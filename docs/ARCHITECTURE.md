# Kiến trúc SlineBook

> Tài liệu khung (P0). Các mục đánh dấu _(P1…P5)_ sẽ được viết dần theo từng phase.

## 1. Tổng quan

SlineBook là ứng dụng kế toán desktop cho doanh nghiệp vừa và nhỏ tại Việt Nam, dùng cho nhiều doanh nghiệp trên một bản cài.

- **Desktop:** WPF làm khung chính (cửa sổ, title bar, sidebar, tab, status bar). Mỗi tab là một `BlazorWebView` hiển thị màn hình nghiệp vụ viết bằng Blazor.
- **CSDL:** PostgreSQL. Một CSDL `sline_master` dùng chung, và mỗi **bộ dữ liệu** (dataset) là một CSDL riêng.

## 2. Các project và chiều phụ thuộc

```
Desktop ──► UI ──► Application ──► Regimes ──► Domain
   │                   ▲   │                      ▲
   └──► Infrastructure ┘   └──────────────────────┘
```

| Project | Vai trò |
| --- | --- |
| `SlineBook.Domain` | Entity, value object, quy tắc nghiệp vụ. Không phụ thuộc project nào. |
| `SlineBook.Regimes` | Định dạng gói chế độ kế toán, loader và các gói TT133/TT200/TT99 (JSON embedded). Chỉ phụ thuộc Domain. |
| `SlineBook.Application` | Use case (command/query handler tự viết), DTO, validator, kiểm tra quyền, interface hạ tầng. |
| `SlineBook.Infrastructure` | EF Core (`MasterDbContext`, `CompanyDbContext`), migration, provisioning CSDL, hồ sơ kết nối (DPAPI), Excel, logging. |
| `SlineBook.UI` | Razor Class Library: component Blazor, trang nghiệp vụ, design tokens. **Không** tham chiếu Infrastructure. |
| `SlineBook.Desktop` | WPF, composition root DI, Shell, tab host. |

Chiều phụ thuộc được kiểm tra tự động bằng `tests/SlineBook.Application.Tests/ArchitectureTests.cs`.

## 3. CSDL master và bộ dữ liệu (P1)

### 3.1 `sline_master`

| Bảng | Nội dung |
| --- | --- |
| `app_user` | Người dùng, mật khẩu băm PBKDF2 (`PasswordHasher`), cờ quản trị hệ thống |
| `role`, `role_permission` | Vai trò và quyền theo hành động (`Partner.View`…) |
| `company` | Pháp nhân: tên, MST (không bắt buộc), địa chỉ |
| `dataset` | Bộ dữ liệu: `alias` (bất biến, duy nhất), `database_name`, chế độ, ngày bắt đầu hạch toán, tháng bắt đầu năm tài chính, trạng thái |
| `dataset_regime_history` | Chế độ theo khoảng thời gian do người dùng đặt |
| `user_dataset_role` | Vai trò của người dùng trên từng bộ dữ liệu |
| `regime_package` | Gói chế độ (JSON), nạp ở P3 |
| `admin_unit`, `bank`, `currency` | Danh mục chung (đơn vị hành chính và ngân hàng chỉ nạp từ file nguồn) |
| `system_setting`, `schema_info` | Cấu hình, lịch sử nâng cấp CSDL |

### 3.2 `sline_c_*` (mỗi bộ dữ liệu một CSDL)

P1 có `schema_info` và `period_lock` (ngày khóa sổ, một dòng). P3 thêm:

| Bảng | Nội dung |
|---|---|
| `account` | Hệ thống tài khoản: số hiệu (duy nhất), tên, cấp, TK cha, tính chất số dư, nhóm, nguồn gốc (`Regime` theo chế độ, `Suggested` gợi ý chi tiết, `User` do người dùng mở), đang sử dụng |
| `business_profile` | Một dòng: lĩnh vực hoạt động (cờ bit Thương mại/Dịch vụ/Sản xuất/Xây lắp), đồng tiền hạch toán (VND), số chữ số thập phân của số lượng, đơn giá, nguyên tệ |
| `accounting_policy` | Chính sách kế toán có hiệu lực theo ngày: (loại, giá trị, hiệu lực từ). Giá trị đang áp dụng tại ngày D là dòng có `effective_from` ≤ D mới nhất |
| `vat_direct_rate` | Danh mục tỷ lệ % GTGT trực tiếp theo nhóm ngành nghề/nghiệp vụ do người dùng khai báo; không nạp sẵn |

