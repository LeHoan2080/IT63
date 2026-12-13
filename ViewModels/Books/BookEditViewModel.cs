
using System.ComponentModel.DataAnnotations;

namespace BookSalesCore.ViewModels.Books;

public class BookEditViewModel
{
    public long BookId { get; set; }

    [StringLength(20)]
    [Display(Name = "ISBN")]
    public string? ISBN { get; set; }

    [Required(ErrorMessage = "Vui lòng nhập tên sách.")]
    [StringLength(300)]
    [Display(Name = "Tên sách")]
    public string BookTitle { get; set; } = string.Empty;

    [Display(Name = "Ngành hàng")]
    public long? ProductCategoryId { get; set; }

    public List<Microsoft.AspNetCore.Mvc.Rendering.SelectListItem> CategoryOptions { get; set; } = new();

    [Range(typeof(decimal), "0", "999999999999999999",
        ErrorMessage = "Giá bán phải lớn hơn hoặc bằng 0.")]
    [Display(Name = "Giá bán (VND)")]
    public decimal SalePrice { get; set; }

    [Display(Name = "Đang kinh doanh")]
    public bool IsActive { get; set; }
}
