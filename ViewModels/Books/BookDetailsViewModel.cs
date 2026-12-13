namespace BookSalesCore.ViewModels.Books;

public class BookDetailsViewModel
{
    public long BookId { get; set; }

    public string SKU { get; set; } = string.Empty;

    public string? ISBN { get; set; }

    public string BookTitle { get; set; } = string.Empty;

    public long? ProductCategoryId { get; set; }

    // Đường dẫn đầy đủ của ngành hàng (Cha / Con).
    public string? CategoryName { get; set; }

    public decimal SalePrice { get; set; }

    public bool IsActive { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public string SalesUnit { get; set; } = string.Empty;

    public bool CanUpdatePrice { get; set; }

    public List<BookPriceHistoryItemViewModel> PriceHistory { get; set; } = [];
}

public class BookPriceHistoryItemViewModel
{
    public DateTime ChangedAt { get; set; }

    public decimal? OldPrice { get; set; }

    public decimal NewPrice { get; set; }

    public string Unit { get; set; } = string.Empty;

    public string? ChangedBy { get; set; }

    public string? Note { get; set; }
}

// Dữ liệu gửi lên từ cửa sổ Cập nhật giá.
public class BookPriceUpdateViewModel
{
    public long BookId { get; set; }

    // Giá đang hiển thị khi mở cửa sổ, dùng để phát hiện người khác vừa đổi giá.
    public decimal CurrentPrice { get; set; }

    [System.ComponentModel.DataAnnotations.Required(ErrorMessage = "Vui lòng nhập giá mới.")]
    [System.ComponentModel.DataAnnotations.Range(typeof(decimal), "0", "999999999999999999", ErrorMessage = "Giá mới phải lớn hơn hoặc bằng 0.")]
    public decimal? NewPrice { get; set; }

    [System.ComponentModel.DataAnnotations.StringLength(500, ErrorMessage = "Ghi chú tối đa 500 ký tự.")]
    public string? Note { get; set; }
}