Danh mục đối tượng thêm ở P4. Sau P5, bổ sung `catalog_item` (`CatalogType`, `Code`, `CodeNormalized`, `Name`, `Description`, `IsActive`, `SearchText`) cho các danh mục dùng chung chưa có bảng chuyên biệt.

Nhập sao kê ngân hàng (ADR-067) thêm `bank_statement` (một file đã nhập: tài khoản ngân hàng, mẫu, kỳ, số dư đầu và cuối) và `bank_statement_line` (ngày, số bút toán, tiền vào, tiền ra, phí, VAT, số dư, đối tác, nội dung, `fingerprint` duy nhất theo tài khoản, `search_text`). Mẫu sao kê tự ghép lưu ở `system_setting` của `sline_master`.

### 3.3 Tạo bộ dữ liệu

1. Kiểm tra quyền (quản trị hệ thống), dữ liệu nhập, alias chưa dùng, tài khoản PG có `CREATEDB`.
2. Ghi `company` (nếu mới), `dataset` (trạng thái `Provisioning`) và lịch sử chế độ vào master để giữ chỗ alias và tên CSDL.
3. `CREATE DATABASE` → chạy migration → seed theo gói chế độ → chuyển `Ready`.
4. Lỗi ở bước 3 thì xóa CSDL vừa tạo và các dòng master tương ứng.

Tên CSDL: `sline_c_<MST>` (dấu `-` thành `_`), trùng thì thêm `_02`, `_03`…; không có MST thì `sline_c_<8 ký tự ngẫu nhiên>`.

### 3.4 Mở bộ dữ liệu

Kiểm tra migration đang chờ hoặc gói chế độ mới hơn phiên bản ghi trong master → hỏi xác nhận (khuyên sao lưu) → chạy migration, bổ sung tài khoản còn thiếu, cập nhật tên tài khoản theo gói mới (không đụng tài khoản người dùng mở), tạo hồ sơ nghiệp vụ và chính sách nếu chưa có → ghi `schema_info` → tạo `DatasetSession` (có lĩnh vực và tháng bắt đầu năm tài chính) cho `IDatasetContext` của tab. Bộ dữ liệu tạo trước P3 được bổ sung theo đường này khi mở.

### 3.5 Kết nối

Hồ sơ kết nối lưu ở `%APPDATA%\SlineBook\connections.json`; mật khẩu mã hóa DPAPI (CurrentUser). Ba kiểu Máy này / Máy chủ / Qua VPN chỉ khác giá trị mặc định (timeout VPN 30s, lệnh 120s). Chuỗi kết nối không bao giờ được ghi log.

## 4. Kỳ làm việc và khóa sổ _(P1–P3)_

Kỳ làm việc theo năm tài chính, nhập liệu liên tục trong năm. Mỗi dataset có ngày khóa sổ; chứng từ có ngày ≤ ngày khóa sổ không được thêm/sửa/xóa.

## 5. Gói chế độ kế toán và chính sách _(P3)_

### 5.1 Gói chế độ

Mỗi chế độ (TT133, TT200, TT99) là một file JSON nhúng trong `SlineBook.Regimes/Packages` (`RegimePackage`: mã, phiên bản, danh sách tài khoản, bảng chuyển đổi TK bãi bỏ/gộp). File được sinh từ workbook `docs/Danh_muc_tai_khoan_ke_toan_TT133_TT200_TT99_v2.xlsx` bằng lệnh `import-regimes` của DevTool (`RegimeWorkbookImporter`, sheet "Danh mục Tổng hợp"); không sửa tay. Một test so khớp kết quả import với file nhúng. Phiên bản gói (`2026.1`) được ghi vào bảng `regime_package` của master; tăng phiên bản thì bộ dữ liệu được đề nghị nâng cấp khi mở.

Số tài khoản: TT133 123 (49 cấp 1), TT200 237 (76), TT99 156 (71) và 77 tài khoản chi tiết gợi ý (tên lấy theo TT200, không có thì TT133), chỉ nạp khi người dùng chọn.

### 5.2 Hồ sơ nghiệp vụ và chính sách

