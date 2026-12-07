# Thiết kế phân hệ chứng từ, công nợ và thu chi (bản chờ duyệt)

Trạng thái: kế hoạch đã duyệt ngày 2026-12-06; bước 6.1 và 6.2 đã làm; đợt 6, 7 và bước 8.1 đến 8.3 và 8.5 đã làm; 8.4 hoãn. Phân tích nghiệp vụ đầy đủ (bảng định khoản, sơ đồ) nằm ở trang artifact "Luồng hạch toán Mua Bán Thu Chi". Các quyết định D1–D12 đã được chủ dự án chốt ngày 2026-12-06 và ghi ở ADR-032 đến ADR-040 trong [DECISIONS.md](DECISIONS.md).

## 1. Nguyên tắc

1. **Chứng từ có ba loại dòng**: dòng hạch toán (`voucher_line`, mỗi dòng là một cặp một Nợ một Có), dòng thuế (`vat_line`), dòng kho (`inventory_line`, đợt 4).
2. **Cặp đối ứng bắt buộc.** Mỗi `voucher_line` có đúng một TK Nợ và một TK Có. Hóa đơn mua có thuế sinh hai dòng: `Nợ 156 / Có 331` (tiền hàng) và `Nợ 1331 / Có 331` (thuế). Không có bút toán nhiều Nợ nhiều Có không rõ cặp. Chứng từ nghiệp vụ khác cũng nhập theo từng cặp.
3. **Sổ cái sinh khi ghi sổ.** Mỗi `voucher_line` sinh hai dòng `ledger_entry` (bên Nợ và bên Có), mỗi dòng lưu `counter_account_id`. Báo cáo, Nhật ký chung, Sổ cái, Sổ chi tiết 111/112/131/331 đọc từ `ledger_entry`.
4. **Bộ sinh bút toán là hàm thuần** (`PostingEngine`): đầu vào là chứng từ nháp, chính sách có hiệu lực tại ngày hạch toán và bảng vai trò TK của chế độ; đầu ra là danh sách `voucher_line` và cảnh báo. Không đọc DB, test được bằng dữ liệu bộ nhớ.
5. **Vai trò TK, không viết cứng số TK.** Gói chế độ có thêm tệp JSON `posting_roles` (vd. `GOODS_INVENTORY`, `VAT_INPUT_GOODS`, `VAT_INPUT_FIXED_ASSET`, `VAT_OUTPUT`, `REVENUE_GOODS`, `REVENUE_SERVICE`, `REVENUE_DEDUCTION`, `COGS`, `PAYABLE_SUPPLIER`, `RECEIVABLE_CUSTOMER`, `EXPENSE_SELLING`, `EXPENSE_ADMIN`, `BANK_FEE`…) map sang số TK cho TT133, TT200, TT99. Bộ dữ liệu có thể ghi đè bằng TK chi tiết do doanh nghiệp mở (bảng `posting_role_override`, có hiệu lực theo ngày).
6. **Ba ngày**: ngày chứng từ, ngày hạch toán, ngày hóa đơn. Chính sách và khóa sổ theo ngày hạch toán; kỳ kê khai thuế theo ngày hóa đơn (chọn lại được).
7. **Thanh toán ngay đi qua công nợ** (ADR-033): hóa đơn luôn ghi `331`/`131`, nếu chọn thanh toán ngay thì sinh phiếu chi/thu (hoặc báo nợ/có) liên kết và gạch nợ 100%.
8. **Gạch nợ không sinh bút toán**: bảng `settlement` nối hai dòng sổ cái cùng đối tượng, cùng TK.
9. Tuân thủ quy tắc chung: số và ngày theo định dạng VN (rule 11), tìm kiếm qua `search_text` (rule 12), quyền kiểm ở tầng Application, không tự chạy test hồi quy (rule 10), mọi thay đổi schema bằng migration mới của dataset context.

### 1a. Tài khoản chi tiết và tài khoản ngân hàng (ADR-041, đã duyệt)

