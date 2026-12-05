# Giao việc: Khởi tạo codebase SlineBook (phần mềm kế toán đa doanh nghiệp)

Thư mục dự án: `D:\Personal\Project\SlineBook`
Môi trường: Windows, PowerShell, .NET 10 SDK, PostgreSQL 15+ (máy local hoặc máy chủ LAN/VPN).

Bạn là kỹ sư chính của dự án. Đọc toàn bộ tài liệu này trước khi làm. **Bắt đầu bằng một kế hoạch triển khai** (danh sách phase, project, package, các điểm cần tôi quyết định), chờ tôi duyệt rồi mới viết code.

---

## 1. Mục tiêu sản phẩm

Ứng dụng kế toán desktop cho doanh nghiệp vừa và nhỏ tại Việt Nam, tương tự MISA AMIS Kế toán về phạm vi phân hệ:

- Một bản cài dùng cho **nhiều doanh nghiệp**.
- Đáp ứng chế độ kế toán **TT133/2016, TT200/2014 (dữ liệu cũ đến hết 2025) và TT99/2025 (hiệu lực từ 01/01/2026)**, và **mở rộng được** khi có chế độ mới mà không sửa lõi.
- Các phân hệ (làm dần): Tiền mặt, Tiền gửi, Mua hàng, Bán hàng, Hóa đơn điện tử, Kho, CCDC, TSCĐ, Tiền lương, Thuế, Giá thành, Tổng hợp, Báo cáo, Danh mục, Hệ thống.

**Phạm vi của đợt này** (không làm vượt):
1. Khung giải pháp theo clean architecture.
2. Kết nối PostgreSQL, CSDL master, multi-tenant (mỗi doanh nghiệp một CSDL).
3. Đăng nhập, tạo/chọn doanh nghiệp.
4. Khung WPF chính (title bar, sidebar, tab, status bar) + hạ tầng Blazor Hybrid + bộ component UI cơ bản.
5. **Phân hệ Danh mục đối tượng**: khách hàng, nhà cung cấp, nhóm KH/NCC – làm đầy đủ.
6. Hạ tầng gói chế độ kế toán (chỉ khung + dữ liệu mẫu tối thiểu).

Các phân hệ khác chỉ cần mục menu mở ra màn hình "Đang phát triển".

---

## 2. Công nghệ bắt buộc

| Hạng mục | Lựa chọn |
|---|---|
| Runtime | .NET 10, C# mới nhất, `Nullable` enable, file-scoped namespace |
| Desktop | **WPF làm khung chính** + **Blazor Hybrid** (`Microsoft.AspNetCore.Components.WebView.Wpf`) cho màn hình nghiệp vụ, nhập liệu, báo cáo |
| MVVM (phần WPF) | CommunityToolkit.Mvvm |
| CSDL | PostgreSQL qua Npgsql + EF Core 10 (`Npgsql.EntityFrameworkCore.PostgreSQL`), `EFCore.NamingConventions` (snake_case) |
| Validation | FluentValidation |
| Logging | Serilog (file tại `%LOCALAPPDATA%\SlineBook\logs`) |
| Excel | ClosedXML |
| Test | xUnit + FluentAssertions (bản giấy phép miễn phí) hoặc Shouldly |

Ràng buộc:
- **Không dùng MediatR, AutoMapper** (đã chuyển giấy phép thương mại). Dùng interface handler tự viết và mapping thủ công.
- Không dùng thư viện UI thương mại. Tự viết component Blazor nhẹ (DataGrid có `Virtualize`, form field, tree, toolbar, dialog, toast).
- Dùng Central Package Management (`Directory.Packages.props`) và `Directory.Build.props`. Muốn thêm package ngoài danh sách trên thì hỏi tôi trước.

---

## 3. Cấu trúc giải pháp

