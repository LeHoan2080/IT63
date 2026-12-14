-- Thuế bán hàng: bảng TaxRates, cột thuế trên dòng đơn bán và tổng thuế trên đơn.
-- Cột "sau thuế" là cột tính toán (trước thuế + tiền thuế). Đơn cũ có thuế = 0.
-- Không xóa dữ liệu, có thể chạy lại nhiều lần.
USE [booksalescore];
GO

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