1. **Chỉ ghi sổ vào TK lá.** TK còn TK con đang dùng thì không ghi sổ trực tiếp (chặn cứng, thông báo "chọn TK chi tiết"). TK cha chỉ có số dư tổng hợp (cộng từ các TK con theo tiền tố số TK trên báo cáo). Nếu mọi TK con bị ngừng dùng, TK cha ghi sổ được trở lại.
2. **Thêm TK con vào TK đã có phát sinh hoặc số dư đầu kỳ thì bị chặn** cho tới khi có công cụ "chuyển phát sinh và số dư sang TK con" (làm sau). Doanh nghiệp nên mở TK con trước khi nhập liệu.
3. **Vai trò TK với TK có con.** Bộ giải vai trò: ghi đè của bộ dữ liệu, rồi TK mặc định của chế độ nếu là TK lá. Nếu TK mặc định không phải TK lá thì kết quả là "chưa xác định": dòng bắt buộc chọn một TK con, ô chọn chỉ hiện các TK con của TK mặc định. Người dùng đặt TK con mặc định lâu dài bằng `posting_role_override`.
4. **Danh mục tài khoản ngân hàng của đơn vị** (`bank_account`): mỗi tài khoản ngân hàng gắn **một TK kế toán lá** dưới 112 (1121 cho VND ở TT133, TT200; TT99 theo TK con doanh nghiệp tự mở). Ràng buộc 1-1: một TK lá chỉ gắn một tài khoản ngân hàng. Khi tạo tài khoản ngân hàng, có tùy chọn **tự tạo TK con** dưới TK cha người dùng chọn (số TK = số TK cha cộng số thứ tự, tên = ngân hàng và số tài khoản, nguồn `User`) và gắn luôn.
5. **Chứng từ ngân hàng chọn tài khoản ngân hàng, không chọn TK.** TK 112x của dòng lấy từ `gl_account_id`. Dòng có bên Nợ hoặc bên Có là TK ngân hàng lưu `debit_bank_account_id` hoặc `credit_bank_account_id`; chuyển tiền giữa hai tài khoản (T10) có cả hai. Sổ cái ghi `bank_account_id` theo từng bên, nên sổ tiền gửi và đối chiếu ngân hàng theo từng tài khoản. TK lá dưới 112 chưa gắn tài khoản ngân hàng thì không ghi sổ được trên chứng từ ngân hàng, và cảnh báo trên chứng từ khác.
6. **Quỹ tiền mặt** theo cùng nguyên tắc (nhiều quỹ, mỗi quỹ một TK lá dưới 111) nhưng chưa làm; chừa chỗ, không thêm bảng bây giờ.
7. **Đối tượng 131, 331 theo `partner_id`**, không mở TK con cho từng đối tượng. Nếu doanh nghiệp tự mở TK con dưới 131 hoặc 331 (ví dụ trong nước, nước ngoài) thì áp dụng điều 3.
8. Hệ quả cho kế hoạch: bảng `bank_account`, danh mục và màn hình tài khoản ngân hàng dời lên **đợt 6** (trước số dư đầu kỳ, vì số dư ngân hàng nhập theo từng tài khoản). Domain 6.1 đổi `PaymentBankAccountId` thành `BankAccountId` dùng cho cả chứng từ ngân hàng lẫn hóa đơn thanh toán chuyển khoản.

## 2. Schema đề xuất (dataset context `CompanyDbContext`)

Khóa chính UUIDv7 (`Entity`), cột kiểm toán và `xmin` theo `AuditableEntity`, chuỗi là `varchar(n)`, tiền `numeric(20,2)` (VND, số thập phân theo `business_profile`), số lượng `numeric(20,4)`.

