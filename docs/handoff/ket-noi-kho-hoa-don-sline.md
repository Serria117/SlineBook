# Đặc tả: SlineBook đọc kho hóa đơn SLINE bằng API key

- **Trạng thái:** chủ dự án duyệt 24/12/2026. Bước 1-3 ở mục 9 (Go, SLINE backend, SLINE web) đã viết, test và commit; chưa push, chưa triển khai. Bước 4 (SlineBook) đã viết, test với máy chủ giả lập và commit; chưa push, chưa thử với SLINE thật.
- **Phạm vi:** ba repo: SLINE (web và backend), `Go_sync_service`, SlineBook.
- **Căn cứ:** đọc mã nguồn ngày 24/12/2026: SLINE backend `master` `49a6f13`, SLINE UI `5f67f5e`, Go service `9616716`, SlineBook `5eaa1b9`. Chưa gọi thử hệ thống đang chạy.
- **Tài liệu liên quan:** `Go_sync_service/docs/INVOICE-STORE-API.md` (đặc tả kho), [hoa-don-dien-tu.md](hoa-don-dien-tu.md) (hộp thư hóa đơn).

## 1. Mục tiêu

Admin tạo API key trên SLINE web và nhập vào SlineBook. SlineBook dùng key để **đọc** hóa đơn của các đơn vị được phép và nạp vào hộp thư hóa đơn.

Không thuộc phạm vi: ghi ngược lên kho, tự lập hoặc ghi sổ chứng từ, tải XML gốc từ kho, yêu cầu Sline Desktop tải mới từ cổng thuế.

## 2. Kiến trúc

```
SlineBook ──(HTTPS, API key)──> SLINE backend ──(loopback, khóa nội bộ)──> sline-sync ──> PostgreSQL
            /api/slinebook/*     kiểm tra key, MST       /internal/invoices/*
```

SlineBook chỉ gọi SLINE. SLINE kiểm tra key và phạm vi MST rồi đọc kho qua API nội bộ có sẵn.

### 2.1 Vì sao không đổi key lấy JWT

Phương án trao đổi trước đó là đổi key lấy JWT ngắn hạn rồi gọi thẳng `sline-sync`. Sau khi đọc mã SLINE, phương án đi qua SLINE đơn giản và chặt hơn:

| Tiêu chí | Đổi key lấy JWT | Đi qua SLINE (chọn) |
|---|---|---|
| Kiểm tra JWT của SLINE | Bắt buộc `sub` là người dùng thật và đúng `auth_version`; key không gắn người dùng sẽ bị từ chối, phải sửa luồng đăng nhập chung | Không đụng tới JWT |
| Phạm vi của token | JWT ký cùng khóa, cùng `aud` với web nên phải chặn thêm ở mọi API khác | Key dùng scheme riêng, chỉ mở được đúng các route `/api/slinebook` |
| Thu hồi | Chờ token hết hạn | Có hiệu lực ở request kế tiếp |
| Quyền MST | `sline-sync` cache theo `sub` 180 giây | Đọc DB SLINE ở mỗi request |
| Mật khẩu thuế, hóa đơn | Phải sửa `/api/org/desktop/assigned` để không trả mật khẩu | Không dùng route này |
| Sửa Go service | Thêm kiểm tra token chỉ đọc cho mọi route | Thêm một route nội bộ |

SLINE đã có mẫu tương tự đang dùng cho tiện ích trình duyệt: token `slx_` (`ExtensionTokenService`, `ExtensionTokenAuthenticationHandler`) và `GoInvoiceIngestClient`. Phần dưới làm theo mẫu đó.

Đánh đổi: dữ liệu đi qua SLINE nên SLINE dừng thì SlineBook không đồng bộ được. Phương án JWT cũng phụ thuộc SLINE để lấy token.

## 3. API key

