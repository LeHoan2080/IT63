/*
    One-shot SQL Server setup for BookSalesCore.

    Run this entire file in SQL Server Management Studio or sqlcmd. It drops
    all user tables and sequences in booksalescore, recreates the current
    schema, and inserts the demo login accounts and TST- sample data.

    Demo Administrator account (must change password after first sign-in):
      Username: admin
      Password: Password!23

    DESTRUCTIVE: intended only for the local/test booksalescore database.
    Back up any data you need before running. All existing tables, including
    old Identity/migration tables and business rows, are removed before reseed.
    Do not run this script against production.

    Creates:
      - 160 books (with active and inactive examples)
      - Product category tree: SACH (Sách) > VH, TN, KN, LS, KH; test books linked by category
      - 125 customers (with active and inactive examples)
      - 12 suppliers (TST-NCC-xxxx); TST-CUS-0001..0003 are both customer and supplier
      - 240 sales documents spanning Draft, Sent, Confirmed, and Cancelled
      - 480 sales-order lines
      - 20 manual-test sales documents (TST-MT-0001..0020) dated
        10/10/2026 to 04/11/2026 (Vietnam time), with 35 lines
      - Audit events for catalog and sales data
*/

SET NOCOUNT ON;

IF DB_ID(N'booksalescore') IS NULL
BEGIN
    CREATE DATABASE [booksalescore];
END;
GO

USE [booksalescore];
GO

SET XACT_ABORT ON;

BEGIN TRY
    BEGIN TRANSACTION;

    DECLARE @DropForeignKeys nvarchar(max) = N'';
    DECLARE @DropTables nvarchar(max) = N'';
    DECLARE @DropSequences nvarchar(max) = N'';

    SELECT @DropForeignKeys = STRING_AGG(
        CONVERT(nvarchar(max),
            N'ALTER TABLE ' + QUOTENAME(schemaInfo.name) + N'.' + QUOTENAME(tableInfo.name) +
            N' DROP CONSTRAINT ' + QUOTENAME(foreignKey.name) + N';'),
        CHAR(10))
    FROM sys.foreign_keys AS foreignKey
    INNER JOIN sys.tables AS tableInfo
        ON tableInfo.object_id = foreignKey.parent_object_id
    INNER JOIN sys.schemas AS schemaInfo
        ON schemaInfo.schema_id = tableInfo.schema_id;

    IF NULLIF(@DropForeignKeys, N'') IS NOT NULL
    BEGIN
        EXEC sys.sp_executesql @DropForeignKeys;
    END;

    SELECT @DropTables = STRING_AGG(
        CONVERT(nvarchar(max),
            N'DROP TABLE ' + QUOTENAME(schemaInfo.name) + N'.' + QUOTENAME(tableInfo.name) + N';'),
        CHAR(10))
    FROM sys.tables AS tableInfo
    INNER JOIN sys.schemas AS schemaInfo
        ON schemaInfo.schema_id = tableInfo.schema_id
    WHERE tableInfo.is_ms_shipped = 0;

    IF NULLIF(@DropTables, N'') IS NOT NULL
    BEGIN
        EXEC sys.sp_executesql @DropTables;
    END;

    SELECT @DropSequences = STRING_AGG(
        CONVERT(nvarchar(max),
            N'DROP SEQUENCE ' + QUOTENAME(schemaInfo.name) + N'.' + QUOTENAME(sequenceInfo.name) + N';'),
        CHAR(10))
    FROM sys.sequences AS sequenceInfo
    INNER JOIN sys.schemas AS schemaInfo
        ON schemaInfo.schema_id = sequenceInfo.schema_id
    WHERE sequenceInfo.is_ms_shipped = 0;

    IF NULLIF(@DropSequences, N'') IS NOT NULL
    BEGIN
        EXEC sys.sp_executesql @DropSequences;
    END;

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0
    BEGIN
        ROLLBACK TRANSACTION;
    END;
    THROW;
END CATCH;

