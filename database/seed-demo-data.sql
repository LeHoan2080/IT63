/*
    Dữ liệu demo "thực tế" cho BookSalesCore — mỗi loại 20 bản ghi.

    YÊU CẦU: database đã rỗng dữ liệu nghiệp vụ (chỉ còn AppUsers/AppRoles/AppSettings)
    và đã có các user: admin (Administrator), Hoan123 (SalesManager), quyen123 (SalesStaff).
    Script dừng nếu bảng Books/Customers/SalesOrders/StockReceipts đã có dữ liệu.

    Nội dung:
      - 20 ngành hàng (8 gốc + 12 con)
      - 20 đầu sách (1 sách ngừng kinh doanh)
      - Khách hàng hệ thống "Khách lẻ" (CUS-WALKIN), 20 khách hàng (CUS-), 20 nhà cung cấp (19 NCC- + 1 đối tác vừa là khách hàng vừa là NCC; 1 NCC ngừng hợp tác)
      - 20 phiếu nhập kho NK-: 16 đã xác nhận, 4 chờ xác nhận
      - 20 đơn bán SO-: 13 đã xác nhận (11 phiếu xuất đã hoàn thành, 2 phiếu xuất chờ hoàn thành),
        3 đã gửi (SO-000016 vượt tồn — dùng để kiểm tra chặn xác nhận), 2 nháp, 2 đã hủy
      - Phiếu xuất XK- sinh theo đơn đã xác nhận, tồn kho tính đúng từ phiếu nhập/xuất, nhật ký thao tác.
    Thông tin liên hệ (điện thoại, email, địa chỉ) là giả lập.
*/
USE [booksalescore];
SET XACT_ABORT ON;
SET NOCOUNT ON;

IF EXISTS (SELECT 1 FROM dbo.Books) OR EXISTS (SELECT 1 FROM dbo.Customers)
   OR EXISTS (SELECT 1 FROM dbo.ProductCategories)
   OR EXISTS (SELECT 1 FROM dbo.SalesOrders) OR EXISTS (SELECT 1 FROM dbo.StockReceipts)
   OR EXISTS (SELECT 1 FROM dbo.StockIssues) OR EXISTS (SELECT 1 FROM dbo.InventoryBalances)
BEGIN
    RAISERROR (N'Database đã có dữ liệu nghiệp vụ. Hãy xóa dữ liệu trước khi chạy script demo.', 16, 1);
    RETURN;
END;

DECLARE @Admin nvarchar(450) = (SELECT Id FROM dbo.AppUsers WHERE NormalizedUserName = N'ADMIN');
DECLARE @Manager nvarchar(450) = (SELECT Id FROM dbo.AppUsers WHERE NormalizedUserName = N'HOAN123');
DECLARE @Staff nvarchar(450) = (SELECT Id FROM dbo.AppUsers WHERE NormalizedUserName = N'QUYEN123');

IF @Admin IS NULL OR @Manager IS NULL OR @Staff IS NULL
BEGIN
    RAISERROR (N'Thiếu user admin / Hoan123 / quyen123.', 16, 1);
    RETURN;
END;

BEGIN TRANSACTION;

-------------------------------------------------------------------------------
-- 1. Ngành hàng (20)
-------------------------------------------------------------------------------
DECLARE @Cat TABLE (Code nvarchar(30), Name nvarchar(150), ParentCode nvarchar(30), Ord int);
INSERT INTO @Cat VALUES
 (N'VH',      N'Văn học',               NULL,  1),
 (N'VH-TT',   N'Tiểu thuyết',           N'VH', 2),
 (N'VH-TN',   N'Truyện ngắn',           N'VH', 3),
 (N'VH-TC',   N'Thơ ca',                N'VH', 4),
 (N'KT',      N'Kinh tế',               NULL,  5),
 (N'KT-QT',   N'Quản trị - Lãnh đạo',   N'KT', 6),
 (N'KT-MK',   N'Marketing - Bán hàng',  N'KT', 7),
 (N'KT-TC',   N'Tài chính - Đầu tư',    N'KT', 8),
 (N'KN',      N'Kỹ năng sống',          NULL,  9),
 (N'KN-PT',   N'Phát triển bản thân',   N'KN', 10),
 (N'KN-GT',   N'Giao tiếp - Ứng xử',    N'KN', 11),
 (N'TN',      N'Thiếu nhi',             NULL,  12),
 (N'TN-TT',   N'Truyện thiếu nhi',      N'TN', 13),
 (N'TN-KT',   N'Kiến thức thiếu nhi',   N'TN', 14),
 (N'LS',      N'Lịch sử - Địa lý',      NULL,  15),
 (N'LS-VN',   N'Lịch sử Việt Nam',      N'LS', 16),
 (N'KH',      N'Khoa học - Công nghệ',  NULL,  17),
 (N'KH-CNTT', N'Công nghệ thông tin',   N'KH', 18),
 (N'NN',      N'Ngoại ngữ',             NULL,  19),
 (N'NN-TA',   N'Tiếng Anh',             N'NN', 20);

INSERT INTO dbo.ProductCategories (CategoryCode, CategoryName, ParentCategoryId, CreatedAt)
SELECT Code, Name, NULL, DATEADD(MINUTE, Ord, '2026-10-20T01:00:00') FROM @Cat WHERE ParentCode IS NULL ORDER BY Ord;