| Mục | Quy định |
|---|---|
| Dạng | `slb_` + 32 byte ngẫu nhiên, Base64Url |
| Lưu ở SLINE | Chỉ SHA-256 (hex thường) và 4 ký tự cuối để nhận diện; key gốc hiện đúng một lần, không ghi log |
| Gắn với | Danh sách đơn vị (`OrganizationId`) do admin chọn, ít nhất một; không có lựa chọn "tất cả" |
| Thời hạn | Bắt buộc; mặc định 365 ngày, tối đa 730 ngày |
| Quyền | Chỉ đọc hóa đơn |
| Số lượng | Nên tạo mỗi máy một key, đặt tên theo máy |
| Người tạo | Lưu để tra cứu. Key **không** mất hiệu lực khi người tạo đổi mật khẩu hoặc bị khóa; admin khác thu hồi được |

Đổi danh sách đơn vị của key có hiệu lực ở request kế tiếp. Không gia hạn key: tạo key mới, thay ở SlineBook, rồi thu hồi key cũ.

## 4. SLINE backend

Repo: `D:\Personal\Project\SlineAPI\WebApi-current_developing`. Đọc `PROJECT_OVERVIEW.md` của repo trước khi làm.

### 4.1 Dữ liệu

EF migration thêm hai bảng:

**`AUTH_SlineBookKeys`**

| Cột | Ghi chú |
|---|---|
| `Id` | UUID v7 |
| `Name` | Tối đa 100 ký tự, bắt buộc |
| `KeyHash` | 64 ký tự, unique |
| `KeySuffix` | 4 ký tự cuối |
| `CreatedByUserId` | Khóa ngoại tới Users, `Restrict` |
| `CreatedAtUtc`, `ExpiresAtUtc` | |
| `LastUsedAtUtc`, `LastUsedIp` | Cập nhật tối đa 5 phút một lần |
| `RevokedAtUtc`, `RevokedByUserId` | |

**`AUTH_SlineBookKeyOrganizations`**: `KeyId`, `OrganizationId`; khóa chính gồm cả hai.

### 4.2 Xác thực

- Scheme riêng `SlineBookKey`, đọc `Authorization: Bearer slb_...`; tiền tố khác trả `NoResult`.
- Từ chối khi key không tồn tại, đã thu hồi hoặc hết hạn.
- Principal chỉ có claim `slb_key_id`. **Không** thêm `NameIdentifier` hay `Role`, để key không bao giờ qua được `[HasAuthority]`.
- Các route `/api/slinebook/*` ghi rõ `[Authorize(AuthenticationSchemes = "SlineBookKey")]`. Không đổi scheme mặc định.
- Giới hạn 120 request/phút theo `slb_key_id`, vượt thì trả 429. Request sai key bị từ chối trước rate limiter hiện tại (`UseRateLimiter` đứng sau `UseAuthorization`); key 256 bit nên không cần thêm chống dò, nhưng cần ghi log số lần sai theo IP.

### 4.3 API quản lý key

Tất cả yêu cầu `[HasAuthority(Permissions.Admin)]`, dùng JWT web.

| Route | Mô tả |
|---|---|
| `GET /api/admin/slinebook-keys/organizations` | Đơn vị chưa xóa để chọn: chỉ `id`, `taxId`, `name` |
| `GET /api/admin/slinebook-keys` | Danh sách key kèm trạng thái và đơn vị; không trả hash |
| `POST /api/admin/slinebook-keys` | `{name, expiresInDays, organizationIds[]}` -> `{id, key, expiresAtUtc}`; phản hồi đặt `Cache-Control: no-store` |
| `PUT /api/admin/slinebook-keys/{id}` | `{name, organizationIds[]}`; key đã thu hồi hoặc hết hạn trả 409 |
| `DELETE /api/admin/slinebook-keys/{id}` | Thu hồi; gọi lặp lại vẫn trả 204 |

### 4.4 API cho SlineBook

**`GET /api/slinebook/me`**

```json
{ "keyName": "PC-KETOAN-01", "expiresAtUtc": "2027-12-24T02:00:00Z",
  "organizations": [ { "taxId": "0101234567", "name": "Công ty ABC" } ] }
```

Chỉ trả đơn vị chưa xóa. **Không** trả bất kỳ mật khẩu hay tài khoản nào.

**`GET /api/slinebook/invoices/changes?ownerMst=&sinceSeq=&limit=`**

