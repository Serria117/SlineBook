# Quyết định kiến trúc (ADR)

Mỗi quyết định một mục ngắn: bối cảnh, quyết định, hệ quả. Ngày theo định dạng YYYY-MM-DD.

---

## ADR-001 · Không dùng MediatR, AutoMapper (2026-12-05)

- **Bối cảnh:** hai thư viện đã chuyển sang giấy phép thương mại.
- **Quyết định:** handler là interface tự viết (`ICommandHandler<,>`, `IQueryHandler<,>`), đăng ký DI và inject trực tiếp. Mapping viết tay.
- **Hệ quả:** ít "phép thuật", dễ debug; phải tự viết decorator cho kiểm quyền/validate/log.

## ADR-002 · Thư viện test: xUnit v3 + Shouldly (2026-12-05)

- **Bối cảnh:** FluentAssertions bản mới đã chuyển giấy phép thương mại; bản miễn phí 7.x đã đóng băng.
- **Quyết định:** dùng Shouldly (MIT). Không dùng thư viện mock, fake viết tay.
- **Hệ quả:** test chạy qua Microsoft.Testing.Platform (cấu hình trong `global.json`), vì .NET 10 SDK không còn chạy xUnit v3 qua VSTest.

## ADR-003 · Package ngoài danh sách brief (2026-12-05)

Được duyệt: `Serilog.Sinks.File`, `Serilog.Extensions.Hosting`, `Microsoft.Extensions.Hosting`, `System.Security.Cryptography.ProtectedData`, `Microsoft.EntityFrameworkCore.Design`, `Microsoft.NET.Test.Sdk`, `xunit.v3`, `xunit.runner.visualstudio`. Mọi package mới khác phải hỏi trước.

## ADR-004 · Ghim .NET SDK 10 (2026-12-05)

Máy phát triển có cả SDK 10 và 11. `global.json` ghim SDK 10.0.4xx (`rollForward: latestFeature`) để build đúng .NET 10.

## ADR-005 · Regimes chỉ phụ thuộc Domain (2026-12-05)

Application dùng kiểu dữ liệu của gói chế độ nên tham chiếu Regimes; nếu Regimes tham chiếu Application sẽ sinh vòng phụ thuộc. Importer Excel → gói chế độ nằm ở Infrastructure (cần ClosedXML).

## ADR-006 · Company và dataset tách riêng (2026-12-05)

Một company (pháp nhân) có nhiều bộ dữ liệu, mỗi bộ một CSDL. Alias do người dùng đặt, duy nhất và không sửa được sau khi tạo; tên CSDL do hệ thống sinh (`sline_c_<MST>`, thêm `_02`, `_03`… nếu trùng; chưa có MST thì dùng chuỗi ngẫu nhiên).

## ADR-007 · Chế độ kế toán do người dùng chọn, không ràng buộc hiệu lực pháp lý (2026-12-05)

Khi khởi tạo dữ liệu, người dùng tự chọn thông tư và ngày bắt đầu hạch toán (ví dụ TT200 từ 01/01/2026 vẫn được). Ba gói TT133, TT200, TT99 nạp từ `docs/Danh_muc_tai_khoan_ke_toan_TT133_TT200_TT99_v2.xlsx`.

## ADR-008 · Kỳ làm việc theo năm + ngày khóa sổ (2026-12-05)

Không chọn kỳ theo tháng. Nhập liệu liên tục trong năm tài chính; chặn chứng từ có ngày ≤ ngày khóa sổ.

## ADR-009 · Quy trình git (2026-12-05)

Cuối mỗi phase: build sạch, test xanh, commit và push thẳng lên `main`.

## ADR-010 · Handler truy vấn master qua `IMasterDbContext` (2026-12-05)

- **Bối cảnh:** viết một repository cho mỗi bảng master tạo nhiều lớp trung gian mà không thêm giá trị.
- **Quyết định:** Application tham chiếu EF Core (chỉ phần lõi, không Npgsql) và định nghĩa `IMasterDbContext` gồm các `DbSet`. Handler dùng LINQ trực tiếp, tạo context ngắn hạn qua `IMasterDbContextFactory`. Phần thao tác vật lý (CREATE/DROP DATABASE, migration) nằm sau `IDatasetDatabaseManager`.
- **Hệ quả:** handler cần CSDL được test bằng integration test PostgreSQL thật; logic thuần (validator, quyền, đặt tên CSDL) có unit test.

## ADR-011 · `IDatasetContext` thay cho `ICompanyContext` (2026-12-05)

Vì một company có nhiều bộ dữ liệu, ngữ cảnh theo tab là bộ dữ liệu: `IDatasetContext` (scoped theo tab) giữ `DatasetSession` gồm dataset, company, chế độ, năm tài chính và quyền của người dùng trên dataset đó.

## ADR-012 · Quyền toàn cục chỉ dành cho quản trị hệ thống (2026-12-05)

Tạo bộ dữ liệu, quản lý người dùng là thao tác toàn cục, chỉ tài khoản quản trị hệ thống được làm. Quyền nghiệp vụ (`Partner.*`…) gán theo vai trò trên từng dataset (`user_dataset_role`); vai trò dựng sẵn: `ACCOUNTANT`, `VIEWER`.

## ADR-013 · Thời gian lưu UTC (2026-12-05)

Cột `timestamptz` chỉ nhận `DateTimeOffset` UTC qua Npgsql, nên `IClock.Now` trả UTC; giao diện đổi sang giờ máy khi hiển thị. Ngày nghiệp vụ (`DateOnly`) lấy theo giờ máy.

## ADR-014 · Alias và tên CSDL bất biến ở cả hai tầng (2026-12-05)

Ngoài việc Domain không có setter, migration đầu tiên của master tạo trigger `trg_dataset_identity_immutable` chặn mọi `UPDATE` đổi `alias`, `alias_key`, `database_name`. Alias duy nhất không phân biệt hoa thường nhờ cột `alias_key` (chữ hoa) có unique index.

## ADR-015 · Màn hình đăng nhập gọn: đăng nhập → đơn vị → dữ liệu (2026-12-05)

- **Bối cảnh:** chủ dự án yêu cầu bỏ panel giới thiệu bên trái của mockup 01 và làm màn hình đăng nhập gọn hơn.
- **Quyết định:** một cửa sổ nhỏ: tên đăng nhập + mật khẩu; sau khi đăng nhập chọn **đơn vị làm việc** (company) rồi chọn **dữ liệu** của đơn vị đó. Nút "Thêm doanh nghiệp" và "Thêm dữ liệu" (chỉ quản trị hệ thống). Thêm dữ liệu luôn phải chọn một doanh nghiệp đã có; doanh nghiệp được tạo riêng (MST không bắt buộc, nhưng không trùng giữa các doanh nghiệp). Cấu hình kết nối PostgreSQL chuyển vào hộp thoại riêng mở từ dòng "Máy chủ dữ liệu".
- **Hệ quả:** người dùng không phải quản trị chỉ thấy các đơn vị có ít nhất một bộ dữ liệu họ được cấp quyền.

## ADR-016 · Mỗi tab một BlazorWebView, scope DI theo trang (2026-12-05)

- **Bối cảnh:** brief §6.2 yêu cầu mỗi tab có `IServiceScope` riêng (DbContext, `IDatasetContext`, trạng thái form).
- **Quyết định:** mỗi tab là một `BlazorWebView`, giữ sống trong vùng tab và chỉ ẩn/hiện khi chuyển tab. `BlazorWebView` tự tạo một DI scope cho mỗi trang, nên đó chính là scope của tab; shell truyền `TabRequest` và `DatasetSession` làm tham số của root component `TabRoot`, và `TabRoot` nạp chúng vào `TabContext` và `IDatasetContext` (scoped) trước khi vẽ màn hình. Mọi WebView dùng chung thư mục dữ liệu `%LOCALAPPDATA%\SlineBook\webview` để chỉ khởi động một nhóm tiến trình WebView2.
- **Hệ quả:** đóng tab là dispose WebView, kéo theo dispose scope và mọi DbContext của tab. Phím tắt trong WebView được `sb.js` chuyển về .NET (`ShortcutService`); Ctrl+K và Ctrl+W do shell xử lý.

## ADR-017 · Desktop nhắm `net10.0-windows10.0.19041.0` (2026-12-05)

WebView2 (qua `Microsoft.AspNetCore.Components.WebView.Wpf` 10) cần `Microsoft.Windows.SDK.NET`, chỉ có khi target framework có phiên bản Windows. Project Desktop dùng `net10.0-windows10.0.19041.0`, `SupportedOSPlatformVersion` 10.0.17763 (Windows 10 1809 trở lên). Các project khác giữ nguyên.

## ADR-018 · RCL tham chiếu `Microsoft.AspNetCore.Components.Web` (2026-12-05)

`SlineBook.UI` chỉ cần Blazor components, không cần cả shared framework ASP.NET Core. Thay `FrameworkReference Microsoft.AspNetCore.App` bằng package `Microsoft.AspNetCore.Components.Web` 10.0.15. Package này vốn đã là phụ thuộc của `Microsoft.AspNetCore.Components.WebView.Wpf` (đã duyệt), nên không thêm thư viện mới vào sản phẩm.

## ADR-019 · Font Inter đóng gói kèm ứng dụng (2026-12-05)

Inter 4.1 (SIL OFL 1.1, tải từ GitHub release chính thức) được nhúng ở hai nơi: file `.woff2` trong `SlineBook.UI/wwwroot/fonts` cho Blazor và file `.ttf` làm WPF resource cho shell. File giấy phép đi kèm cả hai nơi. Font dự phòng: Segoe UI.

## ADR-020 · Gói chế độ là JSON nhúng, sinh từ workbook (2026-12-05)

- **Bối cảnh:** brief yêu cầu dữ liệu chuẩn lấy từ nguồn của chủ dự án, không tự bịa; workbook v2 là nguồn duy nhất cho danh mục tài khoản.
- **Quyết định:** `RegimeWorkbookImporter` (ClosedXML, chỉ chạy trong DevTool và test) đọc sheet "Danh mục Tổng hợp" và sinh `tt133.json`, `tt200.json`, `tt99.json`; ứng dụng chỉ đọc JSON nhúng trong `SlineBook.Regimes`, không cần Excel lúc chạy. Ghi chú "(Doanh nghiệp tự chi tiết)" thành tài khoản gợi ý; "(Bãi bỏ…)" và "(Gộp vào TK…)" thành bảng chuyển đổi. Gói có phiên bản; seeder nâng cấp bổ sung tài khoản thiếu và cập nhật tên tài khoản chế độ, không đụng tài khoản người dùng mở.
- **Hệ quả:** sửa danh mục là sửa workbook rồi chạy lại `import-regimes` và tăng phiên bản; test bảo đảm file nhúng khớp workbook.

## ADR-021 · Chính sách kế toán có hiệu lực theo ngày (2026-12-05)

- **Bối cảnh:** phương pháp tính giá xuất kho, thuế GTGT… có thể đổi giữa các năm; số liệu năm cũ phải tính lại đúng theo chính sách cũ.
- **Quyết định:** bảng `accounting_policy` (loại, giá trị, hiệu lực từ), chỉ thêm dòng, không sửa. Chính sách cần nhất quán trong năm chỉ đổi từ đầu năm tài chính; mọi thay đổi sau ngày khóa sổ. Hồ sơ nghiệp vụ (lĩnh vực, số thập phân) là một dòng `business_profile`.
- **Hệ quả:** nghiệp vụ luôn hỏi chính sách tại ngày chứng từ, không đọc một giá trị toàn cục.