INSERT INTO dbo.ProductCategories (CategoryCode, CategoryName, ParentCategoryId, CreatedAt)
SELECT c.Code, c.Name, p.ProductCategoryId, DATEADD(MINUTE, c.Ord, '2026-10-20T01:00:00')
FROM @Cat c JOIN dbo.ProductCategories p ON p.CategoryCode = c.ParentCode
WHERE c.ParentCode IS NOT NULL ORDER BY c.Ord;

-------------------------------------------------------------------------------
-- 2. Sách (20) — SKU BK-, ISBN-13 hợp lệ (đầu 978-604), giá bán lẻ
-------------------------------------------------------------------------------
DECLARE @Book TABLE (N int, Title nvarchar(300), CatCode nvarchar(30), Price decimal(18,0), Active bit);
INSERT INTO @Book VALUES
 (1,  N'Số đỏ',                                   N'VH-TT',   85000, 1),
 (2,  N'Tắt đèn',                                 N'VH-TT',   68000, 1),
 (3,  N'Nhà giả kim',                             N'VH-TT',   79000, 1),
 (4,  N'Tuyển tập truyện ngắn Nam Cao',           N'VH-TN',  120000, 1),
 (5,  N'Truyện Kiều',                             N'VH-TC',   98000, 1),
 (6,  N'Nhật ký trong tù',                        N'VH-TC',   55000, 1),
 (7,  N'Từ tốt đến vĩ đại',                       N'KT-QT',  135000, 1),
 (8,  N'Marketing căn bản',                       N'KT-MK',  189000, 1),
 (9,  N'Cha giàu cha nghèo',                      N'KT-TC',  115000, 1),
 (10, N'Nhà đầu tư thông minh',                   N'KT-TC',  199000, 1),
 (11, N'Thói quen nguyên tử',                     N'KN-PT',  149000, 1),
 (12, N'Tuổi trẻ đáng giá bao nhiêu',             N'KN-PT',   80000, 1),
 (13, N'Đắc nhân tâm',                            N'KN-GT',   86000, 1),
 (14, N'Dế Mèn phiêu lưu ký',                     N'TN-TT',   50000, 1),
 (15, N'Kính vạn hoa - Tập 1',                    N'TN-TT',   45000, 1),
 (16, N'Mười vạn câu hỏi vì sao',                 N'TN-KT',  145000, 1),
 (17, N'Việt Nam sử lược',                        N'LS-VN',  160000, 1),
 (18, N'Đại Việt sử ký toàn thư (trọn bộ 4 tập)', N'LS-VN',  450000, 0),
 (19, N'Clean Code - Mã sạch',                    N'KH-CNTT',320000, 1),
 (20, N'English Grammar in Use',                  N'NN-TA',  230000, 1);

INSERT INTO dbo.Books (SKU, ISBN, BookTitle, CategoryName, ProductCategoryId, SalePrice, IsActive, CreatedAt, UpdatedAt)
SELECT
    CONCAT(N'BK-', RIGHT(CONCAT(N'000000', b.N), 6)),
    CONCAT(isbn.Base, (10 - isbn.Sum12 % 10) % 10),
    b.Title, c.CategoryName, c.ProductCategoryId, b.Price, b.Active,
    DATEADD(MINUTE, b.N * 3, '2026-10-21T02:00:00'),
    CASE WHEN b.Active = 0 THEN '2026-12-01T03:00:00' END
FROM @Book b
JOIN dbo.ProductCategories c ON c.CategoryCode = b.CatCode
JOIN (
    -- 12 chữ số đầu của ISBN và tổng có trọng số 1/3 để tính số kiểm tra.
    SELECT x.N, x.Base,
           SUM(CAST(SUBSTRING(x.Base, d.i, 1) AS int) * CASE WHEN d.i % 2 = 0 THEN 3 ELSE 1 END) AS Sum12
    FROM (SELECT N, CONCAT(N'97860', RIGHT(CONCAT(N'0000000', 1203457 + N * 7919), 7)) AS Base FROM @Book) AS x
    CROSS JOIN (VALUES (1),(2),(3),(4),(5),(6),(7),(8),(9),(10),(11),(12)) AS d(i)
    GROUP BY x.N, x.Base
) AS isbn ON isbn.N = b.N
ORDER BY b.N;

INSERT INTO dbo.BookPriceHistories (BookId, OldPrice, NewPrice, Unit, ChangedAt, ChangedByUserId, Note)
SELECT b.BookId, NULL, b.SalePrice, N'Cuốn', b.CreatedAt, NULL, N'Giá khởi tạo'
FROM dbo.Books AS b
WHERE b.SKU LIKE N'BK-%'
  AND NOT EXISTS (
      SELECT 1 FROM dbo.BookPriceHistories AS h WHERE h.BookId = b.BookId);

-------------------------------------------------------------------------------
-- 3. Khách hàng (20) và nhà cung cấp (19 + 1 đối tác dùng chung)
--    Mã dùng chung bộ đếm CustomerCodeSequence như ứng dụng.
-------------------------------------------------------------------------------
DECLARE @Partner TABLE (N int, Name nvarchar(200), Phone nvarchar(30), Email nvarchar(255), Address nvarchar(500),
                        IsCustomer bit, IsSupplier bit, IsActive bit);
