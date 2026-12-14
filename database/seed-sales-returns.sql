-- Dữ liệu demo cho Đơn trả hàng bán (chạy sau seed-demo-data.sql và add-sales-returns.sql).
-- Tạo 10 đơn trả trên các đơn bán đã xác nhận, phiếu xuất đã hoàn thành, đủ các trạng thái:
--   5 Đã duyệt (sinh phiếu nhập "Nhập trả hàng bán", cộng tồn kho), 2 Chờ duyệt, 1 Nháp, 2 Đã hủy.
-- Không chạy lại nếu database đã có đơn trả hàng. Thời gian lưu theo UTC (giờ VN = UTC + 7).
USE [booksalescore];
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;

IF EXISTS (SELECT 1 FROM dbo.SalesOrders WHERE OrderType = N'Return')
BEGIN
    RAISERROR (N'Database đã có đơn trả hàng, script không chạy lại.', 16, 1);
    RETURN;
END;

DECLARE @Manager nvarchar(450) = (SELECT Id FROM dbo.AppUsers WHERE UserName = N'Hoan123');
IF @Manager IS NULL
BEGIN
    RAISERROR (N'Không tìm thấy tài khoản quản lý Hoan123.', 16, 1);
    RETURN;
END;

DECLARE @Returns TABLE (
    Seq int PRIMARY KEY,
    OriginalNumber nvarchar(30),
    Status nvarchar(20),          -- Draft / Sent / Confirmed / Cancelled
    CreatedAt datetime2,          -- UTC
    ActedAt datetime2 NULL,       -- UTC: thời điểm duyệt / hủy
    Reason nvarchar(500),
    Note nvarchar(1000) NULL,
    CancelReason nvarchar(500) NULL,
    CancelledByCreator bit NOT NULL DEFAULT 0);

INSERT INTO @Returns (Seq, OriginalNumber, Status, CreatedAt, ActedAt, Reason, Note, CancelReason, CancelledByCreator) VALUES
 (1,  N'SO-000002', N'Confirmed', '2026-11-24T02:30:00', '2026-11-24T08:15:00', N'Sách bong gáy, lỗi đóng xén ở 5 cuốn Tư duy nhanh và chậm', N'Nhà sách gửi kèm ảnh chụp lỗi', NULL, 0),
 (2,  N'SO-000003', N'Confirmed', '2026-11-25T03:00:00', '2026-11-25T04:10:00', N'Khách đặt nhầm tựa sách', NULL, NULL, 0),
 (3,  N'SO-000004', N'Confirmed', '2026-11-27T01:45:00', '2026-11-27T02:20:00', N'Giao thừa 3 cuốn so với số lượng trung tâm đặt', N'Đã đối chiếu biên bản giao hàng', NULL, 0),
 (4,  N'SO-000005', N'Confirmed', '2026-11-29T06:00:00', '2026-11-30T02:00:00', N'Hộp sách móp méo, trầy bìa do vận chuyển', NULL, NULL, 0),
 (5,  N'SO-000006', N'Confirmed', '2026-12-01T07:30:00', '2026-12-02T03:40:00', N'Sách in mờ, thiếu trang', N'Trả 6 cuốn Đắc nhân tâm và 4 cuốn Sapiens', NULL, 0),
 (6,  N'SO-000008', N'Sent',      '2026-12-11T02:00:00', NULL,                  N'Trường giảm sĩ số lớp, trả bớt sách tham khảo', NULL, NULL, 0),
 (7,  N'SO-000009', N'Sent',      '2026-12-12T08:20:00', NULL,                  N'Giao sai phiên bản (bản tái bản cũ)', N'Khách yêu cầu đổi sang bản mới', NULL, 0),
 (8,  N'SO-000010', N'Draft',     '2026-12-13T03:10:00', NULL,                  N'Bìa trầy xước 2 cuốn', N'Chờ nhà sách gửi lại hàng để kiểm tra', NULL, 0),
 (9,  N'SO-000007', N'Cancelled', '2026-12-03T04:00:00', '2026-12-03T09:30:00', N'Khách đổi ý, không còn nhu cầu', NULL, N'Sách đã bóc seal, không đủ điều kiện trả theo chính sách', 0),
 (10, N'SO-000011', N'Cancelled', '2026-12-08T02:30:00', '2026-12-08T05:00:00', N'Khách mua trùng 1 cuốn', NULL, N'Khách quyết định giữ lại sách để tặng', 1);

DECLARE @Lines TABLE (Seq int, SKU nvarchar(50), Quantity int);
INSERT INTO @Lines (Seq, SKU, Quantity) VALUES
 (1,  N'BK-000013', 5),
 (2,  N'BK-000012', 1),
 (3,  N'BK-000020', 3),
 (4,  N'BK-000018', 2),
 (5,  N'BK-000003', 6), (5, N'BK-000009', 4),
 (6,  N'BK-000015', 10),
 (7,  N'BK-000011', 5),
 (8,  N'BK-000008', 2),
 (9,  N'BK-000019', 1),
 (10, N'BK-000010', 1);

