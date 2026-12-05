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
