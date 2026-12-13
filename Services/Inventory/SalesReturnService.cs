using BookSalesCore.Data;
using BookSalesCore.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace BookSalesCore.Services.Inventory;

// Một sách trên đơn bán gốc và số lượng còn được trả.
public class ReturnableLine
{
    public long BookId { get; init; }
    public string SKU { get; init; } = string.Empty;
    public string BookTitle { get; init; } = string.Empty;
    public int SoldQuantity { get; init; }
    // Đã nằm trên các đơn trả khác chưa bị hủy (nháp, chờ duyệt, đã duyệt).
    public int ReturnedQuantity { get; init; }
    // Đơn giá lấy theo đơn bán gốc.
    public decimal UnitPrice { get; init; }
    // Thuế theo dòng của đơn bán gốc.
    public long? TaxRateId { get; init; }
    public string? TaxCode { get; init; }
    public decimal TaxRatePercent { get; init; }
    public int ReturnableQuantity => Math.Max(0, SoldQuantity - ReturnedQuantity);
}

// Nghiệp vụ đơn trả hàng bán: kiểm tra đơn gốc, số lượng được trả, duyệt và sinh phiếu nhập trả hàng.
public class SalesReturnService
{
    private readonly ApplicationDbContext _context;
    private readonly InventoryService _inventory;

    public SalesReturnService(ApplicationDbContext context, InventoryService inventory)
    {
        _context = context;
        _inventory = inventory;
    }

    // Trả về lý do không được trả hàng cho đơn gốc, hoặc null nếu được trả.
    public async Task<string?> GetOriginalBlockReasonAsync(SalesOrder original)
    {
        if (original.OrderType != SalesOrder.TypeSale)
        {
            return "Chỉ tạo đơn trả hàng cho đơn bán.";
        }

        if (original.Status != "Confirmed")
        {
            return "Chỉ trả hàng cho đơn bán đã xác nhận.";
        }

        // Hàng phải đã xuất kho (phiếu xuất hoàn thành) thì mới nhập lại được.
        // Đơn xác nhận trước khi có phân hệ Kho không có phiếu xuất: vẫn cho trả.
        var issue = await _context.StockIssues
            .AsNoTracking()
            .Where(i => i.SalesOrderId == original.SalesOrderId)
            .Select(i => new { i.IssueNumber, i.Status })
            .FirstOrDefaultAsync();
        if (issue is not null && issue.Status != StockIssue.StatusCompleted)
        {
            return $"Phiếu xuất kho {issue.IssueNumber} của đơn chưa hoàn thành (hàng chưa xuất) nên chưa thể trả hàng.";
        }

        return null;
    }

    // Số lượng còn được trả theo từng sách của đơn gốc.
    // excludeReturnId: bỏ qua chính đơn trả đang sửa/duyệt khi cộng số đã trả.
    public async Task<List<ReturnableLine>> GetReturnableLinesAsync(long originalId, long? excludeReturnId = null)
    {
        var sold = await _context.SalesOrderLines
            .AsNoTracking()
            .Where(l => l.SalesOrderId == originalId)
            .OrderBy(l => l.SalesOrderLineId)
            .Select(l => new { l.BookId, l.SKUSnapshot, l.BookTitleSnapshot, l.Quantity, l.UnitPrice, l.TaxRateId, l.TaxCodeSnapshot, l.TaxRatePercent })
            .ToListAsync();

        var returned = await _context.SalesOrderLines
            .AsNoTracking()
            .Where(l =>
                l.SalesOrder.OriginalSalesOrderId == originalId &&
                l.SalesOrder.OrderType == SalesOrder.TypeReturn &&
                l.SalesOrder.Status != "Cancelled" &&
                (excludeReturnId == null || l.SalesOrderId != excludeReturnId))
            .GroupBy(l => l.BookId)
            .Select(g => new { BookId = g.Key, Quantity = g.Sum(l => l.Quantity) })
            .ToDictionaryAsync(x => x.BookId, x => x.Quantity);

        return sold
            .GroupBy(l => l.BookId)
            .Select(g => new ReturnableLine
            {
                BookId = g.Key,
                SKU = g.First().SKUSnapshot,
                BookTitle = g.First().BookTitleSnapshot,
                SoldQuantity = g.Sum(l => l.Quantity),
                ReturnedQuantity = returned.GetValueOrDefault(g.Key),
                // Một sách xuất hiện nhiều dòng: lấy đơn giá của dòng có số lượng lớn nhất.
                UnitPrice = g.OrderByDescending(l => l.Quantity).First().UnitPrice,
                TaxRateId = g.OrderByDescending(l => l.Quantity).First().TaxRateId,
                TaxCode = g.OrderByDescending(l => l.Quantity).First().TaxCodeSnapshot,
                TaxRatePercent = g.OrderByDescending(l => l.Quantity).First().TaxRatePercent
            })
            .ToList();
    }

    // Đơn bán có đơn trả hàng chưa bị hủy (dùng để chặn hủy đơn gốc).
    public Task<bool> HasActiveReturnsAsync(long originalId) =>
        _context.SalesOrders.AnyAsync(o =>
            o.OriginalSalesOrderId == originalId &&
            o.OrderType == SalesOrder.TypeReturn &&
            o.Status != "Cancelled");

