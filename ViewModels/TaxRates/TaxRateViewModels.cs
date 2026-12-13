using System.ComponentModel.DataAnnotations;

namespace BookSalesCore.ViewModels.TaxRates;

public class TaxRateListItemViewModel
{
    public long TaxRateId { get; set; }
    public string TaxCode { get; set; } = string.Empty;
    public string TaxName { get; set; } = string.Empty;
    public decimal RatePercent { get; set; }
    public bool IsDefault { get; set; }
    public bool IsActive { get; set; }
    public string? Description { get; set; }
    public int UsedLineCount { get; set; }
}

public class TaxRateFormViewModel
{
    public long? TaxRateId { get; set; }

    [Required(ErrorMessage = "Vui lòng nhập mã thuế.")]
    [StringLength(20, ErrorMessage = "Mã thuế tối đa 20 ký tự.")]
    [RegularExpression("^[A-Za-z0-9_-]+$", ErrorMessage = "Mã thuế chỉ gồm chữ, số, gạch ngang hoặc gạch dưới.")]
    [Display(Name = "Mã thuế")]
    public string TaxCode { get; set; } = string.Empty;

    [Required(ErrorMessage = "Vui lòng nhập tên loại thuế.")]
    [StringLength(100, ErrorMessage = "Tên loại thuế tối đa 100 ký tự.")]
    [Display(Name = "Tên loại thuế")]
    public string TaxName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Vui lòng nhập thuế suất.")]
    [Range(typeof(decimal), "0", "100", ErrorMessage = "Thuế suất phải từ 0 đến 100%.")]
    [Display(Name = "Thuế suất (%)")]
    public decimal? RatePercent { get; set; }

    [Display(Name = "Mặc định cho dòng mới")]
    public bool IsDefault { get; set; }

    [Display(Name = "Đang sử dụng")]
    public bool IsActive { get; set; } = true;

    [StringLength(500, ErrorMessage = "Mô tả tối đa 500 ký tự.")]
    [Display(Name = "Mô tả")]
    public string? Description { get; set; }

    // Số dòng đơn bán đang dùng loại thuế này (hiển thị cảnh báo khi đổi thuế suất).
    public int UsedLineCount { get; set; }
}
