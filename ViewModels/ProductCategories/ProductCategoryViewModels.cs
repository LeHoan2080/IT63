using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace BookSalesCore.ViewModels.ProductCategories;

public class ProductCategoryListViewModel
{
    public string? SearchTerm { get; set; }
    public int TotalItems { get; set; }
    public List<ProductCategoryListItemViewModel> Categories { get; set; } = new();
}

public class ProductCategoryListItemViewModel
{
    public long ProductCategoryId { get; set; }
    public string CategoryCode { get; set; } = string.Empty;
    public string CategoryName { get; set; } = string.Empty;
    public string FullPath { get; set; } = string.Empty;
    public string? ParentFullPath { get; set; }
    public int Depth { get; set; }
    public int ProductCount { get; set; }
}

public class ProductCategoryFormViewModel
{
    // Null khi tạo mới.
    public long? ProductCategoryId { get; set; }

    [Required(ErrorMessage = "Vui lòng nhập mã ngành hàng.")]
    [StringLength(30, ErrorMessage = "Mã ngành hàng không được vượt quá 30 ký tự.")]
    [RegularExpression(@"^[A-Za-z0-9._-]+$", ErrorMessage = "Mã ngành hàng chỉ gồm chữ, số và các ký tự . _ -")]
    [Display(Name = "Mã ngành hàng")]
    public string CategoryCode { get; set; } = string.Empty;

    [Required(ErrorMessage = "Vui lòng nhập tên ngành hàng.")]
    [StringLength(150, ErrorMessage = "Tên ngành hàng không được vượt quá 150 ký tự.")]
    [Display(Name = "Tên ngành hàng")]
    public string CategoryName { get; set; } = string.Empty;

    [Display(Name = "Ngành hàng cấp cha")]
    public long? ParentCategoryId { get; set; }

    public List<SelectListItem> ParentOptions { get; set; } = new();
}

public class ProductCategoryDetailsViewModel
{
    public long ProductCategoryId { get; set; }
    public string CategoryCode { get; set; } = string.Empty;
    public string CategoryName { get; set; } = string.Empty;
    public string FullPath { get; set; } = string.Empty;
    public long? ParentCategoryId { get; set; }
    public string? ParentFullPath { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }

    // Số sản phẩm thuộc ngành hàng này và các ngành hàng con (cho smart button).
    public int ProductCount { get; set; }

    // Số sản phẩm gắn trực tiếp vào ngành hàng này.
    public int DirectProductCount { get; set; }

    public List<ProductCategoryChildViewModel> Children { get; set; } = new();
}

public class ProductCategoryChildViewModel
{
    public long ProductCategoryId { get; set; }
    public string CategoryCode { get; set; } = string.Empty;
    public string CategoryName { get; set; } = string.Empty;
}
