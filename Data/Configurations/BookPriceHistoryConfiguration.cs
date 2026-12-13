using BookSalesCore.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BookSalesCore.Data.Configurations;

public class BookPriceHistoryConfiguration : IEntityTypeConfiguration<BookPriceHistory>
{
    public void Configure(EntityTypeBuilder<BookPriceHistory> builder)
    {
        builder.ToTable("BookPriceHistories", table =>
        {
            table.HasCheckConstraint(
                "CK_BookPriceHistories_Prices_NonNegative",
                "[NewPrice] >= 0 AND ([OldPrice] IS NULL OR [OldPrice] >= 0)");
        });

        builder.HasKey(x => x.BookPriceHistoryId);

        builder.Property(x => x.OldPrice).HasPrecision(18, 0);
        builder.Property(x => x.NewPrice).HasPrecision(18, 0).IsRequired();
        builder.Property(x => x.Unit).HasMaxLength(50).IsRequired();
        builder.Property(x => x.ChangedAt).IsRequired();
        builder.Property(x => x.ChangedByUserId).HasMaxLength(450);
        builder.Property(x => x.Note).HasMaxLength(500);

        builder.HasOne(x => x.Book)
            .WithMany()
            .HasForeignKey(x => x.BookId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => new { x.BookId, x.ChangedAt });
    }
}
