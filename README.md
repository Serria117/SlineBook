# SlineBook

Phần mềm kế toán desktop đa doanh nghiệp cho doanh nghiệp vừa và nhỏ tại Việt Nam (TT133, TT200, TT99).

> Đang phát triển đợt 1. Xem kiến trúc ở [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) và các quyết định ở [docs/DECISIONS.md](docs/DECISIONS.md).

## Yêu cầu

- Windows 10/11, WebView2 Runtime (có sẵn trên Windows 11).
- .NET 10 SDK (phiên bản được ghim trong `global.json`).
- PostgreSQL 15 trở lên, có một tài khoản được quyền `CREATEDB`.

## Build và chạy

```powershell
dotnet build SlineBook.sln
dotnet run --project src/SlineBook.Desktop
```

## Chạy test

```powershell
dotnet test
```

Integration test cần PostgreSQL thật. Đặt biến môi trường `SLINEBOOK_TEST_PG` bằng chuỗi kết nối Npgsql của một tài khoản có quyền `CREATEDB`; nếu không đặt, các test này tự bỏ qua.

```powershell
$env:SLINEBOOK_TEST_PG = "Host=localhost;Username=sline_test;Password=<mật khẩu>"
dotnet test
```

## Cấu trúc thư mục

```
src/      mã nguồn (Domain, Regimes, Application, Infrastructure, UI, Desktop)
tests/    test cho Domain, Application, Infrastructure
docs/     brief, kiến trúc, ADR, mockup giao diện, file danh mục tài khoản
```

Không đưa mật khẩu hoặc chuỗi kết nối thật vào repo: dùng `appsettings.Development.json` (đã gitignore) hoặc user-secrets.
