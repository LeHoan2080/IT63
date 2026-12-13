using BookSalesCore.Data;
using BookSalesCore.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace BookSalesCore.Services.Inventory;

// Một thay đổi tồn kho của (sản phẩm, đơn vị tính).
public record StockChange(long BookId, string Unit, int Quantity);

// Dòng thiếu tồn khi xuất kho.
public record StockShortage(long BookId, string Unit, int Required, int Available);

// Cộng/trừ tồn kho trong bảng InventoryBalances.
// Các hàm đều yêu cầu đang có transaction để thay đổi tồn đi cùng thay đổi chứng từ.
public class InventoryService
{
    // Đơn bán không có đơn vị tính; phiếu xuất bán trừ tồn theo đơn vị này.
    public const string DefaultSalesUnit = "Cuốn";

    private readonly ApplicationDbContext _context;

    public InventoryService(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task IncreaseAsync(IEnumerable<StockChange> changes, DateTime now)
    {
        EnsureTransaction();

        foreach (var item in Consolidate(changes))
        {
            // Cộng tồn nếu đã có dòng tồn cho (sản phẩm, đơn vị tính), ngược lại tạo mới.
            // UPDLOCK + SERIALIZABLE giữ khóa để hai giao dịch đồng thời không tạo trùng dòng.
            await _context.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE dbo.InventoryBalances WITH (UPDLOCK, SERIALIZABLE)
                SET QuantityOnHand = QuantityOnHand + {item.Quantity}, UpdatedAt = {now}
                WHERE BookId = {item.BookId} AND Unit = {item.Unit};

                IF @@ROWCOUNT = 0
                    INSERT INTO dbo.InventoryBalances (BookId, Unit, QuantityOnHand, UpdatedAt)
                    VALUES ({item.BookId}, {item.Unit}, {item.Quantity}, {now});
                """);
        }
    }

    // Kiểm tra tồn khả dụng = tồn hiện tại - số lượng đang giữ cho các phiếu xuất chờ hoàn thành.
    // (phiếu xuất Nháp — đã hoàn thành rồi bị mở lại — cũng đang giữ hàng như phiếu chờ hoàn thành).
    // Khóa các dòng tồn đến hết transaction, nên hai đơn xác nhận cùng lúc sẽ được kiểm tra lần lượt.
    public async Task<IReadOnlyList<StockShortage>> CheckAvailabilityAsync(IEnumerable<StockChange> changes)
    {
        EnsureTransaction();

        var shortages = new List<StockShortage>();
        foreach (var item in Consolidate(changes))
        {
            var onHand = await GetLockedQuantityAsync(item);
            var reserved = await _context.StockIssueLines
                .Where(l =>
                    l.BookId == item.BookId &&
                    l.Unit == item.Unit &&
                    (l.StockIssue.Status == StockIssue.StatusPending || l.StockIssue.Status == StockIssue.StatusDraft))
                .SumAsync(l => (int?)l.Quantity) ?? 0;

            var available = Math.Max(0, onHand - reserved);
            if (available < item.Quantity)
            {
                shortages.Add(new StockShortage(item.BookId, item.Unit, item.Quantity, available));
            }
        }

        return shortages;
    }

    // Tồn khả dụng để bán theo đơn vị bán hàng (chỉ đọc, không khóa), dùng để hiển thị trên màn hình.
    // Cùng công thức với CheckAvailabilityAsync: tồn hiện tại - phần giữ cho phiếu xuất chờ hoàn thành.
    // Sách không có trong kết quả nghĩa là khả dụng = 0.
    public async Task<Dictionary<long, int>> GetAvailableSalesQuantitiesAsync()
    {
        const string unit = DefaultSalesUnit;

        var onHand = await _context.InventoryBalances
            .AsNoTracking()
            .Where(b => b.Unit == unit)
            .GroupBy(b => b.BookId)
            .Select(g => new { BookId = g.Key, Quantity = g.Sum(b => b.QuantityOnHand) })
            .ToDictionaryAsync(x => x.BookId, x => x.Quantity);

        var reserved = await _context.StockIssueLines
            .AsNoTracking()
            .Where(l => l.Unit == unit &&
                (l.StockIssue.Status == StockIssue.StatusPending || l.StockIssue.Status == StockIssue.StatusDraft))
            .GroupBy(l => l.BookId)
            .Select(g => new { BookId = g.Key, Quantity = g.Sum(l => l.Quantity) })
            .ToDictionaryAsync(x => x.BookId, x => x.Quantity);

        return onHand.ToDictionary(
            x => x.Key,
            x => Math.Max(0, x.Value - reserved.GetValueOrDefault(x.Key)));
    }

    // Trừ tồn kho nếu tất cả dòng đều đủ hàng. Nếu thiếu, không trừ dòng nào và trả về danh sách thiếu.
    public async Task<IReadOnlyList<StockShortage>> TryDecreaseAsync(
        IEnumerable<StockChange> changes,
        DateTime now)
    {
        EnsureTransaction();

        var items = Consolidate(changes);
        var shortages = new List<StockShortage>();

        // Khóa các dòng tồn (theo thứ tự cố định để tránh deadlock) rồi mới kiểm tra.
        foreach (var item in items)
        {
            var available = await GetLockedQuantityAsync(item);

            if (available < item.Quantity)
            {
                shortages.Add(new StockShortage(item.BookId, item.Unit, item.Quantity, available));
            }
        }

        if (shortages.Count > 0)
        {
            return shortages;
        }

        foreach (var item in items)
        {
            var updated = await _context.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE dbo.InventoryBalances
                SET QuantityOnHand = QuantityOnHand - {item.Quantity}, UpdatedAt = {now}
                WHERE BookId = {item.BookId} AND Unit = {item.Unit} AND QuantityOnHand >= {item.Quantity}
                """);

            if (updated != 1)
            {
                throw new InvalidOperationException(
                    $"Inventory changed while decreasing stock for book {item.BookId} ({item.Unit}).");
            }
        }

        return shortages;
    }

    // Đọc tồn hiện tại và giữ khóa cập nhật đến hết transaction (0 nếu chưa có dòng tồn).
    private async Task<int> GetLockedQuantityAsync(StockChange item) =>
        (await _context.Database
            .SqlQuery<int>($"""
                SELECT QuantityOnHand AS [Value]
                FROM dbo.InventoryBalances WITH (UPDLOCK, HOLDLOCK)
                WHERE BookId = {item.BookId} AND Unit = {item.Unit}
                """)
            .ToListAsync())
            .FirstOrDefault();

    // Gộp dòng cùng sản phẩm + đơn vị tính, không phân biệt hoa/thường ("Cuốn" = "cuốn"),
    // khớp với collation không phân biệt hoa/thường của SQL Server.
    private static List<StockChange> Consolidate(IEnumerable<StockChange> changes) =>
        changes
            .Select(c => c with { Unit = c.Unit.Trim() })
            .GroupBy(c => (c.BookId, Unit: c.Unit.ToUpperInvariant()))
            .Select(g => new StockChange(g.Key.BookId, g.First().Unit, g.Sum(c => c.Quantity)))
            .OrderBy(c => c.BookId)
            .ThenBy(c => c.Unit, StringComparer.OrdinalIgnoreCase)
            .ToList();

    private void EnsureTransaction()
    {
        if (_context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Inventory changes require an active transaction.");
        }
    }
}
