using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace BookSalesCore.ViewModels.Admin;

public class SystemSettingsViewModel
{
    [BindRequired]
    [Display(Name = "Tự động hoàn thành phiếu xuất kho bán hàng")]
    public bool AutoCompleteSalesIssue { get; set; }
}
