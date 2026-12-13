-- Thêm danh mục Nhà cung cấp (dùng chung bảng Customers) và liên kết NCC vào phiếu nhập kho.
-- Chạy sau add-stock-receipts.sql. Không xóa dữ liệu, có thể chạy lại nhiều lần.
--
-- Đối tác hiện có được giữ là khách hàng (IsCustomer = 1, IsSupplier = 0).
-- Phiếu nhập kho cũ giữ tên NCC dạng chữ, SupplierId = NULL.
USE [booksalescore];
GO

SET XACT_ABORT ON;

BEGIN TRY
    BEGIN TRANSACTION;

    IF COL_LENGTH(N'dbo.Customers', N'IsCustomer') IS NULL
        ALTER TABLE [dbo].[Customers]
            ADD [IsCustomer] bit NOT NULL CONSTRAINT [DF_Customers_IsCustomer] DEFAULT (1);

    IF COL_LENGTH(N'dbo.Customers', N'IsSupplier') IS NULL
        ALTER TABLE [dbo].[Customers]
            ADD [IsSupplier] bit NOT NULL CONSTRAINT [DF_Customers_IsSupplier] DEFAULT (0);

    -- Ràng buộc tham chiếu cột mới phải chạy qua dynamic SQL (cột chưa tồn tại lúc biên dịch batch).
    IF OBJECT_ID(N'dbo.CK_Customers_PartnerType', N'C') IS NULL
        EXEC (N'ALTER TABLE [dbo].[Customers] ADD CONSTRAINT [CK_Customers_PartnerType]
                CHECK ([IsCustomer] = 1 OR [IsSupplier] = 1);');

    IF OBJECT_ID(N'dbo.CK_Customers_WalkIn_IsCustomer', N'C') IS NULL
        EXEC (N'ALTER TABLE [dbo].[Customers] ADD CONSTRAINT [CK_Customers_WalkIn_IsCustomer]
                CHECK ([CustomerCode] <> ''CUS-WALKIN'' OR [IsCustomer] = 1);');

    IF NOT EXISTS (
        SELECT 1 FROM sys.indexes
        WHERE name = N'IX_Customers_IsSupplier' AND object_id = OBJECT_ID(N'dbo.Customers'))
        EXEC (N'CREATE INDEX [IX_Customers_IsSupplier] ON [dbo].[Customers] ([IsSupplier]);');

    -- Liên kết phiếu nhập kho với nhà cung cấp.
    IF COL_LENGTH(N'dbo.StockReceipts', N'SupplierId') IS NULL
        ALTER TABLE [dbo].[StockReceipts] ADD [SupplierId] bigint NULL;

    IF OBJECT_ID(N'dbo.FK_StockReceipts_Customers_SupplierId', N'F') IS NULL
        EXEC (N'ALTER TABLE [dbo].[StockReceipts] ADD CONSTRAINT [FK_StockReceipts_Customers_SupplierId]
                FOREIGN KEY ([SupplierId]) REFERENCES [dbo].[Customers] ([CustomerId]) ON DELETE NO ACTION;');

    IF NOT EXISTS (
        SELECT 1 FROM sys.indexes
        WHERE name = N'IX_StockReceipts_SupplierId' AND object_id = OBJECT_ID(N'dbo.StockReceipts'))
        EXEC (N'CREATE INDEX [IX_StockReceipts_SupplierId] ON [dbo].[StockReceipts] ([SupplierId]);');

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