- `limit` 1..200, mặc định 100.
- Kiểm tra `ownerMst` thuộc một đơn vị chưa xóa của key, rồi gọi route nội bộ ở mục 5.
- Trả nguyên JSON của Go, chuyển tiếp dạng stream. Không deserialize rồi serialize lại, để không làm đổi `detailJson` và số tiền.
- Gửi `X-Acting-User: slinebook-key:{id}`. `GoInvoiceStoreClient` hiện lấy người dùng từ `IUserManager`, nên cần client riêng nhận tham số này như `GoInvoiceIngestClient`.

**`GET /api/slinebook/invoices/coverage?ownerMst=&fromDate=&toDate=`**

Kiểm tra `ownerMst` như trên, trả nguyên phản hồi `/internal/invoices/coverage`. Khoảng ngày tối đa 1100 ngày.

### 4.5 Lỗi

Dùng khung lỗi hiện có của `ExceptionHandlerMiddleware`; mã nằm ở `data.errorCode`.

| HTTP | `errorCode` | SlineBook hiểu là |
|---|---|---|
| 401 | (thân rỗng) | Key sai, hết hạn hoặc đã thu hồi |
| 403 | `slinebook_org_not_allowed` | Key không có quyền với MST này |
| 400 | mã của Go hoặc `invalid_request` | Lỗi tham số |
| 429 | (thân chữ) | Thử lại sau |
| 503 | `invoice_store_unavailable` | Kho không phản hồi |

`ForbiddenApiException` hiện cố định mã `forbidden`, nên cần một exception riêng cho mã 403 ở trên. Middleware serialize bằng tùy chọn mặc định, nên client phải đọc tên trường **không phân biệt hoa/thường**.

### 4.6 SLINE web

Repo: `SlineUI_5.0`. Trang quản trị "Kết nối SlineBook", chỉ hiện với `SYSTEM.ADMIN`:

- Bảng: tên, 4 ký tự cuối, đơn vị, ngày tạo, hết hạn, lần dùng cuối, IP cuối, trạng thái.
- Tạo key: tên, thời hạn, chọn nhiều đơn vị. Sau khi tạo hiện key một lần với nút **Sao chép** và cảnh báo sẽ không xem lại được.
- Thu hồi phải xác nhận.
- Không lưu key vào `localStorage` hay store.

## 5. Go service

Thêm một route trong nhóm nội bộ, dùng lại `internalauth.Middleware`:

`POST /sync-api/v1/internal/invoices/changes`

```json
{ "ownerMst": "0101234567", "sinceSeq": 0, "limit": 100 }
```

- Gọi lại `invoices.Repository.GetChanges`; phản hồi giống hệt `GET /invoices/changes`.
- Kiểm tra đầu vào: `missing_owner_mst`, `invalid_since_seq`, `invalid_limit` (1..500).
- Timeout 60 giây như các route đọc khác. Chi ưu tiên route tĩnh nên không đụng `GET /{invoiceKey}`.
- Không đổi API công khai, không migration.
- Cập nhật `INVOICE-STORE-API.md` và README.

## 6. SlineBook

### 6.1 Cấu hình kết nối

- Địa chỉ SLINE và API key lưu ở `%APPDATA%\SlineBook\sline-connection.json`; key mã hóa DPAPI `CurrentUser` qua `ISecretProtector`, theo mẫu `PortalCredentialStore`. Không lưu vào CSDL để không lọt vào bản sao lưu.
- Vì mã hóa theo người dùng Windows, mỗi người dùng Windows trên máy phải nhập key một lần.
- Chỉ nhận địa chỉ `https://`; cho phép `http://` với `localhost` và `127.0.0.1` để thử. Không tự theo chuyển hướng, để key không bị gửi sang máy chủ khác.
- Hộp thoại **Kết nối SLINE**: ô địa chỉ, ô key (che, không hiện lại), nút **Kiểm tra kết nối** gọi `/me` và hiện tên key, ngày hết hạn, đơn vị đang mở có được phép không.
- Nhắc khi key còn dưới 30 ngày.

### 6.2 Dữ liệu (migration bộ dữ liệu)

**`invoice_store_state`**: `server_url`, `owner_mst`, `next_seq`, `accounting_start_date`, `last_synced_at`, `last_error`. Khóa duy nhất là `server_url` + `owner_mst`.

**`einvoice`** thêm `store_deleted_at` (rỗng nếu chưa bị xóa trên kho).