BEGIN TRANSACTION;

DECLARE @Seq int = 1, @MaxSeq int = (SELECT MAX(Seq) FROM @Returns);
WHILE @Seq <= @MaxSeq
BEGIN
    DECLARE @OriginalId bigint, @OriginalNumber nvarchar(30), @CustomerId bigint, @CustomerName nvarchar(200),
            @Creator nvarchar(450), @Status nvarchar(20), @CreatedAt datetime2, @ActedAt datetime2,
            @Reason nvarchar(500), @Note nvarchar(1000), @CancelReason nvarchar(500), @CancelledByCreator bit,
            @ReturnNumber nvarchar(30), @ReturnId bigint, @Total decimal(18, 0), @Canceller nvarchar(450);

    SELECT @OriginalId = o.SalesOrderId, @OriginalNumber = o.OrderNumber, @CustomerId = o.CustomerId,
           @CustomerName = o.CustomerNameSnapshot, @Creator = o.CreatedByUserId,
           @Status = r.Status, @CreatedAt = r.CreatedAt, @ActedAt = r.ActedAt, @Reason = r.Reason, @Note = r.Note,
           @CancelReason = r.CancelReason, @CancelledByCreator = r.CancelledByCreator
    FROM @Returns r
    JOIN dbo.SalesOrders o ON o.OrderNumber = r.OriginalNumber AND o.OrderType = N'Sale' AND o.Status = N'Confirmed'
    WHERE r.Seq = @Seq;

    IF @OriginalId IS NULL
        THROW 50001, N'Đơn bán gốc không tồn tại hoặc chưa xác nhận.', 1;

    SET @ReturnNumber = N'TH-' + RIGHT(N'000000' + CAST(NEXT VALUE FOR dbo.SalesReturnNumberSequence AS nvarchar(20)), 6);
    SET @Canceller = CASE WHEN @CancelledByCreator = 1 THEN @Creator ELSE @Manager END;

    INSERT INTO dbo.SalesOrders (
        OrderNumber, OrderDate, CustomerId, CustomerNameSnapshot, CreatedByUserId, CreatedAt, UpdatedAt,
        Status, Note, TotalAmount, SentByUserId, SentAt, ConfirmedByUserId, ConfirmedAt,
        CancelledByUserId, CancelledAt, CancellationReason, OrderType, OriginalSalesOrderId, ReturnReason)
    VALUES (
        @ReturnNumber, @CreatedAt, @CustomerId, @CustomerName, @Creator, @CreatedAt, COALESCE(@ActedAt, @CreatedAt),
        @Status, @Note, 0,
        CASE WHEN @Status = N'Draft' OR (@Status = N'Cancelled' AND @CancelledByCreator = 1) THEN NULL ELSE @Creator END,
        CASE WHEN @Status = N'Draft' OR (@Status = N'Cancelled' AND @CancelledByCreator = 1) THEN NULL ELSE @CreatedAt END,
        CASE WHEN @Status = N'Confirmed' THEN @Manager END,
        CASE WHEN @Status = N'Confirmed' THEN @ActedAt END,
        CASE WHEN @Status = N'Cancelled' THEN @Canceller END,
        CASE WHEN @Status = N'Cancelled' THEN @ActedAt END,
        CASE WHEN @Status = N'Cancelled' THEN @CancelReason END,
        N'Return', @OriginalId, @Reason);
    SET @ReturnId = SCOPE_IDENTITY();

    -- Dòng trả: đơn giá và tên sách lấy theo đơn bán gốc.
    INSERT INTO dbo.SalesOrderLines (SalesOrderId, BookId, SKUSnapshot, BookTitleSnapshot, Quantity, UnitPrice, LineTotal)
    SELECT @ReturnId, ol.BookId, ol.SKUSnapshot, ol.BookTitleSnapshot, l.Quantity, ol.UnitPrice, l.Quantity * ol.UnitPrice
    FROM @Lines l
    JOIN dbo.SalesOrderLines ol ON ol.SalesOrderId = @OriginalId AND ol.SKUSnapshot = l.SKU
    WHERE l.Seq = @Seq AND l.Quantity <= ol.Quantity;

    IF @@ROWCOUNT <> (SELECT COUNT(*) FROM @Lines WHERE Seq = @Seq)
        THROW 50002, N'Dòng trả không thuộc đơn gốc hoặc vượt số lượng đã bán.', 1;

    SELECT @Total = SUM(LineTotal) FROM dbo.SalesOrderLines WHERE SalesOrderId = @ReturnId;
    UPDATE dbo.SalesOrders SET TotalAmount = @Total WHERE SalesOrderId = @ReturnId;

    -- Nhật ký đơn trả.
    INSERT INTO dbo.AuditLogs (UserId, Action, EntityName, EntityId, OldValue, NewValue, Reason, CreatedAt)
    VALUES (@Creator, N'Created', N'SalesReturn', @ReturnNumber, NULL, N'Draft', N'Trả hàng cho đơn ' + @OriginalNumber + N': ' + @Reason, @CreatedAt);
    IF @Status IN (N'Sent', N'Confirmed') OR (@Status = N'Cancelled' AND @CancelledByCreator = 0)
        INSERT INTO dbo.AuditLogs (UserId, Action, EntityName, EntityId, OldValue, NewValue, Reason, CreatedAt)
        VALUES (@Creator, N'Sent', N'SalesReturn', @ReturnNumber, N'Draft', N'Sent', NULL, @CreatedAt);
    IF @Status = N'Cancelled'
        INSERT INTO dbo.AuditLogs (UserId, Action, EntityName, EntityId, OldValue, NewValue, Reason, CreatedAt)
        VALUES (@Canceller, N'Cancelled', N'SalesReturn', @ReturnNumber,
                CASE WHEN @CancelledByCreator = 1 THEN N'Draft' ELSE N'Sent' END, N'Cancelled', @CancelReason, @ActedAt);

    -- Đã duyệt: sinh phiếu nhập trả hàng bán và cộng tồn kho.
    IF @Status = N'Confirmed'
    BEGIN
        DECLARE @ReceiptNumber nvarchar(30) =
            N'NK-' + RIGHT(N'000000' + CAST(NEXT VALUE FOR dbo.StockReceiptNumberSequence AS nvarchar(20)), 6);
        DECLARE @ReceiptId bigint;

        INSERT INTO dbo.StockReceipts (
            ReceiptNumber, ReceiptDate, SupplierName, Note, CreatedByUserId, CreatedAt, Status,
            ConfirmedByUserId, ConfirmedAt, SupplierId, ReceiptType, SalesOrderId)
        VALUES (
            @ReceiptNumber, CAST(DATEADD(HOUR, 7, @ActedAt) AS date), @CustomerName,
            N'Nhập trả hàng bán theo đơn ' + @ReturnNumber + N' (đơn gốc ' + @OriginalNumber + N'). Lý do: ' + @Reason,
            @Manager, @ActedAt, N'Confirmed', @Manager, @ActedAt, NULL, N'SalesReturn', @ReturnId);
        SET @ReceiptId = SCOPE_IDENTITY();

        INSERT INTO dbo.StockReceiptLines (StockReceiptId, BookId, SKUSnapshot, BookTitleSnapshot, Quantity, Unit)
        SELECT @ReceiptId, BookId, SKUSnapshot, BookTitleSnapshot, Quantity, N'Cuốn'
        FROM dbo.SalesOrderLines WHERE SalesOrderId = @ReturnId;

        MERGE dbo.InventoryBalances AS target
        USING (SELECT BookId, SUM(Quantity) AS Quantity FROM dbo.SalesOrderLines WHERE SalesOrderId = @ReturnId GROUP BY BookId) AS src
            ON target.BookId = src.BookId AND target.Unit = N'Cuốn'
        WHEN MATCHED THEN UPDATE SET QuantityOnHand = target.QuantityOnHand + src.Quantity, UpdatedAt = @ActedAt
        WHEN NOT MATCHED THEN INSERT (BookId, Unit, QuantityOnHand, UpdatedAt) VALUES (src.BookId, N'Cuốn', src.Quantity, @ActedAt);

        INSERT INTO dbo.AuditLogs (UserId, Action, EntityName, EntityId, OldValue, NewValue, Reason, CreatedAt)
        VALUES (@Manager, N'Confirmed', N'SalesReturn', @ReturnNumber, N'Sent', N'Confirmed',
                N'Duyệt đơn trả hàng, sinh phiếu nhập ' + @ReceiptNumber, @ActedAt),
               (@Manager, N'Confirmed', N'StockReceipt', @ReceiptNumber, NULL, N'Confirmed',
                N'Nhập trả hàng bán theo đơn ' + @ReturnNumber, @ActedAt);
    END;

    SELECT @OriginalId = NULL;
    SET @Seq += 1;
END;

COMMIT;

SELECT o.OrderNumber, o.Status, g.OrderNumber AS OriginalOrder, o.TotalAmount, r.ReceiptNumber
FROM dbo.SalesOrders o
JOIN dbo.SalesOrders g ON g.SalesOrderId = o.OriginalSalesOrderId
LEFT JOIN dbo.StockReceipts r ON r.SalesOrderId = o.SalesOrderId
WHERE o.OrderType = N'Return'
ORDER BY o.OrderNumber;
