using BookSalesCore.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BookSalesCore.Data.Configurations;

public class StockReceiptConfiguration : IEntityTypeConfiguration<StockReceipt>
{
    public void Configure(EntityTypeBuilder<StockReceipt> builder)
    {
        builder.ToTable("StockReceipts", table =>
        {
            table.HasCheckConstraint(
                "CK_StockReceipts_Status",
                "[Status] IN (N'Draft', N'Pending', N'Confirmed')");
            table.HasCheckConstraint(
                "CK_StockReceipts_ConfirmedAt",
                "[Status] <> N'Confirmed' OR [ConfirmedAt] IS NOT NULL");
            table.HasCheckConstraint(
                "CK_StockReceipts_ReceiptType",
                "[ReceiptType] IN (N'Purchase', N'SalesReturn') AND ([ReceiptType] = N'Purchase' OR [SalesOrderId] IS NOT NULL)");
        });
        builder.HasKey(x => x.StockReceiptId);

        builder.Property(x => x.ReceiptNumber).HasMaxLength(30).IsRequired();
        builder.Property(x => x.ReceiptDate).HasColumnType("date");
        builder.Property(x => x.SupplierName).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Note).HasMaxLength(1000);
        builder.Property(x => x.Status).HasMaxLength(20).IsRequired();
        builder.Property(x => x.CreatedByUserId).HasMaxLength(450);
        builder.Property(x => x.ConfirmedByUserId).HasMaxLength(450);

        builder.HasOne(x => x.Supplier)
            .WithMany()
            .HasForeignKey(x => x.SupplierId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.ReceiptNumber).IsUnique();
        builder.HasIndex(x => x.ReceiptDate);
        builder.HasIndex(x => x.Status);
        builder.HasIndex(x => x.SupplierId);

        builder.Property(x => x.ReceiptType).HasMaxLength(20).IsRequired();
        builder.HasOne(x => x.SalesOrder)
            .WithMany()
            .HasForeignKey(x => x.SalesOrderId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => x.SalesOrderId).IsUnique().HasFilter("[SalesOrderId] IS NOT NULL");
    }
}

public class StockReceiptLineConfiguration : IEntityTypeConfiguration<StockReceiptLine>
{
    public void Configure(EntityTypeBuilder<StockReceiptLine> builder)
    {
        builder.ToTable("StockReceiptLines", table =>
        {
            table.HasCheckConstraint("CK_StockReceiptLines_Quantity", "[Quantity] > 0");
        });
        builder.HasKey(x => x.StockReceiptLineId);

        builder.Property(x => x.SKUSnapshot).HasMaxLength(50).IsRequired();
        builder.Property(x => x.BookTitleSnapshot).HasMaxLength(300).IsRequired();
        builder.Property(x => x.Unit).HasMaxLength(30).IsRequired();

        builder.HasOne(x => x.StockReceipt)
            .WithMany(x => x.Lines)
            .HasForeignKey(x => x.StockReceiptId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.Book)
            .WithMany()
            .HasForeignKey(x => x.BookId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.StockReceiptId);
        builder.HasIndex(x => x.BookId);
    }
}

public class InventoryBalanceConfiguration : IEntityTypeConfiguration<InventoryBalance>
{
    public void Configure(EntityTypeBuilder<InventoryBalance> builder)
    {
        builder.ToTable("InventoryBalances", table =>
        {
            table.HasCheckConstraint("CK_InventoryBalances_QuantityOnHand", "[QuantityOnHand] >= 0");
        });
        builder.HasKey(x => x.InventoryBalanceId);

        builder.Property(x => x.Unit).HasMaxLength(30).IsRequired();

        builder.HasOne(x => x.Book)
            .WithMany()
            .HasForeignKey(x => x.BookId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.BookId, x.Unit }).IsUnique();
    }
}
