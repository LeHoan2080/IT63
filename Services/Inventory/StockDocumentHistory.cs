using BookSalesCore.Data;
using BookSalesCore.ViewModels.Shared;
using Microsoft.EntityFrameworkCore;

namespace BookSalesCore.Services.Inventory;

public static class StockDocumentHistory
{
    // Lần mở lại gần nhất của chứng từ kho (người mở, thời điểm theo giờ Việt Nam, lý do).
    public static async Task<ReopenInfoViewModel?> GetLastReopenAsync(
        this ApplicationDbContext context,
        string entityName,
        string documentNumber)
    {
        var log = await context.AuditLogs
            .AsNoTracking()
            .Where(a => a.EntityName == entityName && a.EntityId == documentNumber && a.Action == "Reopened")
            .OrderByDescending(a => a.CreatedAt)
            .Select(a => new
            {
                a.CreatedAt,
                a.Reason,
                UserName = context.AppUsers.Where(u => u.Id == a.UserId).Select(u => u.UserName).FirstOrDefault()
            })
            .FirstOrDefaultAsync();

        return log is null
            ? null
            : new ReopenInfoViewModel
            {
                ReopenedBy = log.UserName,
                ReopenedAt = VietnamTime.FromUtc(log.CreatedAt),
                Reason = log.Reason
            };
    }
}