IF OBJECT_ID(N'dbo.AppUsers', N'U') IS NULL
BEGIN
    BEGIN TRY
        BEGIN TRANSACTION;

        CREATE TABLE [dbo].[AppRoles] (
            [Id] nvarchar(450) NOT NULL,
            [Code] nvarchar(50) NOT NULL,
            [Name] nvarchar(100) NOT NULL,
            [IsActive] bit NOT NULL,
            CONSTRAINT [PK_AppRoles] PRIMARY KEY ([Id])
        );

        CREATE TABLE [dbo].[AppUsers] (
            [Id] nvarchar(450) NOT NULL,
            [UserName] nvarchar(50) NOT NULL,
            [NormalizedUserName] nvarchar(50) NOT NULL,
            [Email] nvarchar(256) NOT NULL,
            [NormalizedEmail] nvarchar(256) NOT NULL,
            [PasswordHash] nvarchar(max) NOT NULL,
            [RoleId] nvarchar(450) NOT NULL,
            [IsActive] bit NOT NULL,
            [MustChangePassword] bit NOT NULL,
            [FailedAccessCount] int NOT NULL,
            [LockoutEnd] datetimeoffset NULL,
            [CreatedAt] datetime2 NOT NULL,
            [UpdatedAt] datetime2 NULL,
            CONSTRAINT [PK_AppUsers] PRIMARY KEY ([Id]),
            CONSTRAINT [FK_AppUsers_AppRoles_RoleId]
                FOREIGN KEY ([RoleId]) REFERENCES [dbo].[AppRoles] ([Id]) ON DELETE NO ACTION
        );
        CREATE UNIQUE INDEX [IX_AppRoles_Code] ON [dbo].[AppRoles] ([Code]);
        CREATE UNIQUE INDEX [IX_AppUsers_NormalizedUserName]
            ON [dbo].[AppUsers] ([NormalizedUserName]);
        CREATE UNIQUE INDEX [IX_AppUsers_NormalizedEmail]
            ON [dbo].[AppUsers] ([NormalizedEmail]);

        CREATE TABLE [dbo].[ProductCategories] (
            [ProductCategoryId] bigint NOT NULL IDENTITY,
            [CategoryCode] nvarchar(30) NOT NULL,
            [CategoryName] nvarchar(150) NOT NULL,
            [ParentCategoryId] bigint NULL,
            [CreatedAt] datetime2 NOT NULL CONSTRAINT [DF_ProductCategories_CreatedAt] DEFAULT (SYSUTCDATETIME()),
            [UpdatedAt] datetime2 NULL,
            CONSTRAINT [PK_ProductCategories] PRIMARY KEY ([ProductCategoryId]),
            CONSTRAINT [CK_ProductCategories_NotOwnParent]
                CHECK ([ParentCategoryId] IS NULL OR [ParentCategoryId] <> [ProductCategoryId]),
            CONSTRAINT [FK_ProductCategories_ProductCategories_ParentCategoryId]
                FOREIGN KEY ([ParentCategoryId]) REFERENCES [dbo].[ProductCategories] ([ProductCategoryId]) ON DELETE NO ACTION
        );
        CREATE UNIQUE INDEX [IX_ProductCategories_CategoryCode] ON [dbo].[ProductCategories] ([CategoryCode]);
        CREATE INDEX [IX_ProductCategories_ParentCategoryId] ON [dbo].[ProductCategories] ([ParentCategoryId]);

        CREATE TABLE [dbo].[Books] (
            [BookId] bigint NOT NULL IDENTITY,
            [SKU] nvarchar(50) NOT NULL,
            [ISBN] nvarchar(20) NULL,
            [BookTitle] nvarchar(300) NOT NULL,
            [CategoryName] nvarchar(150) NULL,
            [ProductCategoryId] bigint NULL,
            [SalePrice] decimal(18, 0) NOT NULL,
            [IsActive] bit NOT NULL CONSTRAINT [DF_Books_IsActive] DEFAULT (1),
            [CreatedAt] datetime2 NOT NULL CONSTRAINT [DF_Books_CreatedAt] DEFAULT (SYSUTCDATETIME()),
            [UpdatedAt] datetime2 NULL,
            CONSTRAINT [PK_Books] PRIMARY KEY ([BookId]),
            CONSTRAINT [CK_Books_SalePrice_NonNegative] CHECK ([SalePrice] >= 0),
            CONSTRAINT [FK_Books_ProductCategories_ProductCategoryId]
                FOREIGN KEY ([ProductCategoryId]) REFERENCES [dbo].[ProductCategories] ([ProductCategoryId]) ON DELETE NO ACTION
        );
        CREATE INDEX [IX_Books_ProductCategoryId] ON [dbo].[Books] ([ProductCategoryId]);

        CREATE TABLE [dbo].[Customers] (
            [CustomerId] bigint NOT NULL IDENTITY,
            [CustomerCode] nvarchar(30) NOT NULL,
            [CustomerName] nvarchar(200) NOT NULL,
            [Phone] nvarchar(30) NULL,
            [Email] nvarchar(255) NULL,
            [Address] nvarchar(500) NULL,
            [IsActive] bit NOT NULL CONSTRAINT [DF_Customers_IsActive] DEFAULT (1),
            [IsCustomer] bit NOT NULL CONSTRAINT [DF_Customers_IsCustomer] DEFAULT (1),
            [IsSupplier] bit NOT NULL CONSTRAINT [DF_Customers_IsSupplier] DEFAULT (0),
            [CreatedAt] datetime2 NOT NULL,
            [UpdatedAt] datetime2 NULL,
            CONSTRAINT [PK_Customers] PRIMARY KEY ([CustomerId]),
            CONSTRAINT [CK_Customers_WalkIn_Active]
                CHECK ([CustomerCode] <> N'CUS-WALKIN' OR [IsActive] = 1),
            CONSTRAINT [CK_Customers_PartnerType] CHECK ([IsCustomer] = 1 OR [IsSupplier] = 1),
            CONSTRAINT [CK_Customers_WalkIn_IsCustomer]
                CHECK ([CustomerCode] <> N'CUS-WALKIN' OR [IsCustomer] = 1)
        );

        CREATE TABLE [dbo].[AuditLogs] (
            [AuditLogId] bigint NOT NULL IDENTITY,
            [UserId] nvarchar(450) NULL,
            [Action] nvarchar(30) NOT NULL,
            [EntityName] nvarchar(50) NOT NULL,
            [EntityId] nvarchar(450) NOT NULL,
            [OldValue] nvarchar(1000) NULL,
            [NewValue] nvarchar(1000) NULL,
            [Reason] nvarchar(500) NULL,
            [CreatedAt] datetime2 NOT NULL,
            CONSTRAINT [PK_AuditLogs] PRIMARY KEY ([AuditLogId])
        );

        CREATE TABLE [dbo].[SalesOrders] (
            [SalesOrderId] bigint NOT NULL IDENTITY,
            [OrderNumber] nvarchar(30) NOT NULL,
            [OrderDate] datetime2 NOT NULL,
            [CustomerId] bigint NOT NULL,
            [CustomerNameSnapshot] nvarchar(200) NOT NULL,
            [CreatedByUserId] nvarchar(450) NOT NULL,
            [CreatedAt] datetime2 NOT NULL,
            [UpdatedAt] datetime2 NULL,
            [Status] nvarchar(20) NOT NULL,
            [Note] nvarchar(1000) NULL,
            [TotalAmount] decimal(18, 0) NOT NULL,
            [SentByUserId] nvarchar(450) NULL,
            [SentAt] datetime2 NULL,
            [ConfirmedByUserId] nvarchar(450) NULL,
            [ConfirmedAt] datetime2 NULL,
            [CancelledByUserId] nvarchar(450) NULL,
            [CancelledAt] datetime2 NULL,
            [CancellationReason] nvarchar(500) NULL,
            [RowVersion] rowversion NOT NULL,
            CONSTRAINT [PK_SalesOrders] PRIMARY KEY ([SalesOrderId]),
            CONSTRAINT [CK_SalesOrders_Status]
                CHECK ([Status] IN (N'Draft', N'Sent', N'Confirmed', N'Cancelled')),
            CONSTRAINT [CK_SalesOrders_StatusTimestamps]
                CHECK (([Status] <> N'Sent' OR [SentAt] IS NOT NULL)
                    AND ([Status] <> N'Confirmed' OR [ConfirmedAt] IS NOT NULL)
                    AND ([Status] <> N'Cancelled' OR ([CancelledAt] IS NOT NULL AND [CancellationReason] IS NOT NULL))),
            CONSTRAINT [CK_SalesOrders_TotalAmount] CHECK ([TotalAmount] >= 0),
            CONSTRAINT [FK_SalesOrders_Customers_CustomerId]
                FOREIGN KEY ([CustomerId]) REFERENCES [dbo].[Customers] ([CustomerId]) ON DELETE NO ACTION
        );

        CREATE TABLE [dbo].[SalesOrderLines] (
            [SalesOrderLineId] bigint NOT NULL IDENTITY,
            [SalesOrderId] bigint NOT NULL,
            [BookId] bigint NOT NULL,
            [SKUSnapshot] nvarchar(30) NOT NULL,
            [BookTitleSnapshot] nvarchar(300) NOT NULL,
            [Quantity] int NOT NULL,
            [UnitPrice] decimal(18, 0) NOT NULL,
            [LineTotal] decimal(18, 0) NOT NULL,
            CONSTRAINT [PK_SalesOrderLines] PRIMARY KEY ([SalesOrderLineId]),
            CONSTRAINT [CK_SalesOrderLines_LineTotal] CHECK ([LineTotal] = [Quantity] * [UnitPrice]),
            CONSTRAINT [CK_SalesOrderLines_Quantity] CHECK ([Quantity] > 0),
            CONSTRAINT [CK_SalesOrderLines_UnitPrice] CHECK ([UnitPrice] >= 0),
            CONSTRAINT [FK_SalesOrderLines_Books_BookId]
                FOREIGN KEY ([BookId]) REFERENCES [dbo].[Books] ([BookId]) ON DELETE NO ACTION,
            CONSTRAINT [FK_SalesOrderLines_SalesOrders_SalesOrderId]
                FOREIGN KEY ([SalesOrderId]) REFERENCES [dbo].[SalesOrders] ([SalesOrderId]) ON DELETE CASCADE
        );

        CREATE TABLE [dbo].[StockReceipts] (
            [StockReceiptId] bigint NOT NULL IDENTITY,
            [ReceiptNumber] nvarchar(30) NOT NULL,
            [ReceiptDate] date NOT NULL,
            [SupplierId] bigint NULL,
            [SupplierName] nvarchar(200) NOT NULL,
            [Note] nvarchar(1000) NULL,
            [CreatedByUserId] nvarchar(450) NULL,
            [CreatedAt] datetime2 NOT NULL CONSTRAINT [DF_StockReceipts_CreatedAt] DEFAULT (SYSUTCDATETIME()),
            [Status] nvarchar(20) NOT NULL CONSTRAINT [DF_StockReceipts_Status] DEFAULT (N'Pending'),
            [ConfirmedByUserId] nvarchar(450) NULL,
            [ConfirmedAt] datetime2 NULL,
            CONSTRAINT [PK_StockReceipts] PRIMARY KEY ([StockReceiptId]),
            CONSTRAINT [CK_StockReceipts_Status] CHECK ([Status] IN (N'Draft', N'Pending', N'Confirmed')),
            CONSTRAINT [CK_StockReceipts_ConfirmedAt] CHECK ([Status] <> N'Confirmed' OR [ConfirmedAt] IS NOT NULL),
            CONSTRAINT [FK_StockReceipts_Customers_SupplierId]
                FOREIGN KEY ([SupplierId]) REFERENCES [dbo].[Customers] ([CustomerId]) ON DELETE NO ACTION
        );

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

        CREATE TABLE [dbo].[AppSettings] (
            [Key] nvarchar(100) NOT NULL,
            [Value] nvarchar(500) NOT NULL,
            [UpdatedByUserId] nvarchar(450) NULL,
            [UpdatedAt] datetime2 NOT NULL CONSTRAINT [DF_AppSettings_UpdatedAt] DEFAULT (SYSUTCDATETIME()),
            CONSTRAINT [PK_AppSettings] PRIMARY KEY ([Key])
        );

        CREATE UNIQUE INDEX [IX_StockIssues_IssueNumber] ON [dbo].[StockIssues] ([IssueNumber]);
        CREATE UNIQUE INDEX [IX_StockIssues_SalesOrderId] ON [dbo].[StockIssues] ([SalesOrderId]);
        CREATE INDEX [IX_StockIssues_IssueDate] ON [dbo].[StockIssues] ([IssueDate]);
        CREATE INDEX [IX_StockIssues_Status] ON [dbo].[StockIssues] ([Status]);
        CREATE INDEX [IX_StockIssueLines_BookId] ON [dbo].[StockIssueLines] ([BookId]);
        CREATE INDEX [IX_StockIssueLines_StockIssueId] ON [dbo].[StockIssueLines] ([StockIssueId]);
        CREATE UNIQUE INDEX [IX_StockReceipts_ReceiptNumber] ON [dbo].[StockReceipts] ([ReceiptNumber]);
        CREATE INDEX [IX_StockReceipts_ReceiptDate] ON [dbo].[StockReceipts] ([ReceiptDate]);
        CREATE INDEX [IX_StockReceipts_Status] ON [dbo].[StockReceipts] ([Status]);
        CREATE INDEX [IX_StockReceipts_SupplierId] ON [dbo].[StockReceipts] ([SupplierId]);
        CREATE INDEX [IX_Customers_IsSupplier] ON [dbo].[Customers] ([IsSupplier]);
        CREATE UNIQUE INDEX [IX_InventoryBalances_BookId_Unit] ON [dbo].[InventoryBalances] ([BookId], [Unit]);
        CREATE INDEX [IX_StockReceiptLines_BookId] ON [dbo].[StockReceiptLines] ([BookId]);
        CREATE INDEX [IX_StockReceiptLines_StockReceiptId] ON [dbo].[StockReceiptLines] ([StockReceiptId]);
        CREATE UNIQUE INDEX [IX_Books_SKU] ON [dbo].[Books] ([SKU]);
        CREATE UNIQUE INDEX [IX_Customers_CustomerCode] ON [dbo].[Customers] ([CustomerCode]);
        CREATE INDEX [IX_AuditLogs_EntityName_EntityId_CreatedAt]
            ON [dbo].[AuditLogs] ([EntityName], [EntityId], [CreatedAt]);
        CREATE INDEX [IX_SalesOrderLines_BookId] ON [dbo].[SalesOrderLines] ([BookId]);
        CREATE INDEX [IX_SalesOrderLines_SalesOrderId] ON [dbo].[SalesOrderLines] ([SalesOrderId]);
        CREATE INDEX [IX_SalesOrders_CreatedByUserId_Status_ConfirmedAt]
            ON [dbo].[SalesOrders] ([CreatedByUserId], [Status], [ConfirmedAt]);
        CREATE INDEX [IX_SalesOrders_CreatedByUserId_Status_OrderDate]
            ON [dbo].[SalesOrders] ([CreatedByUserId], [Status], [OrderDate]);
        CREATE INDEX [IX_SalesOrders_CustomerId_OrderDate]
            ON [dbo].[SalesOrders] ([CustomerId], [OrderDate]);
        CREATE UNIQUE INDEX [IX_SalesOrders_OrderNumber] ON [dbo].[SalesOrders] ([OrderNumber]);
        CREATE INDEX [IX_SalesOrders_Status_ConfirmedAt] ON [dbo].[SalesOrders] ([Status], [ConfirmedAt]);
        CREATE INDEX [IX_SalesOrders_Status_OrderDate] ON [dbo].[SalesOrders] ([Status], [OrderDate]);

        CREATE SEQUENCE [dbo].[BookCodeSequence] START WITH 1 INCREMENT BY 1 NO CYCLE;
        CREATE SEQUENCE [dbo].[CustomerCodeSequence] START WITH 1 INCREMENT BY 1 NO CYCLE;
        CREATE SEQUENCE [dbo].[SalesOrderNumberSequence] START WITH 1 INCREMENT BY 1 NO CYCLE;
        CREATE SEQUENCE [dbo].[StockReceiptNumberSequence] START WITH 1 INCREMENT BY 1 NO CYCLE;
        CREATE SEQUENCE [dbo].[StockIssueNumberSequence] START WITH 1 INCREMENT BY 1 NO CYCLE;

        -- Mặc định tự động hoàn thành phiếu xuất kho bán hàng khi đơn bán được xác nhận.
        INSERT INTO [dbo].[AppSettings] ([Key], [Value], [UpdatedAt])
        VALUES (N'Inventory.AutoCompleteSalesIssue', N'true', SYSUTCDATETIME());

        INSERT INTO [dbo].[Customers] ([CustomerCode], [CustomerName], [IsActive], [CreatedAt])
        VALUES (N'CUS-WALKIN', N'Khách lẻ', 1, SYSUTCDATETIME());

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;

