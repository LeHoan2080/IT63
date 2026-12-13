namespace BookSalesCore.Models.Entities;

// Dòng sản phẩm trong phiếu nhập kho.
public class StockReceiptLine
{
    public long StockReceiptLineId { get; set; }

    public long StockReceiptId { get; set; }

    public StockReceipt StockReceipt { get; set; } = null!;

    public long BookId { get; set; }

    public Book Book { get; set; } = null!;

    public string SKUSnapshot { get; set; } = string.Empty;

    public string BookTitleSnapshot { get; set; } = string.Empty;

    public int Quantity { get; set; }

    // Đơn vị tính (cuốn, bộ, thùng...).
    public string Unit { get; set; } = string.Empty;
}