## ADR-022 · Phạm vi thiết lập nghiệp vụ theo trả lời của chủ dự án (2026-12-05)

Theo trả lời Q1–Q5 cho tài liệu phân tích thiết lập nghiệp vụ:

1. Chỉ bốn phương pháp tính giá xuất kho: bình quân cuối kỳ, bình quân tức thời, nhập trước xuất trước, đích danh.
2. Cho phép chọn phương pháp riêng cho từng vật tư (phạm vi "theo từng vật tư"); giá trị chung là mặc định.
3. Đợt 1 chỉ hạch toán bằng VND.
4. Đúng bốn lĩnh vực: Thương mại, Dịch vụ, Sản xuất, Xây lắp; không có "Khác". Phân hệ hiển thị theo lĩnh vực.
5. Tỷ lệ % GTGT trực tiếp trên doanh thu là danh mục người dùng tự khai báo theo nhóm ngành nghề và nghiệp vụ (mã, tên, tỷ lệ, hiệu lực); ứng dụng không nạp sẵn tỷ lệ nào.

## ADR-023 · TT99 không có phương pháp kiểm kê định kỳ (2026-12-05)

Chủ dự án xác nhận: Thông tư 99/2025/TT-BTC bỏ cơ chế hạch toán kiểm kê định kỳ gắn với TK 611 và TK 631; doanh nghiệp áp dụng TT99 ghi nhận hàng tồn kho và giá thành trực tiếp trên các tài khoản hàng tồn kho và chi phí. Vì vậy bộ dữ liệu TT99 chỉ có phương pháp kê khai thường xuyên (`PolicyRules.IsInventorySystemAllowed`). TT133 và TT200 vẫn cho chọn cả hai.

## ADR-024 · Đăng ký `IRegimeCatalog` bằng factory (2026-12-05)

`BuiltInRegimeCatalog` có thêm constructor nhận `IEnumerable<RegimePackage>` để test. Container DI của Microsoft chọn constructor nhiều tham số nhất mà nó giải được, và luôn giải được `IEnumerable<T>` (rỗng), nên đăng ký kiểu sẽ cho ra danh mục rỗng. Vì vậy đăng ký bằng factory `_ => new BuiltInRegimeCatalog()`.

## ADR-025 · Mã đối tượng: số lấy khi lưu, khóa dòng `code_sequence` (2026-12-05)

Form chỉ hiện mã gợi ý; nếu người dùng giữ nguyên, số thật được lấy khi lưu trong transaction có `SELECT … FOR UPDATE` trên dòng `code_sequence`, bỏ qua các mã đã có. Hai người lưu cùng lúc nhận hai số khác nhau (test 12 lần lưu song song). Mã gõ tay chỉ đẩy số tiếp theo khi đúng mẫu tiền tố. Cột `code_normalized` (chữ hoa) có unique index để mã duy nhất không phân biệt hoa thường.

## ADR-026 · Tham chiếu đối tượng qua nguồn đăng ký (2026-12-05)

Chưa có bảng chứng từ nên `IPartnerUsageChecker` cộng số đếm từ các `IPartnerReferenceSource` đăng ký trong DI; phân hệ sau tự thêm nguồn. Gộp đối tượng dùng `ReassignAsync` của cùng các nguồn. Không dùng khóa ngoại tổng quát để mỗi phân hệ giữ quyền quyết định cách đếm.

## ADR-027 · Nhập Excel tất cả hoặc không (2026-12-05)

Nhập danh mục kiểm tra mọi dòng; còn một dòng lỗi thì không ghi dòng nào và trả file báo cáo lỗi (cột "Lỗi / cảnh báo"). Trùng MST là cảnh báo, không chặn. Mã trống thì tự sinh; mã đã có thì cập nhật đối tượng và thêm vai trò. Lý do: tránh nhập dở dang khó dọn; người dùng sửa file rồi nhập lại.

## ADR-028 · Quyết định của chủ dự án sau P4 (2026-12-05)

1. **Số kiểm tra MST** (`TaxCodeChecksum`): giữ hàm theo công thức phổ biến (trọng số 31, 29, 23, 19, 17, 13, 7, 5, 3; số kiểm tra = 10 − tổng mod 11) và test của nó, nhưng **không** gọi trong luồng validate (form, nhập Excel, kiểm tra trùng) để dễ test nhanh. Chỉ kiểm tra định dạng.
2. **TK công nợ mặc định của vai trò Nhân viên là 334.** Áp dụng ở `EffectiveRoleSettings` và view `v_partner_role_effective` (migration `EmployeeDefaultAccount`).
3. **Danh mục đơn vị hành chính và ngân hàng** lấy từ hai file JSON chủ dự án đặt trong `docs/`. File được nhúng vào Infrastructure và nạp vào master khi bảng trống; DevTool nạp file mới. File hành chính là bản chụp đầy đủ nên đơn vị vắng mặt trong file mới bị đóng hiệu lực. 50 chi nhánh ngân hàng nước ngoài không có mã nên chưa nạp.

## ADR-029 · Gom nhóm theo nhóm trực tiếp, không kế thừa theo nhóm cha (2026-12-05)

Giá trị mặc định chỉ lấy từ nhóm mà đối tượng thuộc trực tiếp, không đi lên nhóm cha. Nhóm con được điền sẵn mặc định của nhóm cha khi tạo. Lọc danh sách theo một nhóm thì gồm cả đối tượng của các nhóm con.

## ADR-030 · Gom "Danh mục" thành trang hub và bảng `catalog_item` dùng chung (2026-12-06)

- **Bối cảnh:** Danh mục gồm nhiều loại (đối tượng, vật tư, tài khoản, chi phí, ngân hàng, tài sản, thuế, tiền lương, khác); đưa toàn bộ lên sidebar làm menu chính quá dài.
- **Quyết định:** Đưa một mục "Danh mục" vào nhóm "Báo cáo & hệ thống" mở `CatalogHub` (các nhóm thẻ theo lĩnh vực của bộ dữ liệu). Các danh mục đã có màn hình riêng (`customers`, `suppliers`, `employees`, `partner-groups`, `accounts`) vẫn mở màn hình chuyên biệt của mình; 22 danh mục còn lại dùng chung `GenericCatalogPage` và bảng `catalog_item` (kiểm quyền `Catalog.View` / `Catalog.Manage`, không nạp sẵn dữ liệu pháp lý). Mọi danh mục con ẩn khỏi sidebar/menu (`ShowInSidebar = false`, `ShowInMenu = false`) nhưng vẫn tìm được qua Ctrl+K.
- **Hệ quả:** Khi xây dựng phân hệ chứng từ/báo cáo chuyên sâu về sau (như Kho, TSCĐ, Ngân hàng), từng danh mục có thể chuyển sang bảng và màn hình riêng mà không phải thay đổi cấu trúc điều hướng của shell.

## ADR-031 · Tích hợp tra cứu MST qua Casso Open Platform (`open.casso.vn`) (2026-12-06)

- **Bối cảnh:** Cần thay thế `StubTaxCodeLookupService` bằng dịch vụ tra cứu MST thực tế từ `open.casso.vn/api-tra-cuu-mst` (`POST /oauth/token` lấy JWT, `GET /idkit/v1/business/{taxCode}`).
- **Quyết định:**
  1. `CassoTaxCodeLookupService` đọc `SLINEBOOK_CASSO_APP_ID` và `SLINEBOOK_CASSO_APP_SECRET` từ biến môi trường (Process hoặc Windows User), không lưu secret trong repo hay log, cache JWT token và kết quả tra cứu 15 phút trong bộ nhớ.
  2. Gắn tra cứu MST cho cả màn hình thêm/sửa đối tượng (`PartnerForm`) và hộp thoại thêm doanh nghiệp (`CreateCompanyWindow`).
  3. Khi biểu mẫu đã có tên/địa chỉ khác với dữ liệu tra cứu, luôn hỏi xác nhận trước khi ghi đè.
- **Hệ quả:** Người dùng có thể thiết lập hai biến môi trường trên máy mà không cần sửa mã nguồn; hệ thống xử lý rõ các mã lỗi `401` (refresh token 1 lần), `404` và `429`.

## ADR-032 · Mô hình chứng từ: dòng hạch toán là cặp đối ứng, sổ cái lưu TK đối ứng (2026-12-06)

- **Bối cảnh:** cần đúng Nhật ký chung, Sổ cái, sổ chi tiết 111/112/131/331 và tránh bút toán nhiều Nợ nhiều Có không rõ cặp.
- **Quyết định:** mỗi `voucher_line` có một TK Nợ và một TK Có; ghi sổ sinh hai dòng `ledger_entry`, mỗi dòng có `counter_account_id`. Hóa đơn có thuế sinh một dòng tiền hàng và một dòng thuế. Chứng từ có thể có dòng thuế (`vat_line`) hỗ trợ nhiều thuế suất và sửa tay tiền thuế, dòng kho (`inventory_line`, đợt 4). Chừa `currency_code` (VND) và `exchange_rate` (1). Số dư đầu kỳ là `ledger_entry` một bên (`is_opening`). Chi tiết: [VOUCHER_DESIGN.md](VOUCHER_DESIGN.md).

## ADR-033 · Thanh toán ngay đi qua công nợ, tự sinh phiếu thu/chi và gạch nợ (2026-12-06, quyết định D1)

Hóa đơn mua, bán luôn hạch toán qua `331`/`131`. Khi chọn thanh toán ngay, hệ thống sinh phiếu chi/thu hoặc báo nợ/báo có liên kết (`parent_voucher_id`) và gạch nợ 100% (`settlement.kind = AutoImmediate`). Lý do: công nợ đầy đủ theo đối tượng, có chứng từ để in và lên sổ quỹ, sổ ngân hàng.

## ADR-034 · Gộp kho vào chứng từ, TK chi phí mặc định theo lĩnh vực (2026-12-06, D2)

Phiếu nhập/xuất kho gộp vào chứng từ mua/bán hàng hóa, có tùy chọn "Không qua kho" cho dịch vụ và chi phí. TK chi phí mặc định: Thương mại, Dịch vụ: bán hàng `641` (TT133: `6421`), quản lý `642` (TT133: `6422`), giá vốn dịch vụ chọn `154` hoặc `632`. Sản xuất, Xây lắp: `154` (TT133) hoặc `621`/`622`/`627` kết chuyển `154` (TT200, TT99). Sửa được trên từng dòng.

## ADR-035 · Ba ngày trên chứng từ (2026-12-06, D3)

Ngày chứng từ, ngày hạch toán, ngày hóa đơn. Chính sách kế toán và khóa sổ theo ngày hạch toán. Kỳ kê khai thuế theo ngày hóa đơn, cho chọn lại khi hóa đơn về muộn.

## ADR-036 · Thuế đầu vào: cờ "Được khấu trừ" do người dùng chọn (2026-12-06, D4)

