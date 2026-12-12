# Phân tích: tải hóa đơn trực tiếp từ cổng HĐĐT (hoadondientu.gdt.gov.vn)

Trạng thái: **phân tích, chưa triển khai**. Bản 3 — 11/12/2026, sau khi chủ dự án chốt 5 quyết định.
Đọc [PROJECT_OVERVIEW.md](../PROJECT_OVERVIEW.md) trước (quy tắc chung), rồi [hoa-don-dien-tu.md](hoa-don-dien-tu.md).

Nguồn: SlineEtax = `D:\Personal\Project\_ProofOfConcept\Dichvucong_Thuedientu_Invoice\DvcTaxWpf`, nhánh `invoice`.

## 0. Quyết định đã chốt

| # | Quyết định | Hệ quả |
|---|---|---|
| D1 | Credential: `%APPDATA%\SlineBook\portal-credentials.json` + DPAPI | Không migration, không lọt vào sao lưu bộ dữ liệu |
| **D2** | **Luôn lấy JSON detail của từng hóa đơn; XML chỉ là tùy chọn** | **Đổi bản chất: cần bộ đọc JSON, không chỉ chuyển tiếp ZIP XML** |
| D3 | Có sẵn fallback gõ captcha tay, bật khi 3 lần liền bị CQT báo captcha sai | Cần luồng hỏi người dùng giữa lượt tải + hiển thị SVG an toàn |
| D4 | Chưa làm tự động theo lịch | Không cần scheduler, không chạy nền |
| D5 | Viết ADR lúc bắt đầu code | ADR-062 là việc đầu tiên của bước 1 |

Phạm vi: **chỉ `hoadondientu.gdt.gov.vn`**. Không đụng dichvucong/thuedientu, nên toàn bộ stack captcha ảnh
(ONNX, Pillow, CTC, router, OCR server) ra khỏi phạm vi — xem §2.1.

---

## 1. Phần captcha thực sự phải port: 2 tệp

Đã kiểm tra đường đi: `InvoiceModuleRegistration.cs:22` chỉ đăng ký

```csharp
services.AddSingleton<IGdtCaptchaSolver>(_ => new GdtSvgCaptchaSolver());
```

`GdtInvoiceGateway` chỉ nhận `IGdtCaptchaSolver`, không nhận `ICaptchaImageSolver`. Cổng HĐĐT trả captcha **SVG**;
giải bằng bảng băm 61 glyph, thuần BCL (`Regex`, `MD5`, `Encoding`).

| Nguồn | Dòng | Đích | Ghi chú |
|---|---|---|---|
| `DvcTax.Application/Invoices/IGdtCaptchaSolver.cs` (`CaptchaSolveResult` + interface) | 24 | `Application/Portal/Captcha/` | thuần |
| `DvcTax.Infrastructure/Invoices/GdtSvgCaptchaSolver.cs` | 211 | `Infrastructure/Portal/Captcha/` | chỉ BCL |
| `DvcTax.Core.Tests/GdtSvgCaptchaSolverTests.cs` | 169 | `tests/SlineBook.Infrastructure.Tests/` | sửa 1 test |
| `scripts/svg_test/1.svg` (captcha thật, đáp án `QE6AAR`) | 14,7 KB | `tests/.../Fixtures/Captcha/1.svg` | mẫu thật duy nhất |

Thuật toán (đừng "tối ưu" mất): bóc `<path>`, bỏ `fill="none"`; lấy toạ độ X từ lệnh `M` để sắp trái→phải;
**bỏ mọi ký tự không phải chữ cái** khỏi `d` (số/dấu/khoảng trắng đổi mỗi lần, chuỗi lệnh thì không); MD5 → 10 hex
đầu → tra bảng 61 glyph; không có trong bảng → thất bại, không đoán.

**Không thêm package. Không tăng kích thước bản cài.**

Ba chỗ phải sửa khi port (không copy nguyên):

1. Test đang fallback về đường dẫn tuyệt đối `D:\Personal\Project\…\scripts\svg_test\1.svg` → chuyển vào fixtures.
2. **Log đang chứa đáp án captcha** (`"Đã giải mã Captcha thành công: '{CaptchaText}'"`). Bản port chỉ log mục đích,
   số ký tự, thời gian, hash glyph lạ (quy tắc 6).
3. Hook `fallbackOcr` của constructor luôn null trong thực tế → bỏ tham số, đừng mang abstraction chết theo.

---

## 2. D2 làm thay đổi kiến trúc: JSON là nguồn chính

### 2.1 Luồng mới

```
1. Đăng nhập (captcha SVG)  →  Bearer token
2. GET /api/query/invoices/purchase|sold         (phân trang `state`, captcha `ckey/cvalue`)
3. Với TỪNG hóa đơn:  GET /api/{query|sco-query}/invoices/detail?nbmst&khhdon&shdon&khmshdon
   → JSON (bắt buộc, luôn lấy)  →  EInvoiceContent
4. (tùy chọn, best effort)  POST /api/{…}/invoices/export-xml  (lô ~100 id)  →  ZIP XML gốc
   → hóa đơn nào có XML thì gắn thêm
5. Import vào hộp thư (một lần, dùng chung logic chống trùng hiện có)
```

Điểm thuận lợi: **cơ chế chống trùng hiện tại đã xếp hạng sẵn** "có XML gốc" > "có chi tiết" > "thiếu chi tiết"
(`EInvoiceHandlers.cs:99`). Nên "JSON trước, XML sau" khớp tự nhiên: lần đầu nhập bằng JSON, lần sau nếu cổng có
XML thì bản XML **nâng cấp** bản ghi, không tạo trùng. Không phải sửa thuật toán xếp hạng.

### 2.2 Cái bẫy phải sửa trước: `EInvoiceFile` đang đồng nghĩa "có XML gốc"

