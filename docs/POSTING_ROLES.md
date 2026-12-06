# Bảng map vai trò TK sang số TK (đã duyệt 2026-12-06, bước 6.2)

Dữ liệu nạp vào ứng dụng: `src/SlineBook.Regimes/PostingRoles/posting_roles.json`. Vai trò `RevenueDeduction` đã tách thành ba vai trò (dòng 22 đến 24 dưới đây).

Nguồn: workbook v2 (`Danh_muc_tai_khoan_ke_toan_TT133_TT200_TT99_v2.xlsx`) cho sự tồn tại và tên TK; quyết định D2, D5, D6, D7, D9, D10, ADR-028 cho phần còn lại. Không có tỷ lệ hay ngưỡng pháp lý nào trong bảng.

Quy tắc đọc bảng:
- Ô ghi một số TK là TK mặc định của vai trò trong chế độ đó; bộ dữ liệu ghi đè được bằng TK chi tiết do doanh nghiệp tự mở (`posting_role_override`).
- TT99: nếu workbook ghi TK cấp 2 là "(Doanh nghiệp tự chi tiết)" thì mặc định dùng TK cấp 1, doanh nghiệp tự mở TK con rồi ghi đè.
- Dấu (?) là điểm cần bro quyết, xem phần câu hỏi cuối.

| # | Vai trò | TT133 | TT200 | TT99 | Dùng ở nghiệp vụ |
|---|---|---|---|---|---|
| 1 | Cash | 1111 | 1111 | 111 | Phiếu thu, phiếu chi |
| 2 | Bank | 1121 | 1121 | 112 | Báo có, báo nợ. Luôn suy ra từ tài khoản ngân hàng của chứng từ (mục 1a thiết kế), cột này chỉ là TK cha mặc định để tạo TK con |
| 3 | PayableSupplier | 331 | 331 | 331 | M1 đến M12 |
| 4 | ReceivableCustomer | 131 | 131 | 131 | B1 đến B12 |
| 5 | EmployeeAdvance | 141 | 141 | 141 | T3, T4 |
| 6 | PayableEmployee | 334 | 334 | 334 | T5 (ADR-028) |
| 7 | GoodsInventory | 156 | 1561 | 156 | M1, B2 |
| 8 | MaterialInventory | 152 | 152 | 152 | M2 |
| 9 | ToolInventory | 153 | 153 | 153 | M2 |
| 10 | GoodsInTransit | 151 | 151 | 151 | M8 |
| 11 | FinishedGoodsInventory | 155 | 155 | 155 | B5 |
| 12 | GoodsOnConsignment | 157 | 157 | 157 | B9 |
| 13 | FixedAsset | 211 (?) | 211 (?) | 211 (?) | M5 |
| 14 | PrepaidExpense | 242 | 242 | 242 | M6 (TT99 tên "Chi phí chờ phân bổ") |
| 15 | VatInputGoods | 1331 | 1331 | 1331 | M1 đến M9 |
| 16 | VatInputFixedAsset | 1332 | 1332 | 1332 | M5, C5 |
| 17 | VatOutput | 33311 | 33311 | 33311 | B1 đến B7, C5, C6 (thuế trực tiếp cũng ghi 33311 theo D6) |
| 18 | VatPayable | 3331 | 3331 | 3331 | Nộp thuế (T6) |
| 19 | RevenueGoods | 5111 | 5111 | 511 | B1, B3 |
| 20 | RevenueProduct | 5112 | 5112 | 511 | B5 |
| 21 | RevenueService | 5113 | 5113 | 511 | B4 |
| 22 | RevenueDiscount (chiết khấu thương mại) | 511 | 5211 | 521 | B7 (tách vai trò mới) |
| 23 | RevenueReturns (hàng bán bị trả lại) | 511 | 5212 | 521 | B7 (tách vai trò mới) |
| 24 | RevenueAllowance (giảm giá hàng bán) | 511 | 5213 | 521 | B7 (tách vai trò mới) |
| 25 | UnearnedRevenue | 3387 | 3387 | 3387 | B11 (TT99 tên "Doanh thu chờ phân bổ") |
| 26 | FinancialIncome | 515 | 515 | 515 | Lãi tiền gửi |
| 27 | FinancialExpense | 635 | 635 | 635 | Lãi vay |
| 28 | PaymentDiscountReceived | 515 | 515 | 515 | M10 |
| 29 | PaymentDiscountGiven | 635 | 635 | 635 | B8 |
| 30 | CostOfGoodsSold | 632 | 632 | 632 | B2, B5 |
| 31 | WorkInProgress | 154 | 154 | 154 | Giá vốn dịch vụ (chọn 154 hoặc 632), sản xuất, xây lắp (D2) |
| 32 | SellingExpense | 6421 | 641 (?) | 641 (?) | M4, T7 (D2) |
| 33 | AdminExpense | 6422 | 642 (?) | 642 (?) | M4, T7 (D2) |
| 34 | BankFee | 6422 | 6428 | 642 (?) | T11 (D9) |