INSERT INTO @Partner VALUES
 (1,  N'Nhà sách Hòa Bình',                         N'028 3823 4561', N'lienhe@nhasachhoabinh.vn',     N'125 Nguyễn Thị Minh Khai, P. Bến Thành, Q.1, TP. Hồ Chí Minh', 1, 0, 1),
 (2,  N'Trường THCS Lê Quý Đôn',                    N'028 3930 1552', N'vanphong@thcslequydon.edu.vn',  N'2 Lê Quý Đôn, P. Võ Thị Sáu, Q.3, TP. Hồ Chí Minh',          1, 0, 1),
 (3,  N'Thư viện Quận Bình Thạnh',                  N'028 3841 7720', N'thuvien.binhthanh@gmail.com',   N'28 Phan Đăng Lưu, P.6, Q. Bình Thạnh, TP. Hồ Chí Minh',       1, 0, 1),
 (4,  N'Công ty TNHH Giáo dục Ánh Dương',           N'028 6268 3399', N'muahang@anhduongedu.vn',        N'45 Trần Não, P. An Khánh, TP. Thủ Đức, TP. Hồ Chí Minh',       1, 0, 1),
 (5,  N'Nhà sách Tri Thức Thủ Đức',                 N'028 3722 5146', N'trithucthuduc@gmail.com',       N'210 Võ Văn Ngân, P. Bình Thọ, TP. Thủ Đức, TP. Hồ Chí Minh',  1, 0, 1),
 (6,  N'Trung tâm Anh ngữ Sao Việt',                N'028 3512 8800', N'hocvu@saovietenglish.vn',       N'88 Nguyễn Văn Trỗi, P.8, Q. Phú Nhuận, TP. Hồ Chí Minh',      1, 0, 1),
 (7,  N'Trường Tiểu học Nguyễn Bỉnh Khiêm',         N'028 3829 6124', N'thnguyenbinhkhiem@gmail.com',   N'7 Đinh Tiên Hoàng, P. Đa Kao, Q.1, TP. Hồ Chí Minh',          1, 0, 1),
 (8,  N'Công ty CP Truyền thông Văn Lang',          N'024 3974 2288', N'hanhchinh@vanlangmedia.vn',     N'15 Láng Hạ, P. Thành Công, Q. Ba Đình, Hà Nội',               1, 0, 1),
 (9,  N'Nguyễn Thị Lan',                            N'0903 412 857',  N'lan.nguyenthi84@gmail.com',     N'56/3 Lê Văn Sỹ, P.11, Q. Phú Nhuận, TP. Hồ Chí Minh',         1, 0, 1),
 (10, N'Trần Minh Quân',                            N'0918 225 639',  N'quan.tranminh@gmail.com',       N'102 Nguyễn Trãi, P.2, Q.5, TP. Hồ Chí Minh',                  1, 0, 1),
 (11, N'Lê Hoàng Phúc',                             N'0937 680 214',  N'phuc.lehoang@outlook.com',      N'14 Hoàng Diệu, P.12, Q.4, TP. Hồ Chí Minh',                   1, 0, 1),
 (12, N'Phạm Thu Hà',                               N'0986 154 372',  N'thuha.pham92@gmail.com',        N'33 Nguyễn Chí Thanh, P. Láng Hạ, Q. Đống Đa, Hà Nội',         1, 0, 1),
 (13, N'Võ Thanh Tùng',                             N'0909 733 418',  N'tung.vothanh@gmail.com',        N'71 Cách Mạng Tháng 8, P.7, Q. Tân Bình, TP. Hồ Chí Minh',     1, 0, 1),
 (14, N'Đặng Ngọc Anh',                             N'0975 302 661',  N'ngocanh.dang@yahoo.com',        N'9 Trần Phú, P. Hải Châu 1, Q. Hải Châu, Đà Nẵng',             1, 0, 1),
 (15, N'Bùi Quốc Huy',                              N'0868 519 027',  N'huy.buiquoc@gmail.com',         N'220 Lý Thường Kiệt, P.14, Q.10, TP. Hồ Chí Minh',             1, 0, 1),
 (16, N'Hoàng Mai Phương',                          N'0912 846 093',  N'maiphuong.hoang@gmail.com',     N'5 Phan Chu Trinh, P. Phan Chu Trinh, Q. Hoàn Kiếm, Hà Nội',   1, 0, 1),
 (17, N'Nhà sách Bạch Đằng Đà Nẵng',                N'0236 3821 457', N'bachdangbooks.dn@gmail.com',    N'160 Bạch Đằng, P. Hải Châu 1, Q. Hải Châu, Đà Nẵng',          1, 0, 1),
 (18, N'Thư viện Trường THPT Trần Phú',             N'028 3864 0915', N'thuvien.thpttranphu@gmail.com', N'18 Lê Thúc Hoạch, P. Phú Thọ Hòa, Q. Tân Phú, TP. Hồ Chí Minh',1, 0, 1),
 (19, N'Quán cà phê sách Mộc Lan',                  N'0907 118 246',  N'moclan.cafesach@gmail.com',     N'41 Hồ Tùng Mậu, P. Bến Nghé, Q.1, TP. Hồ Chí Minh',           1, 0, 1),
 (20, N'Công ty TNHH Phát hành sách Phương Đông',   N'028 3933 6178', N'kinhdoanh@phuongdongbooks.vn',  N'62 Nguyễn Đình Chiểu, P. Đa Kao, Q.1, TP. Hồ Chí Minh',       1, 1, 1),
 (21, N'Nhà xuất bản Kim Đồng',                     N'024 3943 4730', N'phathanh@kimdongpub.vn',        N'55 Quang Trung, P. Nguyễn Du, Q. Hai Bà Trưng, Hà Nội',       0, 1, 1),
 (22, N'Nhà xuất bản Trẻ',                          N'028 3931 6289', N'phathanh@nxbtre.vn',            N'161B Lý Chính Thắng, P. Võ Thị Sáu, Q.3, TP. Hồ Chí Minh',    0, 1, 1),
 (23, N'Nhà xuất bản Văn học',                      N'024 3822 2135', N'kinhdoanh@nxbvanhoc.vn',        N'18 Nguyễn Trường Tộ, P. Trúc Bạch, Q. Ba Đình, Hà Nội',       0, 1, 1),
 (24, N'Nhà xuất bản Lao động',                     N'024 3851 5380', N'phathanh@nxblaodong.vn',        N'175 Giảng Võ, P. Cát Linh, Q. Đống Đa, Hà Nội',               0, 1, 1),
 (25, N'Nhà xuất bản Tổng hợp TP. Hồ Chí Minh',     N'028 3822 5340', N'phathanh@nxbhcm.vn',            N'62 Nguyễn Thị Minh Khai, P. Đa Kao, Q.1, TP. Hồ Chí Minh',    0, 1, 1),
 (26, N'Nhà xuất bản Hội Nhà văn',                  N'024 3822 2539', N'kinhdoanh@nxbhoinhavan.vn',     N'65 Nguyễn Du, P. Nguyễn Du, Q. Hai Bà Trưng, Hà Nội',         0, 1, 1),
 (27, N'Nhà xuất bản Giáo dục Việt Nam',            N'024 3822 0801', N'phathanh@nxbgd.vn',             N'81 Trần Hưng Đạo, P. Trần Hưng Đạo, Q. Hoàn Kiếm, Hà Nội',    0, 1, 1),
 (28, N'Nhà xuất bản Thế giới',                     N'024 3825 3841', N'phathanh@nxbthegioi.vn',        N'46 Trần Hưng Đạo, P. Hàng Bài, Q. Hoàn Kiếm, Hà Nội',         0, 1, 1),
 (29, N'Nhà xuất bản Đại học Quốc gia Hà Nội',      N'024 3971 4896', N'kinhdoanh@nxbdhqghn.vn',        N'16 Hàng Chuối, P. Phạm Đình Hổ, Q. Hai Bà Trưng, Hà Nội',     0, 1, 1),
 (30, N'Nhà xuất bản Thông tin và Truyền thông',    N'024 3577 2139', N'phathanh@nxbttt.vn',            N'115 Trần Duy Hưng, P. Trung Hòa, Q. Cầu Giấy, Hà Nội',        0, 1, 1),
 (31, N'Nhà xuất bản Dân trí',                      N'024 6686 0751', N'kinhdoanh@nxbdantri.vn',        N'9 Ngõ 26 Hoàng Cầu, P. Ô Chợ Dừa, Q. Đống Đa, Hà Nội',        0, 1, 1),
 (32, N'Nhà xuất bản Phụ nữ Việt Nam',              N'024 3971 0717', N'phathanh@nxbphunu.vn',          N'39 Hàng Chuối, P. Phạm Đình Hổ, Q. Hai Bà Trưng, Hà Nội',     0, 1, 1),
 (33, N'Công ty CP Phát hành sách Hưng Thịnh',      N'028 3990 4527', N'donhang@hungthinhbooks.vn',     N'330 Âu Cơ, P.10, Q. Tân Bình, TP. Hồ Chí Minh',               0, 1, 1),
 (34, N'Công ty TNHH Văn hóa Minh Tâm',             N'028 3846 1138', N'kinhdoanh@minhtambooks.vn',     N'286 Lê Văn Sỹ, P.14, Q.3, TP. Hồ Chí Minh',                   0, 1, 1),
 (35, N'Công ty CP Sách và Thiết bị trường học Đông Á', N'024 3768 5210', N'banhang@dongaedu.vn',       N'120 Xuân Thủy, P. Dịch Vọng Hậu, Q. Cầu Giấy, Hà Nội',        0, 1, 1),
 (36, N'Công ty TNHH Sách Ngoại văn Toàn Cầu',      N'028 3910 6642', N'import@toancaubooks.vn',        N'27 Trần Quốc Thảo, P. Võ Thị Sáu, Q.3, TP. Hồ Chí Minh',      0, 1, 1),
 (37, N'Công ty CP Văn hóa Tân Việt',               N'024 3633 9416', N'kinhdoanh@tanvietbooks.vn',     N'72 Nguyễn Trãi, P. Thượng Đình, Q. Thanh Xuân, Hà Nội',       0, 1, 1),
 (38, N'Công ty TNHH Thương mại Sách Bình Minh',    N'028 3755 2903', N'sales@binhminhbooks.vn',        N'15 Phạm Văn Đồng, P. Hiệp Bình Chánh, TP. Thủ Đức, TP. Hồ Chí Minh', 0, 1, 1),
 (39, N'Công ty TNHH Phân phối Sách Miền Trung',    N'0236 3655 178', N'phanphoi@sachmientrung.vn',     N'48 Nguyễn Văn Linh, P. Nam Dương, Q. Hải Châu, Đà Nẵng',      0, 1, 0);

