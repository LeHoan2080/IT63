
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace BookSalesCore.ViewModels.Sales;

public class SalesOrderCreateViewModel
{
    [Required(ErrorMessage = "Vui lòng chọn khách hàng.")]
    [Display(Name = "Khách hàng")]
    public long? CustomerId { get; set; }

    [StringLength(1000, ErrorMessage = "Ghi chú không được vượt quá 1.000 ký tự.")]
    [Display(Name = "Ghi chú")]
    public string? Note { get; set; }

    public List<SelectListItem> Customers { get; set; } = new();

    public List<SalesOrderLineInputViewModel> Lines { get; set; } =
        new() { new SalesOrderLineInputViewModel() };

    public List<SelectListItem> Books { get; set; } = new();

    public Dictionary<long, decimal> BookPrices { get; set; } = [];

    // Loại thuế chọn được cho dòng sản phẩm và loại thuế mặc định cho dòng mới.
    public List<SalesTaxOptionViewModel> TaxRates { get; set; } = [];

    public long? DefaultTaxRateId { get; set; }

    // BookId -> tồn khả dụng để bán (đơn vị bán hàng). Không có trong từ điển = 0.
    public Dictionary<long, int> BookAvailable { get; set; } = [];

    public string SalesUnit { get; set; } = string.Empty;
}

public class SalesOrderLineInputViewModel
{
    public long? ExistingLineId { get; set; }

    public long? OriginalBookId { get; set; }

    public decimal? UnitPricePreview { get; set; }

    [Display(Name = "Thuế")]
    public long? TaxRateId { get; set; }

    // % thuế đã lưu trên dòng cũ (giữ nguyên nếu không đổi loại thuế).
    public decimal? TaxRatePreview { get; set; }

    public long? OriginalTaxRateId { get; set; }

    [Display(Name = "Sách")]
    public long? BookId { get; set; }

    [Range(1, 100000, ErrorMessage = "Số lượng phải lớn hơn 0.")]
    [Display(Name = "Số lượng")]
    public int Quantity { get; set; } = 1;
}

public class SalesTaxOptionViewModel
{
    public long TaxRateId { get; set; }

    public string TaxCode { get; set; } = string.Empty;

    public string TaxName { get; set; } = string.Empty;

    public decimal RatePercent { get; set; }

    public bool IsActive { get; set; }
}