Ghi chú:
- Dòng 22 đến 24 thay cho vai trò `RevenueDeduction` đã có trong code 6.1; mình sẽ tách thành ba vai trò khi làm 6.2. TT133 ghi thẳng 511 theo workbook, TT99 dùng 521 (cấp 2 tự chi tiết).
- Dòng 7: TT200 dùng 1561 (Giá mua hàng hóa) vì chi phí mua hàng tính vào giá nhập kho (D7). TT133 không mở cấp 2; TT99 để doanh nghiệp tự chi tiết.
- TK ngoài bảng mà nghiệp vụ vẫn dùng nhưng do người dùng chọn trên dòng: TK chi phí chi tiết (6411…6428, 627, 621, 622), 711, 811, 3388, 138x, 341, 411, 244 và 1386.

## Nguyên tắc TK lá (ADR-041, đã duyệt)

Câu 1 dưới đây được đề xuất trả lời như sau: chỉ ghi sổ vào TK lá. Ô nào trong bảng là TK còn TK con đang dùng thì dòng bắt buộc chọn một TK con; người dùng đặt TK con mặc định lâu dài bằng ghi đè. Nên các dấu (?) chỉ là TK cha mặc định, không phải TK ghi sổ cuối cùng.

## Các câu hỏi đã chốt (chủ dự án duyệt theo đề xuất)

1. **TK cha có TK con có ghi sổ trực tiếp được không?** Ví dụ TT200 có 642 và các TK con 6421 đến 6428; TT99 và TT200 có 211 với 2111…, TT133 có 6421 cho "bán hàng" nhưng 6421 của TT200 là "nhân viên quản lý". Code hiện chưa có khái niệm "TK cuối cùng được ghi sổ". Đề xuất: khi TK mặc định của vai trò đã có TK con đang dùng trong bộ dữ liệu thì bắt người dùng chọn TK con trên dòng (cảnh báo khi ghi sổ), không chặn cứng ở mức TK cha. Các dòng đánh (?) chịu ảnh hưởng.
2. **Dòng 13 (TSCĐ):** mặc định 211 hay để trống bắt chọn theo loại TSCĐ? Đề xuất: mặc định 211, chọn TK con theo loại ở dòng và khi có phân hệ TSCĐ.
3. **Dòng 32, 33 với TT200:** TK con của 641 và 642 là chi phí theo yếu tố (nhân viên, vật liệu, khấu hao, bằng tiền…). Đề xuất: mặc định theo bảng (641, 642), người dùng chọn TK con trên từng dòng chi phí theo khoản mục.
4. **TT99 dòng 1, 2, 19 đến 24, 32 đến 34:** mặc định TK cấp 1 vì workbook để doanh nghiệp tự chi tiết. Đồng ý không?
5. **Dòng 34 TT99:** phí ngân hàng mặc định 642 như D9 viết, hay 6428 (cấp 2 tự chi tiết, chỉ có khi doanh nghiệp đã mở)? Đề xuất 642 cho tới khi doanh nghiệp mở 6428.
