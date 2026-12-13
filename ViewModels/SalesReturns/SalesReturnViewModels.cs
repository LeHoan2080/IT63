using System.ComponentModel.DataAnnotations;
using BookSalesCore.Models.Entities;
using BookSalesCore.ViewModels.Sales;

namespace BookSalesCore.ViewModels.SalesReturns;

public class SalesReturnListItemViewModel
{
    public long SalesReturnId { get; set; }
    public string OrderNumber { get; set; } = string.Empty;
    public long OriginalSalesOrderId { get; set; }
    public string OriginalOrderNumber { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public DateTime OrderDate { get; set; }
    public string Status { get; set; } = string.Empty;
    public string? ReturnReason { get; set; }
    public int TotalQuantity { get; set; }
    public decimal TotalAmount { get; set; }
}

public class SalesReturnListViewModel
{
    public string? SearchTerm { get; set; }
    public string? Status { get; set; }
    public DateTime? FromDate { get; set; }
    public DateTime? ToDate { get; set; }
    public int TotalItems { get; set; }
    public decimal TotalReturnAmount { get; set; }
    public List<SalesReturnListItemViewModel> Items { get; set; } = new();
}

// Biểu mẫu tạo / sửa đơn trả hàng: các dòng lấy từ đơn bán gốc, người dùng nhập số lượng trả.
public class SalesReturnFormViewModel
{
    public long? SalesReturnId { get; set; }
    public string? OrderNumber { get; set; }
    public string Status { get; set; } = "Draft";

    public long OriginalSalesOrderId { get; set; }
    public string OriginalOrderNumber { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;

    [Display(Name = "Lý do trả hàng")]
    [Required(ErrorMessage = "Vui lòng nhập lý do trả hàng.")]
    [StringLength(500, ErrorMessage = "Lý do trả hàng tối đa 500 ký tự.")]
    public string? ReturnReason { get; set; }

    [Display(Name = "Ghi chú")]
    [StringLength(1000, ErrorMessage = "Ghi chú tối đa 1000 ký tự.")]
    public string? Note { get; set; }

    // true: lưu và gửi quản lý duyệt luôn; false: lưu nháp.
    public bool SubmitForApproval { get; set; }

    public List<SalesReturnLineInputViewModel> Lines { get; set; } = new();
}

public class SalesReturnLineInputViewModel
{
    public long BookId { get; set; }
    public string SKU { get; set; } = string.Empty;
    public string BookTitle { get; set; } = string.Empty;
    public int SoldQuantity { get; set; }
    public int ReturnableQuantity { get; set; }
    public decimal UnitPrice { get; set; }
    public string? TaxCode { get; set; }
    public decimal TaxRatePercent { get; set; }

    [Range(0, 1_000_000, ErrorMessage = "Số lượng trả không hợp lệ.")]
    public int Quantity { get; set; }
}

public class SalesReturnDetailsViewModel
{
    public SalesOrder Order { get; set; } = null!;
    public string OriginalOrderNumber { get; set; } = string.Empty;
    public DateTime LocalOrderDate { get; set; }
    public string CreatedByName { get; set; } = string.Empty;
    public string? ConfirmedByName { get; set; }
    public DateTime? LocalConfirmedAt { get; set; }
    public string? CancelledByName { get; set; }
    public DateTime? LocalCancelledAt { get; set; }
    public long? StockReceiptId { get; set; }
    public string? StockReceiptNumber { get; set; }
    public bool CanEdit { get; set; }
    public bool CanApprove { get; set; }
    public bool CanCancel { get; set; }
    public List<SalesOrderAuditEventViewModel> History { get; set; } = new();
}
