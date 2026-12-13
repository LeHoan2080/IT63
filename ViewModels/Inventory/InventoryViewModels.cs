namespace BookSalesCore.ViewModels.Inventory;

public class InventoryListViewModel
{
    public string? SearchTerm { get; set; }
    public int TotalItems { get; set; }
    public int TotalProducts { get; set; }
    public int PendingReceiptCount { get; set; }
    public List<InventoryListItemViewModel> Items { get; set; } = new();
}

public class InventoryListItemViewModel
{
    public long BookId { get; set; }
    public string SKU { get; set; } = string.Empty;
    public string BookTitle { get; set; } = string.Empty;
    public bool IsActive { get; set; }
    public int QuantityOnHand { get; set; }
    public string Unit { get; set; } = string.Empty;
    public DateTime UpdatedAt { get; set; }
}
