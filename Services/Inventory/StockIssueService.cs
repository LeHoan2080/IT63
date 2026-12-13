using BookSalesCore.Data;
using BookSalesCore.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace BookSalesCore.Services.Inventory;

public enum CompleteStockIssueResult
{
    Completed,
    NotPending,
    InsufficientStock
}

public record CompleteStockIssueOutcome(
    CompleteStockIssueResult Result,
    IReadOnlyList<string> ShortageMessages);

// Nghiệp vụ phiếu xuất kho bán hàng. Người gọi quản lý transaction (BeginTransaction/Commit).
public class StockIssueService
{
    private readonly ApplicationDbContext _context;
    private readonly InventoryService _inventory;

    public StockIssueService(ApplicationDbContext context, InventoryService inventory)
    {
        _context = context;
        _inventory = inventory;
    }

    // Kiểm tra đơn bán có đủ tồn khả dụng để xuất không. Trả về danh sách dòng thiếu (rỗng nếu đủ).
    public async Task<IReadOnlyList<string>> CheckSalesOrderStockAsync(long salesOrderId)
    {
        var lines = await _context.SalesOrderLines
            .AsNoTracking()
            .Where(l => l.SalesOrderId == salesOrderId)
            .Select(l => new { l.BookId, l.SKUSnapshot, l.Quantity })
            .ToListAsync();

        var shortages = await _inventory.CheckAvailabilityAsync(
            lines.Select(l => new StockChange(l.BookId, InventoryService.DefaultSalesUnit, l.Quantity)));

        var skus = lines
            .GroupBy(l => l.BookId)
            .ToDictionary(g => g.Key, g => g.First().SKUSnapshot);

        return shortages
            .Select(s => $"{skus.GetValueOrDefault(s.BookId, s.BookId.ToString())}: cần {s.Required:N0}, khả dụng {s.Available:N0} {s.Unit}")
            .ToList();
    }

    // Sinh phiếu xuất kho (chờ hoàn thành) từ đơn bán đã xác nhận. Nếu đã có phiếu thì trả về phiếu đó.
    public async Task<StockIssue> CreateForSalesOrderAsync(long salesOrderId, string userId, DateTime now)
    {
        var existing = await _context.StockIssues
            .AsNoTracking()
            .FirstOrDefaultAsync(i => i.SalesOrderId == salesOrderId);
        if (existing is not null && existing.Status != StockIssue.StatusCancelled)
        {
            return existing;
        }

        if (existing is not null)
        {
            // Đơn đã hủy được chuyển về nháp rồi xác nhận lại: mỗi đơn chỉ có một phiếu xuất,
            // nên dùng lại phiếu đã hủy, nạp lại dòng theo đơn hiện tại và đưa về chờ hoàn thành.
            return await ReactivateCancelledIssueAsync(existing.StockIssueId, salesOrderId, userId, now);
        }

        var order = await _context.SalesOrders
            .AsNoTracking()
            .Where(o => o.SalesOrderId == salesOrderId)
            .Select(o => new
            {
                o.SalesOrderId,
                o.OrderNumber,
                o.CustomerNameSnapshot,
                Lines = o.Lines
                    .OrderBy(l => l.SalesOrderLineId)
                    .Select(l => new { l.BookId, l.SKUSnapshot, l.BookTitleSnapshot, l.Quantity })
                    .ToList()
            })
            .SingleAsync();

        var issue = new StockIssue
        {
            IssueNumber = $"XK-{await _context.Database.NextValueAsync(SqlServerSequence.StockIssueNumber):D6}",
            IssueDate = TimeZoneInfo.ConvertTimeFromUtc(
                DateTime.SpecifyKind(now, DateTimeKind.Utc), VietnamTime.Zone).Date,
            SalesOrderId = order.SalesOrderId,
            OrderNumberSnapshot = order.OrderNumber,
            CustomerNameSnapshot = order.CustomerNameSnapshot,
            Note = $"Xuất kho bán hàng theo đơn {order.OrderNumber}",
            Status = StockIssue.StatusPending,
            CreatedByUserId = userId,
            CreatedAt = now,
            Lines = order.Lines.Select(l => new StockIssueLine
            {
                BookId = l.BookId,
                SKUSnapshot = l.SKUSnapshot,
                BookTitleSnapshot = l.BookTitleSnapshot,
                Quantity = l.Quantity,
                Unit = InventoryService.DefaultSalesUnit
            }).ToList()
        };

        _context.StockIssues.Add(issue);
        _context.AuditLogs.Add(new AuditLog
        {
            UserId = userId,
            Action = "Created",
            EntityName = "StockIssue",
            EntityId = issue.IssueNumber,
            NewValue = StockIssue.StatusPending,
            Reason = $"Tự động sinh khi xác nhận đơn {order.OrderNumber}",
            CreatedAt = now
        });
        await _context.SaveChangesAsync();

        return issue;
    }