```
SlineBook/
├─ SlineBook.sln
├─ Directory.Build.props / Directory.Packages.props / .editorconfig / .gitignore
├─ docs/
│  ├─ ARCHITECTURE.md
│  ├─ DECISIONS.md            (ADR ngắn, mỗi quyết định một mục)
│  └─ mockups/                (file .dc.html tham chiếu bố cục, xem mục 9)
├─ src/
│  ├─ SlineBook.Domain/           entity, value object, domain rule – không phụ thuộc gì
│  ├─ SlineBook.Application/      use case (command/query handler), DTO, interface hạ tầng, validator
│  ├─ SlineBook.Infrastructure/   EF Core, MasterDbContext, CompanyDbContext, migration, provisioning CSDL, DPAPI, Excel
│  ├─ SlineBook.Regimes/          định dạng gói chế độ kế toán + loader + gói mẫu (embedded JSON)
│  ├─ SlineBook.UI/               Razor Class Library: component Blazor, trang nghiệp vụ, CSS design tokens
│  └─ SlineBook.Desktop/          WPF: App, cửa sổ kết nối/đăng nhập, Shell, tab host, DI composition root
└─ tests/
   ├─ SlineBook.Domain.Tests/
   ├─ SlineBook.Application.Tests/
   └─ SlineBook.Infrastructure.Tests/  (cần PostgreSQL thật qua biến môi trường `SLINEBOOK_TEST_PG`; tự skip nếu không có)
```

Chiều phụ thuộc: Desktop → UI → Application → Domain; Infrastructure → Application/Domain; Desktop đăng ký DI cho Infrastructure. UI **không** tham chiếu Infrastructure.

---

## 4. CSDL và multi-tenant

### 4.1 Hai loại CSDL
- **`sline_master`** (dùng chung): người dùng, vai trò, quyền, danh sách doanh nghiệp, lịch sử chế độ kế toán của doanh nghiệp, gói chế độ kế toán, danh mục chung (đơn vị hành chính, ngân hàng, loại tiền…), cấu hình hệ thống.
- **`sline_c_<MST>`** (mỗi doanh nghiệp một CSDL; MST có dấu `-` thì đổi thành `_`): toàn bộ dữ liệu kế toán, gồm cả danh mục đối tượng và hệ thống tài khoản riêng của doanh nghiệp (sao chép từ gói chế độ khi tạo, doanh nghiệp được mở thêm tài khoản chi tiết).

### 4.2 Hai DbContext, hai bộ migration riêng
- `MasterDbContext`, `CompanyDbContext`, mỗi context một thư mục migration.
- Khi mở một doanh nghiệp: kiểm tra migration đang chờ → hiện hộp thoại xác nhận (khuyên sao lưu) → áp dụng. Có bảng `schema_info` ghi phiên bản ứng dụng đã nâng cấp CSDL.
- Tạo doanh nghiệp: `CREATE DATABASE` (tài khoản PG cần quyền `CREATEDB`, nếu thiếu thì báo lỗi rõ ràng) → chạy migration → seed hệ thống tài khoản theo chế độ đã chọn → ghi vào master.

### 4.3 Kết nối
- Ba kiểu trên UI: **Máy này** (localhost), **Máy chủ** (LAN, tên miền hoặc IP), **Qua VPN** (Tailscale/WireGuard). Về kỹ thuật cả ba đều là Npgsql. Kiểu kết nối chỉ khác giá trị mặc định: host, timeout (VPN dài hơn), `SslMode` mặc định `Prefer`, có tùy chọn `Require`. Không bắt buộc HTTPS/SSL.
- Hồ sơ kết nối lưu tại `%APPDATA%\SlineBook\connections.json`. **Mật khẩu mã hóa bằng DPAPI** (`ProtectedData`, CurrentUser). Không bao giờ ghi mật khẩu ra log.
- Nút "Kiểm tra kết nối" hiện phiên bản PostgreSQL, độ trễ, phiên bản schema master.

### 4.4 Ngữ cảnh doanh nghiệp theo tab
- `ICompanyContext` (scoped) giữ CompanyId, MST, chuỗi kết nối, chế độ kế toán đang hiệu lực, kỳ làm việc.
- `CompanyDbContext` tạo qua `IDbContextFactory` dựa trên `ICompanyContext`, không giữ context sống lâu.
- Đổi doanh nghiệp từ title bar thì đóng các tab của doanh nghiệp cũ (hỏi nếu tab có dữ liệu chưa lưu).