IF OBJECT_ID(N'dbo.AppRoles', N'U') IS NULL
   OR OBJECT_ID(N'dbo.AppUsers', N'U') IS NULL
   OR OBJECT_ID(N'dbo.Books', N'U') IS NULL
   OR OBJECT_ID(N'dbo.Customers', N'U') IS NULL
   OR OBJECT_ID(N'dbo.AuditLogs', N'U') IS NULL
   OR OBJECT_ID(N'dbo.SalesOrders', N'U') IS NULL
   OR OBJECT_ID(N'dbo.SalesOrderLines', N'U') IS NULL
   OR OBJECT_ID(N'dbo.BookCodeSequence', N'SO') IS NULL
   OR OBJECT_ID(N'dbo.CustomerCodeSequence', N'SO') IS NULL
   OR OBJECT_ID(N'dbo.SalesOrderNumberSequence', N'SO') IS NULL
   OR OBJECT_ID(N'dbo.StockReceipts', N'U') IS NULL
   OR OBJECT_ID(N'dbo.StockReceiptLines', N'U') IS NULL
   OR OBJECT_ID(N'dbo.StockReceiptNumberSequence', N'SO') IS NULL
   OR OBJECT_ID(N'dbo.InventoryBalances', N'U') IS NULL
   OR OBJECT_ID(N'dbo.StockIssues', N'U') IS NULL
   OR OBJECT_ID(N'dbo.StockIssueLines', N'U') IS NULL
   OR OBJECT_ID(N'dbo.StockIssueNumberSequence', N'SO') IS NULL
   OR OBJECT_ID(N'dbo.AppSettings', N'U') IS NULL
   OR COL_LENGTH(N'dbo.StockReceipts', N'Status') IS NULL
   OR COL_LENGTH(N'dbo.StockReceipts', N'ConfirmedAt') IS NULL
   OR COL_LENGTH(N'dbo.StockReceipts', N'SupplierId') IS NULL
   OR COL_LENGTH(N'dbo.Customers', N'IsCustomer') IS NULL
   OR COL_LENGTH(N'dbo.Customers', N'IsSupplier') IS NULL
   OR OBJECT_ID(N'dbo.ProductCategories', N'U') IS NULL
   OR COL_LENGTH(N'dbo.Books', N'ProductCategoryId') IS NULL
   OR COL_LENGTH(N'dbo.AppRoles', N'Code') IS NULL
   OR COL_LENGTH(N'dbo.AppRoles', N'IsActive') IS NULL
   OR COL_LENGTH(N'dbo.AppUsers', N'NormalizedUserName') IS NULL
   OR COL_LENGTH(N'dbo.AppUsers', N'PasswordHash') IS NULL
   OR COL_LENGTH(N'dbo.AppUsers', N'RoleId') IS NULL
   OR COL_LENGTH(N'dbo.AppUsers', N'FailedAccessCount') IS NULL
   OR COL_LENGTH(N'dbo.SalesOrders', N'CustomerNameSnapshot') IS NULL
   OR COL_LENGTH(N'dbo.SalesOrders', N'Note') IS NULL
   OR COL_LENGTH(N'dbo.SalesOrderLines', N'BookTitleSnapshot') IS NULL
   OR (COL_LENGTH(N'dbo.SalesOrderLines', N'BookTitleSnapshot') >= 0
       AND COL_LENGTH(N'dbo.SalesOrderLines', N'BookTitleSnapshot') < 600)
BEGIN
    THROW 51000, 'Database exists but its schema is incomplete or outdated. Use a new empty booksalescore database.', 1;
END;