`EInvoiceHandlers.cs:86` tính `withOriginal` **chỉ bằng sự tồn tại** của dòng `EInvoiceFiles`, và `Attach` lưu
`source.Xml`. Nếu ta lưu JSON vào đó thì:

- Hóa đơn JSON bị xếp hạng 2 (như có XML gốc) → **XML thật về sau không nâng cấp được nữa**, vĩnh viễn.
- Nhãn "có tệp gốc" trong giao diện thành sai (JSON do cổng trả, không phải hóa đơn gốc có chữ ký của người bán).

Cách sửa (nhỏ nhưng bắt buộc): thêm `Kind` vào `EInvoiceFile` (`Xml` / `Spreadsheet` / `PortalJson`) và
`withOriginal` chỉ đếm `Kind == Xml`. Migration trên CSDL bộ dữ liệu, backfill `Xml` cho dữ liệu cũ.

Kèm theo, `ReadEInvoice` (`Application/EInvoices/IEInvoiceReader.cs`) cần chở thêm bytes của nguồn không-XML:

```csharp
public enum EInvoiceSourceKind { Xml, Spreadsheet, PortalJson }

public sealed record ReadEInvoice(
    string FileName, byte[] Xml, EInvoiceContent? Content, string? Error,
    EInvoiceSourceKind Kind = EInvoiceSourceKind.Xml,
    byte[]? RawSource = null);       // JSON hoặc workbook, để lưu vết
```

Chỉ 3 chỗ tạo `ReadEInvoice` (2 reader + 1 chỗ trong Excel reader) và 1 chỗ dùng trong handler — thay đổi gọn.
Lợi thêm: từ đây có thể lưu luôn workbook Excel làm bằng chứng (hiện đang **không** lưu).

### 2.3 Bộ đọc JSON → `EInvoiceContent`

Đây là việc mới, không có sẵn để port. SlineEtax có `GetInvoiceDetailAsync` (dòng 808–1.002) parse `hdhhdvu`
thành `InvoiceLineItem` của nó — dùng làm tham chiếu, nhưng phải map sang `EInvoiceContent` của SlineBook.

**Đã đối chiếu với JSON detail thật** (9 hóa đơn thật do SlineEtax đồng bộ trước đây, còn ở
`%LOCALAPPDATA%\DvcTaxWpf\Invoices\Json\<MST>\*.json`). JSON detail chứa **gần như toàn bộ mô hình TT78**, không
phải bản rút gọn:

| Trường `EInvoiceContent` | Khóa JSON cổng | Kết quả kiểm |
|---|---|---|
| `TemplateCode` / `Series` / `InvoiceNo` | `khmshdon` / `khhdon` / `shdon` | có; **`shdon` là số** (69, 4034124) chứ không phải chuỗi → phải chuyển sang chuỗi |
| `InvoiceDate` | `tdlap` | có, nhưng **xem cảnh báo múi giờ bên dưới** |
| `SellerTaxCode` `SellerName` `SellerAddress` | `nbmst` `nbten` `nbdchi` | có |
| `BuyerTaxCode` `BuyerName` `BuyerAddress` | `nmmst` `nmten` `nmdchi` | có |
| `TotalBeforeTax` `TotalTax` `TotalAmount` | `tgtcthue` `tgtthue` `tgtttbso` | có |
| `TotalFee` | `tgtphi` | có (null khi không có phí) |
| `Currency` / `ExchangeRate` | `dvtte` / `tgia` | có (`VND` / `1.0`) |
| `PaymentMethodText` | `thtttoan` (`TM/CK`) | có |
| `TaxAuthorityCode` | `cqt` | có, dạng `"9901"`; **cần đối chiếu với `MCCQT` trong XML của cùng hóa đơn** để chắc là cùng nghĩa |
| Dòng hàng (`Lines`) | `hdhhdvu[]`: `stt` `ten` `dvtinh` `tchat` `sluong` `dgia` `stckhau` `tlckhau` `thtien` `ltsuat` `tsuat` `tthue` `thtcthue` | có đủ |
| `Taxes` | **`thttltsuat[]`**: `tsuat` `thtien` `tthue` | có sẵn, **không cần suy từ dòng** (khớp `EInvoiceTaxContent` 1-1) |
| `Related` (thay thế / điều chỉnh) | `tthdclquan` (bool) + `khmshdgoc` `khhdgoc` `shdgoc` `tdlhdgoc` `gchdgoc` `lhdgoc` `nbmstgoc` + mảng `hdonLquans` | **có trường**, chưa có mẫu thật để chốt cách đọc |

Chi tiết đáng chú ý:

- `ltsuat` của dòng là chuỗi thuế suất đúng như `VatRateText` cần (`"KKKNT"`, `"8%"`); `tsuat` là số (`0.0`, `8.0`).
  Ưu tiên `ltsuat`, vì nó phân biệt được KCT/KKKNT mà số không làm được.
- `tchat` của dòng (1 = hàng hóa…) map thẳng vào `EInvoiceLineContent.Nature`.
- `tlckhau` / `stckhau` có sẵn cho chiết khấu dòng → map vào `DiscountRate` / `DiscountAmount`.

### 2.3.1 Cảnh báo múi giờ — lỗi lệch một ngày (đã kiểm chứng)

`tdlap` là **thời điểm UTC**, không phải ngày. Ví dụ thật: `2026-10-04T17:00:00Z`.
17:00Z = **00:00 ngày 05/10** giờ Việt Nam. SQLite của SlineEtax lưu `2026-10-05` (đã đối chiếu bảng `Invoices`).

Hệ quả nếu làm sai:

