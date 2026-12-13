namespace BookSalesCore.Models.Entities;

// Lịch sử thay đổi giá bán của sách. OldPrice = null là giá khởi tạo khi tạo sách.
public class BookPriceHistory
{
    public long BookPriceHistoryId { get; set; }

    public long BookId { get; set; }

    public Book Book { get; set; } = null!;

    public decimal? OldPrice { get; set; }

    public decimal NewPrice { get; set; }

    public string Unit { get; set; } = string.Empty;

    public DateTime ChangedAt { get; set; } = DateTime.UtcNow;

    public string? ChangedByUserId { get; set; }

    public string? Note { get; set; }
}
