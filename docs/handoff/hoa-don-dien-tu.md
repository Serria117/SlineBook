# Handoff: nhập hóa đơn điện tử và hạch toán tự động

Cập nhật: 2026-12-11, tại commit `8a95b95`. Đọc [PROJECT_OVERVIEW.md](../PROJECT_OVERVIEW.md) trước (quy tắc chung),
rồi file này. Lý do của từng quyết định nằm trong [DECISIONS.md](../DECISIONS.md), từ ADR-055 đến ADR-063.

## 1. Nạp hóa đơn

- Nút **Nạp hóa đơn** nhận XML, ZIP chứa XML (tối đa 2.000 tệp, 200 MB sau giải nén) và Excel bảng kê xuất từ SlineEtax
  (sheet `DauVao_TongHop`/`DauVao_ChiTiet`, `DauRa_TongHop`/`DauRa_ChiTiet`). Từ 11/12/2026 còn nhận tệp `.json` là
  JSON chi tiết của cổng HĐĐT (dùng cho luồng tải trực tiếp, ADR-062); hộp chọn tệp không lọc `.json`.
- **Kho hóa đơn SLINE** (ADR-076, đặc tả `ket-noi-kho-hoa-don-sline.md`): `SyncInvoiceStoreCommand` đọc từng trang theo con trỏ,
  cùng quy tắc nạp như tệp. JSON đã có không bị thay; hóa đơn thiếu chi tiết xếp thấp nhất; hóa đơn bị xóa trên kho chỉ
  gắn `store_deleted_at`.
  Giao diện: nút **Đồng bộ từ kho SLINE** ở hộp thư (`StoreSyncDialog`), hộp thoại
  **Kết nối SLINE** (`SlineConnectionDialog`), nhãn **Đã xóa trên kho**; chữ ở `Pages/StoreSyncTexts.cs`. Hóa đơn kho thiếu
  chi tiết hiện nguồn là "Kho SLINE": nhận ra nhờ có mẫu số, vì bảng kê Excel không có mẫu số.
- Chiều mua hay bán suy ra từ MST của đơn vị. Hóa đơn của công ty khác bị từ chối.
- Chống trùng theo MST người bán, ký hiệu, số (và mẫu số khi cả hai nguồn đều có; Excel không có mẫu số).
  Nguồn đầy đủ hơn thay nguồn cũ: XML hơn Excel có chi tiết, hơn Excel thiếu chi tiết. Nếu đã lập chứng từ thì chỉ gắn
  thêm tệp gốc, không thay dữ liệu đã duyệt.
- Excel thiếu mẫu số, mã hàng, địa chỉ, mã CQT và số hóa đơn gốc của hóa đơn thay thế/điều chỉnh. Excel không thay được
  XML về mặt pháp lý.
- Không lập chứng từ được: đã hủy, đã bị thay thế, thiếu chi tiết, ngoại tệ, có phí, lệch tổng, thuế suất lạ.
- Hai tab: **Hóa đơn mua vào** (trong Mua hàng) và **Hóa đơn bán ra** (trong Bán hàng).

## 2. Lập chứng từ

- **Chỉ sinh chứng từ nháp**, không bao giờ tự ghi sổ.
- Số tiền lấy theo hóa đơn, không tính lại từ số lượng × đơn giá; chênh lệch làm tròn dồn vào dòng lớn nhất.
  Dòng chiết khấu riêng trừ vào dòng cùng thuế suất. Dòng khuyến mại hoặc 0 đồng bị bỏ qua và có cảnh báo.
- Mỗi nhóm hàng hóa, dịch vụ, TSCĐ một chứng từ.
- Nhiều thuế suất vẫn một chứng từ, bảng thuế một dòng mỗi thuế suất; màn hình Lập chứng từ có bảng **Tổng hợp thuế**.
  Thuế không được khấu trừ chia theo tài khoản của các dòng cùng thuế suất (`VatCost`, `voucher_line.vat_key`, ADR-063).
- Đối tượng: có MST thì được chọn sẵn để tạo; người mua không MST gom vào "Khách lẻ". Mặt hàng mới luôn phải duyệt.
- Màn hình **Lập chứng từ**: tạo/chọn mặt hàng, hệ số quy đổi ĐVT, **Tài khoản chung** (áp cho tất cả hoặc các dòng đã
  tick), gộp cả hóa đơn thành một dòng (được nhớ theo nhà cung cấp).
