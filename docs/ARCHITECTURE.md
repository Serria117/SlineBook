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

## 3. Mô hình dữ liệu master: company và dataset _(P1)_

- `company`: pháp nhân (MST, tên, địa chỉ).
- `dataset`: một bộ dữ liệu kế toán của company, ứng với một CSDL. Giữ alias (người dùng đặt, duy nhất, không sửa được), tên CSDL do hệ thống sinh, chế độ kế toán, ngày bắt đầu hạch toán, tháng bắt đầu năm tài chính.
- `dataset_regime_history`, `user_dataset_role` gắn theo dataset.

## 4. Kỳ làm việc và khóa sổ _(P1–P3)_

Kỳ làm việc theo năm tài chính, nhập liệu liên tục trong năm. Mỗi dataset có ngày khóa sổ; chứng từ có ngày ≤ ngày khóa sổ không được thêm/sửa/xóa.

## 5. Gói chế độ kế toán _(P3)_

## 6. Shell, tab và DI scope theo tab _(P2)_

## 7. Phân hệ Danh mục đối tượng _(P4)_
