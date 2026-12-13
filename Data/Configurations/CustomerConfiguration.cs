
using BookSalesCore.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BookSalesCore.Data.Configurations;

public class CustomerConfiguration
    : IEntityTypeConfiguration<Customer>
{
    public void Configure(EntityTypeBuilder<Customer> builder)
    {
        builder.ToTable("Customers", table =>
        {
            table.HasCheckConstraint(
                "CK_Customers_WalkIn_Active",
                "[CustomerCode] <> 'CUS-WALKIN' OR [IsActive] = 1");
            table.HasCheckConstraint(
                "CK_Customers_PartnerType",
                "[IsCustomer] = 1 OR [IsSupplier] = 1");
            table.HasCheckConstraint(
                "CK_Customers_WalkIn_IsCustomer",
                "[CustomerCode] <> 'CUS-WALKIN' OR [IsCustomer] = 1");
        });

        builder.HasKey(c => c.CustomerId);

        builder.Property(c => c.CustomerId)
            .UseIdentityColumn();

        builder.Property(c => c.CustomerCode)
            .HasMaxLength(30)
            .IsRequired();

        builder.HasIndex(c => c.CustomerCode)
            .IsUnique();

        builder.Property(c => c.CustomerName)
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(c => c.Phone)
            .HasMaxLength(30);

        builder.Property(c => c.Email)
            .HasMaxLength(255);

        builder.Property(c => c.Address)
            .HasMaxLength(500);

        builder.Property(c => c.IsActive)
            .IsRequired();

        // Không dùng HasDefaultValue: với bool, EF sẽ bỏ qua giá trị false khi insert
        // và để database lấy mặc định (true). Mặc định chỉ khai báo trong script SQL.
        builder.Property(c => c.IsCustomer)
            .IsRequired();

        builder.Property(c => c.IsSupplier)
            .IsRequired();

        builder.HasIndex(c => c.IsSupplier);

        builder.Property(c => c.CreatedAt)
            .HasColumnType("datetime2")
            .IsRequired();

        builder.Property(c => c.UpdatedAt)
            .HasColumnType("datetime2");
    }
}