Bước "Thiết lập nghiệp vụ" khi tạo bộ dữ liệu chọn: lĩnh vực (ít nhất một), phương pháp hạch toán hàng tồn kho (TT99 không cho kiểm kê định kỳ, xem ADR-023), phương pháp tính giá xuất kho (bình quân cuối kỳ, bình quân tức thời, FIFO, đích danh) và phạm vi áp dụng (đồng nhất hoặc theo từng vật tư), phương pháp thuế GTGT và kỳ kê khai, tỷ giá ghi sổ khi xuất ngoại tệ, khấu hao mặc định, kỳ và phương pháp tính giá thành (chỉ khi có Sản xuất/Xây lắp), số chữ số thập phân. Tất cả có hiệu lực từ ngày bắt đầu hạch toán.

Đổi chính sách ở "Hệ thống › Tùy chọn" là thêm một dòng hiệu lực mới, không sửa dòng cũ. Các chính sách cần nhất quán trong năm (tồn kho, giá xuất kho, GTGT, kỳ kê khai, tỷ giá xuất ngoại tệ) chỉ được đổi từ ngày đầu một năm tài chính; mọi thay đổi phải sau ngày khóa sổ. Nghiệp vụ đọc chính sách qua `IAccountingPolicies.GetAsync(kind, date)`.

Sidebar và menu lọc phân hệ theo lĩnh vực: Kho cho Thương mại/Sản xuất/Xây lắp, Giá thành cho Sản xuất/Xây lắp. Lĩnh vực và phương pháp GTGT được chép tóm tắt vào bảng `dataset` của master để màn hình chọn dữ liệu hiển thị không cần mở CSDL.

## 6. Shell, tab và DI scope theo tab (P2)

### 6.1 Shell WPF

`ShellWindow` (mockup 02): title bar tự vẽ (`WindowChrome`) gồm logo, menu Tệp / Nghiệp vụ / Báo cáo / Tiện ích / Trợ giúp, ô tìm chức năng (Ctrl+K), nút dữ liệu làm việc (badge chế độ, bấm để đổi dữ liệu), nút năm tài chính, trạng thái kết nối, chữ viết tắt người dùng. Bên trái là sidebar 232px (thu gọn còn 56px) dựng từ **module registry**, 10 mục phân hệ, mỗi mục là workspace có sub-tab (ADR-042); giữa là thanh tab MDI (chấm cam = chưa lưu, × hoặc chuột giữa để đóng); dưới cùng là status bar (CSDL · chế độ + phiên bản gói · người dùng).

- **Đổi dữ liệu:** đóng mọi tab (hỏi nếu có tab chưa lưu) rồi quay về màn hình đăng nhập, vẫn đăng nhập, ở bước chọn đơn vị/dữ liệu.
- **Đổi năm tài chính:** chọn năm từ năm bắt đầu hạch toán đến năm sau năm hiện tại; mở lại dataset với năm đó, đóng các tab và mở lại Tổng quan.

### 6.2 Module registry

`SlineBook.UI.Shell.ModuleDefinition` (id, tiêu đề, icon, nhóm sidebar, nhóm menu, cờ `ShowInSidebar`/`ShowInMenu`, component gốc, quyền cần có, từ khóa tìm kiếm). `IModuleRegistry` lọc theo quyền (quản trị hệ thống thấy hết) và tìm kiếm không phân biệt hoa thường, không dấu ("tien mat" khớp "Tiền mặt"; từ khóa gồm cả số hiệu tài khoản như 111, 331). Sidebar và menu chỉ hiện mục có `ShowInSidebar`/`ShowInMenu` = true; mục **Danh mục** nằm trong nhóm "Báo cáo & hệ thống" và mở `CatalogHub` (nhóm thẻ theo lĩnh vực, mở từng màn hình danh mục riêng hoặc `GenericCatalogPage` dùng `catalog_item`, vẫn tìm được qua Ctrl+K). Các phân hệ chưa làm mở trang "Đang phát triển".

### 6.3 Tab và scope

```
ShellService (singleton, IShellService)
  └─ TabRegistry: danh sách tab, tab đang mở, quy tắc đóng (hỏi khi dirty)
  └─ mỗi tab: BlazorWebView (giữ sống, ẩn/hiện) ─► scope DI của trang
                 └─ TabRoot(Request, Session) ─► TabContext, IDatasetContext ─► DynamicComponent
```

Mở lại một key đang có thì chỉ kích hoạt tab đó. Component gọi `TabContext.SetTitle/SetDirty/CloseAsync`; các lời gọi `IShellService` an toàn từ mọi thread (chuyển về UI thread). Chi tiết ở ADR-016.

### 6.4 Phím tắt

