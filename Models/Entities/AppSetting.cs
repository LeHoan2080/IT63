namespace BookSalesCore.Models.Entities;

// Cấu hình hệ thống dạng khóa - giá trị, do quản trị viên thay đổi.
public class AppSetting
{
    public string Key { get; set; } = string.Empty;

    public string Value { get; set; } = string.Empty;

    public string? UpdatedByUserId { get; set; }

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
