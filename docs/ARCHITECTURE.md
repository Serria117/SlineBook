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

P1 có `schema_info` và `period_lock` (ngày khóa sổ, một dòng). Hệ thống tài khoản thêm ở P3, danh mục đối tượng ở P4.

### 3.3 Tạo bộ dữ liệu

1. Kiểm tra quyền (quản trị hệ thống), dữ liệu nhập, alias chưa dùng, tài khoản PG có `CREATEDB`.
2. Ghi `company` (nếu mới), `dataset` (trạng thái `Provisioning`) và lịch sử chế độ vào master để giữ chỗ alias và tên CSDL.
3. `CREATE DATABASE` → chạy migration → seed theo gói chế độ → chuyển `Ready`.
4. Lỗi ở bước 3 thì xóa CSDL vừa tạo và các dòng master tương ứng.

Tên CSDL: `sline_c_<MST>` (dấu `-` thành `_`), trùng thì thêm `_02`, `_03`…; không có MST thì `sline_c_<8 ký tự ngẫu nhiên>`.

### 3.4 Mở bộ dữ liệu

Kiểm tra migration đang chờ → hỏi xác nhận (khuyên sao lưu) → nâng cấp và ghi `schema_info` → tạo `DatasetSession` cho `IDatasetContext` của tab.

### 3.5 Kết nối

Hồ sơ kết nối lưu ở `%APPDATA%\SlineBook\connections.json`; mật khẩu mã hóa DPAPI (CurrentUser). Ba kiểu Máy này / Máy chủ / Qua VPN chỉ khác giá trị mặc định (timeout VPN 30s, lệnh 120s). Chuỗi kết nối không bao giờ được ghi log.

## 4. Kỳ làm việc và khóa sổ _(P1–P3)_

Kỳ làm việc theo năm tài chính, nhập liệu liên tục trong năm. Mỗi dataset có ngày khóa sổ; chứng từ có ngày ≤ ngày khóa sổ không được thêm/sửa/xóa.

## 5. Gói chế độ kế toán _(P3)_

## 6. Shell, tab và DI scope theo tab _(P2)_

## 7. Phân hệ Danh mục đối tượng _(P4)_