- Lấy `tdlap[..10]` → `2026-10-04` → **lệch một ngày**.
- Hóa đơn `2026-10-31T17:00:00Z` sẽ rơi vào **tháng 10 thay vì tháng 11** → sai kỳ kê khai, sai kỳ khóa sổ.
- Cùng một hóa đơn đến từ XML (`NLap = 2026-11-01`, ngày địa phương) và từ JSON (nếu parse sai) sẽ ra hai ngày
  khác nhau → hộp thư hiển thị sai, dù khoá chống trùng vẫn khớp.

Bắt buộc: parse `tdlap` thành `DateTimeOffset` rồi `TimeZoneInfo.ConvertTime(..., Asia/Ho_Chi_Minh)` (hoặc
`TimeZoneInfo.FindSystemTimeZoneById("SE Asia Standard Time")` trên Windows), lấy `DateOnly`. Đây đúng là việc
`InvoiceDateParser` của SlineEtax làm. Phải có unit test biên tháng: `2026-10-31T17:00:00Z → 2026-11-01`.

Lưu ý: `EInvoiceXmlReader` đọc `NLap` (ngày địa phương, không có giờ) nên **không** bị lỗi này — chỉ nhánh JSON mới có.

### 2.3.2 Chỗ còn phải chốt bằng một hóa đơn thật

- **Hóa đơn thay thế / điều chỉnh**: bộ trường có đủ nhưng 9 mẫu hiện có đều là hóa đơn thường, nên chưa biết
  `tthdclquan` / `shdgoc` / `lhdgoc` được điền thế nào. Cần một hóa đơn thay thế hoặc điều chỉnh thật để chốt
  map sang `EInvoiceRelatedContent`, nếu không ADR-061 phải dùng nút **Xử lý** bằng tay cho nguồn cổng thuế.
- **`tthai`**: cả 9 mẫu đều `1` (hóa đơn bình thường). Giá trị của hóa đơn đã hủy / đã bị thay thế **chưa xác định**.
  Ghi nhận thêm: hiện **không reader nào của SlineBook đặt `EInvoiceIssues.Canceled`** (chỉ có `MarkReplaced()` khi
  hóa đơn thay thế xuất hiện) — đây là lỗ hổng có sẵn, không do thay đổi này gây ra. Đừng đoán giá trị `tthai`;
  nếu chốt được thì cải thiện luôn cả hai nhánh, nếu không thì giữ nguyên hành vi hiện tại.
- **Hóa đơn máy tính tiền**: mới có một XML trong `Invoices\Xml\` (không có JSON tương ứng) để đối chiếu tuyến
  `sco-query`.

Các mẫu JSON thật nằm ngoài repo và **không được commit** (quy tắc 6). Fixture cho test phải là dữ liệu tổng hợp
có cùng bộ khoá, theo đúng cách `EInvoiceSamples.cs` đang làm.

### 2.4 Hệ quả về hiệu năng (phải nói trước với người dùng)

Detail là **một request cho mỗi hóa đơn**, không có lô. Nhịp bắt buộc ≥ 1 s/request:

| Số hóa đơn | Thời gian tối thiểu |
|---|---|
| 50 | ~1 phút |
| 200 | ~3,5 phút |
| 1.000 | ~17 phút |

So với cách chỉ tải ZIP XML (1–3 request), đây là thay đổi lớn về trải nghiệm. Bắt buộc:

- Thanh tiến trình theo **số hóa đơn đã lấy**, không phải theo trang.
- Nút **Hủy**, dừng trong ≤ 2 giây.
- Bỏ qua hóa đơn đã có trong hộp thư (cùng MST + ký hiệu + số) → lần tải sau nhanh hơn nhiều. Cần một query
  "đã có" trước khi gọi detail; cái này Application đã có sẵn dữ liệu để làm.
- Ghi rõ trong hộp thoại: "Sẽ lấy chi tiết từng hóa đơn, khoảng N giây".

---

## 3. Fallback gõ captcha tay (D3)

### 3.1 Chính sách

| Tình huống | Hành vi |
|---|---|
| Giải tự động, CQT nhận | tiếp tục bình thường |
| CQT báo **captcha sai** (`999`) | thử captcha mới, tối đa 3 lần |
| Lần thứ 4 vẫn `999` | **bật chế độ tay**: hiện ảnh captcha cho người dùng gõ |
| Người dùng gõ cũng sai | lấy challenge **mới** (captcha dùng một lần), hỏi lại; tối đa 5 lần rồi dừng |
| Người dùng bấm Hủy / đóng | dừng cả lượt tải, không nhập gì |
| **Không tải được captcha** (mạng, HTTP lỗi, JSON hỏng) | **không** hỏi người dùng, báo lỗi — không có gì để gõ |
| **Sai mật khẩu** (`bad_pw`) / **tài khoản khóa** (`locked`) | **không** hỏi người dùng, dừng ngay |

Đúng ý D3: chỉ bật tay khi lỗi là "captcha không đúng", loại trừ lỗi đăng nhập và lỗi tải captcha.

Chi tiết quan trọng: khi đã bật tay, **giữ chế độ tay cho hết lượt tải** (mỗi trang tra cứu cần một captcha mới;
nếu bảng glyph đã hỏng thì mỗi trang sẽ hỏi lại từ đầu — rất mệt). Hộp thoại có tick
"**Dùng captcha tay cho cả lượt này**", mặc định bật khi đã tự động thất bại.

### 3.2 Hợp đồng

```csharp
public sealed record CaptchaChallenge(string Key, string Svg);
public enum CaptchaAskReason { AutoFailedThreeTimes, UserTypedWrong }

