
namespace BookSalesCore.ViewModels.Books;

public class BookListViewModel
{
    public string? SearchTerm { get; set; }

    public string? Status { get; set; }

    public long? CategoryId { get; set; }

    // Đường dẫn đầy đủ của ngành hàng đang lọc.
    public string? CategoryPath { get; set; }

    public List<Microsoft.AspNetCore.Mvc.Rendering.SelectListItem> CategoryOptions { get; set; } = new();

    public int Page { get; set; } = 1;

    public int PageSize { get; set; } = 20;

    public int TotalItems { get; set; }

    public int TotalPages =>
        (int)Math.Ceiling(TotalItems / (double)PageSize);

    public List<BookListItemViewModel> Books { get; set; } = [];
}

public class BookListItemViewModel
{
    public long BookId { get; set; }

    public string SKU { get; set; } = string.Empty;

    public string? ISBN { get; set; }

    public string BookTitle { get; set; } = string.Empty;

    public long? ProductCategoryId { get; set; }

    // Đường dẫn đầy đủ của ngành hàng.
    public string? CategoryName { get; set; }

    public decimal SalePrice { get; set; }

    public bool IsActive { get; set; }
}
