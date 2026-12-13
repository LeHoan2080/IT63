using System.ComponentModel.DataAnnotations;

namespace BookSalesCore.Models.Entities;

public class SalesOrder
{
    // Loại chứng từ: Sale = đơn bán, Return = đơn trả hàng bán (dùng chung bảng SalesOrders).
    public const string TypeSale = "Sale";
    public const string TypeReturn = "Return";

    public long SalesOrderId { get; set; }

    [Required]
    [StringLength(30)]
    public string OrderNumber { get; set; } = string.Empty;

    public DateTime OrderDate { get; set; } = DateTime.UtcNow;

    public long CustomerId { get; set; }

    public Customer Customer { get; set; } = null!;

    [Required]
    [StringLength(200)]
    public string CustomerNameSnapshot { get; set; } = string.Empty;

    [Required]
    [StringLength(450)]
    public string CreatedByUserId { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public DateTime? UpdatedAt { get; set; }

    [Required]
    [StringLength(20)]
    public string Status { get; set; } = "Draft";

    [StringLength(1000)]
    public string? Note { get; set; }

    public decimal TotalAmount { get; set; }

    // Tổng tiền thuế của các dòng.
    public decimal TaxAmount { get; set; }

    // Cột tính toán trong database: TotalAmount + TaxAmount.
    public decimal TotalAfterTax { get; private set; }

    public string? SentByUserId { get; set; }

    public DateTime? SentAt { get; set; }

    public string? ConfirmedByUserId { get; set; }

    public DateTime? ConfirmedAt { get; set; }

    public string? CancelledByUserId { get; set; }

    public DateTime? CancelledAt { get; set; }

    [StringLength(500)]
    public string? CancellationReason { get; set; }

    public string OrderType { get; set; } = TypeSale;

    // Đơn trả hàng: đơn bán gốc được trả.
    public long? OriginalSalesOrderId { get; set; }

    public SalesOrder? OriginalSalesOrder { get; set; }

    // Đơn trả hàng: lý do khách trả hàng.
    [StringLength(500)]
    public string? ReturnReason { get; set; }

    public byte[] RowVersion { get; set; } = [];

    public ICollection<SalesOrderLine> Lines { get; set; }
        = new List<SalesOrderLine>();
}