Bỏ tích thì cộng thuế vào giá trị hàng hoặc chi phí (`156`/`6xx`) và không ghi `1331`/`1332`. Không mã hóa ngưỡng thanh toán hay quy tắc phân bổ.

## ADR-037 · Vai trò TK theo chế độ; TT99 giữ bản chất như TT200 (2026-12-06, D5, D7, D9, D10)

- Bộ sinh bút toán dùng vai trò TK, map sang số TK theo chế độ (tệp `posting_roles` trong gói chế độ), doanh nghiệp ghi đè bằng TK chi tiết tự mở.
- TT99 giữ bản chất hạch toán như TT200 cho `3387` (Doanh thu chờ phân bổ) và `242` (Chi phí chờ phân bổ), không có `611`/`631`; doanh nghiệp tự mở TK chi tiết dưới `511`, `521`, `641`, `642`, `156`.
- Chi phí mua hàng tính thẳng vào giá nhập kho của dòng hàng; hoãn theo dõi riêng `1562` và phân bổ cuối kỳ.
- Phí ngân hàng mặc định `642` (`6422` ở TT133; `642`/`6428` ở TT200, TT99), sửa được trên dòng.
- Giảm trừ doanh thu theo workbook: TT133 ghi thẳng `511`, TT200 và TT99 dùng `521`/`521x`.

## ADR-038 · Thuế GTGT trực tiếp theo nhóm tỷ lệ (2026-12-06, D6)

Trong kỳ ghi `Nợ 131/111/112 / Có 511` (giá đã gồm thuế). Mỗi dòng bán gắn nhóm tỷ lệ từ danh mục `vat_direct_rate` do người dùng khai báo, nhiều nhóm trên một hóa đơn. Cuối kỳ tổng hợp theo nhóm và sinh chứng từ `Nợ 511 / Có 33311` với thuế = doanh thu × tỷ lệ %.

## ADR-039 · Gạch nợ, ứng trước, bù trừ (2026-12-06, D8, D10)

Gạch nợ chọn tay trên lưới, có nút gợi ý FIFO (hóa đơn cũ nhất trước). Đối trừ ứng trước/trả trước (dư Có 131, dư Nợ 331) vào hóa đơn mới không sinh bút toán. Không ép lập hóa đơn khi nhận tiền trước. Bù trừ công nợ đợt đầu chỉ cặp `131` và `331` cùng đối tượng, có số và ngày biên bản.

## ADR-040 · Cảnh báo hạn mức, kết chuyển thuế cuối kỳ, hoãn (2026-12-06, D11, D12 và yêu cầu bổ sung)

Vượt hạn mức nợ hoặc quá hạn nợ của khách hàng: cảnh báo và yêu cầu xác nhận khi ghi sổ, không chặn cứng (cách tính: ADR-073). Kết chuyển thuế cuối kỳ: `Nợ 33311 / Có 1331, 1332`. Hoãn: ngoại tệ, nhập khẩu, dự phòng và xóa nợ khó đòi.

## ADR-041 · Ghi sổ vào TK lá; tài khoản ngân hàng gắn 1-1 với TK kế toán (2026-12-06, đã duyệt)

- **Bối cảnh:** doanh nghiệp mở TK con (ví dụ dưới 1121) để theo dõi từng tài khoản ngân hàng; danh mục cần gắn mỗi tài khoản ngân hàng với TK kế toán tương ứng.
- **Quyết định:** chỉ ghi sổ vào TK lá; thêm TK con vào TK đã có phát sinh thì bị chặn cho tới khi có công cụ chuyển số dư; vai trò TK trỏ vào TK có con thì dòng bắt buộc chọn TK con; `bank_account` gắn 1-1 với một TK lá dưới 112 và có tùy chọn tự tạo TK con; chứng từ ngân hàng chọn tài khoản ngân hàng, TK 112x suy ra từ đó; `voucher_line` và `ledger_entry` mang `bank_account_id`. Chi tiết: VOUCHER_DESIGN.md mục 1a.
- **Bảng map vai trò TK (duyệt 2026-12-06):** mặc định theo [POSTING_ROLES.md](POSTING_ROLES.md), nạp từ `src/SlineBook.Regimes/PostingRoles/posting_roles.json`. TSCĐ mặc định 211 và chọn TK con theo loại; chi phí TT200 mặc định 641, 642 rồi chọn TK con trên dòng; TT99 mặc định TK cấp 1 vì cấp 2 là "doanh nghiệp tự chi tiết"; phí ngân hàng TT99 mặc định 642 cho tới khi doanh nghiệp mở 6428. `RevenueDeduction` tách thành `RevenueDiscount`, `RevenueReturns`, `RevenueAllowance`.

## ADR-042 · Sidebar 10 mục, workspace có sub-tab (2026-12-07, theo mockup NavigationRedesign)
Sidebar rút từ 26 mục phẳng còn 10 mục phân hệ: Tổng quan, Tiền mặt, Tiền gửi, Tổng hợp & Công nợ, Mua hàng, Bán hàng, Kho (ẩn theo lĩnh vực), Báo cáo & Sổ sách, Danh mục và Thiết lập & Đầu kỳ (ghim đáy); Thuế, TSCĐ, CCDC, Lương, Giá thành gom vào nhóm "Phân hệ mở rộng" thu gọn mặc định. Mô hình: `ModuleDefinition.ParentId` đưa module con thành sub-tab của workspace (component `ModuleWorkspace`); mọi module giữ nguyên `Id`, nên Ctrl+K, menu và link cũ vẫn mở được, khi đó mở tab workspace cha và chọn sub-tab tương ứng (`IShellService.SubTabRequested` khi tab đã mở). Workspace mà mọi sub-tab đều bị ẩn (thiếu quyền, sai lĩnh vực) cũng bị ẩn. Sidebar thu gọn được (chỉ icon); nút "Lập chứng từ nhanh" mở form chứng từ trống (`QuickCreate`). Chưa làm: sub-tab Sổ quỹ / Sổ tiền gửi / Chuyển tiền nội bộ / Khóa sổ & Kết chuyển và "Hệ thống & Quyền" (chưa có màn hình tương ứng), sẽ bổ sung khi có.

## ADR-043 · Thêm/sửa bản ghi bằng dialog, không mở tab (2026-12-07)
Chứng từ (thêm mới và mở chứng từ có sẵn) mở trong `SbDialog` trên danh sách, như đối tượng. Lập chứng từ nhanh mở danh sách và nhờ nó bật dialog qua `NewRecordBroker`. Quy tắc chung: PROJECT_OVERVIEW §4 mục 13.
## ADR-044 · Dòng thuế GTGT `vat_line` (2026-12-07, bước 8.1)
- **Quyết định:** mỗi chứng từ có danh sách `vat_line` (bảng `vat_line`, migration `VatLines`), mỗi dòng là một thuế suất của hóa đơn: hướng (đầu vào/đầu ra), ký hiệu, số, ngày hóa đơn, MST đối tác, tiền hàng, thuế suất, tiền thuế, cờ sửa tay, cờ được khấu trừ, kỳ kê khai, nhóm tỷ lệ trực tiếp. Dòng hạch toán loại `Tax` nối với dòng thuế qua `voucher_line.vat_line_id` (xóa dòng thuế thì để trống, không xóa dòng hạch toán).
- **Tiền thuế** = tiền hàng × thuế suất, làm tròn theo `MoneyRounding.PercentOf` (làm tròn xa số 0, VND không có số lẻ) trừ khi người dùng bật "sửa tay" để khớp hóa đơn. Thuế suất là dữ liệu người dùng nhập, không nạp sẵn (quy tắc 3); ràng buộc chỉ cho 0 đến 100%.
- **Lưu như dòng hạch toán:** `Voucher.ReplaceLines(lines, vatLines)` thay toàn bộ cả hai tập; `SaveVoucherCommand.VatLines` và `VoucherDto.VatLines` là tham số tùy chọn nên form cũ không đổi. Dòng hạch toán trỏ vào dòng thuế bằng `VatLineNo` (số thứ tự bắt đầu từ 1).
- **Kỳ kê khai:** đã chốt ở ADR-045.
- **UI:** `VatLinesEditor` (lưới dòng thuế dùng `SbNumberInput`, `SbDateInput`) chưa gắn vào form nào; bước 8.2 gắn vào hóa đơn mua và bán.
## ADR-045 · Kỳ kê khai VAT theo chính sách; hóa đơn mua/bán và phiếu tự sinh (2026-12-07, bước 8.2)
- **Kỳ kê khai (chủ dự án chốt 2026-12-07):** tháng hay quý là chính sách `VatFilingPeriod` của từng bộ dữ liệu (đã có, chỉ đổi được vào ngày đầu năm tài chính). Đầu kỳ của một dòng thuế mặc định suy ra từ **ngày hạch toán** (`VatFilingPeriods.StartOf`: mùng 1 của tháng hoặc của quý dương lịch) và người dùng sửa tay được, vì thuế đầu vào có thể kê khai bổ sung ở kỳ sau. Quý xác định theo năm dương lịch (chủ dự án chốt 2026-12-07).
- **Hóa đơn mua và bán** (`SaveInvoiceCommand`): người dùng nhập dòng hàng (TK chi phí/tài sản hoặc TK doanh thu, số tiền chưa thuế) và dòng thuế; hệ thống sinh dòng hạch toán. Mua: `Nợ TK dòng / Có 331`, `Nợ 133x / Có 331` cho từng dòng thuế; bán: `Nợ 131 / Có TK doanh thu`, `Nợ 131 / Có 3331`. TK 331, 131, 133x, 3331 lấy theo vai trò TK (`PostingAccountResolver`: ghi đè của bộ dữ liệu, rồi mặc định của chế độ); vai trò trỏ vào TK có con thì báo lỗi và yêu cầu khai báo TK lá. Hóa đơn mua TSCĐ dùng vai trò `VatInputFixedAsset`. Tổng tiền hàng của các dòng thuế phải bằng tổng tiền hàng của hóa đơn, loại thuế phải khớp loại hóa đơn.
- **Thuế đầu vào không được khấu trừ (chủ dự án chốt 2026-12-07):** hạch toán vào chi phí, Nợ cùng TK với dòng hàng đầu tiên của hóa đơn.
- **Thanh toán ngay (D1, ADR-033):** hóa đơn luôn đi qua 331/131 trước. Khi có thanh toán ngay, mỗi lần lưu hóa đơn sinh lại một phiếu thu/chi nháp (`CashReceipt`, `CashPayment`, `BankCredit`, `BankDebit`; giữ số cũ nếu loại không đổi), gắn `parent_voucher_id`, `is_auto_generated`; không sửa riêng được. Ghi sổ hóa đơn thì ghi sổ luôn phiếu và tạo `settlement` loại `AutoImmediate` (gạch từ dòng nợ cũ nhất của hóa đơn). Bỏ ghi sổ hóa đơn thì bỏ ghi sổ phiếu và xóa các gạch nợ tự động; xóa hóa đơn nháp thì xóa cả phiếu nháp.
- **Kỹ thuật:** `SaveVoucherHandler.StageAsync` tách ra để hóa đơn lưu hóa đơn và phiếu trong một giao dịch; bộ kiểm ghi sổ không còn chặn `PaymentMethod` khác `None` cho hai loại hóa đơn. Giao diện: `InvoiceForm` mở trong dialog của danh sách (quy tắc 13), hai mục mới "Hóa đơn mua hàng" và "Hóa đơn bán hàng" là sub-tab của workspace Mua hàng và Bán hàng.
## ADR-046 · Giảm giá, trả lại hàng, chiết khấu thanh toán (2026-12-07, bước 8.3)
- **Hai loại chứng từ mới** `PurchaseAdjustment` (số GM) và `SalesAdjustment` (số GB), migration `Adjustments` (cột `voucher.adjustment_kind`, hai dãy số). Gắn hóa đơn gốc đã ghi sổ bằng `parent_voucher_id` (`is_auto_generated = false`); lý do: chiết khấu thương mại, hàng trả lại, giảm giá. Số tiền nhập dương, loại chứng từ quyết định chiều giảm.
- **Định khoản (M9, B7):** mua: `Nợ 331 / Có TK hàng, chi phí`, `Nợ 331 / Có 133x` (thuế không khấu trừ giảm từ chi phí); bán: `Nợ TK giảm trừ / Có 131`, `Nợ 3331 / Có 131`. TK giảm trừ theo vai trò `RevenueDiscount`, `RevenueReturns`, `RevenueAllowance` (TT133 ghi 511: nếu 511 có TK con thì dùng đúng TK con của hóa đơn gốc).
- **Công nợ:** ghi sổ thì tự gạch vào phần còn nợ của hóa đơn gốc (`settlement` loại `Adjustment`), bỏ ghi sổ thì gỡ. Phần vượt số còn nợ (hóa đơn đã trả) để treo trên đối tượng; nhà cung cấp hoặc khách hoàn tiền thì lập phiếu thu/chi thường rồi gạch. Tổng giảm trừ không vượt giá trị hóa đơn gốc.
- **Chiết khấu thanh toán (M10, B8):** nút trên lưới gạch nợ, ghi sổ ngay một chứng từ nghiệp vụ khác `Nợ 331 / Có 515` hoặc `Nợ 635 / Có 131` và gạch vào khoản nợ đã chọn (loại `PaymentDiscount`). Muốn hủy: bỏ gạch, rồi bỏ ghi sổ và xóa chứng từ.
- **Chưa làm:** trả lại hàng kèm nhập/xuất kho và giá vốn (đợt 9).
## ADR-047 · Hoãn thuế GTGT trực tiếp; kết chuyển thuế GTGT cuối kỳ (2026-12-07, bước 8.5)
- **Hoãn 8.4 (chủ dự án, 2026-12-07):** nghiệp vụ thuế GTGT trực tiếp (nhóm tỷ lệ trên dòng bán, chứng từ cuối kỳ) làm sau. Hệ quả: hóa đơn mua và bán hiện luôn hạch toán theo phương pháp khấu trừ, kể cả bộ dữ liệu khai báo trực tiếp (M11, B6 chưa có); chưa nên dùng hóa đơn cho đơn vị trực tiếp (từ ADR-073 khi ghi sổ có cảnh báo).
- **Kết chuyển:** màn hình "Kết chuyển thuế GTGT" (workspace Tổng hợp). Kỳ là tháng hoặc quý theo chính sách; số kết chuyển = số nhỏ hơn giữa dư Nợ 133x và dư Có 3331 tại ngày cuối kỳ (gồm số còn khấu trừ từ kỳ trước), trừ 1331 trước rồi 1332. Chứng từ `VatClosing` ghi sổ ngay, ngày cuối kỳ.
- Mỗi kỳ một chứng từ; đã kết chuyển kỳ sau thì không kết chuyển lại kỳ trước. Đơn vị trực tiếp bị từ chối. Hóa đơn ghi bổ sung vào kỳ đã kết chuyển không tự cập nhật: hủy chứng từ rồi kết chuyển lại.
- Số kết chuyển tính theo số dư tài khoản, không theo `filing_period_start` của dòng thuế; thuế đầu vào kê khai bổ sung ở kỳ sau vẫn nằm trong số dư của kỳ hạch toán.
## ADR-048 · Báo cáo thuế và công nợ (2026-12-07, bước 8.6)
- **Bảng kê mua vào, bán ra:** dòng thuế của chứng từ đã ghi sổ, lọc theo `filing_period_start`; giảm trừ ghi số âm; cộng theo thuế suất. Đây là bảng kê để đối chiếu, **chưa** theo mẫu tờ khai nào (mẫu biểu pháp lý cần chủ dự án cung cấp).
- **Tuổi nợ:** phần chưa gạch của từng khoản nợ 131/331 tại ngày chọn, chia 0–30, 31–60, 61–90, trên 90 ngày kể từ ngày hóa đơn (số dư đầu kỳ dùng ngày hóa đơn gốc); "quá hạn" theo số ngày được nợ của đối tượng, chưa khai báo thì không tính. Khoản trả trước chưa đối trừ tách cột riêng để cột số dư khớp sổ cái. Các mốc ngày là mặc định, chủ dự án đổi được.
- **Đối chiếu công nợ:** dư đầu, tăng, giảm, dư cuối theo đối tượng; chi tiết từng dòng xem ở sổ chi tiết tài khoản. Chưa có mẫu biên bản đối chiếu để in và chưa xuất Excel.