    // Kiểm tra số lượng trả theo sách so với số còn được trả. Trả về danh sách lỗi (rỗng nếu hợp lệ).
    public static List<string> ValidateQuantities(
        IReadOnlyDictionary<long, int> requested,
        IReadOnlyList<ReturnableLine> returnable)
    {
        var errors = new List<string>();
        foreach (var (bookId, quantity) in requested)
        {
            var line = returnable.FirstOrDefault(r => r.BookId == bookId);
            if (line is null)
            {
                errors.Add("Có sách không thuộc đơn bán gốc.");
            }
            else if (quantity > line.ReturnableQuantity)
            {
                errors.Add($"{line.SKU} - {line.BookTitle}: chỉ còn được trả {line.ReturnableQuantity} (đã bán {line.SoldQuantity}, đã trả/đang trả {line.ReturnedQuantity}).");
            }
        }

        return errors;
    }

    // Duyệt đơn trả (Chờ duyệt -> Đã duyệt), sinh phiếu nhập kho loại "Nhập trả hàng bán" đã xác nhận và cộng tồn.
    // Gọi trong transaction. Trả về (phiếu nhập, null) hoặc (null, lỗi).
    public async Task<(StockReceipt? Receipt, string? Error)> ApproveAsync(long returnId, string userId, DateTime now)
    {
        var order = await _context.SalesOrders
            .Include(o => o.Lines)
            .Include(o => o.OriginalSalesOrder)
            .FirstOrDefaultAsync(o => o.SalesOrderId == returnId && o.OrderType == SalesOrder.TypeReturn);
        if (order is null)
        {
            return (null, "Không tìm thấy đơn trả hàng.");
        }

        if (order.Status != "Sent")
        {
            return (null, $"Chỉ duyệt được đơn trả đang chờ duyệt. Đơn {order.OrderNumber} đang ở trạng thái {BookSalesCore.ViewModels.Shared.DocumentStatus.ReturnLabel(order.Status)}.");
        }

        // Kiểm tra lại trong transaction: đơn gốc vẫn hợp lệ và không trả vượt số đã bán.
        var blockReason = await GetOriginalBlockReasonAsync(order.OriginalSalesOrder!);
        if (blockReason is not null)
        {
            return (null, blockReason);
        }

        var requested = order.Lines
            .GroupBy(l => l.BookId)
            .ToDictionary(g => g.Key, g => g.Sum(l => l.Quantity));
        var errors = ValidateQuantities(requested, await GetReturnableLinesAsync(order.OriginalSalesOrderId!.Value, order.SalesOrderId));
        if (errors.Count > 0)
        {
            return (null, "Số lượng trả vượt số còn được trả: " + string.Join(" ", errors));
        }

        var updated = await _context.SalesOrders
            .Where(o => o.SalesOrderId == returnId && o.Status == "Sent")
            .ExecuteUpdateAsync(s => s
                .SetProperty(o => o.Status, "Confirmed")
                .SetProperty(o => o.ConfirmedByUserId, userId)
                .SetProperty(o => o.ConfirmedAt, now)
                .SetProperty(o => o.UpdatedAt, now));
        if (updated == 0)
        {
            return (null, "Đơn trả hàng vừa được người khác xử lý. Vui lòng tải lại trang.");
        }

        var receipt = new StockReceipt
        {
            ReceiptNumber = $"NK-{await _context.Database.NextValueAsync(SqlServerSequence.StockReceiptNumber):D6}",
            ReceiptDate = VietnamTime.FromUtc(now).Date,
            ReceiptType = StockReceipt.TypeSalesReturn,
            SalesOrderId = order.SalesOrderId,
            SupplierId = null,
            SupplierName = order.CustomerNameSnapshot,
            Note = $"Nhập trả hàng bán theo đơn {order.OrderNumber} (đơn gốc {order.OriginalSalesOrder!.OrderNumber}). Lý do: {order.ReturnReason}",
            Status = StockReceipt.StatusConfirmed,
            CreatedByUserId = userId,
            CreatedAt = now,
            ConfirmedByUserId = userId,
            ConfirmedAt = now,
            Lines = order.Lines.Select(l => new StockReceiptLine
            {
                BookId = l.BookId,
                SKUSnapshot = l.SKUSnapshot,
                BookTitleSnapshot = l.BookTitleSnapshot,
                Quantity = l.Quantity,
                Unit = InventoryService.DefaultSalesUnit
            }).ToList()
        };
        if (receipt.Note.Length > 1000)
        {
            receipt.Note = receipt.Note[..1000];
        }

        _context.StockReceipts.Add(receipt);

        await _inventory.IncreaseAsync(
            receipt.Lines.Select(l => new StockChange(l.BookId, l.Unit, l.Quantity)),
            now);

        _context.AuditLogs.Add(new AuditLog
        {
            UserId = userId,
            Action = "Confirmed",
            EntityName = "SalesReturn",
            EntityId = order.OrderNumber,
            OldValue = "Sent",
            NewValue = "Confirmed",
            Reason = $"Duyệt đơn trả hàng, sinh phiếu nhập {receipt.ReceiptNumber}",
            CreatedAt = now
        });
        _context.AuditLogs.Add(new AuditLog
        {
            UserId = userId,
            Action = "Confirmed",
            EntityName = "StockReceipt",
            EntityId = receipt.ReceiptNumber,
            NewValue = StockReceipt.StatusConfirmed,
            Reason = $"Nhập trả hàng bán theo đơn {order.OrderNumber}",
            CreatedAt = now
        });

        await _context.SaveChangesAsync();
        return (receipt, null);
    }
}