| Bảng | Cột chính | Ghi chú |
|---|---|---|
| `voucher` | `voucher_type` varchar(30), `number` varchar(30), `voucher_date`, `posting_date`, `invoice_date` null, `partner_id` null, `description`, `status` (Draft, Posted), `payment_method` (None, Cash, Bank), `payment_cash_or_bank_id` null, `payment_amount`, `parent_voucher_id` null, `is_auto_generated`, `currency_code` varchar(3) = `VND`, `exchange_rate` numeric(18,6) = 1, `total_amount`, `posted_at`, `posted_by`, `search_text` | Duy nhất (`voucher_type`, `number`). Số lấy từ `code_sequence` (ADR-025). Chỉ mục `posting_date`, `partner_id`, `parent_voucher_id`. |
| `voucher_line` | `voucher_id`, `line_no`, `debit_account_id`, `credit_account_id`, `debit_bank_account_id` null, `credit_bank_account_id` null, `amount`, `partner_id` null (đối tượng của dòng), `item_id` null, `cost_item_id` null, `department_id` null, `description`, `vat_line_id` null | Dòng là cặp đối ứng. Đối tượng bắt buộc khi một trong hai TK là TK công nợ (131, 331, 141, 334, 138, 338…). |
| `ledger_entry` | `voucher_id`, `voucher_line_id`, `posting_date`, `side` (D, C), `account_id` (luôn là TK lá), `counter_account_id` (null chỉ khi `is_opening`), `amount`, `partner_id` null, `bank_account_id` null (lấy từ bên Nợ hoặc Có tương ứng của dòng), `currency_code`, `exchange_rate`, `is_opening`, `seq` | Chỉ ghi khi ghi sổ; bỏ ghi sổ thì xóa. Chỉ mục (`account_id`, `posting_date`), (`partner_id`, `account_id`), `voucher_id`. |
| `settlement` | `partner_id`, `account_id`, `increase_entry_id`, `decrease_entry_id`, `amount` > 0, `settled_on`, `kind` (Manual, Fifo, AutoImmediate, Advance, Offset) | `increase_entry_id` là dòng làm phát sinh nợ (Nợ 131, Có 331), `decrease_entry_id` là dòng thanh toán. Ứng trước/trả trước (dư Có 131, dư Nợ 331) cũng là `decrease_entry`/`increase_entry` chưa gạch hết. Ràng buộc cùng đối tượng, cùng TK, không vượt số còn lại: kiểm ở Application và test tích hợp. |
| `vat_line` | `voucher_id`, `direction` (Input, Output), `invoice_series`, `invoice_no`, `invoice_date`, `partner_tax_code`, `goods_amount`, `vat_rate_percent` numeric(5,2), `vat_amount`, `is_vat_amount_manual`, `is_deductible`, `filing_period_start`, `direct_rate_id` null (khối `vat_direct_rate`) | Nhiều dòng thuế suất trên một hóa đơn; tiền thuế sửa tay được khi lệch làm tròn. Thuế suất là dữ liệu người dùng nhập, không nạp sẵn. |
| `bank_account` | `code`, `bank_id` (master), `account_no`, `account_name`, `branch`, `gl_account_id` (TK lá dưới 112, duy nhất), `is_active` | Tài khoản ngân hàng của chính đơn vị, gắn 1-1 với một TK kế toán lá (mục 1a). |
| `posting_role_override` | `role_code`, `account_id`, `effective_from` | Chỉ thêm dòng, không sửa (như `accounting_policy`). |
| `voucher_history` | `voucher_id`, `at`, `by`, `action`, `summary` | Lịch sử hiển thị ở mockup Phiếu chi. |
| `inventory_line` (đợt 4) | `voucher_id`, `item_id`, `warehouse_id`, `direction`, `quantity`, `unit_price`, `amount`, `cost_amount`, `is_cost_provisional` | Cùng bảng vật tư, kho (chưa có, làm ở đợt 4). |

Số dư đầu kỳ nằm trong `ledger_entry` với `is_opening = true`, `counter_account_id` null, một dòng một bên (quỹ, ngân hàng, từng hóa đơn còn nợ của 131 và 331). Nhờ vậy gạch nợ liên năm dùng lại đúng `settlement`.

## 3. Quyền mới

`Voucher.View`, `Voucher.Create`, `Voucher.Update`, `Voucher.Post`, `Voucher.Unpost`, `Voucher.Delete`, `Settlement.Manage`, `Opening.Manage`. Vai trò `ACCOUNTANT` có đủ; `VIEWER` chỉ `Voucher.View`.

## 4. Kế hoạch triển khai

Mỗi bước nhỏ: build sạch với `-warnaserror`, viết test cho quy tắc nghiệp vụ nhưng chỉ chạy khi chủ dự án yêu cầu (rule 10), commit và push `main`, báo cáo ngắn. Migration mới cho từng bước, không sửa migration đã áp dụng.

### Đợt 6. Nền sổ cái
| Bước | Nội dung | Migration |
|---|---|---|
| 6.1 | Domain: `Voucher`, `VoucherLine`, enum loại chứng từ, `PostingRole`, quy tắc làm tròn. | không |
| 6.2 | Gói chế độ: tệp `posting_roles` cho ba chế độ (chủ dự án duyệt bảng map), `IPostingRoleResolver`. | không |
| 6.3 | Migration `LedgerFoundation`: `voucher`, `voucher_line`, `ledger_entry`, `voucher_history`, `posting_role_override`, `bank_account`; cấu hình EF; chỉ mục. | có |
| 6.4 | Application: lưu nháp, ghi sổ, bỏ ghi sổ, xóa; đánh số qua `code_sequence`; kiểm khóa sổ, hiệu lực TK, cặp đối ứng; quyền; đăng ký `IPartnerReferenceSource` cho chứng từ. | không |
| 6.5a | Danh mục tài khoản ngân hàng của đơn vị: màn hình, gắn TK kế toán lá, tự tạo TK con, kiểm tra TK lá (mục 1a). | không |
| 6.5 | Số dư đầu kỳ: màn hình và nhập Excel cho quỹ, từng tài khoản ngân hàng, công nợ từng hóa đơn của 131, 331 (`is_opening`). | không |
| 6.6 | UI khung dùng chung: lưới danh sách chứng từ, khung form (đầu phiếu, lưới dòng, bút toán xem trước, kiểm tra, lịch sử, Ctrl+S, F9). | không |