BEGIN TRY
    BEGIN TRANSACTION;

    DECLARE @TestActorUserId nvarchar(450);
    DECLARE @AdministratorRoleId nvarchar(450);

    IF NOT EXISTS (SELECT 1 FROM dbo.AppRoles WHERE Code = N'Administrator')
    BEGIN
        INSERT INTO dbo.AppRoles (Id, Code, Name, IsActive)
        VALUES (N'SQL-ROLE-ADMIN', N'Administrator', N'Administrator', 1);
    END;

    IF NOT EXISTS (SELECT 1 FROM dbo.AppRoles WHERE Code = N'SalesStaff')
    BEGIN
        INSERT INTO dbo.AppRoles (Id, Code, Name, IsActive)
        VALUES (N'SQL-ROLE-SALES', N'SalesStaff', N'SalesStaff', 1);
    END;

    IF NOT EXISTS (SELECT 1 FROM dbo.AppRoles WHERE Code = N'SalesManager')
    BEGIN
        INSERT INTO dbo.AppRoles (Id, Code, Name, IsActive)
        VALUES (N'SQL-ROLE-SALES-MANAGER', N'SalesManager', N'SalesManager', 1);
    END;

    SELECT @AdministratorRoleId = Id
    FROM dbo.AppRoles
    WHERE Code = N'Administrator';

    -- Demo login: username admin, password Password!23 (must change on first sign-in).
    -- PasswordHash uses ASP.NET PasswordHasher; the plain password is not stored here.
    IF NOT EXISTS (SELECT 1 FROM dbo.AppUsers WHERE NormalizedUserName = N'ADMIN')
    BEGIN
        INSERT INTO dbo.AppUsers
        (
            Id, UserName, NormalizedUserName, Email, NormalizedEmail, PasswordHash,
            RoleId, IsActive, MustChangePassword, FailedAccessCount, LockoutEnd, CreatedAt
        )
        VALUES
        (
            N'SQL-DEMO-ADMIN', N'admin', N'ADMIN',
            N'admin@example.test', N'ADMIN@EXAMPLE.TEST',
            N'AQAAAAIAAYagAAAAEJ96PYwhtOZQoZfD0ujxBGtffc70ZBp2jdE01TfNNyQ5ybbvpypQFsEbIOnW/KUWoQ==',
            @AdministratorRoleId, 1, 1, 0, NULL, SYSUTCDATETIME()
        );
    END;

    IF NOT EXISTS (SELECT 1 FROM dbo.Customers WHERE CustomerCode = N'CUS-WALKIN')
    BEGIN
        INSERT INTO dbo.Customers (CustomerCode, CustomerName, IsActive, CreatedAt)
        VALUES (N'CUS-WALKIN', N'Khách lẻ', 1, SYSUTCDATETIME());
    END;

    UPDATE dbo.Customers
    SET IsActive = 1
    WHERE CustomerCode = N'CUS-WALKIN'
      AND IsActive = 0;

    SELECT @TestActorUserId = Id
    FROM dbo.AppUsers
    WHERE NormalizedUserName = N'ADMIN';

    IF @TestActorUserId IS NULL
    BEGIN
        THROW 51001, 'The demo Administrator account could not be created.', 1;
    END;

    ;WITH Numbers AS
    (
        SELECT TOP (160)
            CONVERT(int, ROW_NUMBER() OVER (ORDER BY (SELECT NULL))) AS N
        FROM sys.all_objects AS a
        CROSS JOIN sys.all_objects AS b
    )
    INSERT INTO dbo.Books
        (SKU, ISBN, BookTitle, CategoryName, SalePrice, IsActive, CreatedAt)
    SELECT
        CONCAT('TST-BK-', RIGHT(CONCAT('0000', N), 4)),
        CASE
            WHEN N % 7 = 0 THEN NULL
            ELSE CONCAT('978604', RIGHT(CONCAT('0000000', N), 7))
        END,
        CONCAT(N'Sách kiểm thử ', RIGHT(CONCAT('0000', N), 4)),
        CASE N % 5
            WHEN 0 THEN N'Văn học'
            WHEN 1 THEN N'Thiếu nhi'
            WHEN 2 THEN N'Kỹ năng'
            WHEN 3 THEN N'Lịch sử'
            ELSE N'Khoa học'
        END,
        CONVERT(decimal(18, 0), 25000 + (N * 750)),
        CASE WHEN N % 8 = 0 THEN 0 ELSE 1 END,
        DATEADD(day, -N, SYSUTCDATETIME())
    FROM Numbers
    WHERE NOT EXISTS
    (
        SELECT 1
        FROM dbo.Books AS existing
        WHERE existing.SKU = CONCAT('TST-BK-', RIGHT(CONCAT('0000', N), 4))
    );

    -- Cây ngành hàng mẫu: SACH (Sách) là cấp cha của 5 ngành hàng con theo thể loại của sách mẫu.
    IF NOT EXISTS (SELECT 1 FROM dbo.ProductCategories WHERE CategoryCode = N'SACH')
        INSERT INTO dbo.ProductCategories (CategoryCode, CategoryName, CreatedAt)
        VALUES (N'SACH', N'Sách', SYSUTCDATETIME());

    INSERT INTO dbo.ProductCategories (CategoryCode, CategoryName, ParentCategoryId, CreatedAt)
    SELECT seed.Code, seed.Name, parent.ProductCategoryId, SYSUTCDATETIME()
    FROM (VALUES
        (N'VH', N'Văn học'),
        (N'TN', N'Thiếu nhi'),
        (N'KN', N'Kỹ năng'),
        (N'LS', N'Lịch sử'),
        (N'KH', N'Khoa học')
    ) AS seed (Code, Name)
    CROSS JOIN dbo.ProductCategories AS parent
    WHERE parent.CategoryCode = N'SACH'
      AND NOT EXISTS (SELECT 1 FROM dbo.ProductCategories AS existing WHERE existing.CategoryCode = seed.Code);

    UPDATE b
    SET b.ProductCategoryId = c.ProductCategoryId
    FROM dbo.Books AS b
    INNER JOIN dbo.ProductCategories AS c
        ON c.CategoryName = b.CategoryName AND c.ParentCategoryId IS NOT NULL
    WHERE b.SKU LIKE 'TST-BK-%' AND b.ProductCategoryId IS NULL;

    ;WITH Numbers AS
    (
        SELECT TOP (125)
            CONVERT(int, ROW_NUMBER() OVER (ORDER BY (SELECT NULL))) AS N
        FROM sys.all_objects AS a
        CROSS JOIN sys.all_objects AS b
    )
    INSERT INTO dbo.Customers
        (CustomerCode, CustomerName, Phone, Email, Address, IsActive, CreatedAt)
    SELECT
        CONCAT('TST-CUS-', RIGHT(CONCAT('0000', N), 4)),
        CONCAT(N'Khách kiểm thử ', RIGHT(CONCAT('0000', N), 4)),
        CONCAT('090', RIGHT(CONCAT('00000000', N), 8)),
        CONCAT('test-customer-', RIGHT(CONCAT('0000', N), 4), '@example.test'),
        CONCAT(N'Địa chỉ kiểm thử số ', N),
        CASE WHEN N % 9 = 0 THEN 0 ELSE 1 END,
        DATEADD(day, -N, SYSUTCDATETIME())
    FROM Numbers
    WHERE NOT EXISTS
    (
        SELECT 1
        FROM dbo.Customers AS existing
        WHERE existing.CustomerCode = CONCAT('TST-CUS-', RIGHT(CONCAT('0000', N), 4))
    );

    -- Nhà cung cấp kiểm thử (chỉ là NCC).
    ;WITH Numbers AS
    (
        SELECT TOP (12)
            CONVERT(int, ROW_NUMBER() OVER (ORDER BY (SELECT NULL))) AS N
        FROM sys.all_objects
    )
    INSERT INTO dbo.Customers
        (CustomerCode, CustomerName, Phone, Email, Address, IsActive, IsCustomer, IsSupplier, CreatedAt)
    SELECT
        CONCAT('TST-NCC-', RIGHT(CONCAT('0000', N), 4)),
        CONCAT(N'Nhà cung cấp kiểm thử ', RIGHT(CONCAT('0000', N), 4)),
        CONCAT('028', RIGHT(CONCAT('00000000', N), 8)),
        CONCAT('test-supplier-', RIGHT(CONCAT('0000', N), 4), '@example.test'),
        CONCAT(N'Kho nhà cung cấp số ', N),
        CASE WHEN N % 6 = 0 THEN 0 ELSE 1 END,
        0,
        1,
        DATEADD(day, -N, SYSUTCDATETIME())
    FROM Numbers
    WHERE NOT EXISTS
    (
        SELECT 1
        FROM dbo.Customers AS existing
        WHERE existing.CustomerCode = CONCAT('TST-NCC-', RIGHT(CONCAT('0000', N), 4))
    );

    -- Một số đối tác vừa là khách hàng vừa là nhà cung cấp.
    UPDATE dbo.Customers
    SET IsSupplier = 1
    WHERE CustomerCode IN ('TST-CUS-0001', 'TST-CUS-0002', 'TST-CUS-0003');

    CREATE TABLE #TestOrderSeed
    (
        N int NOT NULL PRIMARY KEY,
        OrderNumber nvarchar(30) NOT NULL,
        CustomerId bigint NOT NULL,
        CustomerName nvarchar(200) NOT NULL,
        BookId1 bigint NOT NULL,
        Sku1 nvarchar(30) NOT NULL,
        Title1 nvarchar(200) NOT NULL,
        Price1 decimal(18, 0) NOT NULL,
        Quantity1 int NOT NULL,
        BookId2 bigint NOT NULL,
        Sku2 nvarchar(30) NOT NULL,
        Title2 nvarchar(200) NOT NULL,
        Price2 decimal(18, 0) NOT NULL,
        Quantity2 int NOT NULL,
        Status nvarchar(20) NOT NULL,
        OrderDate datetime2 NOT NULL
    );

    ;WITH Numbers AS
    (
        SELECT TOP (240)
            CONVERT(int, ROW_NUMBER() OVER (ORDER BY (SELECT NULL))) AS N
        FROM sys.all_objects AS a
        CROSS JOIN sys.all_objects AS b
    )
    INSERT INTO #TestOrderSeed
    (
        N, OrderNumber, CustomerId, CustomerName,
        BookId1, Sku1, Title1, Price1, Quantity1,
        BookId2, Sku2, Title2, Price2, Quantity2,
        Status, OrderDate
    )
    SELECT
        n.N,
        CONCAT('TST-SO-', RIGHT(CONCAT('000000', n.N), 6)),
        c.CustomerId,
        c.CustomerName,
        b1.BookId,
        b1.SKU,
        b1.BookTitle,
        b1.SalePrice,
        1 + (n.N % 5),
        b2.BookId,
        b2.SKU,
        b2.BookTitle,
        b2.SalePrice,
        1 + ((n.N + 2) % 3),
        CASE n.N % 4
            WHEN 0 THEN N'Draft'
            WHEN 1 THEN N'Sent'
            WHEN 2 THEN N'Confirmed'
            ELSE N'Cancelled'
        END,
        DATEADD(hour, -(n.N % 24), DATEADD(day, -(n.N % 120), SYSUTCDATETIME()))
    FROM Numbers AS n
    INNER JOIN dbo.Customers AS c
        ON c.CustomerCode = CONCAT(
            'TST-CUS-',
            RIGHT(CONCAT('0000', ((n.N - 1) % 125) + 1), 4))
    INNER JOIN dbo.Books AS b1
        ON b1.SKU = CONCAT(
            'TST-BK-',
            RIGHT(CONCAT('0000', ((n.N - 1) % 160) + 1), 4))
    INNER JOIN dbo.Books AS b2
        ON b2.SKU = CONCAT(
            'TST-BK-',
            RIGHT(CONCAT('0000', ((n.N + 21) % 160) + 1), 4));

    INSERT INTO dbo.SalesOrders
    (
        OrderNumber, OrderDate, CustomerId, CustomerNameSnapshot,
        CreatedByUserId, CreatedAt, UpdatedAt, Status, Note, TotalAmount,
        SentByUserId, SentAt, ConfirmedByUserId, ConfirmedAt,
        CancelledByUserId, CancelledAt, CancellationReason
    )
    SELECT
        seed.OrderNumber,
        seed.OrderDate,
        seed.CustomerId,
        seed.CustomerName,
        @TestActorUserId,
        seed.OrderDate,
        NULL,
        seed.Status,
        CONCAT(N'Ghi chú kiểm thử cho chứng từ ', seed.OrderNumber),
        (seed.Price1 * seed.Quantity1) + (seed.Price2 * seed.Quantity2),
        CASE WHEN seed.Status <> N'Draft'
            THEN @TestActorUserId
        END,
        CASE WHEN seed.Status <> N'Draft' THEN DATEADD(minute, 2, seed.OrderDate) END,
        CASE
            WHEN seed.Status = N'Confirmed'
              OR (seed.Status = N'Cancelled' AND seed.N % 8 = 3)
                THEN @TestActorUserId
        END,
        CASE
            WHEN seed.Status = N'Confirmed'
              OR (seed.Status = N'Cancelled' AND seed.N % 8 = 3)
                THEN DATEADD(minute, 5, seed.OrderDate)
        END,
        CASE WHEN seed.Status = N'Cancelled'
            THEN @TestActorUserId
        END,
        CASE WHEN seed.Status = N'Cancelled' THEN DATEADD(minute, 10, seed.OrderDate) END,
        CASE
            WHEN seed.Status = N'Cancelled'
                THEN CONCAT(N'Lý do hủy kiểm thử ', seed.OrderNumber)
        END
    FROM #TestOrderSeed AS seed
    WHERE NOT EXISTS
    (
        SELECT 1
        FROM dbo.SalesOrders AS existing
        WHERE existing.OrderNumber = seed.OrderNumber
    );

    INSERT INTO dbo.SalesOrderLines
        (SalesOrderId, BookId, SKUSnapshot, BookTitleSnapshot, Quantity, UnitPrice, LineTotal)
    SELECT
        orderHeader.SalesOrderId,
        line.BookId,
        line.SKU,
        line.BookTitle,
        line.Quantity,
        line.UnitPrice,
        line.Quantity * line.UnitPrice
    FROM #TestOrderSeed AS seed
    INNER JOIN dbo.SalesOrders AS orderHeader
        ON orderHeader.OrderNumber = seed.OrderNumber
    CROSS APPLY
    (
        VALUES
            (seed.BookId1, seed.Sku1, seed.Title1, seed.Quantity1, seed.Price1),
            (seed.BookId2, seed.Sku2, seed.Title2, seed.Quantity2, seed.Price2)
    ) AS line(BookId, SKU, BookTitle, Quantity, UnitPrice)
    WHERE NOT EXISTS
    (
        SELECT 1
        FROM dbo.SalesOrderLines AS existing
        WHERE existing.SalesOrderId = orderHeader.SalesOrderId
          AND existing.SKUSnapshot = line.SKU
    );

    CREATE TABLE #TestOrderIds
    (
        N int NOT NULL PRIMARY KEY,
        SalesOrderId bigint NOT NULL,
        OrderNumber nvarchar(30) NOT NULL,
        Status nvarchar(20) NOT NULL,
        OrderDate datetime2 NOT NULL,
        ConfirmedAt datetime2 NULL,
        TotalAmount decimal(18, 0) NOT NULL
    );

    INSERT INTO #TestOrderIds
        (N, SalesOrderId, OrderNumber, Status, OrderDate, ConfirmedAt, TotalAmount)
    SELECT
        seed.N,
        orderHeader.SalesOrderId,
        seed.OrderNumber,
        seed.Status,
        seed.OrderDate,
        CASE
            WHEN seed.Status = N'Confirmed'
              OR (seed.Status = N'Cancelled' AND seed.N % 8 = 3)
                THEN DATEADD(minute, 5, seed.OrderDate)
        END,
        (seed.Price1 * seed.Quantity1) + (seed.Price2 * seed.Quantity2)
    FROM #TestOrderSeed AS seed
    INNER JOIN dbo.SalesOrders AS orderHeader
        ON orderHeader.OrderNumber = seed.OrderNumber;

    INSERT INTO dbo.AuditLogs
        (UserId, Action, EntityName, EntityId, OldValue, NewValue, Reason, CreatedAt)
    SELECT
        @TestActorUserId,
        N'Created',
        N'Book',
        CONVERT(nvarchar(450), book.BookId),
        NULL,
        CONCAT(N'SKU=', book.SKU, N'; Title=', book.BookTitle),
        N'TESTDATA: generated catalog record',
        book.CreatedAt
    FROM dbo.Books AS book
    WHERE book.SKU LIKE 'TST-BK-%'
      AND NOT EXISTS
      (
          SELECT 1
          FROM dbo.AuditLogs AS existing
          WHERE existing.EntityName = N'Book'
            AND existing.EntityId = CONVERT(nvarchar(450), book.BookId)
            AND existing.Reason = N'TESTDATA: generated catalog record'
      );

    INSERT INTO dbo.AuditLogs
        (UserId, Action, EntityName, EntityId, OldValue, NewValue, Reason, CreatedAt)
    SELECT
        @TestActorUserId,
        N'Created',
        N'Customer',
        CONVERT(nvarchar(450), customer.CustomerId),
        NULL,
        CONCAT(N'Code=', customer.CustomerCode, N'; Name=', customer.CustomerName),
        N'TESTDATA: generated catalog record',
        customer.CreatedAt
    FROM dbo.Customers AS customer
    WHERE customer.CustomerCode LIKE 'TST-CUS-%'
      AND NOT EXISTS
      (
          SELECT 1
          FROM dbo.AuditLogs AS existing
          WHERE existing.EntityName = N'Customer'
            AND existing.EntityId = CONVERT(nvarchar(450), customer.CustomerId)
            AND existing.Reason = N'TESTDATA: generated catalog record'
      );

    INSERT INTO dbo.AuditLogs
        (UserId, Action, EntityName, EntityId, OldValue, NewValue, Reason, CreatedAt)
    SELECT
        @TestActorUserId,
        N'Created',
        N'SalesOrder',
        orderSeed.OrderNumber,
        NULL,
        CONCAT(N'Status=Draft; Total=', orderSeed.TotalAmount),
        N'TESTDATA: generated sales document',
        orderSeed.OrderDate
    FROM #TestOrderIds AS orderSeed
    WHERE NOT EXISTS
    (
        SELECT 1
        FROM dbo.AuditLogs AS existing
        WHERE existing.EntityName = N'SalesOrder'
                    AND existing.EntityId = orderSeed.OrderNumber
          AND existing.Action = N'Created'
          AND existing.Reason = N'TESTDATA: generated sales document'
    );

    INSERT INTO dbo.AuditLogs
        (UserId, Action, EntityName, EntityId, OldValue, NewValue, Reason, CreatedAt)
    SELECT
        @TestActorUserId,
        eventData.Action,
        N'SalesOrder',
        orderSeed.OrderNumber,
        eventData.OldValue,
        eventData.NewValue,
        eventData.Reason,
        eventData.CreatedAt
    FROM #TestOrderIds AS orderSeed
    CROSS APPLY
    (
        VALUES
        (
            N'Sent',
            N'Draft',
            N'Sent',
            N'TESTDATA: generated status event',
            DATEADD(minute, 2, orderSeed.OrderDate),
            CASE WHEN orderSeed.Status IN (N'Sent', N'Confirmed', N'Cancelled') THEN 1 ELSE 0 END
        ),
        (
            N'Confirmed',
            N'Sent',
            N'Confirmed',
            N'TESTDATA: generated status event',
            orderSeed.ConfirmedAt,
            CASE WHEN orderSeed.ConfirmedAt IS NOT NULL THEN 1 ELSE 0 END
        ),
        (
            N'Cancelled',
            orderSeed.Status,
            N'Cancelled',
            N'TESTDATA: generated cancellation event',
            DATEADD(minute, 10, orderSeed.OrderDate),
            CASE WHEN orderSeed.Status = N'Cancelled' THEN 1 ELSE 0 END
        )
    ) AS eventData(Action, OldValue, NewValue, Reason, CreatedAt, ShouldInsert)
    WHERE eventData.ShouldInsert = 1
      AND NOT EXISTS
      (
          SELECT 1
          FROM dbo.AuditLogs AS existing
          WHERE existing.EntityName = N'SalesOrder'
                        AND existing.EntityId = orderSeed.OrderNumber
            AND existing.Action = eventData.Action
            AND existing.Reason = eventData.Reason
      );

    -- Manual test documents: 20 sales documents spread from 10/10/2026 to 04/11/2026
    -- (times are Vietnam local time, stored as UTC = local - 7 hours).
    CREATE TABLE #ManualTestOrder
    (
        OrderNumber nvarchar(30) NOT NULL PRIMARY KEY,
        LocalOrderDate datetime2 NOT NULL,
        CustomerCode nvarchar(30) NOT NULL,
        Status nvarchar(20) NOT NULL,
        WasSent bit NOT NULL,
        LocalSentAt datetime2 NULL,
        LocalConfirmedAt datetime2 NULL,
        LocalCancelledAt datetime2 NULL,
        CancellationReason nvarchar(500) NULL,
        Note nvarchar(1000) NULL
    );

    INSERT INTO #ManualTestOrder
        (OrderNumber, LocalOrderDate, CustomerCode, Status, WasSent, LocalSentAt, LocalConfirmedAt, LocalCancelledAt, CancellationReason, Note)
    VALUES
        (N'TST-MT-0001', '2026-10-10T09:15:00', N'TST-CUS-0001', N'Confirmed', 1, '2026-10-10T10:15:00', '2026-10-11T10:00:00', NULL, NULL, N'Đơn sách thiếu nhi cho trường mầm non'),
        (N'TST-MT-0002', '2026-10-11T14:30:00', N'TST-CUS-0002', N'Confirmed', 1, '2026-10-11T15:30:00', '2026-10-12T10:00:00', NULL, NULL, N'Khách đặt bổ sung sách kỹ năng'),
        (N'TST-MT-0003', '2026-10-13T10:05:00', N'TST-CUS-0003', N'Cancelled', 1, '2026-10-13T11:05:00', NULL, '2026-10-14T09:30:00', N'Khách hàng đổi ý, không mua nữa', N'Báo giá sách lịch sử'),
        (N'TST-MT-0004', '2026-10-14T15:40:00', N'TST-CUS-0004', N'Confirmed', 1, '2026-10-14T16:40:00', '2026-10-15T10:00:00', NULL, NULL, N'Đơn sách văn học cho thư viện'),
        (N'TST-MT-0005', '2026-10-15T08:50:00', N'TST-CUS-0005', N'Confirmed', 1, '2026-10-15T09:50:00', '2026-10-16T10:00:00', NULL, NULL, NULL),
        (N'TST-MT-0006', '2026-10-17T11:20:00', N'TST-CUS-0006', N'Confirmed', 1, '2026-10-17T12:20:00', '2026-10-18T10:00:00', NULL, NULL, N'Giao trước ngày 20/10'),
        (N'TST-MT-0007', '2026-10-18T16:10:00', N'TST-CUS-0007', N'Cancelled', 0, NULL, NULL, '2026-10-19T09:00:00', N'Lập trùng báo giá, hủy bản nháp', NULL),
        (N'TST-MT-0008', '2026-10-20T09:40:00', N'TST-CUS-0008', N'Confirmed', 1, '2026-10-20T10:40:00', '2026-10-21T10:00:00', NULL, NULL, N'Quà tặng Ngày Phụ nữ Việt Nam'),
        (N'TST-MT-0009', '2026-10-21T13:15:00', N'TST-CUS-0010', N'Confirmed', 1, '2026-10-21T14:15:00', '2026-10-22T10:00:00', NULL, NULL, NULL),
        (N'TST-MT-0010', '2026-10-22T10:30:00', N'TST-CUS-0011', N'Sent', 1, '2026-10-22T11:30:00', NULL, NULL, NULL, N'Chờ khách xác nhận số lượng'),
        (N'TST-MT-0011', '2026-10-23T15:05:00', N'TST-CUS-0012', N'Confirmed', 1, '2026-10-23T16:05:00', '2026-10-24T10:00:00', NULL, NULL, N'Đơn sách khoa học cho câu lạc bộ'),
        (N'TST-MT-0012', '2026-10-24T09:00:00', N'TST-CUS-0013', N'Cancelled', 1, '2026-10-24T10:00:00', NULL, '2026-10-25T14:00:00', N'Khách chọn nhà cung cấp khác do giá', NULL),
        (N'TST-MT-0013', '2026-10-26T14:20:00', N'TST-CUS-0014', N'Confirmed', 1, '2026-10-26T15:20:00', '2026-10-27T10:00:00', NULL, NULL, NULL),
        (N'TST-MT-0014', '2026-10-27T10:45:00', N'TST-CUS-0015', N'Sent', 1, '2026-10-27T11:45:00', NULL, NULL, NULL, N'Báo giá theo yêu cầu qua email'),
        (N'TST-MT-0015', '2026-10-28T16:30:00', N'TST-CUS-0016', N'Confirmed', 1, '2026-10-28T17:00:00', '2026-10-29T10:00:00', NULL, NULL, NULL),
        (N'TST-MT-0016', '2026-10-29T09:25:00', N'TST-CUS-0017', N'Draft', 0, NULL, NULL, NULL, NULL, N'Đang chờ khách gửi danh sách sách'),
        (N'TST-MT-0017', '2026-10-30T11:50:00', N'TST-CUS-0019', N'Sent', 1, '2026-10-30T12:50:00', NULL, NULL, NULL, NULL),
        (N'TST-MT-0018', '2026-10-31T15:15:00', N'TST-CUS-0020', N'Confirmed', 1, '2026-10-31T16:15:00', '2026-11-01T10:00:00', NULL, NULL, N'Đơn cuối tháng 10'),
        (N'TST-MT-0019', '2026-11-02T10:10:00', N'TST-CUS-0021', N'Draft', 0, NULL, NULL, NULL, NULL, NULL),
        (N'TST-MT-0020', '2026-11-04T14:00:00', N'TST-CUS-0022', N'Sent', 1, '2026-11-04T15:00:00', NULL, NULL, NULL, N'Báo giá sách tham khảo cho học kỳ II');

    CREATE TABLE #ManualTestLine
    (
        OrderNumber nvarchar(30) NOT NULL,
        BookSku nvarchar(30) NOT NULL,
        Quantity int NOT NULL,
        PRIMARY KEY (OrderNumber, BookSku)
    );

    INSERT INTO #ManualTestLine (OrderNumber, BookSku, Quantity)
    VALUES
        (N'TST-MT-0001', N'TST-BK-0001', 10), (N'TST-MT-0001', N'TST-BK-0006', 5),
        (N'TST-MT-0002', N'TST-BK-0002', 3),
        (N'TST-MT-0003', N'TST-BK-0003', 2), (N'TST-MT-0003', N'TST-BK-0013', 1),
        (N'TST-MT-0004', N'TST-BK-0005', 8), (N'TST-MT-0004', N'TST-BK-0010', 6), (N'TST-MT-0004', N'TST-BK-0015', 4),
        (N'TST-MT-0005', N'TST-BK-0004', 2),
        (N'TST-MT-0006', N'TST-BK-0007', 4), (N'TST-MT-0006', N'TST-BK-0009', 3),
        (N'TST-MT-0007', N'TST-BK-0011', 1),
        (N'TST-MT-0008', N'TST-BK-0012', 5), (N'TST-MT-0008', N'TST-BK-0017', 5),
        (N'TST-MT-0009', N'TST-BK-0014', 2), (N'TST-MT-0009', N'TST-BK-0019', 1),
        (N'TST-MT-0010', N'TST-BK-0018', 12),
        (N'TST-MT-0011', N'TST-BK-0020', 6), (N'TST-MT-0011', N'TST-BK-0025', 6),
        (N'TST-MT-0012', N'TST-BK-0021', 3),
        (N'TST-MT-0013', N'TST-BK-0022', 2), (N'TST-MT-0013', N'TST-BK-0023', 2), (N'TST-MT-0013', N'TST-BK-0026', 1),
        (N'TST-MT-0014', N'TST-BK-0027', 15),
        (N'TST-MT-0015', N'TST-BK-0028', 1), (N'TST-MT-0015', N'TST-BK-0029', 2),
        (N'TST-MT-0016', N'TST-BK-0030', 4),
        (N'TST-MT-0017', N'TST-BK-0031', 3), (N'TST-MT-0017', N'TST-BK-0033', 3),
        (N'TST-MT-0018', N'TST-BK-0034', 7), (N'TST-MT-0018', N'TST-BK-0035', 2),
        (N'TST-MT-0019', N'TST-BK-0036', 1), (N'TST-MT-0019', N'TST-BK-0037', 1),
        (N'TST-MT-0020', N'TST-BK-0038', 20), (N'TST-MT-0020', N'TST-BK-0039', 10);

    INSERT INTO dbo.SalesOrders
    (
        OrderNumber, OrderDate, CustomerId, CustomerNameSnapshot,
        CreatedByUserId, CreatedAt, UpdatedAt, Status, Note, TotalAmount,
        SentByUserId, SentAt, ConfirmedByUserId, ConfirmedAt,
        CancelledByUserId, CancelledAt, CancellationReason
    )
    SELECT
        mt.OrderNumber,
        DATEADD(hour, -7, mt.LocalOrderDate),
        customer.CustomerId,
        customer.CustomerName,
        @TestActorUserId,
        DATEADD(hour, -7, mt.LocalOrderDate),
        NULL,
        mt.Status,
        mt.Note,
        totals.TotalAmount,
        CASE WHEN mt.WasSent = 1 THEN @TestActorUserId END,
        DATEADD(hour, -7, mt.LocalSentAt),
        CASE WHEN mt.LocalConfirmedAt IS NOT NULL THEN @TestActorUserId END,
        DATEADD(hour, -7, mt.LocalConfirmedAt),
        CASE WHEN mt.LocalCancelledAt IS NOT NULL THEN @TestActorUserId END,
        DATEADD(hour, -7, mt.LocalCancelledAt),
        mt.CancellationReason
    FROM #ManualTestOrder AS mt
    INNER JOIN dbo.Customers AS customer
        ON customer.CustomerCode = mt.CustomerCode
    CROSS APPLY
    (
        SELECT SUM(line.Quantity * book.SalePrice) AS TotalAmount
        FROM #ManualTestLine AS line
        INNER JOIN dbo.Books AS book ON book.SKU = line.BookSku
        WHERE line.OrderNumber = mt.OrderNumber
    ) AS totals
    WHERE NOT EXISTS
    (
        SELECT 1 FROM dbo.SalesOrders AS existing WHERE existing.OrderNumber = mt.OrderNumber
    );

    INSERT INTO dbo.SalesOrderLines
        (SalesOrderId, BookId, SKUSnapshot, BookTitleSnapshot, Quantity, UnitPrice, LineTotal)
    SELECT
        orderHeader.SalesOrderId,
        book.BookId,
        book.SKU,
        book.BookTitle,
        line.Quantity,
        book.SalePrice,
        line.Quantity * book.SalePrice
    FROM #ManualTestLine AS line
    INNER JOIN dbo.SalesOrders AS orderHeader ON orderHeader.OrderNumber = line.OrderNumber
    INNER JOIN dbo.Books AS book ON book.SKU = line.BookSku
    WHERE NOT EXISTS
    (
        SELECT 1
        FROM dbo.SalesOrderLines AS existing
        WHERE existing.SalesOrderId = orderHeader.SalesOrderId
          AND existing.SKUSnapshot = book.SKU
    );

    INSERT INTO dbo.AuditLogs
        (UserId, Action, EntityName, EntityId, OldValue, NewValue, Reason, CreatedAt)
    SELECT
        @TestActorUserId,
        eventData.Action,
        N'SalesOrder',
        mt.OrderNumber,
        eventData.OldValue,
        eventData.NewValue,
        eventData.Reason,
        DATEADD(hour, -7, eventData.LocalAt)
    FROM #ManualTestOrder AS mt
    INNER JOIN dbo.SalesOrders AS orderHeader ON orderHeader.OrderNumber = mt.OrderNumber
    CROSS APPLY
    (
        VALUES
            (N'Created', NULL, CONCAT(N'Status=Draft; Total=', orderHeader.TotalAmount), N'TESTDATA: manual test document', mt.LocalOrderDate),
            (N'Sent', N'Draft', N'Sent', N'TESTDATA: manual test status event', mt.LocalSentAt),
            (N'Confirmed', N'Sent', N'Confirmed', N'TESTDATA: manual test status event', mt.LocalConfirmedAt),
            (N'Cancelled', CASE WHEN mt.WasSent = 1 THEN N'Sent' ELSE N'Draft' END, N'Cancelled', mt.CancellationReason, mt.LocalCancelledAt)
    ) AS eventData(Action, OldValue, NewValue, Reason, LocalAt)
    WHERE eventData.LocalAt IS NOT NULL
      AND NOT EXISTS
      (
          SELECT 1
          FROM dbo.AuditLogs AS existing
          WHERE existing.EntityName = N'SalesOrder'
            AND existing.EntityId = mt.OrderNumber
            AND existing.Action = eventData.Action
      );

    COMMIT TRANSACTION;

    SELECT N'Books' AS Entity, COUNT_BIG(*) AS SeededRows
    FROM dbo.Books
    WHERE SKU LIKE 'TST-BK-%'
    UNION ALL
    SELECT N'Customers', COUNT_BIG(*)
    FROM dbo.Customers
    WHERE CustomerCode LIKE 'TST-CUS-%'
    UNION ALL
    SELECT N'SalesOrders', COUNT_BIG(*)
    FROM dbo.SalesOrders
    WHERE OrderNumber LIKE 'TST-SO-%'
    UNION ALL
    SELECT N'SalesOrderLines', COUNT_BIG(*)
    FROM dbo.SalesOrderLines AS line
    INNER JOIN dbo.SalesOrders AS orderHeader
        ON orderHeader.SalesOrderId = line.SalesOrderId
    WHERE orderHeader.OrderNumber LIKE 'TST-SO-%'
    UNION ALL
    SELECT N'AuditLogs', COUNT_BIG(*)
    FROM dbo.AuditLogs
    WHERE Reason LIKE N'TESTDATA:%';

    SELECT Status, COUNT_BIG(*) AS TestOrderCount
    FROM dbo.SalesOrders
    WHERE OrderNumber LIKE 'TST-SO-%'
    GROUP BY Status
    ORDER BY Status;

    SELECT
        (
            SELECT COUNT_BIG(*)
            FROM dbo.SalesOrders AS orderHeader
            WHERE orderHeader.OrderNumber LIKE 'TST-SO-%'
              AND orderHeader.TotalAmount <>
                  COALESCE(
                      (
                          SELECT SUM(line.LineTotal)
                          FROM dbo.SalesOrderLines AS line
                          WHERE line.SalesOrderId = orderHeader.SalesOrderId
                      ),
                      0)
        ) AS OrdersWithIncorrectTotal,
        (
            SELECT COUNT_BIG(*)
            FROM dbo.SalesOrders AS orderHeader
            WHERE orderHeader.OrderNumber LIKE 'TST-SO-%'
              AND
              (
                  SELECT COUNT_BIG(*)
                  FROM dbo.SalesOrderLines AS line
                  WHERE line.SalesOrderId = orderHeader.SalesOrderId
              ) <> 2
        ) AS OrdersWithoutTwoLines;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0
    BEGIN
        ROLLBACK TRANSACTION;
    END;
    THROW;
