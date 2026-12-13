using BookSalesCore.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BookSalesCore.Data.Configurations;

public class TaxRateConfiguration : IEntityTypeConfiguration<TaxRate>
{
    public void Configure(EntityTypeBuilder<TaxRate> builder)
    {
        builder.ToTable("TaxRates", table =>
        {
            table.HasCheckConstraint(
                "CK_TaxRates_RatePercent",
                "[RatePercent] >= 0 AND [RatePercent] <= 100");
        });

        builder.HasKey(x => x.TaxRateId);
        builder.Property(x => x.TaxCode).HasMaxLength(20).IsRequired();
        builder.HasIndex(x => x.TaxCode).IsUnique();
        builder.Property(x => x.TaxName).HasMaxLength(100).IsRequired();
        builder.Property(x => x.RatePercent).HasPrecision(5, 2).IsRequired();
        builder.Property(x => x.IsDefault).IsRequired();
        builder.Property(x => x.IsActive).IsRequired();
        builder.Property(x => x.Description).HasMaxLength(500);
        builder.Property(x => x.CreatedAt).IsRequired();

        // Chỉ một loại thuế mặc định.
        builder.HasIndex(x => x.IsDefault)
            .IsUnique()
            .HasFilter("[IsDefault] = 1");
    }
}