### 4.5 Quy ước dữ liệu
- Khóa chính `uuid` (UUIDv7 sinh ở ứng dụng). Tên bảng/cột snake_case.
- Số tiền `numeric(20,4)`, tỷ giá `numeric(18,6)`. **Không dùng double/float cho tiền.**
- Audit: `created_at`, `created_by`, `updated_at`, `updated_by` (timestamptz). Optimistic concurrency bằng cột `xmin`.
- Xóa: dữ liệu đã được tham chiếu thì không xóa cứng, chỉ chuyển "Ngừng theo dõi".

---

## 5. Chế độ kế toán có thể mở rộng

- **Gói chế độ** (`RegimePackage`): mã (`TT99`, `TT200`, `TT133`), phiên bản (`2026.1`), ngày hiệu lực từ–đến, và nội dung gồm hệ thống tài khoản (số TK, tên, cấp, tính chất dư Nợ/Có/lưỡng tính/không số dư, hiệu lực), mẫu báo cáo (chỉ tiêu, mã số, công thức dạng DSL như `DuNo("111") + DuNo("112")`), mẫu chứng từ, bảng ánh xạ chuyển đổi giữa các chế độ.
- Lưu dạng JSON có schema, embedded trong `SlineBook.Regimes`, nạp vào master khi khởi tạo. Sau này nhập thêm được file `.slreg`.
- Doanh nghiệp có **lịch sử chế độ** theo khoảng thời gian (ví dụ TT200 đến 31/12/2025, TT99 từ 01/01/2026). Tài khoản được kiểm tra hợp lệ theo **ngày hạch toán**.
- Lõi nghiệp vụ không có `if (regime == TT99)`. Khác biệt giữa các chế độ nằm trong dữ liệu gói hoặc trong strategy đăng ký qua DI.
- **Không tự bịa dữ liệu pháp lý.** Đợt này chỉ seed một gói **mẫu** (đánh dấu `"sample": true`) với vài tài khoản cần cho phân hệ đối tượng (111, 112, 131, 331, 1368, 141…). Danh mục đầy đủ của TT99/TT200/TT133 tôi sẽ cung cấp file nguồn sau. Viết sẵn bộ import từ Excel/JSON.

---

## 6. Khung giao diện

### 6.1 Luồng khởi động
Cửa sổ Kết nối & đăng nhập (mockup 01) → chọn doanh nghiệp → Shell.

### 6.2 Shell (WPF) – mockup 02
- `WindowChrome` tùy biến. Title bar tối (`#14263F`) gồm: logo, menu (Tệp, Nghiệp vụ, Báo cáo, Tiện ích, Trợ giúp), ô tìm kiếm chức năng (Ctrl+K), nút đổi doanh nghiệp (kèm badge chế độ), nút đổi kỳ, trạng thái kết nối, người dùng.
- **Sidebar trái là khung điều hướng chính** (đã chốt, không dùng ribbon). Rộng 232px, có nhóm mục; mục đang chọn nền `#E8F0FB`, chữ `#174A96`.
- Vùng tab kiểu MDI, status bar (CSDL, chế độ + phiên bản gói, người dùng).
- **Mỗi tab là một `BlazorWebView` riêng** (đã chốt). Yêu cầu:
  - Mọi `BlazorWebView` dùng chung một `CoreWebView2Environment` / UserDataFolder để chung tiến trình trình duyệt, giảm RAM.
  - Mỗi tab có DI scope riêng (`ICompanyContext`, DbContext factory…).
  - Mỗi tab có khóa định danh (ví dụ `partner:{id}`). Mở lại đối tượng đang mở thì chuyển sang tab cũ, không tạo tab mới.
  - Tab có trạng thái "chưa lưu" (dấu chấm). Đóng tab chưa lưu thì hỏi xác nhận.
- `IShellService` (singleton, có giao diện trong Application/UI) để Blazor gọi sang WPF: mở tab, đóng tab, đặt tiêu đề, đặt cờ dirty, hiện toast, hiện hộp thoại xác nhận.
- **Module registry**: mỗi phân hệ khai báo mục menu (id, tiêu đề, icon, nhóm, root component, quyền). Sidebar và ô tìm kiếm Ctrl+K đều đọc từ registry này.

