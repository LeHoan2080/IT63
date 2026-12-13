namespace BookSalesCore.ViewModels.Sales;

public class SalesOrderAuditEventViewModel
{
    public string Action { get; set; } = string.Empty;

    public string? OldValue { get; set; }

    public string? NewValue { get; set; }

    public string? Reason { get; set; }

    public DateTime LocalCreatedAt { get; set; }

    public string ActorName { get; set; } = string.Empty;
}

// Đơn trả hàng của một đơn bán (hiển thị trên chi tiết đơn bán).
public class SalesOrderReturnSummaryViewModel
{
    public long SalesReturnId { get; set; }
    public string OrderNumber { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public string? ReturnReason { get; set; }
    public decimal TotalAmount { get; set; }
}