## ADR-049 · Xuất Excel và biên bản đối chiếu công nợ (2026-12-09, bước 8.6)
- Bảng kê, tuổi nợ, đối chiếu công nợ xuất Excel đúng các cột trên màn hình (ClosedXML).
- Biên bản đối chiếu công nợ dùng mẫu do SlineBook tự thiết kế, chủ dự án đã duyệt; không phải mẫu theo quy định. Liệt kê từng chứng từ trong kỳ; người đại diện và chức vụ để trống để ghi tay. Thay cho ghi chú "chưa có mẫu biên bản" ở ADR-048.

## ADR-050 · Kết chuyển lãi lỗ (2026-12-09, D1–D4)

- Một chứng từ `ProfitClosing` mỗi lần, ghi ngày cuối kỳ: 521 → 511 (TT200, TT99), rồi doanh thu, thu nhập và chi phí → 911, rồi 911 → 4212. TT99 làm như TT200.
- Kết chuyển theo số dư từng TK chi tiết tính đến ngày cuối kỳ. Khoản giảm trừ trừ lần lượt vào các TK 511 có doanh thu theo thứ tự số hiệu.
- Không tự kết chuyển 621, 622, 623, 627, 611 và không tự tính thuế TNDN.
- Đã kết chuyển ngày bằng hoặc sau thì không kết chuyển lại; hủy từ chứng từ mới nhất.
- Đầu năm tài chính có nút riêng chuyển 4212 → 4211 (chứng từ `ProfitCarryForward`).

## ADR-051 · Khóa sổ (2026-12-09, D5)

- Một ngày khóa sổ cho mỗi dataset. Tiến ngày cần quyền `Period.Lock`; lùi hoặc bỏ khóa cần `Period.Unlock` và lý do.
- Chặn khóa khi còn chứng từ lưu tạm đến ngày khóa hoặc sổ cái lệch Nợ/Có. Chỉ cảnh báo: thuế GTGT chưa bù trừ, TK loại 5 đến 9 còn số dư, 611, 62x, 631 còn số dư.
- Mọi lần khóa, mở lưu vào `period_lock_change`.

## ADR-052 · Bảng cân đối số phát sinh (2026-12-09, D6)

- Sáu cột đầu kỳ, phát sinh, cuối kỳ (Nợ/Có) cho khoảng ngày bất kỳ. TK cha cộng từ TK con; tổng cộng chỉ cộng cấp 1.
- Checkbox "Hiển thị số dư 2 bên" (mặc định bật): TK lưỡng tính tách dư Nợ và dư Có theo từng đối tượng; tắt thì bù trừ.
- Bút toán số dư đầu kỳ luôn nằm ở cột đầu kỳ, cả trên sổ chi tiết tài khoản.

## ADR-053 · Nối kho, đợt 3A (2026-12-10)
Chủ dự án duyệt kế hoạch 7 điểm; riêng điểm 4 mặc định chặn xuất quá tồn và có thiết lập để chỉ cảnh báo.
- **Dữ liệu:** `voucher_line.warehouse_id` (có kho = qua kho), `stock_movement` (sinh khi ghi sổ, xóa khi bỏ ghi sổ), `opening_stock`, `business_profile.allow_negative_stock`. Kho là danh mục chung `warehouses`.
- **Giá vốn:** dòng `Cost` (Nợ 632 / Có TK kho) trên chính chứng từ bán, do bộ tính giá ghi và viết lại. Bình quân theo từng mã hàng trong từng kho.
- **Bình quân tức thời:** ghi, bỏ ghi chứng từ ngày cũ thì tính lại các phiếu xuất sau đó, trừ kỳ đã khóa sổ. **Bình quân cuối kỳ:** giá tạm khi ghi sổ, nút "Tính giá xuất kho" chốt theo tháng.
- Giá nhập gồm cả thuế GTGT không được khấu trừ (ADR-045). Phiếu xuất ghi Có TK kho của lần nhập gần nhất.
- Bỏ ghi sổ không bị chặn vì tồn âm; chỉ chặn (hoặc cảnh báo) khi ghi sổ chứng từ xuất.
- **Chưa làm:** trả lại, giảm giá có kho (3B, đã làm ở ADR-070, ADR-071, ADR-072); xuất dùng, chuyển kho, FIFO, đích danh, kiểm kê định kỳ (3C). Xuất dùng và nhập xuất kho khác đã làm ở ADR-074 (3C-1), chuyển kho ở ADR-075 (3C-2).

## ADR-054 · Chiết khấu trên dòng chứng từ mua, bán (2026-12-10)
- Chủ dự án chốt: nhập "% CK" hoặc "Tiền CK" theo dòng; ghi thẳng giá sau chiết khấu vào doanh thu, giá mua hoặc chi phí, không dùng TK 521; thuế GTGT và giá nhập kho tính trên tiền sau chiết khấu.
- `voucher_line.amount` là số sau chiết khấu, thêm `discount_rate`, `discount_amount` để hiển thị. Chiết khấu phải nhỏ hơn thành tiền.
- Chưa làm: chiết khấu tổng cả hóa đơn.

## ADR-055 · Loại thuế KCT, KKKNT trên dòng thuế GTGT (2026-12-10, D2)
- Chủ dự án duyệt: `vat_line.category` (`Rate`, `Exempt` = KCT, `NotDeclared` = KKKNT). Dòng KCT, KKKNT có thuế suất 0 và tiền thuế 0 (ràng buộc `ck_vat_line_category`).
- Bảng kê hóa đơn hiện chữ `KCT`, `KKKNT` ở cột thuế suất và cộng riêng theo từng loại, không lẫn với 0%.