### 6.3 Design tokens (lấy từ mockup)
- Font Inter (đóng gói kèm ứng dụng, không tải từ mạng). Số dùng `font-variant-numeric: tabular-nums`.
- Màu nền `#F4F6F8`, bề mặt `#FFFFFF`, viền `#E2E6EB`/`#CBD2DA`, chữ `#16202B`, chữ phụ `#5B6673`, nhấn `#1F5BB8` (hover `#174A96`, nền nhạt `#E8F0FB`), thành công `#1E7A4E`, cảnh báo `#9A4A06`/`#FDF1E3`, lỗi `#B42318`.
- Badge chế độ: TT99 `#F0EAFB`/`#5B21B6`, TT200 `#E8F0FB`/`#174A96`, TT133 `#E3F4F1`/`#0B5E57`.
- Bo góc 6px (input, nút), 10px (card). Input cao 34px. Dòng lưới khoảng 36px. Cỡ chữ cơ bản 13–14px.
- Token đặt trong một file CSS biến (`--sb-*`) của `SlineBook.UI`. WPF dùng `ResourceDictionary` với cùng giá trị.

### 6.4 Phím tắt
Ctrl+S lưu, F9 ghi sổ (dùng sau), Ctrl+N thêm mới, Esc đóng hộp thoại, Ctrl+K tìm chức năng, Ctrl+W đóng tab.

---

## 7. Phân hệ Danh mục đối tượng (làm đầy đủ)

### 7.1 Các quyết định đã chốt
1. **Một đối tượng – nhiều vai trò**: một bảng đối tượng chung. Vai trò gồm Khách hàng, Nhà cung cấp, Nhân viên. Màn hình "Khách hàng"/"Nhà cung cấp" chỉ là danh sách lọc theo vai trò.
2. **Mã đối tượng tự sinh và điền sẵn gợi ý; người dùng vẫn được sửa** trước khi lưu.
3. **Đối tượng đã phát sinh chứng từ thì khóa đổi mã**, chỉ được ngừng theo dõi.

### 7.2 Mô hình dữ liệu (CompanyDbContext)
- `partner`: id, code (unique, không phân biệt hoa thường), kind (Organization/Individual), name, short_name, tax_code, budget_unit_code (mã ĐVQHNS, nếu có), address, province_code, ward_code, phone, email, invoice_email, website, note, is_active, audit, xmin.
- `partner_role`: partner_id, role, group_id, account_code (131/331…), payment_term_days **nullable**, credit_limit **nullable**, employee_in_charge_id (nullable). Unique (partner_id, role).
  - Giá trị `null` nghĩa là **kế thừa từ nhóm**. Giá trị hiệu lực = giá trị riêng ?? giá trị mặc định của nhóm. Có hàm/view để đọc giá trị hiệu lực.
- `partner_group`: id, role_type (Customer/Supplier), code (unique theo role_type), name, parent_id, level (tối đa 3 cấp), default_account_code, default_payment_term_days, default_credit_limit, is_active. Mỗi đối tượng thuộc đúng một nhóm cho mỗi vai trò. Đối tượng chưa chọn nhóm hiện trong mục "Chưa phân nhóm".
- `partner_contact`: họ tên, chức vụ, điện thoại, email, nhận hóa đơn (bool).
- `partner_bank_account`: số tài khoản, ngân hàng (tham chiếu danh mục ngân hàng ở master), chi nhánh, chủ tài khoản, mặc định (bool).
- `partner_delivery_address`: địa chỉ, tỉnh, phường/xã, người nhận, điện thoại, mặc định (bool).
- `code_sequence`: entity_type, prefix, next_number, padding. Mặc định KH/5 số, NCC/4 số, NV/4 số, chỉnh được trong cấu hình.

