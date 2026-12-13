namespace BookSalesCore.Models.Entities;

// Tồn kho hiện tại của một sản phẩm theo đơn vị tính.
public class InventoryBalance
{
    public long InventoryBalanceId { get; set; }

    public long BookId { get; set; }

    public Book Book { get; set; } = null!;

    // Đơn vị tính (cuốn, bộ, thùng...). Mỗi sản phẩm có một dòng tồn cho mỗi đơn vị tính.
    public string Unit { get; set; } = string.Empty;

    public int QuantityOnHand { get; set; }

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