### 6.3 Luồng đồng bộ

`SyncInvoiceStoreCommand`, quyền `VoucherCreate`:

1. Lấy MST của bộ dữ liệu; đọc `next_seq`, chưa có thì 0.
2. Gọi `changes` từng trang.
3. Mỗi trang: chuyển hóa đơn sang `EInvoiceContent`, bỏ hóa đơn trước ngày bắt đầu hạch toán, nạp bằng **cùng quy tắc** của `ImportEInvoicesHandler`, áp dụng quan hệ và hóa đơn bị xóa.
4. Lưu `next_seq` **trong cùng transaction** với dữ liệu của trang. Hiện `ImportEInvoicesHandler` tự mở `DbContext` và tự `SaveChanges`, nên phải tách phần xử lý chung để hai bên dùng cùng một context.
5. `hasMore` thì lặp lại. Hủy hoặc lỗi giữa chừng giữ các trang đã xong.
6. Gọi `coverage` từ ngày bắt đầu hạch toán đến hôm nay, chia khoảng nếu quá 1100 ngày. Còn ngày thiếu thì cảnh báo, không chặn.

Đồng bộ lại từ 0 khi ngày bắt đầu hạch toán chuyển về sớm hơn, hoặc khi người dùng chọn **Đồng bộ lại từ đầu**. Lệnh này cũng cần khi kho được khôi phục từ bản sao lưu, vì `syncSeq` khi đó lùi lại và SlineBook không tự phát hiện được. Nạp lại không tạo trùng.

### 6.4 Quy tắc chuyển đổi

| Trường hợp | Xử lý |
|---|---|
| Có `detailJson` đọc được | Đọc bằng `PortalInvoiceJsonReader`, nguồn `PortalJson` |
| Không có, hoặc `detailJson` thiếu thông tin hóa đơn | Tạo từ các trường của bản ghi, cờ `MissingDetail`, xếp hạng thấp nhất để nguồn khác thay được. Không suy đoán dòng hàng |
| Trạng thái | Lấy `status` của bản ghi, không lấy `tthai` trong `detailJson`: `Original`=1, `Replacement`=2, `Adjustment`=3, `Replaced`=4, `Adjusted`=5, `Canceled`=6 |
| Quan hệ | Ưu tiên `relations` của kho; không có thì lấy từ `detailJson`. Bỏ qua `Explanation` |
| Quan hệ đến ở trang khác với hóa đơn | Áp dụng vào hóa đơn đã nạp; quan hệ của hóa đơn ngoài phạm vi thì bỏ qua |
| Hóa đơn đã có `PortalJson` tải thẳng từ cổng | Giữ tệp cũ, chỉ cập nhật trạng thái và quan hệ. Kho lưu JSONB nên SHA luôn khác, không dùng SHA để biết có thay đổi |
| Hóa đơn đã có XML gốc | XML vẫn là nguồn tốt nhất, chỉ cập nhật trạng thái và quan hệ |
| Đã lập chứng từ | Không đổi số liệu đã duyệt, như ADR-062 |
| Có trong `deletedKeys` | Đặt `store_deleted_at` và hiện nhãn "Đã xóa trên kho"; không xóa hóa đơn hay chứng từ. Hóa đơn xuất hiện lại trong `invoices` thì bỏ nhãn |
| Không phải MST của đơn vị | Từ chối và liệt kê như khi nạp tệp |

Khóa của kho có dạng `{ownerMst}_{Kind}_{Source}_{người bán}_{mẫu số}_{ký hiệu}_{số}`. Với `deletedKeys` và quan hệ, SlineBook tách khóa rồi tìm theo chiều, MST người bán, mẫu số, ký hiệu, số. `KHONGMST` và `KHONGKH` coi là rỗng. Khóa không tách được thì ghi vào kết quả, không dừng lượt đồng bộ.

### 6.5 Giao diện

- Hộp thư hóa đơn thêm nút **Đồng bộ từ kho SLINE** và dòng "Đồng bộ lần cuối". Nút tải từ cổng thuế giữ nguyên.
- Kết quả hiện số thêm mới, cập nhật, trùng, từ chối, thiếu chi tiết, bị xóa trên kho và số ngày chưa tải.
- Đợt đầu chỉ chạy khi bấm nút. Không bao giờ tự lập chứng từ.