-- Khách hàng hệ thống "Khách lẻ" (ứng dụng cần bản ghi này; không tính vào 20 khách hàng demo).
INSERT INTO dbo.Customers (CustomerCode, CustomerName, IsActive, IsCustomer, IsSupplier, CreatedAt)
VALUES (N'CUS-WALKIN', N'Khách lẻ', 1, 1, 0, '2026-10-22T01:00:00');

INSERT INTO dbo.Customers (CustomerCode, CustomerName, Phone, Email, Address, IsActive, IsCustomer, IsSupplier, CreatedAt, UpdatedAt)
SELECT
    CONCAT(CASE WHEN IsCustomer = 1 THEN N'CUS-' ELSE N'NCC-' END, RIGHT(CONCAT(N'000000', N), 6)),
    Name, Phone, Email, Address, IsActive, IsCustomer, IsSupplier,
    DATEADD(MINUTE, N * 7, '2026-10-22T02:00:00'),
    CASE WHEN IsActive = 0 THEN '2026-12-05T04:00:00' END
FROM @Partner ORDER BY N;

-------------------------------------------------------------------------------
-- 4. Phiếu nhập kho (20). Giờ lưu UTC (= giờ Việt Nam - 7).
-------------------------------------------------------------------------------
DECLARE @Receipt TABLE (N int, ReceiptDate date, SupplierN int, CreatedBy nvarchar(450), Confirmed bit, Note nvarchar(1000));
INSERT INTO @Receipt VALUES
 (1,  '2026-11-02', 23, @Staff,   1, N'Nhập theo hóa đơn GTGT số 0004512 - đợt văn học kinh điển'),
 (2,  '2026-11-03', 21, @Staff,   1, N'Hàng thiếu nhi chuẩn bị mùa sách cuối năm'),
 (3,  '2026-11-05', 25, @Staff,   1, N'Hóa đơn số 0012876, thanh toán chuyển khoản 30 ngày'),
 (4,  '2026-11-06', 26, @Staff,   1, N'Nhập bổ sung sách bán chạy'),
 (5,  '2026-11-08', 24, @Manager, 1, N'Đơn đặt hàng PO-2611-05, hàng kinh tế'),
 (6,  '2026-11-10', 27, @Staff,   1, N'Sách phục vụ khách hàng trường học'),
 (7,  '2026-11-12', 28, @Staff,   1, N'Hóa đơn số 0003391'),
 (8,  '2026-11-13', 36, @Staff,   1, N'Sách ngoại văn nhập khẩu, kiểm đủ tem nhãn phụ'),
 (9,  '2026-11-15', 29, @Manager, 1, N'Sách lịch sử - đặt riêng cho thư viện'),
 (10, '2026-11-17', 33, @Staff,   1, N'Nhập theo phiếu giao hàng số GH-1711'),
 (11, '2026-11-19', 20, @Staff,   1, N'Mua lại từ đối tác Phương Đông, hóa đơn số 0000874'),
 (12, '2026-11-21', 22, @Staff,   1, N'Tái bản mới, bìa 2026'),
 (13, '2026-11-24', 34, @Staff,   1, N'Nhập bổ sung văn học Việt Nam'),
 (14, '2026-11-26', 35, @Staff,   1, N'Hàng cho đợt khuyến mãi tháng 12'),
 (15, '2026-11-28', 37, @Manager, 1, N'Đơn đặt hàng PO-2611-15'),
 (16, '2026-12-02', 38, @Staff,   1, N'Nhập bổ sung thơ ca và truyện thiếu nhi'),
 (17, '2026-12-09', 31, @Staff,   0, N'Chờ quản lý đối chiếu hóa đơn trước khi nhập'),
 (18, '2026-12-10', 32, @Staff,   0, N'Hàng đã về kho, chờ xác nhận'),
 (19, '2026-12-11', 30, @Staff,   0, N'Sách ngoại văn đợt 2'),
 (20, '2026-12-12', 21, @Staff,   0, N'Chuẩn bị hàng Tết thiếu nhi');

