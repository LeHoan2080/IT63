-- Thêm danh mục Ngành hàng (dạng cây) và liên kết sách với ngành hàng.
-- Không xóa dữ liệu, có thể chạy lại nhiều lần.
--
-- Chuyển dữ liệu: mỗi giá trị "Thể loại" (Books.CategoryName) khác nhau đang có được tạo thành
-- một ngành hàng gốc (mã NH-001, NH-002, ...) và sách được gắn vào ngành hàng tương ứng.
-- Cột Books.CategoryName được giữ lại (ứng dụng đồng bộ với tên ngành hàng).
USE [booksalescore];
GO

SET XACT_ABORT ON;

BEGIN TRY
    BEGIN TRANSACTION;

    IF OBJECT_ID(N'dbo.ProductCategories', N'U') IS NULL
    BEGIN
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
    END;

    IF COL_LENGTH(N'dbo.Books', N'ProductCategoryId') IS NULL
        ALTER TABLE [dbo].[Books] ADD [ProductCategoryId] bigint NULL;

    IF OBJECT_ID(N'dbo.FK_Books_ProductCategories_ProductCategoryId', N'F') IS NULL
        EXEC (N'ALTER TABLE [dbo].[Books] ADD CONSTRAINT [FK_Books_ProductCategories_ProductCategoryId]
                FOREIGN KEY ([ProductCategoryId]) REFERENCES [dbo].[ProductCategories] ([ProductCategoryId]) ON DELETE NO ACTION;');

    IF NOT EXISTS (
        SELECT 1 FROM sys.indexes
        WHERE name = N'IX_Books_ProductCategoryId' AND object_id = OBJECT_ID(N'dbo.Books'))
        EXEC (N'CREATE INDEX [IX_Books_ProductCategoryId] ON [dbo].[Books] ([ProductCategoryId]);');

    -- Chuyển thể loại dạng chữ thành ngành hàng (chỉ những tên chưa có ngành hàng gốc cùng tên).
    EXEC (N'
        DECLARE @Offset int =
        (
            SELECT COALESCE(MAX(TRY_CONVERT(int, SUBSTRING(CategoryCode, 4, 30))), 0)
            FROM dbo.ProductCategories
            WHERE CategoryCode LIKE N''NH-%''
        );

        ;WITH Names AS
        (
            SELECT DISTINCT LTRIM(RTRIM(b.CategoryName)) AS Name
            FROM dbo.Books AS b
            WHERE b.ProductCategoryId IS NULL
              AND NULLIF(LTRIM(RTRIM(b.CategoryName)), N'''') IS NOT NULL
              AND NOT EXISTS (
                  SELECT 1 FROM dbo.ProductCategories AS c
                  WHERE c.ParentCategoryId IS NULL AND c.CategoryName = LTRIM(RTRIM(b.CategoryName)))
        ),
        NumberedNames AS
        (
            SELECT Name, ROW_NUMBER() OVER (ORDER BY Name) AS RowNumber
            FROM Names
        )
        INSERT INTO dbo.ProductCategories (CategoryCode, CategoryName, CreatedAt)
        SELECT
            CONCAT(
                N''NH-'',
                CASE
                    WHEN @Offset + n.RowNumber < 1000
                        THEN RIGHT(CONCAT(N''000'', @Offset + n.RowNumber), 3)
                    ELSE CONVERT(nvarchar(20), @Offset + n.RowNumber)
                END),
            n.Name,
            SYSUTCDATETIME()
        FROM NumberedNames AS n;

        UPDATE b
        SET b.ProductCategoryId = c.ProductCategoryId
        FROM dbo.Books AS b
        INNER JOIN dbo.ProductCategories AS c
            ON c.ParentCategoryId IS NULL AND c.CategoryName = LTRIM(RTRIM(b.CategoryName))
        WHERE b.ProductCategoryId IS NULL;
    ');

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