    private async Task<StockIssue> ReactivateCancelledIssueAsync(
        long stockIssueId,
        long salesOrderId,
        string userId,
        DateTime now)
    {
        var issue = await _context.StockIssues
            .Include(i => i.Lines)
            .SingleAsync(i => i.StockIssueId == stockIssueId);
        var order = await _context.SalesOrders
            .AsNoTracking()
            .Where(o => o.SalesOrderId == salesOrderId)
            .Select(o => new
            {
                o.OrderNumber,
                o.CustomerNameSnapshot,
                Lines = o.Lines
                    .OrderBy(l => l.SalesOrderLineId)
                    .Select(l => new { l.BookId, l.SKUSnapshot, l.BookTitleSnapshot, l.Quantity })
                    .ToList()
            })
            .SingleAsync();

        _context.StockIssueLines.RemoveRange(issue.Lines);
        issue.Lines = order.Lines.Select(l => new StockIssueLine
        {
            BookId = l.BookId,
            SKUSnapshot = l.SKUSnapshot,
            BookTitleSnapshot = l.BookTitleSnapshot,
            Quantity = l.Quantity,
            Unit = InventoryService.DefaultSalesUnit
        }).ToList();
        issue.Status = StockIssue.StatusPending;
        issue.IssueDate = TimeZoneInfo.ConvertTimeFromUtc(
            DateTime.SpecifyKind(now, DateTimeKind.Utc), VietnamTime.Zone).Date;
        issue.CustomerNameSnapshot = order.CustomerNameSnapshot;
        issue.CompletedByUserId = null;
        issue.CompletedAt = null;
        issue.CancelledByUserId = null;
        issue.CancelledAt = null;
        issue.CancellationReason = null;

        _context.AuditLogs.Add(new AuditLog
        {
            UserId = userId,
            Action = "Reopened",
            EntityName = "StockIssue",
            EntityId = issue.IssueNumber,
            OldValue = StockIssue.StatusCancelled,
            NewValue = StockIssue.StatusPending,
            Reason = $"Xác nhận lại đơn {order.OrderNumber} sau khi chuyển về nháp",
            CreatedAt = now
        });
        await _context.SaveChangesAsync();

        return issue;
    }

    // Hoàn thành phiếu: chuyển sang Completed và trừ tồn kho. Không đủ tồn thì giữ nguyên phiếu.
    public async Task<CompleteStockIssueOutcome> CompleteAsync(
        long stockIssueId,
        string userId,
        DateTime now,
        bool automatic)
    {
        var issue = await _context.StockIssues
            .AsNoTracking()
            .Where(i => i.StockIssueId == stockIssueId)
            .Select(i => new
            {
                i.IssueNumber,
                i.Status,
                Lines = i.Lines.Select(l => new { l.BookId, l.SKUSnapshot, l.Unit, l.Quantity }).ToList()
            })
            .SingleAsync();

        // Hoàn thành được phiếu Chờ hoàn thành hoặc Nháp (đã mở lại để điều chỉnh).
        if (!CanComplete(issue.Status))
        {
            return new CompleteStockIssueOutcome(CompleteStockIssueResult.NotPending, []);
        }

        // Đổi trạng thái trước: giữ khóa dòng phiếu nên hai người hoàn thành cùng lúc
        // thì người sau sẽ không cập nhật được và không trừ tồn lần hai.
        var updated = await _context.StockIssues
            .Where(i => i.StockIssueId == stockIssueId && i.Status == issue.Status)
            .ExecuteUpdateAsync(s => s
                .SetProperty(i => i.Status, StockIssue.StatusCompleted)
                .SetProperty(i => i.CompletedByUserId, userId)
                .SetProperty(i => i.CompletedAt, now));

        if (updated != 1)
        {
            return new CompleteStockIssueOutcome(CompleteStockIssueResult.NotPending, []);
        }

        var shortages = await _inventory.TryDecreaseAsync(
            issue.Lines.Select(l => new StockChange(l.BookId, l.Unit, l.Quantity)),
            now);

        if (shortages.Count > 0)
        {
            // Trả phiếu về trạng thái trước đó (chưa có dòng tồn nào bị trừ).
            await _context.StockIssues
                .Where(i => i.StockIssueId == stockIssueId)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(i => i.Status, issue.Status)
                    .SetProperty(i => i.CompletedByUserId, (string?)null)
                    .SetProperty(i => i.CompletedAt, (DateTime?)null));

            var skus = issue.Lines
                .GroupBy(l => l.BookId)
                .ToDictionary(g => g.Key, g => g.First().SKUSnapshot);
            var messages = shortages
                .Select(s => $"{skus.GetValueOrDefault(s.BookId, s.BookId.ToString())}: cần {s.Required:N0}, còn {s.Available:N0} {s.Unit}")
                .ToList();

            return new CompleteStockIssueOutcome(CompleteStockIssueResult.InsufficientStock, messages);
        }