DECLARE @ReceiptLine TABLE (ReceiptN int, BookN int, Qty int);
INSERT INTO @ReceiptLine VALUES
 (1,1,100),(1,2,80),(1,4,60),
 (2,14,150),(2,15,200),
 (3,13,200),(3,9,120),
 (4,3,150),(4,12,120),
 (5,7,60),(5,10,50),
 (6,16,80),(6,5,100),
 (7,11,150),(7,8,60),
 (8,20,60),(8,19,40),
 (9,17,50),(9,18,20),
 (10,6,100),(10,5,50),
 (11,13,100),(11,11,80),(11,9,60),
 (12,12,80),(12,3,60),
 (13,1,50),(13,2,50),
 (14,16,60),(14,14,100),
 (15,7,40),(15,8,30),(15,10,30),
 (16,15,150),(16,6,60),
 (17,4,40),(17,1,30),
 (18,13,80),
 (19,19,30),(19,20,40),
 (20,14,120),(20,15,100),(20,16,40);

INSERT INTO dbo.StockReceipts (ReceiptNumber, ReceiptDate, SupplierId, SupplierName, Note, CreatedByUserId, CreatedAt,
                               Status, ConfirmedByUserId, ConfirmedAt)
SELECT
    CONCAT(N'NK-', RIGHT(CONCAT(N'000000', r.N), 6)), r.ReceiptDate, s.CustomerId, s.CustomerName, r.Note,
    r.CreatedBy, DATEADD(HOUR, 1 + r.N % 3, CAST(r.ReceiptDate AS datetime2)),
    CASE WHEN r.Confirmed = 1 THEN N'Confirmed' ELSE N'Pending' END,
    CASE WHEN r.Confirmed = 1 THEN @Manager END,
    CASE WHEN r.Confirmed = 1 THEN DATEADD(HOUR, 7, CAST(r.ReceiptDate AS datetime2)) END