public interface ICaptchaAnswerPrompter
{
    /// <summary>Trả về đáp án, hoặc null khi người dùng hủy.</summary>
    Task<string?> AskAsync(CaptchaChallenge challenge, CaptchaAskReason reason, CancellationToken ct);
}
```

`ICaptchaAnswerPrompter` đặt ở Application; `PortalFetchDialog.razor` cài đặt nó. Handler truyền xuống fetcher.
Nhờ vậy: UI không tham chiếu Infrastructure (quy tắc 5), fetcher không biết gì về Blazor.

Phía fetcher: một `CaptchaAnswerProvider` nhỏ giữ trạng thái `auto → manual`, đếm số lần `999`, và gọi prompter.
Nó là chỗ duy nhất quyết định "khi nào hỏi người".

### 3.3 Hiển thị SVG an toàn

SVG là XML có thể mang `<script>`/`onload`. **Không** chèn inline bằng `MarkupString`. Dùng:

```html
<img src="data:image/svg+xml;base64,@Convert.ToBase64String(Encoding.UTF8.GetBytes(svg))" />
```

Trình duyệt **không thực thi script** trong SVG khi nạp qua `<img>`. Rẻ, an toàn, không cần thư viện sanitize.
Kèm ô nhập 6 ký tự, nút **Gửi**, **Hủy**, và dòng giải thích ngắn.

---

## 4. Kiến trúc đích

```
UI  EInvoiceInbox.razor ──► PortalFetchDialog.razor  (cài ICaptchaAnswerPrompter)
        │ ICommandHandler<FetchPortalInvoicesCommand, Result<ImportEInvoicesResult>>
        ▼
Application
  Portal/FetchPortalInvoicesHandler.cs  ──► IPortalInvoiceFetcher     (mới)
        │                                  IPortalCredentialStore     (mới)
        │                                  ICaptchaAnswerPrompter     (mới)
        │                                  IEInvoiceReader            (đã có)
        ▼
Infrastructure
  Portal/Gdt/GdtPortalClient.cs           (gateway rút gọn: auth, query, detail, export-xml)
  Portal/Gdt/GdtRequestPacer.cs           (1.000 ms + jitter, cooldown 429)
  Portal/Gdt/PortalInvoiceJsonReader.cs   (JSON detail → EInvoiceContent)   ← mới
  Portal/Captcha/GdtSvgCaptchaSolver.cs   (port nguyên thuật toán)
  Portal/PortalCredentialStore.cs         (DPAPI + JSON)
```

### 4.1 Hợp đồng tải

```csharp
public sealed record PortalFetchRequest(DateOnly FromDate, DateOnly ToDate,
    bool IncludePurchase = true, bool IncludeSold = true, bool DownloadOriginalXml = true);

public sealed record PortalFetchResult(
    IReadOnlyList<ReadEInvoice> Invoices,   // JSON đã parse + XML nếu có
    int Queried, int WithXml, int SkippedExisting,
    IReadOnlyList<string> Warnings);