END CATCH;

GO

-- ===== Đơn trả hàng bán (giống database/add-sales-returns.sql) =====
-- Đơn trả hàng bán: dùng chung bảng SalesOrders (OrderType = 'Return') và sinh phiếu nhập kho
-- loại 'SalesReturn' khi SalesManager duyệt. Chạy được nhiều lần, không xóa dữ liệu.
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF COL_LENGTH('dbo.SalesOrders', 'OrderType') IS NULL
    ALTER TABLE dbo.SalesOrders ADD OrderType nvarchar(20) NOT NULL
        CONSTRAINT DF_SalesOrders_OrderType DEFAULT (N'Sale');
IF COL_LENGTH('dbo.SalesOrders', 'OriginalSalesOrderId') IS NULL
    ALTER TABLE dbo.SalesOrders ADD OriginalSalesOrderId bigint NULL;
IF COL_LENGTH('dbo.SalesOrders', 'ReturnReason') IS NULL
    ALTER TABLE dbo.SalesOrders ADD ReturnReason nvarchar(500) NULL;

IF COL_LENGTH('dbo.StockReceipts', 'ReceiptType') IS NULL
    ALTER TABLE dbo.StockReceipts ADD ReceiptType nvarchar(20) NOT NULL
        CONSTRAINT DF_StockReceipts_ReceiptType DEFAULT (N'Purchase');
