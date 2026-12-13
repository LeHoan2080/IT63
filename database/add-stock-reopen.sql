-- Cho phép mở lại phiếu kho: thêm trạng thái Draft (Nháp) cho phiếu nhập kho và phiếu xuất kho.
-- Không xóa dữ liệu, có thể chạy lại nhiều lần.
USE [booksalescore];
GO

SET XACT_ABORT ON;

BEGIN TRY
    BEGIN TRANSACTION;

    IF OBJECT_ID(N'dbo.CK_StockReceipts_Status', N'C') IS NOT NULL
        ALTER TABLE [dbo].[StockReceipts] DROP CONSTRAINT [CK_StockReceipts_Status];
    ALTER TABLE [dbo].[StockReceipts] ADD CONSTRAINT [CK_StockReceipts_Status]
        CHECK ([Status] IN (N'Draft', N'Pending', N'Confirmed'));

    IF OBJECT_ID(N'dbo.CK_StockIssues_Status', N'C') IS NOT NULL
        ALTER TABLE [dbo].[StockIssues] DROP CONSTRAINT [CK_StockIssues_Status];
    ALTER TABLE [dbo].[StockIssues] ADD CONSTRAINT [CK_StockIssues_Status]
        CHECK ([Status] IN (N'Draft', N'Pending', N'Completed', N'Cancelled'));

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
