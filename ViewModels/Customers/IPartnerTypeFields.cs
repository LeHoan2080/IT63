namespace BookSalesCore.ViewModels.Customers;

// Hai cờ loại đối tác, dùng cho partial _PartnerTypeFields.
public interface IPartnerTypeFields
{
    bool IsCustomer { get; set; }

    bool IsSupplier { get; set; }
}