## ADR-056 · Hộp thư hóa đơn điện tử, đợt N1 (2026-12-10, D1, D3, D11)
- Chủ dự án chốt: làm XML trước (nhận cả ZIP chứa XML), PDF để giai đoạn sau, tệp gốc lưu trong cơ sở dữ liệu của bộ dữ liệu.
- Bảng `einvoice`, `einvoice_line`, `einvoice_tax`, `einvoice_file`. Chống trùng theo chiều, MST người bán, mẫu số, ký hiệu, số (bỏ số 0 đầu). Chỉ nhận hóa đơn có MST người mua trùng MST đơn vị.
- Kiểm tra khi nạp: lệch tổng (cho phép 2 đồng), thay thế, điều chỉnh, bị thay thế, ngoại tệ, dòng 0 đồng, phí, thuế suất lạ; hiển thị cảnh báo, không chặn. Hóa đơn đã nhập tay (cùng MST, số, ngày) được đánh dấu.
- Đọc XML: cấm DTD, giới hạn kích thước; chưa xác minh chữ ký số. Thẻ hóa đơn liên quan rỗng không được coi là thay thế, điều chỉnh.
- Chưa tạo bảng `import_batch` như bản phân tích: người và giờ nạp đã có trong cột audit của `einvoice`. Bảng ghi nhớ khớp hàng, liên kết chứng từ làm ở đợt N2.
- Quyết định đã chốt cho N2 (D5–D10, D13) nằm trong tài liệu phân tích, ghi ADR khi làm.

## ADR-057 · Sinh chứng từ mua nháp từ hộp thư hóa đơn, đợt N2 (2026-12-10, D5, D7, D8, D9, D10, D13)
- Chủ dự án chốt: chỉ sinh nháp; đối tượng có MST được chọn sẵn để tạo, mặt hàng luôn phải duyệt; ĐVT khác nhau dùng hệ số quy đổi; khuyến mại và dòng 0 đồng bỏ qua kèm cảnh báo; thay thế, điều chỉnh nhập tay; cho gộp cả hóa đơn thành một dòng và ghi nhớ.
- Hóa đơn lệch tổng, ngoại tệ, có phí, thuế suất lạ cũng chưa sinh tự động.
- Số tiền lấy theo hóa đơn, không tính lại từ số lượng × đơn giá; chênh lệch làm tròn dồn vào dòng lớn nhất. Dòng chiết khấu riêng trừ vào dòng trước đó cùng thuế suất (cột Tiền CK). Tiền thuế theo hóa đơn, bật "sửa tay" khi khác phép tính.
- Mỗi nhóm hàng hóa, dịch vụ, TSCĐ một chứng từ; nhóm suy ra từ loại mặt hàng và TK Nợ. Chứng từ dịch vụ chỉ nhận mặt hàng loại dịch vụ.
- Khớp đối tượng: ghi nhớ theo MST, rồi MST trùng đúng một; trùng nhiều hoặc chỉ trùng 10 số đầu thì người dùng chọn. Khớp hàng: ghi nhớ theo mã người bán, rồi theo tên (cùng ĐVT), rồi tên trùng hoàn toàn; tên gần giống chỉ gợi ý.
- Bảng `item_mapping`, `partner_import_default`, `einvoice_voucher`. Đối tượng, mặt hàng, chứng từ, liên kết và ghi nhớ lưu trong một giao dịch (`SaveInvoiceHandler.SaveInTransactionAsync`). Xóa chứng từ nháp thì hóa đơn trở lại chờ xử lý.
- Chưa làm: màn hình quản lý các dòng ghi nhớ (đợt N3).

## ADR-058 · Hóa đơn bán ra, lập hàng loạt, quản lý ghi nhớ, đợt N3 (2026-12-10, D6, D9)
- Chiều hóa đơn suy từ MST đơn vị: là người mua thì mua vào, là người bán thì bán ra. Hộp thư bán ra là mô-đun riêng dưới Bán hàng, dùng chung trang `EInvoiceInbox`.
- Khách không có MST dùng chung một đối tượng "Khách lẻ" (D6), ghi nhớ bằng `partner_import_default` với MST quy ước `*`; tên người mua nằm trong diễn giải.
- Chứng từ bán: nhóm hàng hóa/dịch vụ theo loại mặt hàng, rồi theo TK doanh thu (5111, 5112 là hàng; 5113 là dịch vụ); TK dùng chung thì theo ô "là dịch vụ", được ghi nhớ theo đối tượng.
- Lập hàng loạt chỉ nhận hóa đơn không cần quyết định gì: đối tượng khớp chắc (hoặc tạo mới theo MST khi người dùng tick), mọi dòng đã ghi nhớ hoặc trùng mã hàng, không có dòng 0 đồng, kỳ chưa khóa. Mỗi hóa đơn một giao dịch; hóa đơn bị bỏ qua có nêu lý do. Vẫn chỉ sinh nháp (D9).
- Trang "Ghi nhớ khớp hóa đơn": xem, sửa mặt hàng/tài khoản/hệ số, xóa; xóa chỉ làm lần sau phải chọn lại, không đụng chứng từ đã lập.

## ADR-059 · Nhập hóa đơn từ bảng kê Excel của SlineEtax (2026-12-10)
- Chủ dự án duyệt: Excel là nguồn thứ hai của hộp thư hóa đơn, dùng chung phần khớp và lập chứng từ. Thay cho "gói trao đổi" SlineEtax dự tính ở D4. Đọc bằng ClosedXML đã có, không thêm gói.
- Đọc theo tên cột ở 4 sheet `DauVao_*`, `DauRa_*`; MST đơn vị lấy ở ô đầu sheet. Excel không có mẫu số, mã hàng, địa chỉ, mã CQT: để trống, không suy đoán.
- Cùng một hóa đơn nhận theo MST người bán, ký hiệu, số; mẫu số chỉ so khi cả hai nguồn đều có. Nguồn đầy đủ hơn (XML > Excel có dòng hàng > Excel thiếu chi tiết) thay bản chưa lập chứng từ; bản đã lập chứng từ chỉ nhận thêm file XML gốc.
- Excel không phải hóa đơn gốc nên không lưu vào `einvoice_file`.
- Hóa đơn đã hủy hoặc thiếu chi tiết vẫn vào hộp thư nhưng không sinh chứng từ (thiếu chi tiết thì không biết thuế suất). Dòng chiết khấu trong Excel ghi âm, lưu dương như XML.

## ADR-060 · Tự học tài khoản khi lập chứng từ từ hóa đơn (2026-12-10)
- Chủ dự án duyệt cả ba hướng. Thứ tự điền: ghi nhớ đúng mã/tên; trùng mã hoặc tên mặt hàng trong danh mục; ghi nhớ theo tên gần giống; tài khoản thường dùng của đối tượng.
- Tên gần giống: bỏ mọi từ có chữ số và các từ chỉ kỳ (tháng, quý, năm, ngày, kỳ, đợt), cần còn ít nhất 2 từ và cùng ĐVT. Chỉ mặt hàng dịch vụ được điền sẵn; hàng hóa chỉ đưa vào gợi ý vì chữ số có thể phân biệt quy cách.
- Tài khoản thường dùng: tài khoản xuất hiện ở nhiều dòng ghi nhớ nhất của đối tượng, chưa có thì lấy tài khoản chọn lần trước.
- Mặt hàng không có tài khoản riêng lấy tài khoản theo loại mặt hàng của chế độ (cùng quy tắc với `SuggestItemAccountsQuery`).
- Gợi ý theo tên gần giống và tài khoản thường dùng có nhãn trên màn hình duyệt và không được tính là khớp chắc khi lập hàng loạt.

## ADR-061 · Hóa đơn thay thế và điều chỉnh (2026-12-10)
- Chủ dự án duyệt. Hóa đơn gốc tìm theo MST, ký hiệu, số (hộp thư, rồi dòng thuế trên chứng từ), không thấy thì người dùng chọn.
- **Điều chỉnh:** phần giảm là chứng từ GM/GB gắn chứng từ gốc đã ghi sổ; phần tăng là chứng từ mua/bán riêng; không đổi tiền thì chỉ liên kết. Hóa đơn vừa giảm vừa tăng sinh cả hai, khi ghi sổ phần giảm gạch vào gốc trước, phần còn lại gạch với chứng từ tăng.
- **Thay thế:** chứng từ gốc chưa khóa, chưa thanh toán, chưa gạch, chưa điều chỉnh thì thay bằng chứng từ nháp mới (đã ghi sổ phải xác nhận; bỏ ghi sổ, lập mới, rồi xóa cũ). Còn lại chỉ ghi chênh lệch theo từng thuế suất so với dòng thuế của chứng từ gốc.
- Thêm lý do `AdjustmentKind.Correction` (hóa đơn gốc lập sai): ghi giảm thẳng tài khoản của chứng từ gốc; kỳ kê khai mặc định là kỳ của hóa đơn gốc, lý do khác là kỳ của ngày hạch toán. Căn cứ kỳ kê khai do chủ dự án chốt, chưa đối chiếu văn bản gốc.
- Bên mua đổi được tài khoản từng dòng (632 khi hàng đã bán), có nhắc khi gốc là tài khoản tồn kho. Bên bán được nhắc kiểm tra ngày hạch toán khi giảm trừ cho hàng bán năm trước.
- Không lập hàng loạt cho các hóa đơn này.