FROM @Receipt r
JOIN dbo.Customers s ON s.CustomerCode = CONCAT(CASE WHEN r.SupplierN = 20 THEN N'CUS-' ELSE N'NCC-' END, RIGHT(CONCAT(N'000000', r.SupplierN), 6))
ORDER BY r.N;

INSERT INTO dbo.StockReceiptLines (StockReceiptId, BookId, SKUSnapshot, BookTitleSnapshot, Quantity, Unit)
SELECT sr.StockReceiptId, b.BookId, b.SKU, b.BookTitle, l.Qty, N'Cuốn'
FROM @ReceiptLine l
JOIN dbo.StockReceipts sr ON sr.ReceiptNumber = CONCAT(N'NK-', RIGHT(CONCAT(N'000000', l.ReceiptN), 6))
JOIN dbo.Books b ON b.SKU = CONCAT(N'BK-', RIGHT(CONCAT(N'000000', l.BookN), 6))
ORDER BY l.ReceiptN, l.BookN;

-------------------------------------------------------------------------------
-- 5. Đơn bán hàng (20)
--    Status: D = nháp, S = đã gửi, C = đã xác nhận (phiếu xuất hoàn thành),
--            P = đã xác nhận (phiếu xuất chờ hoàn thành), XD = hủy từ nháp, XS = hủy sau khi gửi
-------------------------------------------------------------------------------
DECLARE @Order TABLE (N int, CreatedLocal datetime2, CustomerN int, CreatedBy nvarchar(450), ConfirmedBy nvarchar(450),
                      Flow nvarchar(2), Note nvarchar(1000), CancelReason nvarchar(500));
INSERT INTO @Order VALUES
 (1,  '2026-11-20T08:45:00', 2,  @Staff,   @Manager, N'C',  N'Sách thư viện học kỳ I, giao tại trường', NULL),
 (2,  '2026-11-21T09:10:00', 1,  @Staff,   @Manager, N'C',  N'Đại lý lấy hàng theo hợp đồng năm', NULL),
 (3,  '2026-11-22T14:20:00', 9,  @Staff,   @Staff,   N'C',  N'Khách lẻ mua tại quầy, gói quà', NULL),
 (4,  '2026-11-24T10:05:00', 6,  @Manager, @Manager, N'C',  N'Giáo trình lớp tiếng Anh khóa tháng 12', NULL),
 (5,  '2026-11-25T15:30:00', 3,  @Staff,   @Manager, N'C',  N'Bổ sung tủ sách lịch sử - văn học', NULL),
 (6,  '2026-11-27T09:40:00', 5,  @Staff,   @Manager, N'C',  N'Nhà sách đặt lấy hàng tại kho', NULL),
 (7,  '2026-11-29T16:15:00', 10, @Staff,   @Staff,   N'C',  N'Giao hàng tận nơi trong ngày', NULL),
 (8,  '2026-12-01T08:30:00', 7,  @Staff,   @Manager, N'C',  N'Phần thưởng học sinh giỏi', NULL),
 (9,  '2026-12-02T11:00:00', 4,  @Staff,   @Manager, N'C',  N'Sách kỹ năng cho khóa đào tạo', NULL),
 (10, '2026-12-04T13:45:00', 17, @Manager, @Manager, N'C',  N'Gửi xe khách ra Đà Nẵng', NULL),
 (11, '2026-12-05T10:20:00', 11, @Staff,   @Staff,   N'C',  N'Khách thanh toán chuyển khoản', NULL),
 (12, '2026-12-08T09:15:00', 8,  @Staff,   @Manager, N'P',  N'Quà tặng đối tác cuối năm, giao tại Hà Nội', NULL),
 (13, '2026-12-09T14:00:00', 18, @Manager, @Manager, N'P',  N'Đơn thư viện - xuất kho khi có lịch giao', NULL),
 (14, '2026-12-10T10:30:00', 19, @Staff,   NULL,     N'S',  N'Báo giá trưng bày quán cà phê sách', NULL),
 (15, '2026-12-11T09:05:00', 12, @Staff,   NULL,     N'S',  N'Khách hỏi giá mua cho con', NULL),
 (16, '2026-12-11T15:40:00', 1,  @Staff,   NULL,     N'S',  N'Đặt số lượng lớn Clean Code - cần kiểm tra tồn trước khi chốt', NULL),
 (17, '2026-12-12T10:10:00', 13, @Staff,   NULL,     N'D',  N'Đang chờ khách chốt số lượng', NULL),
 (18, '2026-12-12T16:25:00', 14, @Staff,   NULL,     N'D',  NULL, NULL),
 (19, '2026-12-03T09:50:00', 15, @Staff,   NULL,     N'XD', N'Khách hỏi mua qua điện thoại', N'Khách đổi ý, không mua nữa'),
 (20, '2026-12-06T11:35:00', 16, @Staff,   NULL,     N'XS', N'Giao hàng tận nhà', N'Khách hủy do không nhận hàng kịp trước chuyến công tác');

DECLARE @OrderLine TABLE (OrderN int, BookN int, Qty int);
INSERT INTO @OrderLine VALUES
 (1,16,30),(1,14,40),
 (2,1,20),(2,2,20),(2,13,30),
 (3,11,1),(3,12,1),
 (4,20,25),
 (5,17,10),(5,18,5),(5,5,10),
 (6,3,30),(6,9,20),(6,13,40),
 (7,19,1),(7,7,1),
 (8,15,50),(8,14,30),
 (9,11,40),(9,12,30),
 (10,4,15),(10,6,20),(10,8,10),
 (11,10,2),
 (12,7,20),(12,10,15),
 (13,16,25),(13,17,10),
 (14,3,15),(14,13,15),
 (15,14,2),(15,15,3),
 (16,19,120),
 (17,1,1),(17,5,1),
 (18,20,2),
 (19,9,1),
 (20,8,2),(20,11,1);