### Đợt 7. Thu chi và gạch nợ
| Bước | Nội dung | Migration |
|---|---|---|
| 7.1 | Migration `Settlement`: bảng `settlement`. | có |
| 7.2 | Phiếu thu, phiếu chi, báo có, báo nợ, chuyển tiền giữa hai tài khoản ngân hàng, thu chi khác. | không |
| 7.3 | Gạch nợ: dòng nợ còn lại theo đối tượng, gạch tay trên lưới, nút gợi ý FIFO, đối trừ ứng trước và trả trước, bỏ gạch. | không |
| 7.4 | Chứng từ bù trừ 131 và 331 cùng đối tượng (số, ngày biên bản). Chứng từ nghiệp vụ khác. | không |
| 7.5 | Tạm ứng và quyết toán tạm ứng (141). | không |
| 7.6 | Sổ quỹ, sổ tiền gửi, sổ chi tiết công nợ; điền cột dư nợ và panel chứng từ gần đây của danh mục đối tượng; cảnh báo hạn mức, quá hạn nợ. | không |

### Đợt 8. Mua, bán dịch vụ, chi phí và thuế
| Bước | Nội dung | Migration |
|---|---|---|
| 8.1 ✓ | Migration `VatLines`; thành phần nhập dòng thuế (nhiều thuế suất, sửa tay tiền thuế, cờ được khấu trừ, ba ngày, kỳ kê khai). Đã làm, xem ADR-044. | có |
| 8.2 ✓ | Hóa đơn mua dịch vụ, chi phí, TSCĐ (không qua kho) và hóa đơn bán dịch vụ; tự sinh phiếu thu/chi khi thanh toán ngay (ADR-033). Đã làm, xem ADR-045. | không |
| 8.3 ✓ | Giảm giá, chiết khấu, hàng trả lại, giảm trừ doanh thu; chiết khấu thanh toán trong lưới gạch nợ. Đã làm, xem ADR-046. | có |
| 8.4 (hoãn, ADR-047) | Thuế GTGT trực tiếp: nhóm tỷ lệ trên dòng bán, chứng từ cuối kỳ `Nợ 511 / Có 33311` theo nhóm. | không |
| 8.5 ✓ | Kết chuyển thuế GTGT cuối kỳ `Nợ 33311 / Có 1331, 1332`. | không |
| 8.6 | Báo cáo: bảng kê mua vào, bán ra, tuổi nợ, đối chiếu công nợ. | không |

### Đợt 9. Kho và giá vốn
Vật tư và kho (bảng riêng), migration `InventoryLines`, nhập xuất kho gộp trong hóa đơn mua bán hàng hóa kèm "không qua kho", bốn phương pháp giá xuất (giá tạm với bình quân cuối kỳ), giá vốn tự sinh, kiểm kê định kỳ cho TT133 và TT200 (kết chuyển cuối kỳ), chi phí mua hàng tính vào giá nhập (ADR-037).

### Hoãn
Ngoại tệ và nhập khẩu (cột `currency_code`, `exchange_rate` đã chừa), dự phòng và xóa nợ khó đòi, theo dõi riêng 1562 và phân bổ chi phí mua hàng cuối kỳ.

## 5. Giả định cần chủ dự án xác nhận khi duyệt

1. **Số dư đầu kỳ** lưu một bên trong `ledger_entry` (không có TK đối ứng), không dùng TK đối ứng giả. Chỉ dùng ở ngày bắt đầu hạch toán của bộ dữ liệu.
2. **TK ngân hàng của đơn vị** là bảng mới `bank_account` gắn 1-1 với một TK kế toán lá dưới 112 (mục 1a); danh mục ngân hàng master giữ nguyên.
3. **Thanh toán một phần ngay**: ô số tiền thanh toán ngay mặc định bằng tổng, sửa được; phần còn lại là nợ.
4. **Phiếu tự sinh** (D1): không sửa riêng được số tiền, đối tượng; sửa ngày, quỹ hoặc tài khoản ngân hàng trên hóa đơn gốc rồi sinh lại. Bỏ ghi sổ hoặc xóa hóa đơn thì kéo theo phiếu.
5. **Đánh số** theo mockup (`PC00125`): tiền tố theo loại chứng từ cộng 5 chữ số, không reset theo năm; chủ dự án đổi được nếu muốn.
6. **Bảng vai trò TK** (6.2) dựa trên workbook v2 và thông lệ TT200. TT99 giữ bản chất như TT200 theo D5. Chủ dự án duyệt tệp này trước khi nạp.