## ADR-062 · Tải hóa đơn trực tiếp từ cổng HĐĐT (2026-12-11)
- **Bối cảnh:** hộp thư hóa đơn chỉ nhận tệp người dùng tự tải (ADR-056, ADR-059). Chủ dự án muốn lấy hóa đơn trực tiếp từ `hoadondientu.gdt.gov.vn` và tái dùng bộ giải captcha SVG của SlineEtax. Quyết định cũ "không chép bộ tự giải captcha" đã được chủ dự án bỏ ngày 2026-12-11 và đã xoá khỏi handoff `hoa-don-dien-tu.md`.
- **Phạm vi:** chỉ cổng hóa đơn. Không dùng, không port phần dichvucong/thuedientu (captcha ảnh, ONNX, OCR server). Nhờ vậy không thêm package và không tăng kích thước bản cài.
- **Nguồn dữ liệu:** luôn lấy **JSON detail** của từng hóa đơn làm nguồn chính; XML gốc chỉ gắn thêm khi cổng có. JSON detail chứa đủ trường TT78 (đã đối chiếu 9 hóa đơn thật): tiền tệ, phí, dòng hàng, tổng thuế theo thuế suất và tham chiếu hóa đơn gốc.
- **Ngày lập:** `tdlap` là thời điểm UTC. Đổi sang giờ Việt Nam rồi lấy ngày; không cắt 10 ký tự đầu (sẽ lệch một ngày và có thể sai kỳ kê khai ở cuối tháng).
- **Tệp gốc:** `EInvoiceFile` thêm `Kind` (Xml/Spreadsheet/PortalJson). Chỉ `Kind = Xml` được tính là "có tệp gốc", để bản XML về sau còn nâng cấp được bản ghi đã nhập từ JSON.
- **Credential cổng thuế:** `%APPDATA%\SlineBook\portal-credentials.json`, mật khẩu DPAPI `CurrentUser`, khoá theo công ty. Không lưu trong CSDL để không lọt vào bản sao lưu/phục hồi bộ dữ liệu.
- **Captcha:** có fallback gõ tay, chỉ bật khi ba lần liền cổng báo captcha sai; không bật khi sai thông tin đăng nhập hoặc không tải được captcha. Đã bật tay thì giữ chế độ tay cho hết lượt.
- **Không chạy tự động theo lịch.** Mỗi lượt tải dùng `HttpClient`/`CookieContainer` riêng để không lẫn phiên giữa hai đơn vị.
- **Ràng buộc:** nhịp tối thiểu 1.000 ms + jitter 0–350 ms mỗi request, cooldown theo `Retry-After` khi gặp 429; captcha sai tối đa 3 lần rồi dừng; `bad_pw`/`locked` dừng ngay; không log đáp án captcha, mật khẩu hay token; không tự chế XML từ JSON.
- **Tệp gốc:** `EInvoiceFile` thêm `Kind` (Xml/Spreadsheet/PortalJson) và `EInvoice.SourceKind`; chỉ `Kind = Xml` được tính là "có tệp gốc". JSON detail được thay thế **cả khi hóa đơn đã lập chứng từ**, vì bản mới có thể mang trạng thái mới (bị thay thế, bị điều chỉnh); số liệu đã duyệt thì không đổi. Không lưu file Excel bảng kê.
- **Lịch sử tải:** mỗi lượt tải ghi một dòng `portal_fetch_run` (kỳ, chiều, thời điểm, kết quả, số lượng, lỗi) để tra cứu về sau.
- **Hai pha:** tra xong toàn bộ danh sách trước (biết tổng số hóa đơn), rồi mới tải chi tiết/XML từng hóa đơn, nhờ vậy màn hình hiện được "đã tải / tổng" và phần trăm. Hóa đơn được nhập theo lô 200 nên hủy giữa chừng vẫn giữ phần đã nhập.
- **Thử lại:** khi có hóa đơn lỗi, nút thử lại chỉ tải lại đúng những hóa đơn đó (đăng nhập lại một lần), không tra lại danh sách.
- **Hàng đợi hóa đơn chờ:** hóa đơn danh sách trả về nhưng tải chi tiết/XML thất bại (429, 500, mất mạng, hết phiên) được ghi vào `portal_pending_invoice` (một dòng mỗi hóa đơn, `needs_detail`/`needs_xml`, số lần, lỗi cuối). Tải lại thành công thì dòng tự xóa; "cổng không có XML" không vào hàng đợi. Xóa hóa đơn khỏi hộp thư thì xóa luôn dòng chờ (tránh hóa đơn đã xóa "sống lại").
- **Trạng thái và quan hệ từ `tthai`:** 1 mới, 2 thay thế, 3 điều chỉnh, 4 bị thay thế, 5 bị điều chỉnh, 6 hủy
  (quy tắc của SlineEtax, đã đối chiếu cổng). Với 2/3, dựng quan hệ từ `khmshdgoc`/`khhdgoc`/`shdgoc`/`tdlhdgoc`;
  4 → `Replaced`, 6 → `Canceled` (không lập được chứng từ); 5 chỉ lưu trạng thái. Nhập lại cùng hạng nguồn thì chỉ
  đồng bộ trạng thái/quan hệ, **không** đụng số tiền, dòng hàng hay đối tượng.
- **Loại hóa đơn máy tính tiền** suy từ ký hiệu (ký tự thứ 4 = `M`, quy ước của cổng) và lưu lại; không đưa vào khóa
  chống trùng (khóa vẫn là chiều + MST người bán + mẫu + ký hiệu + số; MST đơn vị ngầm định theo bộ dữ liệu).
- **Giới hạn số ngày mỗi lần tra** (2026-12-24): cổng báo vượt giới hạn thì chia kỳ thành các đoạn và tra đủ từng đoạn. Một đoạn lỗi thì
  ghi lỗi kèm ngày của đoạn rồi tra tiếp; chỉ dừng danh sách đó khi hết phiên đăng nhập hoặc người dùng đóng hộp thoại captcha.
- **Menu "Quản lý hóa đơn":** một mục trên sidebar mở workspace với hai tab — "Lượt tải hóa đơn" (kỳ, thời điểm, kết quả, số lượng, lỗi) và "Hóa đơn chờ tải lại" (tải lại riêng, không tra danh sách).
- **Hệ quả:** cần migration cho `EInvoiceFile.Kind`/`EInvoice.SourceKind`, bảng `portal_fetch_run` và một hộp thoại tải trong hộp thư. Phân tích và kế hoạch: `docs/handoff/tai-hoa-don-tu-cong-thue.md`.

## ADR-063 · Phân bổ thuế GTGT đầu vào không được khấu trừ (2026-12-11)

- Thay cách cũ (dồn vào tài khoản của dòng đầu tiên, ADR-045): thuế của mỗi thuế suất ghi vào tài khoản của **các dòng chịu thuế suất đó**, theo tỷ lệ tiền hàng; phần dư làm tròn dồn vào tài khoản có tiền hàng lớn nhất. Áp dụng cho chứng từ mua và giảm trừ mua.
- Chủ dự án chốt phương án A: dòng chứng từ lưu ngầm thuế suất (`voucher_line.vat_key`: `8`, `10`, `KCT`, `KKKNT`) khi lập từ hóa đơn, giữ nguyên khi sửa. Không thêm ô nhập.
- Không dòng nào cùng thuế suất (chứng từ nhập tay, đã đổi thuế suất trong bảng thuế) thì chia cho các dòng chưa có thuế suất, nếu không có thì chia cho mọi dòng.
- Giá trị nhập kho cộng thuế cho đúng các dòng cùng thuế suất. Chứng từ cũ không đổi cho đến khi được lưu lại.

## ADR-064 · Chọn hóa đơn khi nhập chứng từ tay (2026-12-11)

- Form chứng từ mua và bán có nút **Chọn từ hóa đơn**: chọn hóa đơn đang chờ lập, form điền đối tượng, ngày, diễn giải, dòng hàng (mặt hàng, tài khoản đề xuất) và bảng thuế. Chủ dự án chốt: được chọn nhiều hóa đơn **cùng một đối tượng**; form đang nhập dở thì thêm dòng vào cuối; đối tượng chưa có thì hỏi tạo mới.
- Hóa đơn chỉ gắn với chứng từ khi **lưu**, trong cùng giao dịch (`SaveInvoiceCommand.EInvoiceIds`). Xóa hết dòng thuế của một hóa đơn thì hóa đơn đó không được gắn.
- Hóa đơn lẫn hàng hóa, dịch vụ, TSCĐ không lấy được theo cách này (dùng Lập chứng từ để tách). Lưu theo cách này chưa ghi nhớ khớp mặt hàng, tài khoản.
- Vì một chứng từ có thể mang nhiều hóa đơn: hóa đơn thay thế không được thay cả chứng từ đó, chỉ ghi chênh lệch so với phần của hóa đơn bị thay.

## ADR-065 · Nhận hóa đơn từ tiện ích Chrome (2026-12-12)

- **Bối cảnh:** khi duyệt hóa đơn trên hoadondientu bằng tiện ích InvoiceCapt, người dùng muốn gửi ngay hóa đơn đang xem vào phần mềm.
- **Kết nối:** app tự mở `http://localhost:47821` (HttpListener, không cần quyền quản trị). Mặc định tắt; bật ở danh sách hóa đơn → **Kết nối với browser**. Mỗi yêu cầu phải có mã kết nối (tạo ngẫu nhiên, lưu `%LOCALAPPDATA%\SlineBook\extension.json`) và không được đến từ trang web (kiểm `Origin`). Không chọn native messaging (thêm chương trình trung gian, registry) và URL scheme (không chứa nổi dữ liệu).
- **Nhận:** tiện ích gửi JSON chi tiết và XML/ZIP nếu có; app dùng đúng luồng nạp hóa đơn sẵn có (kiểm MST, phân mua/bán, chống trùng). Chỉ nhận vào dữ liệu đang mở, không tự chuyển đơn vị.
- **Lập chứng từ:** nút "Gửi và lập chứng từ" mở màn hình xem trước (hoặc màn hình xử lý với hóa đơn thay thế/điều chỉnh) để người dùng duyệt; không tự lưu, không tự ghi sổ.

## ADR-066 · Cấu hình tài khoản được dùng theo loại chứng từ (2026-12-12)

- **Quyết định của chủ dự án:** phiếu thu, phiếu chi, báo có, báo nợ cũng giới hạn tài khoản đối ứng như mua, bán; thêm màn hình để tự thêm bớt; một cấu hình **dùng chung cho mọi đơn vị**.
- **9 danh sách đầu số:** mua hàng hóa, tài sản cố định, dịch vụ; bán hàng hóa, dịch vụ; phiếu thu, phiếu chi, báo có, báo nợ. Mặc định nằm trong `AccountRules` (Domain). Phiếu thu chặn 511, phiếu chi chặn 15x và 21x (bán, mua trả tiền ngay thì lập chứng từ bán, mua để có thuế và kho).
- **Lưu:** bảng `system_setting` của `sline_master`, khóa `account_rule.<loại>`, chỉ lưu danh sách đã sửa; khôi phục mặc định là xóa dòng. Không cần migration.
- **Quyền:** chỉ quản trị hệ thống được sửa, vì cấu hình áp cho mọi đơn vị.
- **Áp dụng:** ô chọn tài khoản, kiểm tra khi lưu, danh mục mặt hàng và lập chứng từ từ hóa đơn điện tử đọc chung cấu hình. Chứng từ do ứng dụng tự sinh không kiểm. TK tiền giữ cố định; TK 511 (TT99) luôn dùng được cho bán hàng.
- Chứng từ cũ dùng tài khoản ngoài danh sách vẫn ghi sổ được; khi sửa và lưu lại phải đổi tài khoản.

## ADR-067 · Nhập sao kê ngân hàng, đợt S1 (2026-12-12)

- **Chủ dự án duyệt:** làm đợt S1 (nhập và xem sao kê) theo bản phân tích; phí ngân hàng được gộp VAT vào chi phí (áp dụng từ đợt sinh chứng từ).
- **Mẫu là dữ liệu:** mỗi mẫu khai báo tiêu đề cột và dấu hiệu nhận ngân hàng; tìm cột theo tiêu đề, không theo vị trí. Cài sẵn `vcb`, `mb`, `tcb`, làm từ file thật chủ dự án gửi. Chỉ nhận `.xlsx` (ClosedXML), chỉ VND.
- **Mẫu tự ghép:** người dùng chọn dòng tiêu đề và cột; lưu ở `system_setting` của `sline_master`, khóa `statement_layout.<id>`, dùng chung mọi đơn vị, chỉ quản trị hệ thống sửa (như ADR-066). Mẫu tự ghép khớp đúng cả tiêu đề; điểm bằng nhau thì ưu tiên mẫu cài sẵn.
- **Chốt kiểm tra:** số dư từng dòng và số dư đầu, cuối kỳ phải khớp, lệch thì không nhập. Thứ tự cũ, mới của file suy từ số dư.
- **Đơn vị:** số tài khoản trên file phải có trong danh mục tài khoản ngân hàng của đơn vị đang mở. Mã số thuế khác chỉ cảnh báo.
- **Chống trùng:** dấu vân tay gồm tài khoản, ngày giờ, các số tiền, số dư, số bút toán, nội dung đã bỏ khoảng trắng; chỉ mục duy nhất theo tài khoản. Giao dịch đã có thì bỏ qua.
- **Dữ liệu:** `bank_statement`, `bank_statement_line` (tiền vào, ra, phí, VAT tách cột). Sao kê không sửa được, chỉ xóa rồi nhập lại. Chưa có khớp chứng từ; thuộc đợt S2 trở đi.

