using BookSalesCore.Data;
using BookSalesCore.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace BookSalesCore.Services;

// Đọc/ghi cấu hình hệ thống trong bảng AppSettings.
public class AppSettingsService
{
    // Bật: khi đơn bán được xác nhận, phiếu xuất kho được hoàn thành (trừ tồn) ngay.
    // Tắt: phiếu xuất kho chờ quản lý bán hàng hoàn thành.
    public const string AutoCompleteSalesIssueKey = "Inventory.AutoCompleteSalesIssue";

    // Giá trị mặc định khi database chưa có dòng cấu hình.
    private const bool AutoCompleteSalesIssueDefault = true;

    private readonly ApplicationDbContext _context;

    public AppSettingsService(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<bool> GetAutoCompleteSalesIssueAsync()
    {
        var value = await _context.AppSettings
            .AsNoTracking()
            .Where(s => s.Key == AutoCompleteSalesIssueKey)
            .Select(s => s.Value)
            .FirstOrDefaultAsync();

        return bool.TryParse(value, out var enabled) ? enabled : AutoCompleteSalesIssueDefault;
    }

    // Trả về giá trị cũ. Người gọi tự SaveChanges (cùng với nhật ký thao tác).
    public async Task<bool> SetAutoCompleteSalesIssueAsync(bool enabled, string? userId, DateTime now)
    {
        var oldValue = await GetAutoCompleteSalesIssueAsync();
        var setting = await _context.AppSettings.FindAsync(AutoCompleteSalesIssueKey);
        if (setting is null)
        {
            setting = new AppSetting { Key = AutoCompleteSalesIssueKey };
            _context.AppSettings.Add(setting);
        }

        setting.Value = enabled ? "true" : "false";
        setting.UpdatedByUserId = userId;
        setting.UpdatedAt = now;
        return oldValue;
    }
}
