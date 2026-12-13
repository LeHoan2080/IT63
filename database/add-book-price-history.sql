-- Lịch sử giá bán sách: tạo bảng BookPriceHistories và ghi giá hiện tại của mỗi sách làm giá khởi tạo.
-- Không xóa dữ liệu, có thể chạy lại nhiều lần.
USE [booksalescore];
GO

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
