-- Đơn trả hàng bán: dùng chung bảng SalesOrders (OrderType = 'Return') và sinh phiếu nhập kho
-- loại 'SalesReturn' khi SalesManager duyệt. Chạy được nhiều lần, không xóa dữ liệu.
USE [booksalescore];
GO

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