## ADR-068 · Sửa lỗi mua, bán: sửa rồi đóng, giảm trừ, kỳ kê khai, TSCĐ, tuổi nợ (2026-12-23)

- **"Sửa" rồi đóng mà không lưu:** "Sửa" vẫn bỏ ghi sổ ngay, nhưng khi đóng form chưa lưu gì thì chứng từ được ghi sổ lại nguyên trạng (cả ba form chứng từ). Không ghi sổ lại được thì hỏi trước khi đóng. Đã bấm Lưu tạm thì giữ trạng thái lưu tạm.
- **Bỏ ghi sổ hóa đơn gốc:** chặn khi còn chứng từ giảm trừ đã ghi sổ trỏ vào, kể cả khi giảm trừ không gạch được khoản nợ nào (hóa đơn đã thanh toán đủ).
- **Kỳ kê khai:** đổi ngày hạch toán thì các dòng thuế đang ở kỳ mặc định đổi theo; kỳ nhập tay khác kỳ mặc định và giảm trừ lý do "hóa đơn gốc lập sai" (ADR-061) giữ nguyên.
- **Mua TSCĐ:** không lưu cờ; suy từ TK 1332 hoặc từ dòng hàng dùng TK chỉ có trong danh sách TSCĐ (ADR-066).
- **Tuổi nợ:** hạn nợ lấy của đối tượng, không có thì lấy mặc định của nhóm.

## ADR-069 · Cảnh báo trước khi ghi sổ mua, bán và quỹ tiền mặt (2026-12-23)

- **Chỉ cảnh báo, không chặn;** người dùng xác nhận thì vẫn ghi sổ, như cảnh báo xuất quá tồn (ADR-053).
- **Không có dòng thuế:** hóa đơn mua, bán không có dòng thuế GTGT nào. Bộ dữ liệu thuế trực tiếp không cảnh báo.
- **Bán hàng hóa không qua kho:** nhắc không có giá vốn tự động. Chỉ nhắc khi danh mục có kho đang dùng và không theo kiểm kê định kỳ.
- **Âm quỹ:** mọi chứng từ làm giảm TK 111, kể cả phiếu chi sinh từ hóa đơn. Xét số dư cuối từng ngày, từ ngày hạch toán trở đi, theo từng TK quỹ.
- **Trùng số hóa đơn:** hóa đơn bán cũng được nhắc khi lưu, so theo ký hiệu và số trên mọi khách hàng (hóa đơn mua so trong cùng nhà cung cấp).
- **Xem trước bút toán:** hiện đủ lỗi, cảnh báo như khi ghi sổ, và giá vốn tạm tính của chứng từ bán lưu tạm (không ghi gì vào cơ sở dữ liệu).
- **Dòng hàng nhập dở:** chỉ dòng trống hoàn toàn được bỏ qua khi lưu; dòng đã có mặt hàng, số lượng, diễn giải mà thiếu tài khoản hoặc số tiền thì báo lỗi.

## ADR-070 · Trả lại hàng mua thì xuất kho, đợt 3B-1 (2026-12-23)

- **Chủ dự án đã duyệt:** hàng mua trả lại xuất kho theo giá trên hóa đơn gốc (gồm cả thuế không được khấu trừ). Nếu làm vậy kho bị âm giá trị, hoặc còn giá trị mà không còn hàng, phần chênh lệch đưa vào TK 632.
- **Lấy hàng từ hóa đơn gốc:** chọn lý do "trả lại" thì hiện các dòng hàng của hóa đơn gốc để nhập số lượng trả. Số trả cộng dồn (kể cả chứng từ lưu tạm) không quá số đã mua.
- **Kho:** xuất đúng kho đã nhập, ghi có đúng TK hàng đã nhập.
- **Chênh lệch:** bút toán "Chênh lệch giá trị hàng trả lại" giữa TK hàng và 632, để sổ TK 15x luôn khớp thẻ kho. Bình quân cuối kỳ: hàng trả xuất trước, phần còn lại mới chia đơn giá; tính giá tháng sẽ viết lại chênh lệch.
- **Cảnh báo:** dòng trả lại không qua kho ghi vào đúng TK đã nhập kho thì nhắc khi ghi sổ: số dư giảm nhưng tồn kho không giảm.
- **Cơ sở dữ liệu:** `voucher_line.source_line_id` (dòng hóa đơn gốc) và `stock_movement.return_value` (giá trị ghi có TK hàng), migration `AddPurchaseReturnStock`.
- **Chưa làm:** hàng bán bị trả lại nhập kho theo giá vốn lúc bán, chỉ vào đúng kho đã xuất (3B-2, đã làm ở ADR-071); giảm giá hàng mua chia giữa hàng còn trong kho và TK 632, cảnh báo khi điều chỉnh hóa đơn điện tử (3B-3, đã làm ở ADR-072).

## ADR-071 · Hàng bán bị trả lại thì nhập lại kho, đợt 3B-2 (2026-12-23)

- **Chủ dự án đã duyệt:** hàng khách trả nhập lại kho theo giá vốn lúc bán, và chỉ vào đúng kho đã xuất. Bút toán giá vốn: Nợ TK hàng (đúng TK đã xuất) / Có 632. Bút toán giảm trừ doanh thu (Nợ 521x hoặc 511, Nợ 3331 / Có 131) giữ nguyên.
- **Lấy hàng từ hóa đơn gốc:** như trả lại hàng mua (ADR-070). Để trống TK thì dùng TK giảm trừ doanh thu; TT133 dùng đúng TK 511 của dòng bán.
- **Giá trị nhập lại:** tính cộng dồn theo tỷ lệ số lượng trên giá vốn của dòng bán, nên trả hết, dù chia mấy lần, thì đúng bằng giá vốn đã ghi. Giá vốn lúc bán thay đổi (tính lại giá, sửa phiếu trước đó) thì phiếu trả lại đổi theo. Kỳ đã khóa sổ giữ nguyên.
- **Thứ tự trong ngày:** hàng trả cùng ngày bán được tính sau phiếu bán; hàng của ngày trước được tính cùng các phiếu nhập trong ngày.
- **Bình quân cuối kỳ:** hàng trả của phiếu bán kỳ trước tính vào đơn giá như hàng nhập; của phiếu bán trong kỳ thì không làm đổi đơn giá. Trước khi tính giá tháng, lấy giá vốn đang ghi của phiếu bán.
- **Cảnh báo:** dòng trả lại không lấy từ hóa đơn gốc, trong khi hóa đơn gốc có hàng qua kho, thì nhắc khi ghi sổ: hàng không nhập lại kho, giá vốn không giảm.
- **Cơ sở dữ liệu:** `stock_movement.source_movement_id` (phiếu xuất của lần bán), migration `AddSalesReturnStock`.
- **Chưa làm:** giảm giá hàng mua chia giữa hàng còn trong kho và TK 632, cảnh báo khi điều chỉnh hóa đơn điện tử (3B-3, đã làm ở ADR-072); nhận hàng trả vào kho khác kho đã xuất (3C).

## ADR-072 · Giảm giá hàng mua chia giữa tồn kho và giá vốn, đợt 3B-3 (2026-12-23)

- **Chủ dự án đã duyệt:** giảm giá, chiết khấu thương mại hàng mua đã qua kho được chia theo lượng còn tồn: phần còn trong kho giảm giá trị tồn (TK 156), phần đã bán giảm giá vốn (TK 632). Hóa đơn điện tử thay thế, điều chỉnh không tự đổi kho, chỉ cảnh báo.
- **Lấy hàng từ hóa đơn gốc:** chọn lý do "giảm giá" hoặc "chiết khấu" thì hiện các dòng hàng của hóa đơn gốc để nhập số tiền giảm. Tổng giảm của một dòng (kể cả chứng từ lưu tạm) không quá giá trị còn lại của dòng đó.
- **Số lượng được giảm:** số mua trừ số đã trả (chứng từ đã ghi sổ đến ngày giảm giá), ghi cố định khi ghi sổ. Phần vào tồn = số tiền × min(tồn, số được giảm) / số được giảm, không quá giá trị tồn.
- **Kho:** ghi một dòng chỉ có giá trị (số lượng 0). Bút toán chính Nợ 331 / Có TK hàng đủ số tiền; phần hàng đã bán ghi thêm Nợ TK hàng / Có 632 "Giảm giá phần hàng đã bán".
- **Bình quân cuối kỳ:** giảm giá tính sau hàng nhập và hàng trả, trước khi chia đơn giá, nên hàng mua trong tháng được giảm toàn bộ vào đơn giá tháng đó.
- **Cảnh báo:** dòng giảm giá hoặc chứng từ điều chỉnh không qua kho mà ghi vào đúng TK đã nhập kho thì nhắc khi ghi sổ. Màn hình lập chứng từ từ hóa đơn điện tử thay thế, điều chỉnh nhắc kiểm tra kho.
- **Cơ sở dữ liệu:** `stock_movement.allowance_quantity`, migration `AddPurchaseAllowanceStock`.
- **Giới hạn:** không theo dõi theo lô nên hàng cùng mã nhập thêm cũng được tính là còn tồn. Số lượng được giảm không tính lại khi sau đó ghi, bỏ phiếu trả hàng lùi ngày. Trả hàng sau khi giảm giá vẫn ghi theo giá hóa đơn gốc. Giảm giá hàng bán không đổi kho.

## ADR-073 · Hạn thanh toán trên hóa đơn; cảnh báo công nợ và thuế trực tiếp (2026-12-23)

- **Hạn thanh toán:** hóa đơn mua và bán có ô "Hạn thanh toán" (`voucher.due_date`, migration `AddVoucherDueDate`), không trước ngày hóa đơn (chưa có thì ngày hạch toán). Để trống thì theo hạn nợ của đối tượng, rồi của nhóm, như trước; không lưu ngày tính sẵn nên đổi hạn nợ vẫn có tác dụng. Loại chứng từ khác không lưu. Hóa đơn lập từ hóa đơn điện tử để trống; riêng hóa đơn thay thế giữ hạn đã nhập trên hóa đơn gốc nếu còn hợp lệ.
- **Quá hạn:** ngày xem sau hạn thanh toán của hóa đơn; không có thì tuổi nợ lớn hơn số ngày được nợ; không có cả hai thì không quá hạn. Báo cáo tuổi nợ và cảnh báo dùng chung một cách tính; các cột tuổi nợ vẫn theo ngày hóa đơn.
- **Cảnh báo khi ghi sổ hóa đơn bán** (chỉ khi làm tăng nợ: ghi Nợ 131 trừ số thu ngay): vượt hạn mức khi dư 131 của khách (mọi chứng từ đã ghi sổ, không xét ngày) cộng nợ mới lớn hơn hạn mức của khách, không có thì của nhóm; để trống là không kiểm, 0 là hạn mức thật. Đang nợ quá hạn tính đến ngày hạch toán của hóa đơn.
- **Thuế trực tiếp:** bộ dữ liệu kê khai trực tiếp mà hóa đơn mua, bán hoặc chứng từ điều chỉnh có tiền thuế thì cảnh báo, vì phần mềm chưa hỗ trợ phương pháp này trên hóa đơn (ADR-047). Không có dòng thuế thì không nhắc.
- **Giới hạn:** chỉ tính chứng từ đã ghi sổ; khoản đã thu nhưng chưa đối trừ vẫn để hóa đơn bị tính quá hạn; hạn mức so với dư sổ hiện tại kể cả chứng từ ghi ngày sau. Ghi sổ lại khi đóng form sau "Sửa" không hỏi lại cảnh báo.