- **Lập hàng loạt** (nút bấm = lập tất cả; mũi tên = "Lập hóa đơn đã chọn") chỉ lập khi hóa đơn "chắc chắn":
  đối tượng đã nhớ, trùng MST hoặc khách lẻ (hoặc cho phép tạo đối tượng có MST); mọi dòng khớp **đã nhớ** hoặc
  **trùng mã** (bán ra), có tài khoản, tên không đổi khác; hoặc hóa đơn được nhớ là gộp một dòng; không có dòng bị bỏ;
  kỳ không bị dời do khóa sổ.

**Chiều ngược lại** (ADR-064): form chứng từ mua/bán nhập tay có nút **Chọn từ hóa đơn** (`EInvoiceFill.cs`,
`EInvoicePickDialog.razor`); hóa đơn gắn với chứng từ khi lưu. Một chứng từ có thể mang nhiều hóa đơn cùng đối tượng.

## 3. Tự học tài khoản

Thứ tự khi điền tài khoản (ADR-060):

1. Lựa chọn đã nhớ theo mã người bán hoặc tên dòng và ĐVT (`item_mapping`).
2. Mặt hàng trong danh mục trùng mã (bán ra) hoặc trùng tên; mặt hàng không có TK riêng thì lấy TK theo loại mặt hàng.
3. Tên gần giống: bỏ từ có chữ số và từ chỉ kỳ (`ItemMapping.LooseKeyOf`). Chỉ dịch vụ được điền sẵn mặt hàng.
4. TK đối tượng thường dùng.

Mức 3, 4 và "trùng tên" **không** được tính là chắc chắn khi lập hàng loạt. Màn hình ghi nhớ khớp (trong Mua hàng) cho
sửa và xóa những gì đã học.

## 4. Hóa đơn thay thế và điều chỉnh (nút **Xử lý**, ADR-061)

- Tìm hóa đơn gốc theo MST, ký hiệu, số (hóa đơn đã nạp, rồi dòng thuế của chứng từ); không thấy thì người dùng chọn.
- **Thay thế:** gốc chưa lập chứng từ thì gốc bị đánh dấu "đã bị thay thế" và lập từ hóa đơn mới. Chứng từ gốc chưa
  khóa, chưa thanh toán, chưa gạch nợ, chưa điều chỉnh thì thay bằng chứng từ nháp mới (đã ghi sổ phải xác nhận: bỏ ghi
  sổ, lập mới, xóa cũ). Còn lại chỉ ghi chênh lệch theo từng thuế suất.
- **Điều chỉnh:** phần giảm là chứng từ GM/GB gắn chứng từ gốc **đã ghi sổ**; phần tăng là chứng từ mua/bán riêng;
  không đổi tiền thì chỉ liên kết. Vừa giảm vừa tăng thì sinh cả hai, khi ghi sổ phần giảm gạch vào gốc trước, phần
  còn lại gạch với chứng từ tăng.
- **Hóa đơn gốc lập sai** (`AdjustmentKind.Correction`): ghi giảm thẳng TK của chứng từ gốc; kê khai về kỳ gốc.
  Chiết khấu, trả hàng, giảm giá: kỳ của ngày hạch toán; bên bán dùng TK giảm trừ doanh thu.
- Bên mua đổi được TK từng dòng (156 còn tồn, 632 đã bán, 154/642 đã dùng). Bên bán được nhắc chọn ngày hạch toán khi
  giảm trừ cho hàng bán năm trước.
- Phiếu hạch toán và dòng thuế không nhận số âm, nên giảm và tăng luôn là hai chứng từ.
- Quy tắc kỳ kê khai do chủ dự án chốt dựa trên bài hướng dẫn của đơn vị tư vấn và phần mềm; **chưa đối chiếu văn bản
  pháp luật gốc**.

## 5. Mã nguồn

