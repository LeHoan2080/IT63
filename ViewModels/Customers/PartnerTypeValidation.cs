using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace BookSalesCore.ViewModels.Customers;

// Quy tắc loại đối tác dùng chung cho màn hình Khách hàng và Nhà cung cấp.
public static class PartnerTypeValidation
{
    public const string WalkInCustomerCode = "CUS-WALKIN";

    public static void Validate(ModelStateDictionary modelState, bool isCustomer, bool isSupplier)
    {
        if (!isCustomer && !isSupplier)
        {
            modelState.AddModelError(
                nameof(CustomerCreateViewModel.IsCustomer),
                "Vui lòng chọn ít nhất một loại: khách hàng hoặc nhà cung cấp.");
        }
    }
}
