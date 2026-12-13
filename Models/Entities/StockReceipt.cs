namespace BookSalesCore.Models.Entities;

// Phiếu nhập kho.
public class StockReceipt
{
    // Nháp: phiếu đã xác nhận bị quản lý mở lại để điều chỉnh (tồn kho đã được trừ lại).
    public const string StatusDraft = "Draft";
    public const string StatusPending = "Pending";
    public const string StatusConfirmed = "Confirmed";

    // Loại phiếu nhập: nhập mua hàng từ nhà cung cấp, hoặc nhập trả hàng bán (sinh khi duyệt đơn trả hàng).
    public const string TypePurchase = "Purchase";
    public const string TypeSalesReturn = "SalesReturn";

    public string ReceiptType { get; set; } = TypePurchase;

    // Phiếu nhập trả hàng bán: đơn trả hàng đã sinh ra phiếu.
    public long? SalesOrderId { get; set; }

    public SalesOrder? SalesOrder { get; set; }

    public long StockReceiptId { get; set; }

    public string ReceiptNumber { get; set; } = string.Empty;

    // Ngày nhập kho.
    public DateTime ReceiptDate { get; set; }

    // Nhà cung cấp (đối tác có IsSupplier = true). Null với phiếu tạo trước khi có danh mục NCC.
    public long? SupplierId { get; set; }

    public Customer? Supplier { get; set; }

    // Tên nhà cung cấp tại thời điểm lập phiếu.
    public string SupplierName { get; set; } = string.Empty;

    public string? Note { get; set; }

    // Pending: chờ quản lý xác nhận; Confirmed: đã xác nhận và đã cộng tồn kho.
    public string Status { get; set; } = StatusPending;

    public string? CreatedByUserId { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public string? ConfirmedByUserId { get; set; }

    public DateTime? ConfirmedAt { get; set; }

    public List<StockReceiptLine> Lines { get; set; } = new();
}