| Việc | File |
|---|---|
| Đọc XML/ZIP, Excel | `src/SlineBook.Infrastructure/EInvoices/EInvoiceXmlReader.cs`, `EInvoiceExcelReader.cs` |
| Thực thể, khớp, tính dòng và thuế | `src/SlineBook.Domain/EInvoices/` (`EInvoice`, `EInvoiceMapping`, `EInvoicePosting`, `EInvoiceCorrectionPosting`) |
| Nạp, danh sách | `src/SlineBook.Application/EInvoices/EInvoiceHandlers.cs`; quy tắc nạp chung ở `EInvoiceImporter.cs` |
| Đồng bộ kho SLINE | `src/SlineBook.Application/SlineStore/` (lệnh, kết nối, chuyển đổi); `src/SlineBook.Infrastructure/SlineStore/` (tệp kết nối, HTTP); `InvoiceStoreState` |
| Đề xuất và gợi ý tài khoản | `.../EInvoiceDraft.cs` |
| Sinh chứng từ | `.../EInvoiceVouchers.cs` |
| Hàng loạt, ghi nhớ | `.../EInvoiceBatchAndMemory.cs` |
| Thay thế, điều chỉnh | `.../EInvoiceCorrections.cs` |
| Gạch nợ giữa hai chứng từ điều chỉnh | `CorrectionSiblings` trong `src/SlineBook.Application/Vouchers/VoucherCommands.cs` |
| Giao diện | `src/SlineBook.UI/Pages/EInvoiceInbox.razor`, `EInvoiceMemoryPage.razor`; `Components/EInvoiceVoucherDialog.razor`, `EInvoiceCorrectionDialog.razor` |

Migration: `AddEInvoiceInboxAndVatCategory`, `AddEInvoiceMatching`, `AddEInvoiceSales`, `AddVoucherLineVatKey`, `AddInvoiceStoreSync`.

## 6. Kiểm thử

- `tests/SlineBook.Domain.Tests/EInvoiceRulesTests.cs`
- `tests/SlineBook.Infrastructure.Tests/EInvoiceReaderTests.cs`, `EInvoiceFlowTests.cs`
- Kho SLINE: `SlineConnectionStoreTests.cs`, `SlineInvoiceStoreClientTests.cs`, `StoreInvoiceMapperTests.cs`,
  `InvoiceStoreSyncTests.cs` (máy chủ giả lập; mới biên dịch, chưa chạy lần nào tính đến 24/12/2026).
  Chữ và gộp dải ngày của giao diện: `tests/SlineBook.UI.Tests/StoreSyncTextsTests.cs` (mới biên dịch).
- Hóa đơn giả do `EInvoiceSamples.cs` tạo. Không đưa tệp trong `ref/` (hóa đơn thật, không commit) vào test.
- Toàn bộ 355 test đạt (2026-12-11, gồm test cho Chọn từ hóa đơn, ADR-064). Theo quy tắc dự án, chỉ chạy test khi chủ dự án yêu cầu.
- Giao diện chưa có test. Chưa có hóa đơn **thay thế** thật hay điều chỉnh **bán ra** thật để thử (mới thử bằng XML tự
  tạo); màn hình thay thế chưa được xem trực quan.

## 7. Việc còn lại

- Hóa đơn chiết khấu thương mại tách riêng (hiện chỉ cảnh báo).
- Hóa đơn ngoại tệ, có phí, lệch tổng (đang nhập tay).
- Hàng tặng chiết khấu 100%.
- Đọc PDF (đã để giai đoạn sau).

## Tiện ích Chrome gửi hóa đơn (ADR-065)

- App: `Infrastructure/Extension/ExtensionBridge.cs` (listener), `Application/EInvoices/ReceiveEInvoice.cs`, `Desktop/Services/ExtensionBridgeHost.cs`, `UI/Shell/EInvoiceInbound.cs`, `UI/Components/ExtensionBridgeDialog.razor`.
- Tiện ích: `D:\Personal\Project\Extension\InvoiceCapt` (ngoài repo, không có git), từ bản 1.8.0: `background.js` (`callSlineBook`), `content/invoice-ui.js` (`sendToSlineBook`), ô mã kết nối trong popup. Bản 1.7.3 cũ ở thư mục `InvoiceCapt-1.7.3-backup` bên cạnh.
- Đã thử đường gửi bằng chương trình tạm trên dữ liệu tạm; chưa thử tiện ích thật trên cổng thuế trong Chrome.