IF COL_LENGTH('dbo.StockReceipts', 'SalesOrderId') IS NULL
    ALTER TABLE dbo.StockReceipts ADD SalesOrderId bigint NULL;
COMMIT;
GO

SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF OBJECT_ID('dbo.CK_SalesOrders_OrderType', 'C') IS NULL
    ALTER TABLE dbo.SalesOrders ADD CONSTRAINT CK_SalesOrders_OrderType
        CHECK ([OrderType] IN ('Sale', 'Return') AND ([OrderType] = 'Sale' OR [OriginalSalesOrderId] IS NOT NULL));
IF OBJECT_ID('dbo.FK_SalesOrders_SalesOrders_OriginalSalesOrderId', 'F') IS NULL
    ALTER TABLE dbo.SalesOrders ADD CONSTRAINT FK_SalesOrders_SalesOrders_OriginalSalesOrderId
        FOREIGN KEY (OriginalSalesOrderId) REFERENCES dbo.SalesOrders (SalesOrderId);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_SalesOrders_OriginalSalesOrderId')
    CREATE INDEX IX_SalesOrders_OriginalSalesOrderId ON dbo.SalesOrders (OriginalSalesOrderId);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_SalesOrders_OrderType_Status_ConfirmedAt')
    CREATE INDEX IX_SalesOrders_OrderType_Status_ConfirmedAt ON dbo.SalesOrders (OrderType, Status, ConfirmedAt);

