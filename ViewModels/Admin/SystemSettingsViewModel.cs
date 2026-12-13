using System.ComponentModel.DataAnnotations;

namespace BookSalesCore.ViewModels.Admin;

public class SystemSettingsViewModel
{
    [Display(Name = "Tự động hoàn thành phiếu xuất kho bán hàng")]
    public bool AutoCompleteSalesIssue { get; set; }
}