`wwwroot/js/sb.js` bắt phím trong WebView: Ctrl+S (lưu; trên chứng từ là lưu và ghi sổ), Ctrl+Shift+S (lưu nháp chứng từ), F9 (ghi sổ), Ctrl+N (thêm), Esc, Ctrl+K (bảng tìm chức năng), Ctrl+W (đóng tab). Ctrl+K/Ctrl+W cũng được gắn ở cửa sổ WPF.

### 6.5 Design system

Token màu, bo góc, font ở `SlineBook.UI/wwwroot/css/sb-tokens.css` (Blazor) và `SlineBook.Desktop/Themes/Tokens.xaml` (WPF), cùng giá trị. Component dùng chung: `SbDataGrid` (ảo hóa, sắp xếp, chọn nhiều), `SbTree`, `SbToolbar`, `SbFormField`, `SbBadge`, `SbDialog`, `SbEmptyState`, toast. Trang **Mẫu giao diện** (chỉ bản Debug) trình diễn các component với 10.000 dòng.

## 7. Phân hệ Danh mục đối tượng _(P4)_

### 7.1 Dữ liệu (CSDL bộ dữ liệu)

| Bảng | Nội dung |
|---|---|
| `partner` | Đối tượng: mã (duy nhất không phân biệt hoa thường qua cột `code_normalized`), loại Tổ chức/Cá nhân, tên, MST, mã ĐVQHNS, địa chỉ, tỉnh, phường/xã, liên lạc, ghi chú, đang theo dõi, `search_text` (không dấu, để tìm kiếm) |
| `partner_role` | Vai trò Khách hàng / Nhà cung cấp / Nhân viên (duy nhất theo đối tượng + vai trò): nhóm, TK công nợ, hạn nợ, hạn mức, nhân viên phụ trách. `null` = kế thừa từ nhóm |
| `partner_group` | Nhóm KH hoặc NCC, tối đa 3 cấp, mã duy nhất theo loại; mặc định TK công nợ, hạn nợ, hạn mức |
| `partner_contact`, `partner_bank_account`, `partner_delivery_address` | Bảng con, thay toàn bộ khi lưu form |
| `code_sequence` | Mã tự sinh: KH + 5 số, NCC + 4 số, NV + 4 số (sửa ở Tùy chọn) |
| `saved_filter` | Bộ lọc đã lưu của từng người dùng (JSON) |
| view `v_partner_role_effective` | Giá trị hiệu lực của từng vai trò cho truy vấn SQL/báo cáo |