IF OBJECT_ID('dbo.CK_StockReceipts_ReceiptType', 'C') IS NULL
    ALTER TABLE dbo.StockReceipts ADD CONSTRAINT CK_StockReceipts_ReceiptType
        CHECK ([ReceiptType] IN (N'Purchase', N'SalesReturn') AND ([ReceiptType] = N'Purchase' OR [SalesOrderId] IS NOT NULL));
IF OBJECT_ID('dbo.FK_StockReceipts_SalesOrders_SalesOrderId', 'F') IS NULL
    ALTER TABLE dbo.StockReceipts ADD CONSTRAINT FK_StockReceipts_SalesOrders_SalesOrderId
        FOREIGN KEY (SalesOrderId) REFERENCES dbo.SalesOrders (SalesOrderId);
-- Mỗi đơn trả hàng sinh tối đa một phiếu nhập.
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_StockReceipts_SalesOrderId')
    CREATE UNIQUE INDEX IX_StockReceipts_SalesOrderId ON dbo.StockReceipts (SalesOrderId) WHERE SalesOrderId IS NOT NULL;

IF OBJECT_ID('dbo.SalesReturnNumberSequence', 'SO') IS NULL
    CREATE SEQUENCE dbo.SalesReturnNumberSequence AS bigint START WITH 1 INCREMENT BY 1;

COMMIT;
GO

