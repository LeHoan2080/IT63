using BookSalesCore.Models.Entities;

namespace BookSalesCore.ViewModels.Suppliers;

public class SupplierListViewModel
{
    public string? SearchTerm { get; set; }
    public string? Status { get; set; }
    public int TotalItems { get; set; }
    public List<Customer> Suppliers { get; set; } = [];
}

public class SupplierDetailsViewModel
{
    public long SupplierId { get; set; }
    public string SupplierCode { get; set; } = string.Empty;
    public string SupplierName { get; set; } = string.Empty;
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Address { get; set; }
    public bool IsActive { get; set; }
    public bool IsCustomer { get; set; }

    public int TotalReceipts { get; set; }
    public int ConfirmedReceipts { get; set; }
    public int ConfirmedQuantity { get; set; }

    public List<SupplierReceiptListItemViewModel> Receipts { get; set; } = [];
}

public class SupplierReceiptListItemViewModel
{
    public long StockReceiptId { get; set; }
    public string ReceiptNumber { get; set; } = string.Empty;
    public DateTime ReceiptDate { get; set; }
    public string Status { get; set; } = string.Empty;
    public int LineCount { get; set; }
    public int TotalQuantity { get; set; }
}