## ADR-074 · Phiếu nhập kho khác, phiếu xuất kho khác, đợt 3C-1 (2026-12-23)
Chủ dự án duyệt:
- **E1:** khi xuất kho, người dùng chọn TK nhận giá trị. Công cụ dùng nhiều kỳ đưa vào 242; phân bổ để mô-đun CCDC làm.
- **E2:** nhập kho gõ giá trị và chọn TK đối ứng.
- **E3:** chênh lệch kiểm kê (thừa, thiếu) lập bằng hai phiếu này, không có phiếu kiểm kê riêng.
- **E8:** tùy chọn chưa dùng được (kiểm kê định kỳ, nhập trước xuất trước, đích danh, đặt giá xuất riêng theo vật tư) ghi "(chưa hỗ trợ)".

Thiết kế:
- Loại chứng từ `StockReceipt` (tiền tố PNK) và `StockIssue` (PXK), đánh số riêng theo loại; chỉ màn hình phiếu kho lập và sửa được (`SaveStockVoucherCommand`), lệnh lưu chứng từ chung từ chối hai loại này. Không có thuế GTGT, thanh toán ngay; đối tượng ở đầu phiếu là tùy chọn và chỉ ghi vào dòng có TK theo dõi công nợ (131, 331, 141, 334, 138, 338).
- **Phiếu nhập:** dòng thường, Nợ TK kho / Có TK đối ứng, giá trị nhập bằng thành tiền. TK kho là 152, 153, 155, 156 (hoặc chi tiết); để trống thì theo mã hàng như phiếu xuất.
- **Phiếu xuất:** dòng nhập tay loại `StockIssue`: Nợ TK chi phí / Có TK kho, có số lượng, số tiền bằng 0 vì giá chỉ biết khi tính giá; dòng này không sinh bút toán. Giá trị được ghi bằng dòng `Cost` như giá vốn bán hàng, chép đối tượng từ dòng gốc và trỏ về dòng đó (`source_line_id`). TK kho theo lần nhập gần nhất; lúc ghi sổ khác lúc lưu thì lấy theo lúc ghi sổ.
- **Tổng tiền phiếu xuất** bằng tổng các dòng `Cost`, viết lại mỗi lần tính lại giá (kể cả "Tính giá xuất kho" cuối kỳ); phiếu lưu tạm và phiếu đã bỏ ghi sổ là 0. Xuất quá tồn chặn hoặc cảnh báo như bán hàng (ADR-053).
- **TK đối ứng và TK chi phí không được là 152, 153, 155, 156:** số dư TK sẽ đổi mà thẻ kho không đổi. 151, 154, 157 được dùng.
- **Migration `AddStockVouchers`:** ràng buộc `ck_voucher_line_amount` cho phép số tiền 0 riêng cho dòng `StockIssue`; thêm hai bộ đánh số. Hạ phiên bản (Down) dừng và không đổi gì khi còn phiếu nhập hoặc xuất kho.
- **Chênh lệch kiểm kê:** riêng trên hai phiếu này, TK 1381 và 3381 không bắt buộc đối tượng vì chưa xác định ai chịu. Chứng từ khác giữ quy tắc cũ.
- **Màn hình:** không gian làm việc "Kho" gồm Phiếu nhập kho khác, Phiếu xuất kho khác, Nhập - xuất - tồn và Tồn đầu kỳ.
- **Giới hạn:** kiểm kê định kỳ, nhập trước xuất trước, đích danh chưa ghi sổ được; chưa có mục chi phí, bộ phận trên phiếu.
- **Chưa làm:** chuyển kho (3C-2, đã làm ở ADR-075); FIFO, đích danh, kiểm kê định kỳ.

## ADR-075 · Phiếu chuyển kho, đợt 3C-2 (2026-12-23)
Chủ dự án duyệt: hàng chuyển theo giá vốn của kho xuất, không lãi lỗ; hai kho cùng TK hàng thì không có bút toán; bình quân vẫn theo từng kho, bình quân cuối kỳ giải chung các kho có chuyển qua lại.

Thiết kế:
- Loại chứng từ `StockTransfer` (tiền tố PCK), dòng loại `StockTransfer`: Nợ TK kho đến / Có TK kho đi (được trùng nhau), số tiền 0, không sinh bút toán; `voucher_line.to_warehouse_id` là kho đến. Chỉ `SaveStockTransferCommand` lập và sửa. TK kho đi theo lần nhập gần nhất; TK kho đến là TK của lần nhập gần nhất tại kho đó, chưa nhập bao giờ thì dùng TK kho đi.
- **Kho:** mỗi dòng ghi một phát sinh xuất ở kho đi và một phát sinh nhập ở kho đến, cùng ngày, mã hàng, số lượng; phát sinh nhập trỏ về phát sinh xuất (`stock_movement.transfer_movement_id`) và giá trị luôn bằng nhau.
- **Bút toán:** hai kho khác TK thì dòng `Cost` Nợ TK kho đến / Có TK kho đi. Tổng tiền phiếu là giá trị hàng chuyển, kể cả khi không có bút toán; lưu tạm hoặc bỏ ghi sổ là 0.
- **Thứ tự trong ngày:** nhập trước, rồi chuyển kho theo thứ tự ghi sổ, rồi xuất.
- **Tính giá:** thay đổi ở một kho thì tính lại mọi kho nối với nó bằng phiếu chuyển của mã hàng đó. Bình quân cuối kỳ: kho nguồn tính trước; các kho chuyển vòng quanh giải hệ phương trình rồi lặp đến khi làm tròn ổn định.
- **Migration `AddStockTransfer`:** thêm hai cột trên, nới `ck_voucher_line_amount` và `ck_voucher_line_accounts` riêng cho dòng chuyển kho, `voucher_line.kind` rộng 20 ký tự, thêm bộ đánh số. Down dừng khi còn phiếu chuyển kho.
- **Giới hạn:** hàng khách trả trong ngày được tính sau các phiếu chuyển của ngày đó; phiếu chưa có đối tượng, mục chi phí, bộ phận; chưa có bước hàng đang đi đường (TK 157, 151). Kho chuyển vòng quanh mà bị xuất hết có thể còn lệch làm tròn 1 đồng.

## ADR-076 · Đọc kho hóa đơn SLINE bằng API key (2026-12-24)
Chủ dự án duyệt: SlineBook lấy hóa đơn từ kho chung trên máy chủ SLINE; admin SLINE tạo API key rồi nhập vào SlineBook. Đặc tả: `docs/handoff/ket-noi-kho-hoa-don-sline.md`.

- **Đường kết nối:** SlineBook chỉ gọi SLINE backend (`/api/slinebook/*`); SLINE kiểm tra key và MST rồi đọc `sline-sync` qua API nội bộ. Không đổi key lấy JWT, vì JWT của SLINE phải gắn với người dùng thật và dùng được ở các API khác. Đánh đổi: SLINE dừng thì không đồng bộ được.
- **Key:** tiền tố `slb_`, chỉ đọc, chọn từng đơn vị, mặc định 365 ngày, tối đa 730 ngày; chỉ `SYSTEM.ADMIN` tạo; thu hồi có hiệu lực ở request kế tiếp.
- **SlineBook:** chỉ đồng bộ khi bấm nút, chỉ nạp vào hộp thư hóa đơn, không tự lập chứng từ, không ghi ngược lên kho. Tải thẳng từ cổng thuế (ADR-062) giữ làm dự phòng.
- **Kết nối trong SlineBook:** một kết nối cho mỗi người dùng Windows, `%APPDATA%\SlineBook\sline-connection.json`, key mã hóa DPAPI. Để trống key thì giữ key cũ, chỉ khi cùng giao thức, máy chủ và cổng.
- **Chuyển đổi:** `status` của kho được ghi đè vào `tthai` trước khi đọc `detailJson` (tệp lưu vẫn là JSON nguyên bản). JSON không có dòng hàng mà `detailStatus` khác `Ok`, hoặc ghi hóa đơn khác, thì coi như thiếu chi tiết.
- **Tệp:** JSON đã có không bị thay bằng JSON của kho. Kho lưu JSONB nên SHA luôn khác.
- **Con trỏ:** mỗi trang lưu cùng `next_seq` trong một lần `SaveChanges`; `xmin` của `invoice_store_state` và của hóa đơn chặn hai người đồng bộ ghi đè nhau. `coverage` lỗi chỉ cảnh báo.
- **MST:** gọi `changes` theo cách viết MST của kho (lấy từ `/me`, bỏ qua dấu `-`); con trỏ lưu theo MST của bộ dữ liệu.
- **Nạp hóa đơn:** quy tắc nằm ở `EInvoiceImporter`, dùng chung cho tệp, tiện ích và kho; chỉ tải các hóa đơn cùng số hoặc có liên quan thay vì toàn bộ của người bán.
- **Chưa làm:** giao diện.

## ADR-077 · DPI theo từng màn hình (PerMonitorV2) (2026-12-26)
Ứng dụng khai báo PerMonitorV2 (dự phòng PerMonitor) trong `src/SlineBook.Desktop/app.manifest`. Trước đó không có manifest nên ứng dụng chạy ở chế độ System DPI aware: chuyển cửa sổ sang màn hình có tỷ lệ khác (200% sang 175%) thì Windows co giãn ảnh bitmap, chữ bị nhòe.

Hệ quả: WPF và WebView2 vẽ lại theo DPI của từng màn hình; code dùng tọa độ pixel Win32 phải quy đổi theo DPI hiện tại của cửa sổ.

## ADR-078 · Chế độ dựng chữ theo tỷ lệ màn hình (2026-12-26)
Cửa sổ WPF dùng `TextFormattingMode.Display` khi tỷ lệ màn hình dưới 150%, từ 150% trở lên giữ `Ideal`; đổi lại khi cửa sổ sang màn hình khác (`Themes/DpiTextFormatting.cs`, bật trong style `SbWindow` cùng `UseLayoutRounding`). Lý do: chữ Inter nhỏ (11–12.5) bị mềm ở 100% với chế độ `Ideal` mặc định.

Hệ quả: ở chế độ `Display` bề rộng chữ thay đổi nhẹ; nội dung trong tab WebView2 không bị ảnh hưởng.

## ADR-079 · Bo góc cửa sổ qua DWM (2026-12-26)
Cửa sổ WPF xin Windows bo góc bằng `DwmSetWindowAttribute` (`DWMWA_WINDOW_CORNER_PREFERENCE` = `DWMWCP_ROUND`), khai trong `Themes/RoundedCorners.cs` và bật trong style `SbWindow`. Lý do: `WindowChrome` với `GlassFrameThickness=0` khiến Windows để góc vuông; không đổi giá trị này vì nút caption của hệ thống sẽ hiện ra.

Hệ quả: Windows 11 tự để góc vuông khi cửa sổ phóng to, Windows 10 giữ góc vuông. Đã xét Mica nhưng tạm chưa làm vì thanh tiêu đề sẽ mất màu navy và khung cửa sổ phải làm lại.