### 6.6 Thông báo lỗi

| Lỗi | Nội dung |
|---|---|
| 401 | API key không đúng, đã hết hạn hoặc đã bị thu hồi. Liên hệ admin SLINE để lấy key mới. |
| 403 | API key không được cấp quyền cho MST {MST}. |
| 429 | Gửi yêu cầu quá nhanh. Thử lại sau một phút. |
| 503, mất mạng | Không kết nối được kho hóa đơn. Dữ liệu đã nạp vẫn được giữ. |

## 7. Yêu cầu bảo mật

- Key gốc không xuất hiện trong log, thông báo lỗi, URL hay CSDL ở bất kỳ bên nào.
- Khóa nội bộ của Go chỉ nằm ở máy chủ. IIS vẫn phải chặn `/sync-api/v1/internal/`.
- Ai dùng được key thì đọc được mọi MST của key. Việc người nào trên máy xem đơn vị nào do phân quyền của SlineBook quyết định.
- Kho chỉ ghi nhận key nào truy cập, không biết cá nhân nào.

## 8. Kiểm thử và tiêu chí nhận

**SLINE:** key thu hồi, hết hạn, sai đều 401; MST ngoài phạm vi 403; key `slb_` gọi các API khác của SLINE bị từ chối; JWT web và token `slx_` gọi `/api/slinebook/*` bị từ chối; `/me` không chứa trường mật khẩu; key gốc không có trong DB và log.

**Go:** route mới trả giống `GET /invoices/changes` với cùng dữ liệu; thiếu khóa nội bộ hoặc có header proxy trả 404.

**SlineBook** (máy chủ giả lập, CSDL tạm):
- Đồng bộ hai lần không tạo trùng; lỗi giữa chừng thì chạy tiếp từ trang dở.
- `status` mới hơn `tthai` thì lấy `status`.
- Hóa đơn thiếu chi tiết được bổ sung ở lượt sau.
- Hóa đơn đã lập chứng từ không đổi số liệu.
- Hóa đơn bị xóa trên kho chỉ bị gắn nhãn.
- Không gửi key tới địa chỉ `http://` ngoài máy cục bộ hoặc theo chuyển hướng.

**Thử chung:** dùng DB riêng hoặc môi trường thử, một MST có đủ hóa đơn mua, bán, thay thế, điều chỉnh, máy tính tiền.

## 9. Thứ tự làm

1. **Go:** route `internal/invoices/changes`.
2. **SLINE backend:** bảng, xác thực, API quản lý, ba route `/api/slinebook`.
3. **SLINE web:** trang quản lý key.
4. **SlineBook:** kết nối, đồng bộ, giao diện. Làm song song được với máy chủ giả lập theo mục 4.4. *Đã xong, chưa push.*
5. Triển khai Go trước, SLINE sau, rồi thử chung.

Các bên chỉ thêm route và bảng mới, nên SlineEtax và tiện ích trình duyệt đang chạy không bị ảnh hưởng.

Khi được duyệt, ghi quyết định vào `DECISIONS.md` của SlineBook.

## 10. Để sau

- Tự đồng bộ khi mở hộp thư hóa đơn.
- Tải XML gốc: Sline Desktop phải đẩy XML hóa đơn lên kho tệp trước; kho hiện chỉ có `xmlSha256`.
- Yêu cầu Sline Desktop tải mới từ cổng thuế: API nội bộ đã có, nhưng cần liên kết thiết bị theo tài khoản SLINE, không theo key.
- Khóa `invoice_cqt_pull` để SlineBook không tải thẳng từ cổng thuế cùng lúc với SlineEtax.

## 11. Mặc định đã duyệt

| Mục | Đang chọn |
|---|---|
| Đường kết nối | Đi qua SLINE, thay cho đổi key lấy JWT |
| Người được tạo key | Chỉ `SYSTEM.ADMIN` |
| Thời hạn key | 365 ngày, tối đa 730 ngày |
| Phạm vi | Chọn từng đơn vị, không có "tất cả" |
| Đồng bộ | Chỉ khi bấm nút |