        _context.AuditLogs.Add(new AuditLog
        {
            UserId = userId,
            Action = "Completed",
            EntityName = "StockIssue",
            EntityId = issue.IssueNumber,
            OldValue = issue.Status,
            NewValue = StockIssue.StatusCompleted,
            Reason = automatic ? "Tự động hoàn thành theo cấu hình" : null,
            CreatedAt = now
        });
        await _context.SaveChangesAsync();

        return new CompleteStockIssueOutcome(CompleteStockIssueResult.Completed, []);
    }

    public static bool CanComplete(string status) =>
        status is StockIssue.StatusPending or StockIssue.StatusDraft;

    // Mở lại phiếu đã hoàn thành: chuyển về Nháp và cộng trả số lượng đã trừ vào tồn kho,
    // để quản lý điều chỉnh rồi hoàn thành lại. Trả về false nếu phiếu không còn ở trạng thái Đã hoàn thành.
    public async Task<bool> ReopenAsync(long stockIssueId, string userId, DateTime now, string reason)
    {
        var issue = await _context.StockIssues
            .AsNoTracking()
            .Where(i => i.StockIssueId == stockIssueId)
            .Select(i => new
            {
                i.IssueNumber,
                Lines = i.Lines.Select(l => new { l.BookId, l.Unit, l.Quantity }).ToList()
            })
            .SingleAsync();

        // Chỉ người cập nhật được trạng thái mới cộng trả tồn, tránh cộng hai lần khi bấm cùng lúc.
        var updated = await _context.StockIssues
            .Where(i => i.StockIssueId == stockIssueId && i.Status == StockIssue.StatusCompleted)
            .ExecuteUpdateAsync(s => s
                .SetProperty(i => i.Status, StockIssue.StatusDraft)
                .SetProperty(i => i.CompletedByUserId, (string?)null)
                .SetProperty(i => i.CompletedAt, (DateTime?)null));

        if (updated != 1)
        {
            return false;
        }

        await _inventory.IncreaseAsync(
            issue.Lines.Select(l => new StockChange(l.BookId, l.Unit, l.Quantity)),
            now);

        _context.AuditLogs.Add(new AuditLog
        {
            UserId = userId,
            Action = "Reopened",
            EntityName = "StockIssue",
            EntityId = issue.IssueNumber,
            OldValue = StockIssue.StatusCompleted,
            NewValue = StockIssue.StatusDraft,
            Reason = reason,
            CreatedAt = now
        });
        await _context.SaveChangesAsync();

        return true;
    }

    // Hủy phiếu xuất kho của đơn bán bị hủy. Phiếu đã hoàn thành thì hoàn lại tồn kho.
    // Trả về thông báo cho người dùng, hoặc null nếu đơn không có phiếu xuất kho.
    public async Task<string?> CancelForSalesOrderAsync(
        long salesOrderId,
        string userId,
        DateTime now,
        string reason)
    {
        var issue = await _context.StockIssues
            .AsNoTracking()
            .Where(i => i.SalesOrderId == salesOrderId)
            .Select(i => new
            {
                i.StockIssueId,
                i.IssueNumber,
                i.Status,
                Lines = i.Lines.Select(l => new { l.BookId, l.Unit, l.Quantity }).ToList()
            })
            .FirstOrDefaultAsync();

        if (issue is null || issue.Status == StockIssue.StatusCancelled)
        {
            return null;
        }

        var updated = await _context.StockIssues
            .Where(i => i.StockIssueId == issue.StockIssueId && i.Status == issue.Status)
            .ExecuteUpdateAsync(s => s
                .SetProperty(i => i.Status, StockIssue.StatusCancelled)
                .SetProperty(i => i.CancelledByUserId, userId)
                .SetProperty(i => i.CancelledAt, now)
                .SetProperty(i => i.CancellationReason, reason));

        if (updated != 1)
        {
            throw new InvalidOperationException(
                $"Stock issue {issue.IssueNumber} changed while cancelling.");
        }

        var restock = issue.Status == StockIssue.StatusCompleted;
        if (restock)
        {
            await _inventory.IncreaseAsync(
                issue.Lines.Select(l => new StockChange(l.BookId, l.Unit, l.Quantity)),
                now);
        }

        _context.AuditLogs.Add(new AuditLog
        {
            UserId = userId,
            Action = "Cancelled",
            EntityName = "StockIssue",
            EntityId = issue.IssueNumber,
            OldValue = issue.Status,
            NewValue = StockIssue.StatusCancelled,
            Reason = restock ? $"Hủy đơn bán, hoàn lại tồn kho. {reason}" : $"Hủy đơn bán. {reason}",
            CreatedAt = now
        });
        await _context.SaveChangesAsync();

        return restock
            ? $"Phiếu xuất kho {issue.IssueNumber} đã được hủy và hoàn lại tồn kho."
            : $"Phiếu xuất kho {issue.IssueNumber} đã được hủy.";
    }
}