### 7.3 Quy tắc nghiệp vụ
- **Sinh mã**: khi mở form thêm mới, gợi ý mã kế tiếp theo tiền tố của vai trò đầu tiên được chọn. Đổi vai trò khi người dùng chưa sửa mã thì đổi gợi ý theo. Chỉ tăng `next_number` khi lưu thành công và mã đúng mẫu tiền tố. Cấp số trong transaction (`SELECT … FOR UPDATE`) + unique constraint; trùng thì gợi ý lại mã khác.
- **Khóa mã**: `IPartnerUsageChecker` đếm số tham chiếu. Hiện tại chưa có bảng chứng từ, nên dùng cơ chế đăng ký nguồn tham chiếu (mỗi phân hệ sau này tự đăng ký bảng của mình). Có tham chiếu thì trường mã chỉ đọc và hiện thông báo "Đã có N chứng từ: không đổi được mã, chỉ được ngừng theo dõi". Xóa cũng chỉ được khi không có tham chiếu.
- **MST**: chấp nhận 10 số, 10 số kèm 3 số chi nhánh dạng `0123456789-001`, và 12 số (số định danh cá nhân dùng làm MST). Kiểm tra checksum viết thành validator riêng, **mặc định tắt** cho tới khi tôi xác nhận thuật toán. Trùng MST với đối tượng khác thì **cảnh báo và yêu cầu xác nhận**, không chặn cứng.
- **Lấy thông tin từ MST**: định nghĩa `ITaxCodeLookupService`. Đợt này chỉ viết bản stub, chưa gọi dịch vụ bên ngoài.
- **Đơn vị hành chính**: danh mục ở master, có hiệu lực theo thời gian (địa giới mới gồm 2 cấp Tỉnh/TP – Phường/Xã, vẫn giữ mã cũ cho dữ liệu lịch sử). Seed từ file CSV tôi cung cấp, viết sẵn bộ import. Không tự bịa danh sách.
- **Đổi giá trị mặc định của nhóm** (hạn nợ, hạn mức, TK): hỏi người dùng chọn "Chỉ áp dụng cho đối tượng mới" hay "Cập nhật cả N đối tượng hiện có (trừ M đối tượng đã đặt riêng)". Theo mô hình kế thừa, phương án thứ nhất nghĩa là gán giá trị cũ vào các đối tượng đang kế thừa trước khi đổi; phương án thứ hai thì chỉ cần đổi giá trị của nhóm.
- Tài khoản công nợ phải là tài khoản có hiệu lực theo chế độ kế toán của doanh nghiệp tại ngày hiện hành.
- Gộp đối tượng (chuyển tham chiếu từ đối tượng A sang B rồi ngừng theo dõi A): đợt này chỉ khai báo use case và interface, chưa cần UI hoàn chỉnh.

### 7.4 Màn hình (Blazor, mỗi màn hình mở trong một tab)
- **Danh sách khách hàng / nhà cung cấp** (mockup 06, 07): bên trái là cây nhóm kèm số lượng và bộ lọc đã lưu. Thanh lệnh gồm Thêm, Nhập Excel, Xuất Excel, Chuyển nhóm, Gộp, Ngừng theo dõi. Có ô tìm theo mã/tên/MST/điện thoại và các chip lọc. Lưới cột: chọn, mã, tên, MST, nhóm, điện thoại, hạn nợ, dư nợ 131 (hoặc dư có 331), trạng thái. Lưới có virtualization, phân trang phía server, sắp xếp được. Panel phải hiện thẻ tóm tắt đối tượng đang chọn. Phần công nợ và chứng từ gần đây hiện "chưa có dữ liệu" cho tới khi có phân hệ chứng từ, nhưng dựng sẵn component.
- **Thêm/sửa đối tượng** (mockup 08): loại Tổ chức/Cá nhân, checkbox vai trò. Phần thông tin chung gồm mã (có gợi ý, khóa khi đã dùng), MST + nút lấy thông tin, mã ĐVQHNS, tên, địa chỉ, tỉnh, phường/xã, điện thoại, email nhận hóa đơn. Các tab: Người liên hệ, Tài khoản ngân hàng, Địa chỉ giao hàng, Ghi chú. Panel phải có thiết lập theo từng vai trò (chỉ hiện vai trò đã chọn) và hiện rõ giá trị nào đang kế thừa từ nhóm. Khối "Kiểm tra" hiện kết quả validate. Nút: Lưu (Ctrl+S), Lưu và thêm mới, Đóng.
- **Nhóm KH/NCC** (mockup 09): chuyển giữa nhóm khách hàng và nhóm nhà cung cấp. Lưới dạng cây gồm mã, tên, số đối tượng, TK công nợ, hạn nợ, hạn mức, trạng thái. Panel phải để sửa nhóm, kèm hộp chọn cách áp dụng khi đổi giá trị mặc định.
- **Nhập/Xuất Excel**: có file mẫu kèm theo. Khi nhập phải kiểm tra từng dòng, xuất báo cáo lỗi theo dòng, có chế độ chạy thử (không ghi CSDL).

