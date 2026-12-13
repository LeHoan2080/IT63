using System.ComponentModel.DataAnnotations;
using BookSalesCore.ViewModels.Shared;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace BookSalesCore.ViewModels.StockReceipts;

public class StockReceiptListViewModel
{
    public string? SearchTerm { get; set; }
    public DateTime? FromDate { get; set; }
    public DateTime? ToDate { get; set; }
    public string? ReceiptType { get; set; }
    public string? Status { get; set; }
    public int TotalItems { get; set; }
    public List<StockReceiptListItemViewModel> Receipts { get; set; } = new();
}

public class StockReceiptListItemViewModel
{
    public long StockReceiptId { get; set; }
    public string ReceiptNumber { get; set; } = string.Empty;
    public DateTime ReceiptDate { get; set; }
    public string SupplierName { get; set; } = string.Empty;
    public int LineCount { get; set; }
    public int TotalQuantity { get; set; }
    public string Status { get; set; } = string.Empty;
    public string ReceiptType { get; set; } = "Purchase";
}

public class StockReceiptCreateViewModel
{
    // Có giá trị khi điều chỉnh phiếu (Nháp hoặc Chờ xác nhận); null khi tạo mới.
    public long? StockReceiptId { get; set; }

    public string? ReceiptNumber { get; set; }

    public string Status { get; set; } = "Pending";

    [Required(ErrorMessage = "Vui lòng chọn ngày nhập kho.")]
    [DataType(DataType.Date)]
    [Display(Name = "Ngày nhập kho")]
    public DateTime? ReceiptDate { get; set; }

    [Required(ErrorMessage = "Vui lòng chọn nhà cung cấp.")]
    [Display(Name = "Nhà cung cấp")]
    public long? SupplierId { get; set; }

    [StringLength(1000, ErrorMessage = "Ghi chú không được vượt quá 1.000 ký tự.")]
    [Display(Name = "Ghi chú")]
    public string? Note { get; set; }

    public List<StockReceiptLineInputViewModel> Lines { get; set; } =
        new() { new StockReceiptLineInputViewModel() };

    // Nhà cung cấp đang hoạt động để chọn (Value = CustomerId).
    public List<SelectListItem> Suppliers { get; set; } = new();

    // Danh sách sách để chọn (Value = BookId).
    public List<SelectListItem> Books { get; set; } = new();

    // BookId -> SKU, dùng hiển thị mã sản phẩm khi chọn sách.
    public Dictionary<long, string> BookSkus { get; set; } = [];
}

public class StockReceiptLineInputViewModel
{
    [Display(Name = "Sản phẩm")]
    public long? BookId { get; set; }

    [Range(1, 1000000, ErrorMessage = "Số lượng phải lớn hơn 0.")]
    [Display(Name = "Số lượng")]
    public int Quantity { get; set; } = 1;

    [StringLength(30, ErrorMessage = "Đơn vị tính không được vượt quá 30 ký tự.")]
    [Display(Name = "Đơn vị tính")]
    public string? Unit { get; set; } = "Cuốn";
}

public class StockReceiptDetailsViewModel
{
    public string ReceiptType { get; set; } = "Purchase";
    // Phiếu nhập trả hàng bán: đơn trả hàng và đơn bán gốc.
    public long? SalesReturnId { get; set; }
    public string? SalesReturnNumber { get; set; }
    public long? OriginalSalesOrderId { get; set; }
    public string? OriginalOrderNumber { get; set; }
    public bool IsSalesReturn => ReceiptType == "SalesReturn";
    public long StockReceiptId { get; set; }
    public string ReceiptNumber { get; set; } = string.Empty;
    public DateTime ReceiptDate { get; set; }
    public long? SupplierId { get; set; }
    public string? SupplierCode { get; set; }
    public string SupplierName { get; set; } = string.Empty;
    public string? SupplierPhone { get; set; }
    public string? SupplierAddress { get; set; }
    public string? Note { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; }
    public string Status { get; set; } = string.Empty;
    public string? ConfirmedBy { get; set; }
    public DateTime? ConfirmedAt { get; set; }
    public bool CanEdit { get; set; }
    public bool CanConfirm { get; set; }
    public bool CanReopen { get; set; }
    public ReopenInfoViewModel? LastReopen { get; set; }
    public List<StockReceiptLineViewModel> Lines { get; set; } = new();
}

public class StockReceiptLineViewModel
{
    public long BookId { get; set; }
    public string SKU { get; set; } = string.Empty;
    public string BookTitle { get; set; } = string.Empty;
    public int Quantity { get; set; }
    public string Unit { get; set; } = string.Empty;
}
