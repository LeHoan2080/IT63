namespace BookSalesCore.Models.Entities;

// Loại thuế bán hàng (VAT 0%, 5%, 8%, 10%...). Dòng đơn bán lưu lại % thuế tại thời điểm lập.
public class TaxRate
{
    public long TaxRateId { get; set; }

    public string TaxCode { get; set; } = string.Empty;

    public string TaxName { get; set; } = string.Empty;

    // Thuế suất theo %, ví dụ 8 = 8%.
    public decimal RatePercent { get; set; }

    // Loại thuế được chọn sẵn cho dòng mới trên đơn bán.
    public bool IsDefault { get; set; }

    public bool IsActive { get; set; } = true;

    public string? Description { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public DateTime? UpdatedAt { get; set; }
}
