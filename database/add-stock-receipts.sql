-- Thêm/cập nhật phân hệ Kho (nhập kho, xuất kho bán hàng, tồn kho, cấu hình) vào database
-- booksalescore đang có, không xóa dữ liệu. Có thể chạy lại nhiều lần.
--
-- Phiếu nhập kho đã có trước khi chạy script sẽ ở trạng thái "Pending" (chờ xác nhận):
-- quản lý bán hàng cần xác nhận để các phiếu này được cộng vào tồn kho.
USE [booksalescore];
GO

SET XACT_ABORT ON;

BEGIN TRY
    BEGIN TRANSACTION;

    IF OBJECT_ID(N'dbo.StockReceiptNumberSequence', N'SO') IS NULL
        CREATE SEQUENCE [dbo].[StockReceiptNumberSequence] START WITH 1 INCREMENT BY 1 NO CYCLE;

    IF OBJECT_ID(N'dbo.StockReceipts', N'U') IS NULL
    BEGIN
        CREATE TABLE [dbo].[StockReceipts] (
            [StockReceiptId] bigint NOT NULL IDENTITY,
            [ReceiptNumber] nvarchar(30) NOT NULL,
            [ReceiptDate] date NOT NULL,
            [SupplierName] nvarchar(200) NOT NULL,
            [Note] nvarchar(1000) NULL,
            [CreatedByUserId] nvarchar(450) NULL,
            [CreatedAt] datetime2 NOT NULL CONSTRAINT [DF_StockReceipts_CreatedAt] DEFAULT (SYSUTCDATETIME()),
            CONSTRAINT [PK_StockReceipts] PRIMARY KEY ([StockReceiptId])
        );
        CREATE UNIQUE INDEX [IX_StockReceipts_ReceiptNumber] ON [dbo].[StockReceipts] ([ReceiptNumber]);
        CREATE INDEX [IX_StockReceipts_ReceiptDate] ON [dbo].[StockReceipts] ([ReceiptDate]);
    END;

    -- Trạng thái phiếu và thông tin xác nhận.
    IF COL_LENGTH(N'dbo.StockReceipts', N'Status') IS NULL
        ALTER TABLE [dbo].[StockReceipts]
            ADD [Status] nvarchar(20) NOT NULL
                CONSTRAINT [DF_StockReceipts_Status] DEFAULT (N'Pending');

    IF COL_LENGTH(N'dbo.StockReceipts', N'ConfirmedByUserId') IS NULL
        ALTER TABLE [dbo].[StockReceipts] ADD [ConfirmedByUserId] nvarchar(450) NULL;

    IF COL_LENGTH(N'dbo.StockReceipts', N'ConfirmedAt') IS NULL
        ALTER TABLE [dbo].[StockReceipts] ADD [ConfirmedAt] datetime2 NULL;

    -- Ràng buộc tham chiếu cột mới phải chạy qua dynamic SQL (cột chưa tồn tại lúc biên dịch batch).
    IF OBJECT_ID(N'dbo.CK_StockReceipts_Status', N'C') IS NULL
        EXEC (N'ALTER TABLE [dbo].[StockReceipts] ADD CONSTRAINT [CK_StockReceipts_Status]
                CHECK ([Status] IN (N''Draft'', N''Pending'', N''Confirmed''));');

    IF OBJECT_ID(N'dbo.CK_StockReceipts_ConfirmedAt', N'C') IS NULL
        EXEC (N'ALTER TABLE [dbo].[StockReceipts] ADD CONSTRAINT [CK_StockReceipts_ConfirmedAt]
                CHECK ([Status] <> N''Confirmed'' OR [ConfirmedAt] IS NOT NULL);');

    IF NOT EXISTS (
        SELECT 1 FROM sys.indexes
        WHERE name = N'IX_StockReceipts_Status' AND object_id = OBJECT_ID(N'dbo.StockReceipts'))
        EXEC (N'CREATE INDEX [IX_StockReceipts_Status] ON [dbo].[StockReceipts] ([Status]);');

    IF OBJECT_ID(N'dbo.StockReceiptLines', N'U') IS NULL
    BEGIN
        CREATE TABLE [dbo].[StockReceiptLines] (
            [StockReceiptLineId] bigint NOT NULL IDENTITY,
            [StockReceiptId] bigint NOT NULL,
            [BookId] bigint NOT NULL,
            [SKUSnapshot] nvarchar(50) NOT NULL,
            [BookTitleSnapshot] nvarchar(300) NOT NULL,
            [Quantity] int NOT NULL,
            [Unit] nvarchar(30) NOT NULL,
            CONSTRAINT [PK_StockReceiptLines] PRIMARY KEY ([StockReceiptLineId]),
            CONSTRAINT [CK_StockReceiptLines_Quantity] CHECK ([Quantity] > 0),
            CONSTRAINT [FK_StockReceiptLines_Books_BookId]
                FOREIGN KEY ([BookId]) REFERENCES [dbo].[Books] ([BookId]) ON DELETE NO ACTION,
            CONSTRAINT [FK_StockReceiptLines_StockReceipts_StockReceiptId]
                FOREIGN KEY ([StockReceiptId]) REFERENCES [dbo].[StockReceipts] ([StockReceiptId]) ON DELETE CASCADE
        );
        CREATE INDEX [IX_StockReceiptLines_BookId] ON [dbo].[StockReceiptLines] ([BookId]);
        CREATE INDEX [IX_StockReceiptLines_StockReceiptId] ON [dbo].[StockReceiptLines] ([StockReceiptId]);
    END;

    -- Tồn kho hiện tại theo sản phẩm + đơn vị tính.
    IF OBJECT_ID(N'dbo.InventoryBalances', N'U') IS NULL
    BEGIN
        CREATE TABLE [dbo].[InventoryBalances] (
            [InventoryBalanceId] bigint NOT NULL IDENTITY,
            [BookId] bigint NOT NULL,
            [Unit] nvarchar(30) NOT NULL,
            [QuantityOnHand] int NOT NULL,
            [UpdatedAt] datetime2 NOT NULL CONSTRAINT [DF_InventoryBalances_UpdatedAt] DEFAULT (SYSUTCDATETIME()),
            CONSTRAINT [PK_InventoryBalances] PRIMARY KEY ([InventoryBalanceId]),
            CONSTRAINT [CK_InventoryBalances_QuantityOnHand] CHECK ([QuantityOnHand] >= 0),
            CONSTRAINT [FK_InventoryBalances_Books_BookId]
                FOREIGN KEY ([BookId]) REFERENCES [dbo].[Books] ([BookId]) ON DELETE NO ACTION
        );
        CREATE UNIQUE INDEX [IX_InventoryBalances_BookId_Unit] ON [dbo].[InventoryBalances] ([BookId], [Unit]);
    END;

    -- Xuất kho bán hàng: phiếu xuất sinh tự động khi đơn bán được xác nhận.
    IF OBJECT_ID(N'dbo.StockIssueNumberSequence', N'SO') IS NULL
        CREATE SEQUENCE [dbo].[StockIssueNumberSequence] START WITH 1 INCREMENT BY 1 NO CYCLE;

    IF OBJECT_ID(N'dbo.StockIssues', N'U') IS NULL
    BEGIN
        CREATE TABLE [dbo].[StockIssues] (
            [StockIssueId] bigint NOT NULL IDENTITY,
            [IssueNumber] nvarchar(30) NOT NULL,
            [IssueDate] date NOT NULL,
            [SalesOrderId] bigint NOT NULL,
            [OrderNumberSnapshot] nvarchar(30) NOT NULL,
            [CustomerNameSnapshot] nvarchar(200) NOT NULL,
            [Note] nvarchar(1000) NULL,
            [Status] nvarchar(20) NOT NULL CONSTRAINT [DF_StockIssues_Status] DEFAULT (N'Pending'),
            [CreatedByUserId] nvarchar(450) NULL,
            [CreatedAt] datetime2 NOT NULL CONSTRAINT [DF_StockIssues_CreatedAt] DEFAULT (SYSUTCDATETIME()),
            [CompletedByUserId] nvarchar(450) NULL,
            [CompletedAt] datetime2 NULL,
            [CancelledByUserId] nvarchar(450) NULL,
            [CancelledAt] datetime2 NULL,
            [CancellationReason] nvarchar(500) NULL,
            CONSTRAINT [PK_StockIssues] PRIMARY KEY ([StockIssueId]),
            CONSTRAINT [CK_StockIssues_Status] CHECK ([Status] IN (N'Draft', N'Pending', N'Completed', N'Cancelled')),
            CONSTRAINT [CK_StockIssues_StatusTimestamps]
                CHECK (([Status] <> N'Completed' OR [CompletedAt] IS NOT NULL)
                    AND ([Status] <> N'Cancelled' OR [CancelledAt] IS NOT NULL)),
            CONSTRAINT [FK_StockIssues_SalesOrders_SalesOrderId]
                FOREIGN KEY ([SalesOrderId]) REFERENCES [dbo].[SalesOrders] ([SalesOrderId]) ON DELETE NO ACTION
        );
        CREATE UNIQUE INDEX [IX_StockIssues_IssueNumber] ON [dbo].[StockIssues] ([IssueNumber]);
        CREATE UNIQUE INDEX [IX_StockIssues_SalesOrderId] ON [dbo].[StockIssues] ([SalesOrderId]);
        CREATE INDEX [IX_StockIssues_IssueDate] ON [dbo].[StockIssues] ([IssueDate]);
        CREATE INDEX [IX_StockIssues_Status] ON [dbo].[StockIssues] ([Status]);
    END;

    IF OBJECT_ID(N'dbo.StockIssueLines', N'U') IS NULL
    BEGIN
        CREATE TABLE [dbo].[StockIssueLines] (
            [StockIssueLineId] bigint NOT NULL IDENTITY,
            [StockIssueId] bigint NOT NULL,
            [BookId] bigint NOT NULL,
            [SKUSnapshot] nvarchar(50) NOT NULL,
            [BookTitleSnapshot] nvarchar(300) NOT NULL,
            [Quantity] int NOT NULL,
            [Unit] nvarchar(30) NOT NULL,
            CONSTRAINT [PK_StockIssueLines] PRIMARY KEY ([StockIssueLineId]),
            CONSTRAINT [CK_StockIssueLines_Quantity] CHECK ([Quantity] > 0),
            CONSTRAINT [FK_StockIssueLines_Books_BookId]
                FOREIGN KEY ([BookId]) REFERENCES [dbo].[Books] ([BookId]) ON DELETE NO ACTION,
            CONSTRAINT [FK_StockIssueLines_StockIssues_StockIssueId]
                FOREIGN KEY ([StockIssueId]) REFERENCES [dbo].[StockIssues] ([StockIssueId]) ON DELETE CASCADE
        );
        CREATE INDEX [IX_StockIssueLines_BookId] ON [dbo].[StockIssueLines] ([BookId]);
        CREATE INDEX [IX_StockIssueLines_StockIssueId] ON [dbo].[StockIssueLines] ([StockIssueId]);
    END;

    -- Cấu hình hệ thống.
    IF OBJECT_ID(N'dbo.AppSettings', N'U') IS NULL
    BEGIN
        CREATE TABLE [dbo].[AppSettings] (
            [Key] nvarchar(100) NOT NULL,
            [Value] nvarchar(500) NOT NULL,
            [UpdatedByUserId] nvarchar(450) NULL,
            [UpdatedAt] datetime2 NOT NULL CONSTRAINT [DF_AppSettings_UpdatedAt] DEFAULT (SYSUTCDATETIME()),
            CONSTRAINT [PK_AppSettings] PRIMARY KEY ([Key])
        );
    END;

    -- Mặc định: tự động hoàn thành phiếu xuất kho bán hàng khi đơn bán được xác nhận.
    EXEC (N'IF NOT EXISTS (SELECT 1 FROM [dbo].[AppSettings] WHERE [Key] = N''Inventory.AutoCompleteSalesIssue'')
              INSERT INTO [dbo].[AppSettings] ([Key], [Value]) VALUES (N''Inventory.AutoCompleteSalesIssue'', N''true'');');

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
