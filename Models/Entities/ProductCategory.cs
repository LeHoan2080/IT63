namespace BookSalesCore.Models.Entities;

// Ngành hàng sản phẩm, dạng cây (có ngành hàng cấp cha).
public class ProductCategory
{
    public long ProductCategoryId { get; set; }

    public string CategoryCode { get; set; } = string.Empty;

    public string CategoryName { get; set; } = string.Empty;

    public long? ParentCategoryId { get; set; }

    public ProductCategory? ParentCategory { get; set; }

    public List<ProductCategory> Children { get; set; } = new();

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public DateTime? UpdatedAt { get; set; }
}