-- Mốc thời gian (UTC) của từng đơn.
DECLARE @OrderTime TABLE (N int, CreatedAt datetime2, SentAt datetime2, ConfirmedAt datetime2, CancelledAt datetime2);
INSERT INTO @OrderTime
SELECT o.N,
       DATEADD(HOUR, -7, o.CreatedLocal),
       CASE WHEN o.Flow IN (N'S', N'C', N'P', N'XS') THEN DATEADD(HOUR, -5, o.CreatedLocal) END,
       CASE WHEN o.Flow IN (N'C', N'P') THEN DATEADD(HOUR, 17, o.CreatedLocal) END,
       CASE WHEN o.Flow IN (N'XD', N'XS') THEN DATEADD(HOUR, 19, o.CreatedLocal) END
FROM @Order o;

INSERT INTO dbo.SalesOrders (OrderNumber, OrderDate, CustomerId, CustomerNameSnapshot, CreatedByUserId, CreatedAt, UpdatedAt,
                             Status, Note, TotalAmount, SentByUserId, SentAt, ConfirmedByUserId, ConfirmedAt,
                             CancelledByUserId, CancelledAt, CancellationReason)
SELECT
    CONCAT(N'SO-', RIGHT(CONCAT(N'000000', o.N), 6)), t.CreatedAt, c.CustomerId, c.CustomerName, o.CreatedBy, t.CreatedAt,
    COALESCE(t.ConfirmedAt, t.CancelledAt, t.SentAt),
    CASE o.Flow WHEN N'D' THEN N'Draft' WHEN N'S' THEN N'Sent' WHEN N'XD' THEN N'Cancelled' WHEN N'XS' THEN N'Cancelled' ELSE N'Confirmed' END,
    o.Note,
    (SELECT SUM(l.Qty * b.SalePrice) FROM @OrderLine l JOIN dbo.Books b ON b.SKU = CONCAT(N'BK-', RIGHT(CONCAT(N'000000', l.BookN), 6)) WHERE l.OrderN = o.N),
    CASE WHEN t.SentAt IS NOT NULL THEN o.CreatedBy END, t.SentAt,
    o.ConfirmedBy, t.ConfirmedAt,
    CASE o.Flow WHEN N'XD' THEN @Staff WHEN N'XS' THEN @Manager END, t.CancelledAt, o.CancelReason
FROM @Order o
JOIN @OrderTime t ON t.N = o.N
JOIN dbo.Customers c ON c.CustomerCode = CONCAT(N'CUS-', RIGHT(CONCAT(N'000000', o.CustomerN), 6))
ORDER BY o.N;

INSERT INTO dbo.SalesOrderLines (SalesOrderId, BookId, SKUSnapshot, BookTitleSnapshot, Quantity, UnitPrice, LineTotal)
SELECT so.SalesOrderId, b.BookId, b.SKU, b.BookTitle, l.Qty, b.SalePrice, l.Qty * b.SalePrice
FROM @OrderLine l
JOIN dbo.SalesOrders so ON so.OrderNumber = CONCAT(N'SO-', RIGHT(CONCAT(N'000000', l.OrderN), 6))
JOIN dbo.Books b ON b.SKU = CONCAT(N'BK-', RIGHT(CONCAT(N'000000', l.BookN), 6))
ORDER BY l.OrderN, l.BookN;

-------------------------------------------------------------------------------
-- 6. Phiếu xuất kho bán hàng: sinh cho mỗi đơn đã xác nhận (theo thứ tự xác nhận).
--    Flow C: tự động hoàn thành ngay khi xác nhận; Flow P: chờ quản lý hoàn thành.
-------------------------------------------------------------------------------
INSERT INTO dbo.StockIssues (IssueNumber, IssueDate, SalesOrderId, OrderNumberSnapshot, CustomerNameSnapshot, Note, Status,
                             CreatedByUserId, CreatedAt, CompletedByUserId, CompletedAt)
SELECT
    CONCAT(N'XK-', RIGHT(CONCAT(N'000000', ROW_NUMBER() OVER (ORDER BY t.ConfirmedAt)), 6)),
    CAST(DATEADD(HOUR, 7, t.ConfirmedAt) AS date),
    so.SalesOrderId, so.OrderNumber, so.CustomerNameSnapshot,
    CONCAT(N'Xuất kho theo đơn bán ', so.OrderNumber),
    CASE WHEN o.Flow = N'C' THEN N'Completed' ELSE N'Pending' END,
    o.ConfirmedBy, t.ConfirmedAt,
    CASE WHEN o.Flow = N'C' THEN o.ConfirmedBy END,
    CASE WHEN o.Flow = N'C' THEN t.ConfirmedAt END
FROM @Order o
JOIN @OrderTime t ON t.N = o.N
JOIN dbo.SalesOrders so ON so.OrderNumber = CONCAT(N'SO-', RIGHT(CONCAT(N'000000', o.N), 6))
WHERE o.Flow IN (N'C', N'P');