### 7.5 Quyền
Quyền theo hành động: `Partner.View`, `Partner.Create`, `Partner.Update`, `Partner.Deactivate`, `Partner.Delete`, `Partner.Import`, `Partner.Export`, `PartnerGroup.Manage`. Kiểm tra quyền ở tầng Application, không chỉ ẩn nút.

---

## 8. Chất lượng và cách làm việc

- **Lên kế hoạch trước, chờ duyệt.** Sau đó làm theo phase. Cuối mỗi phase: `dotnet build` sạch cảnh báo quan trọng, `dotnet test` xanh, commit git với thông điệp rõ ràng, và báo cáo ngắn (đã làm gì, còn gì, điểm cần tôi quyết định).
- Gợi ý phase:
  - **P0**: khởi tạo solution, props, editorconfig, git, docs khung.
  - **P1**: master DB, hồ sơ kết nối, đăng nhập (hash mật khẩu bằng `PasswordHasher` của `Microsoft.Extensions.Identity.Core`), tạo/chọn doanh nghiệp, provisioning CSDL.
  - **P2**: Shell WPF, tab host nhiều BlazorWebView, module registry, design tokens, bộ component cơ bản.
  - **P3**: hạ tầng gói chế độ + gói mẫu, hệ thống tài khoản của doanh nghiệp.
  - **P4**: phân hệ Danh mục đối tượng (domain → application → infrastructure → UI), Excel.
  - **P5**: hoàn thiện test, `ARCHITECTURE.md`, `DECISIONS.md`, hướng dẫn chạy (`README.md`).
- Test bắt buộc: sinh mã (kể cả đồng thời), kế thừa giá trị nhóm, khóa mã khi có tham chiếu, validator MST, áp dụng thay đổi mặc định của nhóm, migration và provisioning CSDL doanh nghiệp (integration test).
- Phong cách code: nhất quán, rõ ràng, ít "phép thuật". Đặt tên tiếng Anh cho code, chuỗi giao diện tiếng Việt gom về một chỗ cho dễ sửa. Nếu thư mục dự án đã có code thì đọc và theo đúng phong cách sẵn có. Ở mỗi phase, giải thích ngắn các lựa chọn không hiển nhiên để tôi đọc hiểu được.
- Gặp điểm cần quyết định về nghiệp vụ kế toán, pháp lý hoặc dữ liệu chuẩn thì **đánh dấu rõ `// DECISION NEEDED:` và hỏi tôi**, không tự đoán.
- Không đưa mật khẩu, chuỗi kết nối thật hay dữ liệu thật vào repo. Dùng `appsettings.Development.json` (gitignore) hoặc user-secrets.

---

## 9. Tài liệu tham chiếu kèm theo

Thư mục `docs/mockups/` chứa mã nguồn các mockup giao diện (định dạng `.dc.html`, mở bằng trình soạn thảo để đọc bố cục, màu sắc, nội dung; không chạy độc lập được):

| File | Màn hình |
|---|---|
| `Main.dc.html` | 01 · Kết nối & chọn doanh nghiệp |
| `Dashboard.dc.html` | 02 · Khung chính + Tổng quan |
| `Voucher.dc.html` | 03 · Phiếu chi (mẫu màn hình nhập chứng từ – tham khảo, chưa làm) |
| `Report.dc.html` | 04 · Báo cáo tình hình tài chính (tham khảo, chưa làm) |
| `Regime.dc.html` | 05 · Chế độ kế toán & phiên bản (tham khảo cho P3) |
| `Customers.dc.html` | 06 · Danh sách khách hàng |
| `Suppliers.dc.html` | 07 · Danh sách nhà cung cấp |
| `PartnerForm.dc.html` | 08 · Thêm/sửa đối tượng |
| `Groups.dc.html` | 09 · Nhóm KH/NCC |

Bám sát bố cục, mật độ và màu sắc của mockup. Dữ liệu trong mockup chỉ là minh họa.