public interface IPortalInvoiceFetcher
{
    Task<PortalFetchResult> FetchAsync(string companyTaxCode, PortalFetchRequest request,
        IProgress<PortalFetchProgress>? progress, ICaptchaAnswerPrompter? prompter, CancellationToken ct);
}
```

`ReadEInvoice` đã là đúng kiểu trung gian (có `Content` + `Xml` + `Kind`), nên handler chỉ cần đưa danh sách này
vào phần lõi của `ImportEInvoicesHandler`. Đề nghị tách lõi đó thành một phương thức dùng chung
(`ImportAsync(IEnumerable<ReadEInvoice>, …)`) để **không nhân đôi** toàn bộ logic chống trùng/xếp hạng.

### 4.2 Những gì không port

`InvoiceXmlParser`, `InvoiceXmlSynthesizer`, `InvoiceDetailJsonService`, `IInvoiceRepository`,
`SqliteInvoiceRepository`, `InvoiceKey`/`InvoiceLineageService`, `ExportInvoicePackageUseCase`,
`OpenXmlInvoiceExporter`, `WebView2PdfRenderer`, `InvoicesViewModel` — SlineBook có mô hình riêng, tốt hơn cho
mục tiêu của nó. Đặc biệt **không** port `InvoiceXmlSynthesizer`: JSON là nguồn chính rồi thì không cần chế XML
giả, và chế XML giả sẽ làm nhãn "tệp gốc" thành dối.

### 4.3 HttpClient riêng mỗi lượt

SlineEtax đăng ký gateway **singleton** với một `CookieContainer` dùng chung. SlineBook chạy nhiều đơn vị →
mỗi lượt tải phải có `HttpClient` + `CookieContainer` **riêng**, tạo và huỷ trong phạm vi lượt. Dùng chung sẽ
lẫn phiên giữa hai công ty (triệu chứng: đăng nhập đúng mà tra ra hóa đơn của công ty khác).

---

## 5. Rủi ro

| Rủi ro | Mức | Giảm thiểu |
|---|---|---|
| **`tdlap` là UTC, không phải ngày** → lệch 1 ngày, sai kỳ kê khai | **Cao — đã xảy ra nếu parse `[..10]`** | Convert sang giờ Việt Nam rồi lấy ngày; unit test biên tháng (§2.3.1) |
| Chưa xác định cách đọc hóa đơn thay thế/điều chỉnh trong JSON | TB | Cần 1 mẫu thật; nếu không → dùng nút **Xử lý** bằng tay |
| `tthai` chưa rõ nghĩa các giá trị hủy/thay thế | TB | Không đoán; giữ hành vi hiện tại, ghi vào ADR |
| Cổng đổi font SVG → bảng 61 glyph sai | Cao | Glyph lạ → thất bại + log **hash**, bổ sung bảng; fallback gõ tay (D3) là đường sống |
| Cổng đổi sang captcha ảnh | Thấp–TB | Ngoài phạm vi; tính năng dừng, đường lùi là xuất ZIP từ SlineEtax |
| Nhập JSON làm nhãn "tệp gốc" sai, chặn nâng cấp XML | **Cao nếu bỏ qua** | Thêm `EInvoiceFile.Kind`, `withOriginal` chỉ đếm `Xml` (§2.2) |
| Tải chi tiết quá lâu (N request × 1 s) | Cao về trải nghiệm | Tiến trình theo số hóa đơn, hủy được, bỏ qua hóa đơn đã có |
| Cổng đổi API (`/api/…`, `search`, `ckey`) | Cao (đã xảy ra 10/2026) | Gom endpoint/hằng số một chỗ; test `HttpMessageHandler` giả; log đã che token |
| Bị chặn tạm (429/403) | TB | Pacer + cooldown `Retry-After`; không chạy nền |
| Lẫn phiên giữa hai công ty | TB | HttpClient/CookieContainer riêng mỗi lượt |
| Log lộ đáp án captcha | TB | Viết lại 3 dòng log khi port (§1) |
| Port máy móc vi phạm quy tắc 2/5/11 | TB | Comment tiếng Anh, text vào `PortalTexts.cs`, dùng `SbFormat` |

---

## 6. Kế hoạch và ước lượng

| Bước | Nội dung | Đầu ra | Ước lượng |
|---|---|---|---|
| **0** | Chốt cách đọc `tdlap` (đã kiểm chứng), lấy **1 hóa đơn thay thế/điều chỉnh thật** nếu có; ghi ADR-062 | Bảng map chốt + ADR | 0,5 ngày |
| 1 | Khung Application: `PortalInvoices.cs`, `IPortalInvoiceFetcher`, `IPortalCredentialStore`, `ICaptchaAnswerPrompter`, `PortalTexts.cs`, DI, kiểm quyền | build sạch | 1 ngày |
| 2 | Port `GdtSvgCaptchaSolver` + test + fixture `1.svg` | giải đúng `QE6AAR` | 0,5–1 ngày |
| 3 | Port gateway rút gọn + `GdtRequestPacer` + `PortalCredentialStore`; HttpClient riêng mỗi lượt | đăng nhập + tra cứu + detail chạy từ dev tool | 2–3 ngày |
| 4 | `PortalInvoiceJsonReader` (JSON → `EInvoiceContent`) + test với phản hồi thật | hóa đơn có dòng hàng, đúng thuế suất | 1,5–2 ngày |
| 5 | `EInvoiceFile.Kind` + migration + sửa xếp hạng + test (XML nâng cấp JSON, không tạo trùng) | chống trùng đúng | 1 ngày |
| 6 | Tách lõi nhập dùng chung; `FetchPortalInvoicesHandler`; bỏ qua hóa đơn đã có; báo cáo | nhập được vào hộp thư | 1–1,5 ngày |
| 7 | `PortalFetchDialog.razor`: đăng nhập, tiến trình, hủy, **fallback captcha tay** | dùng được đầu–cuối | 2 ngày |
| 8 | Tài liệu: ADR-062, `hoa-don-dien-tu.md` (§1, §5, §6, §7), `ARCHITECTURE.md`, README | — | 0,5 ngày |

**Tổng: 10–13,5 ngày** (bản 2 là 5,5–8,5; phần tăng nằm ở D2: bộ đọc JSON, `EInvoiceFile.Kind`, tải từng hóa đơn).
Vẫn **không thêm package, không tăng kích thước bản cài**.

Thứ tự: làm bước 2–3 trước (độc lập, rủi ro thấp, kiểm bằng dev tool), rồi 4–6, cuối cùng là giao diện.

---

## 7. Tiêu chí nghiệm thu

1. Tải 1 tháng của đơn vị thử nghiệm: số hóa đơn nhập khớp số CQT báo, **mọi hóa đơn đều có dòng hàng** (lấy từ JSON).
2. Hóa đơn không có XML gốc trên cổng: vẫn nhập được đầy đủ dòng hàng; nhãn nguồn ghi **JSON**, không ghi "tệp gốc".
3. Hóa đơn có XML: tải thêm được; lần nhập sau **nâng cấp** bản ghi, **không** tạo hóa đơn trùng, không mất dữ liệu
   đã duyệt (nếu đã lập chứng từ thì chỉ gắn thêm tệp).
4. Chạy lần hai cùng kỳ: 0 hóa đơn mới, và **không gọi detail** cho hóa đơn đã có.
5. Hủy giữa lúc tải: dừng ≤ 2 giây, không nhập dở.
6. Fallback captcha tay: sau 3 lần `999` thì hiện ảnh; gõ đúng → chạy tiếp. Sai mật khẩu → **không** hiện ảnh.
   Mất mạng khi lấy captcha → **không** hiện ảnh.
7. SVG hiển thị qua `<img>` (kiểm bằng cách nhúng thử một SVG có `<script>`, script không chạy).
8. Nhịp request ≥ 1.000 ms (đo bằng log); log không có đáp án captcha, mật khẩu, token.
9. Hai công ty tải liên tiếp: không lẫn phiên.
10. `dotnet build SlineBook.sln -c Release -warnaserror` sạch; test chỉ chạy khi chủ dự án yêu cầu (quy tắc 10).

---

## 8. Việc phải xác minh trước khi viết code

Đã xác minh bằng 9 JSON detail thật (§2.3): trường tiền tệ, phí, thuế, dòng hàng, tổng thuế theo thuế suất và
cách đọc `tdlap`. Còn lại:

1. **Một hóa đơn thay thế hoặc điều chỉnh thật** → chốt `tthdclquan` / `shdgoc` / `khhdgoc` / `lhdgoc` /
   `hdonLquans` map sang `EInvoiceRelatedContent` thế nào.
2. **Nghĩa các giá trị `tthai`** cho hóa đơn đã hủy / đã bị thay thế.
3. **Hóa đơn máy tính tiền**: detail trả ở `/api/sco-query/...` có cùng bộ khoá không (mới có một mẫu XML).
4. Giới hạn số ngày mỗi truy vấn danh sách (SlineEtax đã xử lý nhưng cần biết con số thực tế).
5. Tốc độ thật của `GET /invoices/detail`: có bị giới hạn/429 riêng không, vì đây là request lặp nhiều nhất.

---

## 9. Thiết kế dữ liệu lưu hóa đơn (đã duyệt và đã làm 11/12/2026)

### 9.1 Nguyên tắc

1. **Metadata chuẩn hóa để truy vấn** — đã có trong `einvoice` / `einvoice_line` / `einvoice_tax`; không đổi.
2. **Nội dung gốc lưu nguyên văn (verbatim)** để đối chiếu và để parse lại khi cần — JSON detail và XML gốc.
   Không lưu bản đã chuẩn hóa thay cho bản gốc: nếu sau này phát hiện đọc sai một trường (ví dụ hóa đơn thay
   thế), còn dữ liệu thật để sửa mà không phải gọi lại cổng thuế.
3. **Một hóa đơn một bản JSON** (bản mới nhất), **nhiều XML nếu thật sự khác nhau**. JSON là ảnh chụp tại thời
   điểm tải; XML là tệp pháp lý, chỉ thêm chứ không thay.
4. **Không lưu gì ngoài CSDL bộ dữ liệu.** Sao lưu/phục hồi/chuyển máy đã có sẵn một đường; để tệp trên đĩa sẽ
   làm bộ dữ liệu không còn tự chứa.

### 9.2 Kích thước thật (đo trên 9 hóa đơn thật)

| Loại | Kích thước | Ghi chú |
|---|---|---|
| JSON detail | **4,3 – 4,8 KB**/hóa đơn (1 dòng hàng) | phần lớn là header ~150 trường; 10 dòng hàng ước ~5–6 KB |
| XML gốc | **0,8 – 8,7 KB**/hóa đơn | chỉ có khi bên bán nộp; hóa đơn máy tính tiền ~0,8 KB |
| Tổng thêm | **~5 KB luôn có + ~8 KB khi có XML** | 1.000 hóa đơn ≈ 13 MB thô, ít hơn nhiều sau khi `pg_dump` nén |

So với một bộ dữ liệu kế toán bình thường, đây là mức chấp nhận được.

### 9.3 Thay đổi schema (2 cột + 1 index)

**`einvoice.source_kind`** — nguồn tốt nhất đã có cho hóa đơn này (`Xml` > `PortalJson` > `Spreadsheet`).

- Hiện `EInvoiceHandlers` suy ra "có tệp gốc" bằng **sự tồn tại** của dòng `einvoice_file`. Đó là suy luận ngầm,
  và sẽ sai ngay khi `einvoice_file` chứa cả JSON. Thay bằng một cột tường minh.
- Dùng luôn cho thứ hạng khi nhập trùng, thay cho join đếm file: `Xml=3`, `PortalJson=2`, `Spreadsheet=1`.
- Lợi thêm: hộp thư hiện được nhãn nguồn mà không phải join.

**`einvoice_file.kind`** — `Xml` / `PortalJson` / `Spreadsheet` (mặc định `Xml` cho dữ liệu cũ).

**Index một phần** để bảo đảm "một JSON cho một hóa đơn", vẫn cho phép nhiều XML:

```sql
create unique index ix_einvoice_file_portal_json
  on einvoice_file (einvoice_id) where kind = 'PortalJson';
