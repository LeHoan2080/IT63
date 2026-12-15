# Phần mềm quản lý bán sách

Ứng dụng MVC quản lý danh mục sách, khách hàng, báo giá/đơn bán và báo cáo doanh số.

## Yêu cầu

- .NET 10 SDK
- SQL Server 2022 hoặc mới hơn, đang chạy

## Khởi tạo database

Mở [database/seed-test-data.sql](./database/seed-test-data.sql) trong SQL Server Management Studio và chạy toàn bộ file (hoặc dùng `sqlcmd`). **Script có tính phá hủy:** trong database `booksalescore`, script xóa toàn bộ bảng và sequence hiện có (gồm schema cũ, dữ liệu nghiệp vụ và migration history), sau đó tạo schema hiện tại và nạp lại dữ liệu demo `TST-`. Chỉ chạy trên database local/test; hãy sao lưu trước nếu cần giữ dữ liệu khác.

Nếu database đã có dữ liệu cần giữ, **không chạy `seed-test-data.sql`**. Hãy sao lưu database trước, rồi chạy lần lượt các script nâng cấp an toàn bên dưới trong SSMS (chọn database `booksalescore`, mở từng file và nhấn **Execute**):

1. [database/add-product-categories.sql](./database/add-product-categories.sql)
2. [database/add-stock-receipts.sql](./database/add-stock-receipts.sql)
3. [database/add-stock-reopen.sql](./database/add-stock-reopen.sql)
4. [database/add-suppliers.sql](./database/add-suppliers.sql)
5. [database/add-sales-returns.sql](./database/add-sales-returns.sql)
6. [database/add-book-price-history.sql](./database/add-book-price-history.sql)
7. [database/add-sales-tax.sql](./database/add-sales-tax.sql)
8. [database/add-sales-manager-role.sql](./database/add-sales-manager-role.sql)

Các script nâng cấp trên có thể chạy lại và giữ dữ liệu nghiệp vụ; chạy theo thứ tự để các bảng phụ thuộc đã tồn tại trước khi thêm quan hệ. Không chạy script seed demo như một bước nâng cấp. Sau khi hoàn tất, kiểm tra cửa sổ **Messages** trong SSMS để chắc chắn từng script chạy không có lỗi.

Tài khoản Administrator được tạo từ SQL:

| Vai trò | Tên đăng nhập | Mật khẩu tạm |
|---|---|---|
| Administrator | `admin` | `Password!23` |

Tài khoản yêu cầu đổi mật khẩu ở lần đăng nhập đầu. Chỉ dùng cho môi trường phát triển/kiểm thử; không chạy script hoặc dùng tài khoản này trên production.

Ứng dụng mặc định kết nối SQL Server tại `localhost,1434`, database `booksalescore`. Với SQL Login, lưu connection string đầy đủ bằng User Secrets (không nhập mật khẩu vào file cấu hình):

```sh
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Server=localhost,1434;Database=booksalescore;User ID=sa;Password=<SQL_PASSWORD>;TrustServerCertificate=True;MultipleActiveResultSets=true"
```

Thay `<SQL_PASSWORD>` bằng mật khẩu SQL Login trên máy của bạn. Có thể dùng biến môi trường `ConnectionStrings__DefaultConnection` thay User Secrets. Không commit mật khẩu hay connection string có thông tin xác thực vào source control.

## Chạy

Sau khi SQL Server được cấu hình và chạy:

```sh
dotnet restore
dotnet build
dotnet run
```

Ứng dụng không tự tạo hoặc thay đổi schema khi khởi động; hãy chạy script SQL ở trên trước.

Tài khoản được lưu trong hai bảng `AppUsers` và `AppRoles` theo các model `AppUser`/`AppRole`, không dùng ASP.NET Identity stores hoặc `UserManager`/`SignInManager`. Mật khẩu được băm bằng `PasswordHasher`; ứng dụng giữ đăng nhập bằng cookie HttpOnly và kiểm tra trạng thái/vai trò tài khoản trong cơ sở dữ liệu.