Giá trị hiệu lực = giá trị riêng ?? mặc định của nhóm ?? mặc định hệ thống (TK 131 cho khách hàng, 331 cho nhà cung cấp, 334 cho nhân viên; ADR-028). Cùng quy tắc ở `EffectiveRoleSettings` (C#) và view; test so sánh hai bên.

### 7.2 Quy tắc

- **Sinh mã:** form gợi ý mã kế tiếp theo vai trò được tích đầu tiên. Người dùng không sửa mã thì số được lấy trong transaction lúc lưu (`SELECT … FOR UPDATE` trên `code_sequence`), nên lưu đồng thời không trùng số. Mã gõ tay đúng mẫu tiền tố thì đẩy số tiếp theo qua nó; trùng thì báo kèm mã gợi ý mới.
- **Khóa mã:** `IPartnerUsageChecker` cộng số tham chiếu từ mọi `IPartnerReferenceSource` đã đăng ký. Mỗi phân hệ chứng từ sau này đăng ký nguồn của mình; P4 chưa có nguồn nào. Có tham chiếu thì không đổi mã, không xóa, chỉ ngừng theo dõi. Gộp đối tượng gọi `ReassignAsync` của từng nguồn rồi ngừng theo dõi đối tượng bị gộp.
- **MST:** chỉ kiểm tra định dạng; hàm số kiểm tra (`TaxCodeChecksum`) có sẵn nhưng chưa nối vào validate (ADR-028). Trùng MST chỉ cảnh báo, người dùng xác nhận thì vẫn lưu. `ITaxCodeLookupService` được triển khai bởi `CassoTaxCodeLookupService` (gọi API Casso Open Platform `open.casso.vn`, đọc `SLINEBOOK_CASSO_APP_ID` / `SLINEBOOK_CASSO_APP_SECRET` từ biến môi trường, xem ADR-031) và gắn trên cả form đối tượng lẫn hộp thoại thêm doanh nghiệp.
- **TK công nợ** phải có và đang sử dụng trong hệ thống tài khoản của bộ dữ liệu.
- **Đổi mặc định của nhóm:** "Chỉ áp dụng cho đối tượng mới" chép giá trị cũ vào các đối tượng đang kế thừa trước khi đổi; "Cập nhật cả N đối tượng" chỉ đổi nhóm.
- **Danh mục dùng chung** (đơn vị hành chính, ngân hàng) ở master, nạp từ hai file JSON chủ dự án cung cấp trong `docs/` (nhúng vào app, tự nạp khi bảng trống; DevTool `import-admin-units`, `import-banks` nạp file mới). Ngân hàng không có trong danh mục vẫn gõ tên tự do được.

### 7.3 Màn hình

Khách hàng, Nhà cung cấp, Nhân viên dùng chung `PartnerList` (lọc theo vai trò): lưới phân trang phía server, thẻ tóm tắt bên phải (ẩn khi cửa sổ hẹp). Thêm/sửa đối tượng (`PartnerForm`) và thêm/sửa nhóm KH/NCC (`PartnerGroups`) mở trong hộp thoại modal (`SbDialog`) trên cùng trang danh sách. Nhập/xuất Excel dùng một mẫu cột; nhập có chạy thử, báo lỗi từng dòng và file báo cáo lỗi; còn lỗi thì không ghi dòng nào. Các tab nghe `PartnerEvents` để tự tải lại khi danh mục đổi ở tab khác.

## 8. Phân quyền

- Quyền theo hành động, lưu ở master (`role`, `role_permission`), nạp vào `DatasetSession.Permissions` khi mở bộ dữ liệu. Danh sách mã ở `SlineBook.Domain.Security.Permissions` (`Partner.View`, `Partner.Create`, `Partner.Update`, `Partner.Deactivate`, `Partner.Delete`, `Partner.Import`, `Partner.Export`, `PartnerGroup.Manage`, `Policy.Change`…).
- Mỗi handler gọi `Authorizer.Require(...)` trước khi đọc hay ghi; quản trị hệ thống qua mọi kiểm tra. Giao diện chỉ ẩn nút cho gọn, không phải lớp bảo vệ: test `Handlers_check_permissions_not_only_the_screens` gọi thẳng handler bằng người dùng chỉ có `Partner.View`.
- Sidebar và Ctrl+K chỉ liệt kê phân hệ người dùng có quyền mở.

## 9. Kiểm thử

| Project | Phạm vi |
|---|---|
| `SlineBook.Domain.Tests` | Quy tắc thuần: MST (định dạng, số kiểm tra), mã tự sinh, kế thừa nhóm, tài khoản, chính sách, kỳ làm việc, đặt tên CSDL |
| `SlineBook.Application.Tests` | Kiến trúc (chiều phụ thuộc giữa project), `Authorizer`, validator tạo bộ dữ liệu, gói chế độ |
| `SlineBook.Infrastructure.Tests` | Integration với PostgreSQL thật: master, provisioning và migration bộ dữ liệu, hệ thống tài khoản, danh mục đối tượng, nhập/xuất Excel, danh mục dùng chung |
| `SlineBook.UI.Tests` | Module registry (quyền, tìm kiếm không dấu), tab registry |

Các test bắt buộc của brief §8 và nơi chúng nằm:

| Yêu cầu | Test |
|---|---|
| Sinh mã, kể cả đồng thời | `PartnerCatalogTests.Automatic_codes_are_unique_under_concurrent_saves`, `Typed_codes_are_unique_…`; `PartnerTests` (sequence) |
| Kế thừa giá trị nhóm | `PartnerTests` (EffectiveRoleSettings); `PartnerCatalogTests.Group_defaults_are_inherited_…` (so với view) |
| Khóa mã khi có tham chiếu | `PartnerCatalogTests.Referenced_partner_keeps_its_code_and_cannot_be_deleted` |
| Validator MST | `TaxCodeTests`, `PartnerTests` (checksum); `Duplicate_tax_code_warns_…` (định dạng, trùng, số kiểm tra không chặn) |
| Áp dụng thay đổi mặc định của nhóm | `PartnerCatalogTests.Group_defaults_are_inherited_and_changes_apply_as_chosen` |
| Migration và provisioning CSDL doanh nghiệp | `DatasetProvisioningTests`, `MasterDatabaseTests` |

Integration test cần `SLINEBOOK_TEST_PG`; mỗi test tạo CSDL tạm riêng nên chạy song song được, và xóa khi xong.

