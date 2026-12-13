using BookSalesCore.ViewModels.Shared;
namespace BookSalesCore.ViewModels.StockIssues;

public class StockIssueListViewModel
{
    public string? SearchTerm { get; set; }
    public DateTime? FromDate { get; set; }
    public DateTime? ToDate { get; set; }
    public string? Status { get; set; }
    public int TotalItems { get; set; }
    public bool AutoCompleteEnabled { get; set; }
    public List<StockIssueListItemViewModel> Issues { get; set; } = new();
}

public class StockIssueListItemViewModel
{
    public long StockIssueId { get; set; }
    public string IssueNumber { get; set; } = string.Empty;
    public DateTime IssueDate { get; set; }
    public string OrderNumber { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public int LineCount { get; set; }
    public int TotalQuantity { get; set; }
}

public class StockIssueDetailsViewModel
{
    public long CustomerId { get; set; }
    public long StockIssueId { get; set; }
    public string IssueNumber { get; set; } = string.Empty;
    public DateTime IssueDate { get; set; }
    public long SalesOrderId { get; set; }
    public string OrderNumber { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public string? Note { get; set; }
    public string Status { get; set; } = string.Empty;
    public string? CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; }
    public string? CompletedBy { get; set; }
    public DateTime? CompletedAt { get; set; }
    public string? CancelledBy { get; set; }
    public DateTime? CancelledAt { get; set; }
    public string? CancellationReason { get; set; }
    public bool CanEdit { get; set; }
    public bool CanComplete { get; set; }
    public bool CanReopen { get; set; }
    public ReopenInfoViewModel? LastReopen { get; set; }
    public List<StockIssueLineViewModel> Lines { get; set; } = new();
}

public class StockIssueLineViewModel
{
    public long BookId { get; set; }
    public string SKU { get; set; } = string.Empty;
    public string BookTitle { get; set; } = string.Empty;
    public int Quantity { get; set; }
    public string Unit { get; set; } = string.Empty;

    // Tồn hiện tại, chỉ hiển thị khi phiếu đang chờ hoàn thành.
    public int? Available { get; set; }
}

// Điều chỉnh phiếu xuất kho ở trạng thái Nháp (đã mở lại) hoặc Chờ hoàn thành.
public class StockIssueEditViewModel
{
    public long StockIssueId { get; set; }
    public string IssueNumber { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public long SalesOrderId { get; set; }
    public string OrderNumber { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;

    [System.ComponentModel.DataAnnotations.Required(ErrorMessage = "Vui lòng chọn ngày xuất kho.")]
    [System.ComponentModel.DataAnnotations.DataType(System.ComponentModel.DataAnnotations.DataType.Date)]
    [System.ComponentModel.DataAnnotations.Display(Name = "Ngày xuất kho")]
    public DateTime? IssueDate { get; set; }

    [System.ComponentModel.DataAnnotations.StringLength(1000, ErrorMessage = "Ghi chú không được vượt quá 1.000 ký tự.")]
    [System.ComponentModel.DataAnnotations.Display(Name = "Ghi chú")]
    public string? Note { get; set; }

    public List<StockIssueLineInputViewModel> Lines { get; set; } = new();

    // Danh sách sách để chọn (Value = BookId) và BookId -> SKU.
    public List<Microsoft.AspNetCore.Mvc.Rendering.SelectListItem> Books { get; set; } = new();
    public Dictionary<long, string> BookSkus { get; set; } = [];
}

public class StockIssueLineInputViewModel
{
    public long? BookId { get; set; }

    [System.ComponentModel.DataAnnotations.Range(1, 1000000, ErrorMessage = "Số lượng phải lớn hơn 0.")]
    public int Quantity { get; set; } = 1;

    [System.ComponentModel.DataAnnotations.StringLength(30, ErrorMessage = "Đơn vị tính không được vượt quá 30 ký tự.")]
    public string? Unit { get; set; } = "Cuốn";
}
