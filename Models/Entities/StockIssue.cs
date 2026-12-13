namespace BookSalesCore.Models.Entities;

// Phiếu xuất kho bán hàng, sinh tự động khi đơn bán được xác nhận.
public class StockIssue
{
    // Nháp: phiếu đã hoàn thành bị quản lý mở lại để điều chỉnh (tồn kho đã được cộng trả lại).
    public const string StatusDraft = "Draft";
    public const string StatusPending = "Pending";
    public const string StatusCompleted = "Completed";
    public const string StatusCancelled = "Cancelled";

    public long StockIssueId { get; set; }

    public string IssueNumber { get; set; } = string.Empty;

    // Ngày xuất kho (ngày Việt Nam).
    public DateTime IssueDate { get; set; }

    public long SalesOrderId { get; set; }

    public SalesOrder SalesOrder { get; set; } = null!;

    public string OrderNumberSnapshot { get; set; } = string.Empty;

    // Đơn vị nhận hàng (khách hàng của đơn bán).
    public string CustomerNameSnapshot { get; set; } = string.Empty;

    public string? Note { get; set; }

    // Pending: chờ hoàn thành; Completed: đã trừ tồn kho; Cancelled: đơn bán bị hủy.
    public string Status { get; set; } = StatusPending;

    public string? CreatedByUserId { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public string? CompletedByUserId { get; set; }

    public DateTime? CompletedAt { get; set; }

    public string? CancelledByUserId { get; set; }

    public DateTime? CancelledAt { get; set; }

    public string? CancellationReason { get; set; }

    public List<StockIssueLine> Lines { get; set; } = new();
}