## Phạm vi MVP

Luồng nghiệp vụ gồm sách → khách hàng → báo giá → xác nhận thành đơn bán hàng → báo cáo. Thanh toán, thuế, giao hàng và API/JWT chưa thuộc MVP.

## Ngành hàng

**Ngành hàng** (`/ProductCategories`) quản lý cây phân loại sản phẩm: mã ngành hàng (duy nhất, chữ in hoa), tên ngành hàng và ngành hàng cấp cha (không được chọn chính nó hoặc ngành hàng con làm cha). Mọi vai trò được xem; chỉ Administrator được thêm/sửa/xóa. Trang chi tiết có smart button **Sản phẩm** dẫn tới danh sách sách thuộc ngành hàng đó, gồm cả ngành hàng con (`/Books?categoryId=…`).

Với database đã có dữ liệu, [database/add-product-categories.sql](./database/add-product-categories.sql) chuyển mỗi giá trị "Thể loại" cũ của sách thành một ngành hàng gốc (`NH-001`, …) và gắn sách vào ngành hàng tương ứng.

## Khách hàng và Nhà cung cấp

Khách hàng và nhà cung cấp dùng chung bảng `Customers` (đối tác) với hai cờ `IsCustomer` / `IsSupplier`; phải tích ít nhất một. Đối tác tích cả hai xuất hiện ở cả màn hình **Khách hàng** (`/Customers`) và **Nhà cung cấp** (`/Suppliers`). Đối tác tạo từ màn hình Nhà cung cấp có mã `NCC-…` (dùng chung sequence với `CUS-…`). Đơn bán chỉ chọn được đối tác là khách hàng; phiếu nhập kho chỉ chọn được đối tác là nhà cung cấp.

Với database đã có dữ liệu, chạy [database/add-suppliers.sql](./database/add-suppliers.sql) sau `add-stock-receipts.sql`. Đối tác hiện có được giữ là khách hàng.

## Kho

- **Nhập kho** (`/StockReceipts`): Administrator, SalesManager và SalesStaff đều tạo được phiếu nhập. Phiếu mới ở trạng thái *Chờ xác nhận*.
- **Xác nhận phiếu nhập**: chỉ SalesManager (và Administrator) được xác nhận. Khi xác nhận, số lượng trên phiếu được cộng vào tồn kho; mỗi phiếu chỉ được cộng một lần và không hoàn tác được.
- **Xuất kho bán hàng** (`/StockIssues`): khi đơn bán được xác nhận, hệ thống tự sinh phiếu xuất kho (`XK-000001`) với các dòng sách của đơn, đơn vị tính `Cuốn`.
  - Cấu hình **Tự động hoàn thành phiếu xuất kho bán hàng** (Quản trị hệ thống → Cấu hình hệ thống, mặc định bật): bật thì phiếu được hoàn thành và trừ tồn ngay; tắt thì phiếu chờ SalesManager (hoặc Administrator) bấm *Hoàn thành xuất kho*.
  - **Chặn xác nhận đơn khi không đủ tồn**: tồn khả dụng = tồn hiện tại − số lượng đang giữ cho các phiếu xuất chờ hoàn thành (theo đơn vị `Cuốn`). Thiếu bất kỳ sách nào thì đơn không được xác nhận và không sinh phiếu xuất.
  - Hủy đơn bán đã xác nhận: phiếu xuất kho bị hủy; nếu phiếu đã hoàn thành thì số lượng được hoàn lại tồn kho.
