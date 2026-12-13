using BookSalesCore.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BookSalesCore.Data.Configurations;

public class StockIssueConfiguration : IEntityTypeConfiguration<StockIssue>
{
    public void Configure(EntityTypeBuilder<StockIssue> builder)
    {
        builder.ToTable("StockIssues", table =>
        {
            table.HasCheckConstraint(
                "CK_StockIssues_Status",
                "[Status] IN (N'Draft', N'Pending', N'Completed', N'Cancelled')");
            table.HasCheckConstraint(
                "CK_StockIssues_StatusTimestamps",
                "([Status] <> N'Completed' OR [CompletedAt] IS NOT NULL) AND ([Status] <> N'Cancelled' OR [CancelledAt] IS NOT NULL)");
        });
        builder.HasKey(x => x.StockIssueId);

        builder.Property(x => x.IssueNumber).HasMaxLength(30).IsRequired();
        builder.Property(x => x.IssueDate).HasColumnType("date");
        builder.Property(x => x.OrderNumberSnapshot).HasMaxLength(30).IsRequired();
        builder.Property(x => x.CustomerNameSnapshot).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Note).HasMaxLength(1000);
        builder.Property(x => x.Status).HasMaxLength(20).IsRequired();
        builder.Property(x => x.CreatedByUserId).HasMaxLength(450);
        builder.Property(x => x.CompletedByUserId).HasMaxLength(450);
        builder.Property(x => x.CancelledByUserId).HasMaxLength(450);
        builder.Property(x => x.CancellationReason).HasMaxLength(500);

        // Mỗi đơn bán chỉ có một phiếu xuất kho.
        builder.HasOne(x => x.SalesOrder)
            .WithMany()
            .HasForeignKey(x => x.SalesOrderId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.IssueNumber).IsUnique();
        builder.HasIndex(x => x.SalesOrderId).IsUnique();
        builder.HasIndex(x => x.IssueDate);
        builder.HasIndex(x => x.Status);
    }
}

public class StockIssueLineConfiguration : IEntityTypeConfiguration<StockIssueLine>
{
    public void Configure(EntityTypeBuilder<StockIssueLine> builder)
    {
        builder.ToTable("StockIssueLines", table =>
        {
            table.HasCheckConstraint("CK_StockIssueLines_Quantity", "[Quantity] > 0");
        });
        builder.HasKey(x => x.StockIssueLineId);

        builder.Property(x => x.SKUSnapshot).HasMaxLength(50).IsRequired();
        builder.Property(x => x.BookTitleSnapshot).HasMaxLength(300).IsRequired();
        builder.Property(x => x.Unit).HasMaxLength(30).IsRequired();

        builder.HasOne(x => x.StockIssue)
            .WithMany(x => x.Lines)
            .HasForeignKey(x => x.StockIssueId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.Book)
            .WithMany()
            .HasForeignKey(x => x.BookId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.StockIssueId);
        builder.HasIndex(x => x.BookId);
    }
}

public class AppSettingConfiguration : IEntityTypeConfiguration<AppSetting>
{
    public void Configure(EntityTypeBuilder<AppSetting> builder)
    {
        builder.ToTable("AppSettings");
        builder.HasKey(x => x.Key);
        builder.Property(x => x.Key).HasMaxLength(100);
        builder.Property(x => x.Value).HasMaxLength(500).IsRequired();
        builder.Property(x => x.UpdatedByUserId).HasMaxLength(450);
    }
}