-- Lịch sử giá bán sách: tạo bảng BookPriceHistories và ghi giá hiện tại của mỗi sách làm giá khởi tạo.
-- Không xóa dữ liệu, có thể chạy lại nhiều lần.

SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF OBJECT_ID(N'dbo.BookPriceHistories', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[BookPriceHistories] (
        [BookPriceHistoryId] bigint IDENTITY(1,1) NOT NULL CONSTRAINT [PK_BookPriceHistories] PRIMARY KEY,
        [BookId] bigint NOT NULL,
        [OldPrice] decimal(18,0) NULL,
        [NewPrice] decimal(18,0) NOT NULL,
        [Unit] nvarchar(50) NOT NULL,
        [ChangedAt] datetime2 NOT NULL,
        [ChangedByUserId] nvarchar(450) NULL,
        [Note] nvarchar(500) NULL,
        CONSTRAINT [FK_BookPriceHistories_Books_BookId] FOREIGN KEY ([BookId])
            REFERENCES [dbo].[Books] ([BookId]) ON DELETE CASCADE,
        CONSTRAINT [CK_BookPriceHistories_Prices_NonNegative]
            CHECK ([NewPrice] >= 0 AND ([OldPrice] IS NULL OR [OldPrice] >= 0))
    );

    CREATE INDEX [IX_BookPriceHistories_BookId_ChangedAt]
        ON [dbo].[BookPriceHistories] ([BookId], [ChangedAt]);
END;

-- Sách chưa có dòng lịch sử nào: ghi giá hiện tại làm giá khởi tạo.
INSERT INTO [dbo].[BookPriceHistories] ([BookId], [OldPrice], [NewPrice], [Unit], [ChangedAt], [ChangedByUserId], [Note])
SELECT b.[BookId], NULL, b.[SalePrice], N'Cuốn', b.[CreatedAt], NULL, N'Giá khởi tạo'
FROM [dbo].[Books] b
WHERE NOT EXISTS (SELECT 1 FROM [dbo].[BookPriceHistories] h WHERE h.[BookId] = b.[BookId]);

COMMIT TRANSACTION;
GO

-- Thuế bán hàng: bảng TaxRates, cột thuế trên dòng đơn bán và tổng thuế trên đơn.
-- Cột "sau thuế" là cột tính toán (trước thuế + tiền thuế). Đơn cũ có thuế = 0.
-- Không xóa dữ liệu, có thể chạy lại nhiều lần.

SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF OBJECT_ID(N'dbo.TaxRates', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[TaxRates] (
        [TaxRateId] bigint IDENTITY(1,1) NOT NULL CONSTRAINT [PK_TaxRates] PRIMARY KEY,
        [TaxCode] nvarchar(20) NOT NULL,
        [TaxName] nvarchar(100) NOT NULL,
        [RatePercent] decimal(5,2) NOT NULL,
        [IsDefault] bit NOT NULL CONSTRAINT [DF_TaxRates_IsDefault] DEFAULT (0),
        [IsActive] bit NOT NULL CONSTRAINT [DF_TaxRates_IsActive] DEFAULT (1),
        [Description] nvarchar(500) NULL,
        [CreatedAt] datetime2 NOT NULL CONSTRAINT [DF_TaxRates_CreatedAt] DEFAULT (SYSUTCDATETIME()),
        [UpdatedAt] datetime2 NULL,
        CONSTRAINT [CK_TaxRates_RatePercent] CHECK ([RatePercent] >= 0 AND [RatePercent] <= 100)
    );
END;

IF NOT EXISTS (
    SELECT 1 FROM sys.indexes
    WHERE name = N'IX_TaxRates_TaxCode' AND object_id = OBJECT_ID(N'dbo.TaxRates'))
    CREATE UNIQUE INDEX [IX_TaxRates_TaxCode] ON [dbo].[TaxRates] ([TaxCode]);
IF NOT EXISTS (
    SELECT 1 FROM sys.indexes
    WHERE name = N'IX_TaxRates_IsDefault' AND object_id = OBJECT_ID(N'dbo.TaxRates'))
    CREATE UNIQUE INDEX [IX_TaxRates_IsDefault] ON [dbo].[TaxRates] ([IsDefault]) WHERE [IsDefault] = 1;

DECLARE @StandardTaxRates TABLE (
    TaxCode nvarchar(20) NOT NULL,
    TaxName nvarchar(100) NOT NULL,
    RatePercent decimal(5,2) NOT NULL,
    IsDefault bit NOT NULL,
    Description nvarchar(500) NULL
);
INSERT INTO @StandardTaxRates (TaxCode, TaxName, RatePercent, IsDefault, Description) VALUES
    (N'KCT', N'Không chịu thuế', 0, 0, N'Hàng hóa không thuộc diện chịu thuế GTGT (ví dụ sách giáo khoa).'),
    (N'VAT0', N'Thuế GTGT 0%', 0, 0, NULL),
    (N'VAT5', N'Thuế GTGT 5%', 5, 1, N'Thuế suất phổ biến cho sách.'),
    (N'VAT8', N'Thuế GTGT 8%', 8, 0, NULL),
    (N'VAT10', N'Thuế GTGT 10%', 10, 0, NULL);

INSERT INTO [dbo].[TaxRates] ([TaxCode], [TaxName], [RatePercent], [IsDefault], [IsActive], [Description])
SELECT rates.TaxCode, rates.TaxName, rates.RatePercent,
       CASE WHEN rates.IsDefault = 1
                  AND NOT EXISTS (SELECT 1 FROM dbo.TaxRates WHERE IsDefault = 1)
            THEN 1 ELSE 0 END,
       1, rates.Description
FROM @StandardTaxRates AS rates
WHERE NOT EXISTS (SELECT 1 FROM dbo.TaxRates AS existing WHERE existing.TaxCode = rates.TaxCode);

IF NOT EXISTS (SELECT 1 FROM dbo.TaxRates WHERE IsDefault = 1)
    UPDATE dbo.TaxRates
    SET IsDefault = 1
    WHERE TaxCode = N'VAT5' AND IsActive = 1;

IF COL_LENGTH('dbo.SalesOrderLines', 'TaxRateId') IS NULL
    ALTER TABLE [dbo].[SalesOrderLines] ADD [TaxRateId] bigint NULL;
IF COL_LENGTH('dbo.SalesOrderLines', 'TaxCodeSnapshot') IS NULL
    ALTER TABLE [dbo].[SalesOrderLines] ADD [TaxCodeSnapshot] nvarchar(20) NULL;
IF COL_LENGTH('dbo.SalesOrderLines', 'TaxRatePercent') IS NULL
    ALTER TABLE [dbo].[SalesOrderLines] ADD [TaxRatePercent] decimal(5,2) NOT NULL
        CONSTRAINT [DF_SalesOrderLines_TaxRatePercent] DEFAULT (0);
IF COL_LENGTH('dbo.SalesOrderLines', 'TaxAmount') IS NULL
    ALTER TABLE [dbo].[SalesOrderLines] ADD [TaxAmount] decimal(18,0) NOT NULL
        CONSTRAINT [DF_SalesOrderLines_TaxAmount] DEFAULT (0);
IF COL_LENGTH('dbo.SalesOrders', 'TaxAmount') IS NULL
    ALTER TABLE [dbo].[SalesOrders] ADD [TaxAmount] decimal(18,0) NOT NULL
        CONSTRAINT [DF_SalesOrders_TaxAmount] DEFAULT (0);

COMMIT TRANSACTION;
GO

SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
IF COL_LENGTH('dbo.SalesOrderLines', 'LineTotalAfterTax') IS NULL
    ALTER TABLE [dbo].[SalesOrderLines] ADD [LineTotalAfterTax] AS ([LineTotal] + [TaxAmount]) PERSISTED;
IF COL_LENGTH('dbo.SalesOrders', 'TotalAfterTax') IS NULL
    ALTER TABLE [dbo].[SalesOrders] ADD [TotalAfterTax] AS ([TotalAmount] + [TaxAmount]) PERSISTED;

IF OBJECT_ID(N'dbo.FK_SalesOrderLines_TaxRates_TaxRateId', N'F') IS NULL
    ALTER TABLE [dbo].[SalesOrderLines] ADD CONSTRAINT [FK_SalesOrderLines_TaxRates_TaxRateId]
        FOREIGN KEY ([TaxRateId]) REFERENCES [dbo].[TaxRates] ([TaxRateId]);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_SalesOrderLines_TaxRateId')
    CREATE INDEX [IX_SalesOrderLines_TaxRateId] ON [dbo].[SalesOrderLines] ([TaxRateId]);
IF OBJECT_ID(N'dbo.CK_SalesOrderLines_Tax', N'C') IS NULL
    ALTER TABLE [dbo].[SalesOrderLines] ADD CONSTRAINT [CK_SalesOrderLines_Tax]
        CHECK ([TaxAmount] >= 0 AND [TaxRatePercent] >= 0 AND [TaxRatePercent] <= 100);
IF OBJECT_ID(N'dbo.CK_SalesOrders_TaxAmount', N'C') IS NULL
    ALTER TABLE [dbo].[SalesOrders] ADD CONSTRAINT [CK_SalesOrders_TaxAmount] CHECK ([TaxAmount] >= 0);
GO