- **Tồn kho** (`/Inventory`): xem tồn hiện tại theo sản phẩm và đơn vị tính.
- **Mở lại phiếu kho** (nhập/xuất sai): SalesManager (và Administrator) bấm *Mở lại* trên phiếu đã xác nhận / đã hoàn thành, nhập lý do bắt buộc. Phiếu về trạng thái *Nháp*, tồn kho được hoàn tác (phiếu nhập trừ lại, phiếu xuất cộng trả), rồi bấm *Điều chỉnh* để sửa ngày, ghi chú, dòng sản phẩm và xác nhận / hoàn thành lại.
  - Không mở lại được phiếu nhập nếu số lượng đã nhập đã bán hoặc đang giữ cho phiếu xuất (tồn khả dụng không đủ để trừ lại).
  - Phiếu xuất ở trạng thái Nháp vẫn giữ hàng cho đơn bán như phiếu chờ hoàn thành.
  - Phiếu nhập *Chờ xác nhận* cũng điều chỉnh được (người lập phiếu hoặc quản lý); phiếu *Nháp* chỉ quản lý điều chỉnh. Mỗi lần mở lại/điều chỉnh đều ghi vào nhật ký hệ thống.
- **Đơn trả hàng bán** (`/SalesReturns`, menu *Đơn trả hàng* dưới *Báo giá / Đơn bán*): bấm *Trả hàng* trên đơn bán đã xác nhận (phiếu xuất đã hoàn thành) để lập đơn trả. Đơn trả dùng chung bảng `SalesOrders` với `OrderType = Return`, liên kết đơn gốc (`OriginalSalesOrderId`), số `TH-000001`, đơn giá lấy theo đơn gốc, bắt buộc nhập lý do trả.
  - Luồng: Nháp → Chờ duyệt → Đã duyệt (hoặc Đã hủy). Chỉ SalesManager (và Administrator) được duyệt; khi duyệt hệ thống sinh phiếu nhập kho loại *Nhập trả hàng bán* (đã xác nhận) và cộng lại tồn kho.
  - Không trả vượt số đã bán (trừ các đơn trả khác chưa hủy). Đơn bán đã có đơn trả thì không hủy được; đơn trả đã duyệt và phiếu nhập trả hàng không hủy/mở lại được.
  - Doanh thu (báo cáo, tổng quan, chi tiết khách hàng) = đơn bán đã xác nhận − đơn trả đã duyệt, tính theo ngày duyệt; sách bán chạy tính theo số lượng thuần.
- **Thanh trạng thái**: các màn hình chứng từ có trạng thái (đơn bán, phiếu nhập, phiếu xuất) hiển thị thanh trạng thái nằm ngang ở góc phải phía trên.

Các phiếu nhập tạo trước khi chạy script sẽ ở trạng thái *Chờ xác nhận*; đơn bán đã xác nhận từ trước sẽ không tự có phiếu xuất kho và tồn kho khởi tạo. Lịch sử giá được khởi tạo bằng giá hiện tại của mỗi sách. Thuế của các đơn cũ mặc định bằng 0. Giao diện quản trị dùng ngôn ngữ tiếng Việt, VND và múi giờ `Asia/Ho_Chi_Minh`.

## Dữ liệu kiểm thử

`database/seed-test-data.sql` là file SQL duy nhất để tạo schema và dữ liệu mẫu có tiền tố `TST-` cho tìm kiếm, lọc và phân trang.

`database/seed-demo-data.sql` nạp bộ dữ liệu demo sát thực tế (mỗi loại 20 bản ghi: ngành hàng, sách, khách hàng, nhà cung cấp, phiếu nhập, đơn bán; phiếu xuất và tồn kho tính theo chứng từ). Script yêu cầu schema mới nhất (chạy các script nâng cấp ở trên trước), database trống dữ liệu nghiệp vụ và có sẵn các user `admin`, `Hoan123` (SalesManager), `quyen123` (SalesStaff); thông tin liên hệ là giả lập. [database/seed-sales-returns.sql](./database/seed-sales-returns.sql) là dữ liệu mẫu bổ sung tùy chọn, chỉ chạy sau bộ demo, khi có đơn bán hợp lệ và user `Hoan123`; script sẽ dừng nếu đã có đơn trả hàng. Cả hai script này đều không phải script nâng cấp database đang sử dụng.
