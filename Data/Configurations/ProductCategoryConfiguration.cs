using BookSalesCore.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BookSalesCore.Data.Configurations;

public class ProductCategoryConfiguration : IEntityTypeConfiguration<ProductCategory>
{
    public void Configure(EntityTypeBuilder<ProductCategory> builder)
    {
        builder.ToTable("ProductCategories", table =>
        {
            table.HasCheckConstraint(
                "CK_ProductCategories_NotOwnParent",
                "[ParentCategoryId] IS NULL OR [ParentCategoryId] <> [ProductCategoryId]");
        });
        builder.HasKey(x => x.ProductCategoryId);

        builder.Property(x => x.CategoryCode).HasMaxLength(30).IsRequired();
        builder.Property(x => x.CategoryName).HasMaxLength(150).IsRequired();
        builder.Property(x => x.CreatedAt).HasColumnType("datetime2");
        builder.Property(x => x.UpdatedAt).HasColumnType("datetime2");

        builder.HasOne(x => x.ParentCategory)
            .WithMany(x => x.Children)
            .HasForeignKey(x => x.ParentCategoryId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.CategoryCode).IsUnique();
        builder.HasIndex(x => x.ParentCategoryId);
    }
}
