# SlineBook

> Tổng quan dự án và quy tắc chung cho mọi tác vụ: [docs/PROJECT_OVERVIEW.md](docs/PROJECT_OVERVIEW.md) (agent AI đọc qua `CLAUDE.md` / `AGENTS.md`).

Phần mềm kế toán desktop đa doanh nghiệp cho doanh nghiệp vừa và nhỏ tại Việt Nam (TT133, TT200, TT99).

> Đang phát triển đợt 1. Xem kiến trúc ở [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) và các quyết định ở [docs/DECISIONS.md](docs/DECISIONS.md).

## Yêu cầu

- Windows 10/11, WebView2 Runtime (có sẵn trên Windows 11).
- .NET 10 SDK (phiên bản được ghim trong `global.json`).
- PostgreSQL 15 trở lên, có một tài khoản được quyền `CREATEDB`.

## Menu lệnh cho dev

```powershell
pwsh -File scripts/dev.ps1
```

Menu gồm: build, chạy app, chuẩn bị dữ liệu test (`dev-setup`: tạo `sline_master`, tài khoản `admin` với mật khẩu ngẫu nhiên ghi vào `login.json` đã gitignore, và lưu sẵn hồ sơ kết nối), test nhanh/đầy đủ, thêm/liệt kê/xóa migration, xuất script SQL, publish bản Windows x64, clean, mở thư mục log, thiết lập PostgreSQL. Có thể gọi thẳng một lệnh, ví dụ `pwsh -File scripts/dev.ps1 test-all`.

## Thiết lập PostgreSQL cho dev/test (một lần)

```powershell
pwsh -File scripts/setup-dev-postgres.ps1
```

Script tạo role `sline_admin` (LOGIN, CREATEDB) với mật khẩu ngẫu nhiên và lưu chuỗi kết nối vào biến `SLINEBOOK_TEST_PG` (mức User). psql sẽ hỏi mật khẩu của `postgres`.

## Build và chạy

```powershell
dotnet build SlineBook.sln
dotnet run --project src/SlineBook.Desktop
```

## Chạy test

```powershell
dotnet test --solution SlineBook.sln
```

Trước khi commit, chạy như cuối mỗi phase (build coi cảnh báo là lỗi):

```powershell
dotnet build SlineBook.sln -c Release -warnaserror
dotnet test --solution SlineBook.sln -c Release --no-build
```

Nếu app đang mở và khóa file trong `bin`, thêm `-p:BaseOutputPath=artifacts/check/` vào cả hai lệnh.

Integration test cần PostgreSQL thật qua biến `SLINEBOOK_TEST_PG` (xem mục trên); nếu không đặt, các test này tự bỏ qua. Mỗi lần chạy, test tạo CSDL tạm `sline_master_test_*` và `sline_c_9*` rồi xóa khi xong.

## Migration

Dùng công cụ `dotnet-ef` cục bộ (`dotnet tool restore`) hoặc menu `scripts/dev.ps1`. Hai bộ migration riêng:

- `MasterDbContext` → `src/SlineBook.Infrastructure/Persistence/Master/Migrations`
- `CompanyDbContext` → `src/SlineBook.Infrastructure/Persistence/DatasetDb/Migrations`

Ứng dụng tự phát hiện migration đang chờ khi đăng nhập (master) hoặc mở bộ dữ liệu, và hỏi trước khi nâng cấp.

## Gói chế độ kế toán

Danh mục tài khoản TT133/TT200/TT99 nằm ở `src/SlineBook.Regimes/Packages/*.json`, sinh từ workbook trong `docs`. Sau khi sửa workbook, chạy lại (tham số cuối là phiên bản gói, tăng lên để bộ dữ liệu cũ được đề nghị nâng cấp):

```
dotnet run --project tools/SlineBook.DevTool -- import-regimes docs/Danh_muc_tai_khoan_ke_toan_TT133_TT200_TT99_v2.xlsx src/SlineBook.Regimes/Packages 2026.1
```

## Danh mục đơn vị hành chính và ngân hàng

Hai file JSON trong `docs/` (`danh_muc_hanh_chinh_VN_*.json`, `danh_sach_ngan_hang_VN_*.json`) được nhúng vào app và nạp vào `sline_master` khi bảng còn trống. Khi có file mới cùng cấu trúc, nạp bằng DevTool (dùng kết nối trong `SLINEBOOK_TEST_PG`), hoặc đổi tên file trong `SlineBook.Infrastructure.csproj`:

```
dotnet run --project tools/SlineBook.DevTool -- import-admin-units docs/danh_muc_hanh_chinh_VN_2026-12-05.json
dotnet run --project tools/SlineBook.DevTool -- import-banks docs/danh_sach_ngan_hang_VN_2026-12-05.json
```

Chạy lại được nhiều lần (cập nhật theo mã). Đơn vị hành chính không còn trong file mới được đóng hiệu lực từ ngày trước `hieu_luc` của file. Chi nhánh ngân hàng nước ngoài chưa có mã nên được bỏ qua; người dùng vẫn gõ tên ngân hàng được.

## Lần chạy đầu

1. Bấm **Đổi** cạnh "Máy chủ dữ liệu" để khai báo kết nối PostgreSQL (Máy này / Máy chủ / Qua VPN), kiểm tra rồi **Lưu**.
2. Nhập tên đăng nhập, mật khẩu, bấm **Đăng nhập**. Nếu máy chủ chưa có `sline_master`, ứng dụng hỏi để tạo, rồi mở hộp thoại tạo tài khoản quản trị.
3. Bấm **+** cạnh "Đơn vị làm việc" để thêm doanh nghiệp.
4. Chọn đơn vị, bấm **+** cạnh "Dữ liệu" để thêm dữ liệu (đặt tên, chọn chế độ, ngày bắt đầu hạch toán).
5. Chọn dữ liệu và bấm **Vào làm việc**. Cửa sổ chính mở tab **Tổng quan**; chọn chức năng ở sidebar, menu hoặc Ctrl+K. Bấm tên dữ liệu trên title bar để đổi dữ liệu, bấm "Năm …" để đổi năm tài chính.

Bản Debug có thêm trang **Mẫu giao diện** và DevTools của WebView (F12).

## Cấu trúc thư mục

```
src/      mã nguồn (Domain, Regimes, Application, Infrastructure, UI, Desktop)
tests/    test cho Domain, Application, Infrastructure, UI
docs/     brief, kiến trúc, ADR, mockup giao diện, file danh mục tài khoản
```

Không đưa mật khẩu hoặc chuỗi kết nối thật vào repo: dùng `appsettings.Development.json` (đã gitignore) hoặc user-secrets.

## Tra cứu mã số thuế (Casso Open Platform)

Để bật nút **Lấy thông tin từ MST** (ở hộp thoại Thêm doanh nghiệp và form Đối tượng), bạn có thể:

1. Điền `Casso:AppId` và `Casso:AppSecret` vào file `src/SlineBook.Desktop/appsettings.local.json` (file này đã được gitignore, không bao giờ commit lên repo); **hoặc**
2. Khai báo hai biến môi trường (Process hoặc User):
   - `SLINEBOOK_CASSO_APP_ID`
   - `SLINEBOOK_CASSO_APP_SECRET`