```

### 9.4 Quy tắc ghi

| Nguồn | Ghi vào `einvoice_file` | Ghi đè? |
|---|---|---|
| XML gốc | `kind = 'Xml'`, tên `{MST}_{mẫu}_{ký hiệu}_{số}.xml` | Không; bỏ qua nếu **cùng SHA-256** đã có |
| JSON detail | `kind = 'PortalJson'`, tên `{MST}_{mẫu}_{ký hiệu}_{số}.json` | **Có** — thay bản cũ của cùng hóa đơn (index một phần ở trên) |
| Bảng kê Excel (nếu muốn giữ) | `kind = 'Spreadsheet'`, tên như hiện tại | Không; bỏ qua nếu cùng SHA-256 |

Đã lập chứng từ thì giữ nguyên quy tắc hiện có (ADR-056): **chỉ gắn thêm tệp/metadata, không thay dữ liệu đã
duyệt**. JSON của hóa đơn đã duyệt vẫn được cập nhật vì không làm đổi số liệu đã hạch toán — cần chốt rõ điểm này
(xem câu hỏi 3).

### 9.5 Migration và backfill

| Migration | Nội dung |
|---|---|
| `AddEInvoiceSourceKind` | `einvoice_file.kind` (varchar 15, not null, default `Xml`); `einvoice.source_kind` (varchar 15, not null, default `Spreadsheet`); index một phần; backfill `source_kind = 'Xml'` cho hóa đơn đang có dòng `einvoice_file` |

Backfill chạy trong chính migration (một câu `update ... where exists (...)`); dữ liệu cũ của Excel giữ
`Spreadsheet`, đúng như hành vi hiện tại.

### 9.6 Ảnh hưởng tới mã nguồn

- `EInvoiceSourceKind` (Domain) + `EInvoice.SourceKind`.
- `ReadEInvoice` thêm `Kind` và `RawSource` (bytes của nguồn không-XML); 3 chỗ tạo, 1 chỗ dùng.
- `EInvoiceHandlers`: `Rank()` đọc `SourceKind` thay vì join; `Attach()` nhận `Kind`; thêm `AttachOrReplaceJson()`.
- `EInvoiceFile` constructor nhận `Kind`.

### 9.7 Phương án đã cân nhắc và không chọn

| Phương án | Vì sao không chọn |
|---|---|
| Bảng riêng `einvoice_portal_detail` (1-1 với hóa đơn) | Đúng ngữ nghĩa "một bản mới nhất" nhưng thêm bảng, thêm join, và phải làm lại cơ chế cascade/restore mà `einvoice_file` đã có |
| Lưu JSON/XML ra đĩa (`%APPDATA%`) | Sao lưu/phục hồi bộ dữ liệu sẽ **không** mang theo; chuyển máy mất bằng chứng; trái với "một bộ dữ liệu một CSDL" |
| Cột `jsonb` trên `einvoice` | Truy vấn được bằng SQL nhưng inflate bảng chính (mọi truy vấn danh sách đều chạm), và không còn là bản nguyên văn từng byte |
| Không lưu JSON, chỉ lưu bản đã chuẩn hóa | Mất khả năng sửa khi đọc sai trường; phải gọi lại cổng thuế cho từng hóa đơn |

### 9.8 Đã chốt (11/12/2026)

1. Hai cột + index, **không** thêm bảng cho JSON.
2. **Không** lưu file Excel bảng kê.
3. JSON mới **thay** bản cũ cả khi hóa đơn đã lập chứng từ, vì nó mang trạng thái mới (bị thay thế / bị điều chỉnh).
   Số liệu đã duyệt không đổi.
4. **Có** bảng `portal_fetch_run` ghi lịch sử từng lượt tải.

### 9.9 Đã triển khai

- Migration `AddEInvoicePortalSources`: `einvoice.source_kind`, `einvoice_file.kind`, bảng `portal_fetch_run`,
  index `ix_portal_fetch_run_started_at`; backfill `source_kind = 'Xml'` cho hóa đơn đang có tệp, mặc định
  `'Spreadsheet'` cho phần còn lại.
- Index một phần đặt trên **cặp cột** `(e_invoice_id, kind)`, lọc `kind = 'PortalJson'`: EF gộp hai `HasIndex` cùng
  một cột thành một, nên nếu chỉ đặt trên `e_invoice_id` thì index thường bị mất. Với cặp cột, cả index thường và
  index một phần cùng tồn tại.
- `EInvoice.Create` nay **bắt buộc** truyền `EInvoiceSourceKind`, để không còn đường tạo hóa đơn với nguồn sai.
- `ReadEInvoice` thêm `Kind` và `RawSource`; reader Excel gắn `Spreadsheet`.
- Thứ hạng khi nhập trùng: `(int)SourceKind * 2 + (MissingDetail ? 0 : 1)` — XML > JSON > Excel; trong cùng nguồn
  thì bản có dòng hàng thắng.
- JSON được lưu/thay ở mọi nhánh (kể cả hóa đơn đã lập chứng từ); XML chỉ thêm khi chưa có cùng SHA-256.
- Chưa làm: ghi dòng `portal_fetch_run` (thuộc bước có luồng tải) và test luồng JSON (cần bộ đọc JSON ở bước 4).

---

## 10. Tiến độ (11/12/2026)

- **Đã làm**
  - Bước 0: ADR-062.
  - Bước 2: `IPortalCaptchaSolver` + `GdtSvgCaptchaSolver` (port, bỏ hook OCR chết, không log đáp án) + fixture captcha
    thật + 6 test.
  - Bước 4: `PortalInvoiceJsonReader` (JSON detail → `EInvoiceContent`, `tdlap` đổi sang giờ Việt Nam, `shdon` dạng số)
    + 6 test.
  - Bước 5: schema (`EInvoice.SourceKind`, `EInvoiceFile.Kind`, `portal_fetch_run`) + migration + thứ hạng theo nguồn
    + JSON thay thế ở mọi nhánh + giữ JSON khi XML thay thế dòng.
  - Một phần bước 6: `EInvoiceFileReader` định tuyến tệp `.json`, nên luồng tải chỉ cần trả về `EInvoiceSourceFile`
    và dùng lại `ImportEInvoicesCommand` — **không phải sửa handler**.
  - Bước 3: `GdtPortalClient` (đăng nhập, tra cứu, detail, export-xml) + `PortalRequestPacer` + `PortalCredentialStore`
    (DPAPI) + `ICaptchaAnswerPrompter` (hợp đồng cho hộp thoại gõ tay ở bước 7) + 17 test dùng fixture của SlineEtax.
  - Bước 6: `PortalQueryScope`, `PortalDateChunks` (chia khoảng theo giới hạn cổng), `IPortalSession`/`PortalSession`,
    `FetchPortalInvoicesHandler` (nhập vào hộp thư qua đúng `ImportEInvoicesCommand`, ghi `portal_fetch_run`, chỉ xin
    XML cho hóa đơn chưa có XML) và **lệnh DevTool `portal-fetch`** chạy thẳng lên cổng thật.
  - Bước 7: `PortalFetchDialog` (modal) + `PortalFetchTexts` + CSS `sb-btn-success` và các lớp của hộp thoại; tiến
    trình chi tiết (đã tải/tổng, phần trăm, hóa đơn đang xử lý, đếm XML/lỗi), báo cáo lỗi theo từng hóa đơn và nút
    **thử lại chỉ các hóa đơn lỗi**; nút
    **Tải từ cổng thuế** (xanh chính) đứng trước **Nạp hóa đơn** (xanh lá); badge nguồn nhỏ trong ô số hóa đơn
    (`XML` / `JSON` / `Bảng kê`); combobox nhóm 5/6/máy tính tiền; tiến trình, hủy, fallback gõ captcha, bảng kết quả
    có cảnh báo và nút sao chép.
  - Sau bước 7: hàng đợi `portal_pending_invoice` + menu **Quản lý hóa đơn** (tab "Lượt tải hóa đơn", "Hóa đơn chờ tải lại"),
    migration `AddPortalPendingInvoices`; xóa hóa đơn thì xóa luôn dòng chờ.
- **Còn lại**
  - Bước 8: phần tài liệu còn lại (`ARCHITECTURE.md`, README) và chạy thử giao diện trên máy chủ dự án.
  - Bước 8: tài liệu còn lại (`ARCHITECTURE.md`, README).
- **Kiểm thử** (11/12/2026, sau bước 7): `dotnet test --solution SlineBook.sln -c Release --no-build` — **351/351 đạt**.
- **Đổi luồng ở bước 7:** handler chạy 2 pha (tra hết danh sách rồi mới tải chi tiết) để biết tổng số; nhập theo lô
  200; `PortalFetchProgress` thêm `Found/Xml/Failed/Current`; kết quả trả danh sách lỗi kèm hóa đơn để thử lại.
  Lần chạy trước (sau bước 4): `dotnet test --solution SlineBook.sln -c Release --no-build` — **326/326 đạt**,
  gồm 17 test mới. Hai lỗi đầu tiên đều ở test tự viết, không phải hồi quy: một tổng tiền cộng sai trong test ngoại
  tệ, một chuỗi tiếng Việt bị `JsonNode.ToJsonString()` escape nên so chuỗi thô không khớp (đã đổi sang mốc ASCII).
- **Ghi chú**
  - Hộp chọn tệp của nút **Nạp hóa đơn** vẫn chỉ lọc XML/ZIP/XLSX: tệp `.json` là bản cổng thuế trả về, người dùng
    không tự có. Đường nhập JSON chỉ dùng nội bộ cho luồng tải.
  - Thứ tự gửi tệp trong một lượt tải không còn quan trọng: XML đến trước hay sau JSON đều cho kết quả như nhau
    (JSON được giữ lại khi XML thay thế dòng).

---

## 11. Những gì cổng thuế bắt buộc (ghi lại để không mất)

Đã port từ SlineEtax, có bằng chứng là ứng dụng đó chạy được trên cổng thật:

- **Mỗi lượt tra cứu cần một captcha mới**, và captcha bị tiêu thụ ngay khi gửi — kể cả khi chuyển trang.
  Không dùng lại được.
- **Danh sách mua vào phải lọc theo "kết quả kiểm tra" (`ttxly`)**, mỗi nhóm một lượt riêng:
  - `5` — CQT đã cấp mã hóa đơn;
  - `6` — CQT đã nhận hóa đơn không mã;
  - `8` — CQT đã nhận hóa đơn có mã khởi tạo từ máy tính tiền.
  Bán ra và hóa đơn máy tính tiền thì tra một lượt không lọc `ttxly`.
  Vì vậy một kỳ mua vào + bán ra thường tốn khoảng 5–9 captcha, không phải 1.
- **Phân hệ API theo nguồn hóa đơn**: hóa đơn thường ở `/api/query/...`, hóa đơn máy tính tiền ở
  `/api/sco-query/...`. Danh sách, chi tiết và export-xml **phải cùng phân hệ**; ký hiệu hóa đơn máy tính tiền có
  ký tự thứ 4 là `M` (regex của cổng: `/^.{3}M/`).
- **Định dạng ngày trong bộ lọc**: `tdlap=ge=dd/MM/yyyyT00:00:00;tdlap=le=dd/MM/yyyyT23:59:59`. Gửi ISO sẽ bị
  HTTP 400 "Truy vấn không hợp lệ".
- **Giới hạn khoảng ngày** do cổng báo trong nội dung lỗi (ví dụ "không được lớn hơn 10 ngày"); phải đọc ra rồi
  chia nhỏ khoảng, không đoán trước con số.
- **Trạng thái `tthai`**: 1 mới, 2 thay thế, 3 điều chỉnh, 4 bị thay thế, 5 bị điều chỉnh, 6 hủy. Với 2/3, hóa đơn
  gốc nằm ở `khmshdgoc`/`khhdgoc`/`shdgoc`/`tdlhdgoc` (nguồn: quy tắc của SlineEtax).
- **Đăng nhập**: captcha sai → HTTP `999`; sai mật khẩu → `bad_pw`/`BadCredentials`; khóa → `locked`/`AccountLocked`.
  Chỉ `999` mới được thử lại captcha.
- **XML gốc lấy TỪNG hóa đơn bằng GET** `/api/{phân hệ}/invoices/export-xml?nbmst&khhdon&shdon&khmshdon`.
  Dùng POST kèm `{ ids: [...] }` thì cổng trả lỗi (đã thử 11/12/2026: toàn bộ lô hỏng).
- **"Cổng không có XML" là chuyện bình thường, không phải lỗi**: cổng trả **HTTP 500** kèm câu
  "CQT chưa có hồ sơ gốc để xuất XML cho hóa đơn này." (hoặc biến thể có "hồ sơ gốc" + từ phủ định), hoặc trả
  body rỗng, hoặc ZIP không có tệp `.xml`. Cả ba phải phân loại `NotAvailable` và **không** tính là lỗi.
- Kết quả chạy thật (11/12/2026, MST 0109752720, kỳ 11/10–10/11): đúng **14 hóa đơn** (1 + 3 + 1 mua vào, 9 bán ra,
  0 máy tính tiền bán ra) · **14/14 chi tiết** · **13 tệp XML gốc** · **1 hóa đơn đúng là không có XML** và được
  phân loại `NotAvailable` · **0 lỗi**. Lần chạy đầu dùng POST `export-xml` theo lô nên hỏng toàn bộ — bài học đã
  ghi ở trên.