INSERT INTO dbo.StockIssueLines (StockIssueId, BookId, SKUSnapshot, BookTitleSnapshot, Quantity, Unit)
SELECT si.StockIssueId, l.BookId, l.SKUSnapshot, l.BookTitleSnapshot, l.Quantity, N'Cuốn'
FROM dbo.StockIssues si
JOIN dbo.SalesOrderLines l ON l.SalesOrderId = si.SalesOrderId
ORDER BY si.StockIssueId, l.SalesOrderLineId;

-------------------------------------------------------------------------------
-- 7. Tồn kho = nhập đã xác nhận - xuất đã hoàn thành
-------------------------------------------------------------------------------
INSERT INTO dbo.InventoryBalances (BookId, Unit, QuantityOnHand, UpdatedAt)
SELECT m.BookId, N'Cuốn', SUM(m.Qty), MAX(m.At)
FROM (
    SELECT l.BookId, l.Quantity AS Qty, r.ConfirmedAt AS At
    FROM dbo.StockReceiptLines l JOIN dbo.StockReceipts r ON r.StockReceiptId = l.StockReceiptId
    WHERE r.Status = N'Confirmed'
    UNION ALL
    SELECT l.BookId, -l.Quantity, i.CompletedAt
    FROM dbo.StockIssueLines l JOIN dbo.StockIssues i ON i.StockIssueId = l.StockIssueId
    WHERE i.Status = N'Completed'
) AS m
GROUP BY m.BookId;

-------------------------------------------------------------------------------
-- 8. Nhật ký thao tác (giống nội dung ứng dụng ghi)
-------------------------------------------------------------------------------
INSERT INTO dbo.AuditLogs (UserId, Action, EntityName, EntityId, OldValue, NewValue, Reason, CreatedAt)
SELECT UserId, Action, EntityName, EntityId, OldValue, NewValue, Reason, CreatedAt
FROM (
    SELECT CreatedByUserId AS UserId, N'Created' AS Action, N'StockReceipt' AS EntityName, ReceiptNumber AS EntityId,
           CAST(NULL AS nvarchar(100)) AS OldValue, N'Pending' AS NewValue, CAST(NULL AS nvarchar(500)) AS Reason, CreatedAt
    FROM dbo.StockReceipts
    UNION ALL
    SELECT ConfirmedByUserId, N'Confirmed', N'StockReceipt', ReceiptNumber, N'Pending', N'Confirmed', NULL, ConfirmedAt
    FROM dbo.StockReceipts WHERE Status = N'Confirmed'
    UNION ALL
    SELECT CreatedByUserId, N'Created', N'SalesOrder', OrderNumber, NULL, N'Draft', NULL, CreatedAt
    FROM dbo.SalesOrders
    UNION ALL
    SELECT SentByUserId, N'Sent', N'SalesOrder', OrderNumber, N'Draft', N'Sent', NULL, SentAt
    FROM dbo.SalesOrders WHERE SentAt IS NOT NULL
    UNION ALL
    SELECT ConfirmedByUserId, N'Confirmed', N'SalesOrder', OrderNumber, N'Sent', N'Confirmed', NULL, ConfirmedAt
    FROM dbo.SalesOrders WHERE Status = N'Confirmed'
    UNION ALL
    SELECT CancelledByUserId, N'Cancelled', N'SalesOrder', OrderNumber,
           CASE WHEN SentAt IS NULL THEN N'Draft' ELSE N'Sent' END, N'Cancelled', CancellationReason, CancelledAt
    FROM dbo.SalesOrders WHERE Status = N'Cancelled'
    UNION ALL
    SELECT CreatedByUserId, N'Created', N'StockIssue', IssueNumber, NULL, N'Pending',
           CONCAT(N'Tự động sinh khi xác nhận đơn ', OrderNumberSnapshot), CreatedAt
    FROM dbo.StockIssues
    UNION ALL
    SELECT CompletedByUserId, N'Completed', N'StockIssue', IssueNumber, N'Pending', N'Completed', NULL, CompletedAt
    FROM dbo.StockIssues WHERE Status = N'Completed'
) AS a
ORDER BY CreatedAt;

COMMIT TRANSACTION;

-- Bộ đếm số chứng từ tiếp tục sau dữ liệu demo.
ALTER SEQUENCE dbo.BookCodeSequence RESTART WITH 21;
ALTER SEQUENCE dbo.CustomerCodeSequence RESTART WITH 40;
ALTER SEQUENCE dbo.StockReceiptNumberSequence RESTART WITH 21;
ALTER SEQUENCE dbo.SalesOrderNumberSequence RESTART WITH 21;
ALTER SEQUENCE dbo.StockIssueNumberSequence RESTART WITH 14;

SELECT N'ProductCategories' AS T, COUNT(*) AS N FROM dbo.ProductCategories
UNION ALL SELECT N'Books', COUNT(*) FROM dbo.Books
UNION ALL SELECT N'Customers (IsCustomer)', COUNT(*) FROM dbo.Customers WHERE IsCustomer = 1
UNION ALL SELECT N'Suppliers (IsSupplier)', COUNT(*) FROM dbo.Customers WHERE IsSupplier = 1
UNION ALL SELECT N'StockReceipts', COUNT(*) FROM dbo.StockReceipts
UNION ALL SELECT N'SalesOrders', COUNT(*) FROM dbo.SalesOrders
UNION ALL SELECT N'StockIssues', COUNT(*) FROM dbo.StockIssues
UNION ALL SELECT N'InventoryBalances', COUNT(*) FROM dbo.InventoryBalances
UNION ALL SELECT N'AuditLogs', COUNT(*) FROM dbo.AuditLogs;
