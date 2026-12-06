# Luồng nhập liệu và đối ứng hạch toán: Mua, Bán, Thu chi, Công nợ

Phân tích cho phase chứng từ và báo cáo của SlineBook. Viết theo vai trò kế toán, chỉ phân tích, chưa có mã.

Khấu trừTrực tiếpKiểm kê định kỳTT133 / TT200 / TT99: chỉ áp dụng cho chế độ nêuCần chốt: chờ quyết định của chủ dự án

[Tóm tắt](#tom-tat)[Sơ đồ](#so-do)[Chính sách](#chinh-sach)[Mua](#mua)[Bán](#ban)[Thu chi](#thu-chi)[Công nợ](#cong-no)[Nhập liệu](#nhap-lieu)[Khác biệt chế độ](#che-do)[Kiểm tra](#kiem-tra)[Mô hình và lộ trình](#lo-trinh)[Cần chốt](#quyet-dinh)

## Tóm tắt

**Ba TK trung tâm**Mọi nghiệp vụ Mua, Bán, Thu, Chi đều đi qua 331 (phải trả), 131 (phải thu) và tiền (111, 112). Hóa đơn tạo nợ, phiếu thu chi trả nợ, gạch nợ nối hai phía.

**Một chứng từ, ba loại dòng**Dòng hạch toán (Nợ, Có), dòng thuế (số hóa đơn, thuế suất, được khấu trừ hay không), dòng kho (SL, giá). Người dùng nhập một lần, hệ thống sinh bút toán và cho xem trước.

**Chính sách quyết định bút toán**Phương pháp thuế, hệ thống kho, phương pháp giá xuất và chế độ đã có trong bộ dữ liệu. Chứng từ không hỏi lại, chỉ đọc chính sách tại ngày hạch toán.

**Gạch nợ không sinh bút toán**Gạch nợ là bảng liên kết giữa dòng nợ và dòng thanh toán. Số dư 131, 331 là lưỡng tính nên báo cáo phải đọc số dư theo từng đối tượng.

**Không viết cứng số TK**Chế độ khác nhau ở 521, 611, 641, 642, 156, 3387, 242. Bộ sinh bút toán dùng vai trò TK và map theo chế độ (xem mục Khác biệt chế độ).

**7 điểm cần chủ dự án chốt trước khi code**Gồm mô hình thanh toán ngay, gộp kho, thuế không được khấu trừ, thuế trực tiếp và TT99. Danh sách đầy đủ ở cuối trang.

Nguồn của bảng định khoản: thông lệ kế toán theo khung TT200, đối chiếu với tên và sự tồn tại của TK trong workbook v2 cho từng chế độ. Chưa có tài liệu hướng dẫn hạch toán của TT99 và TT133 từ chủ dự án nên mọi chỗ khác biệt chưa xác nhận đều gắn nhãn Cần chốt. Không có thuế suất hay ngưỡng pháp lý nào được tự đặt.

## Sơ đồ luồng tổng quan

Bốn nhóm chứng từ ở bên trái đổ vào ba nhóm TK trung tâm. Mũi tên mang nhãn Nợ hoặc Có là bút toán sinh ra khi ghi sổ.

Hóa đơn mua và bán tạo công nợ, đồng thời đổ sang kho, chi phí, doanh thu và thuế. Phiếu chi và phiếu thu làm công nợ giảm và đi qua quỹ hoặc ngân hàng. Nét đứt là hai quan hệ không đi qua tiền: bù trừ công nợ và xuất kho thành giá vốn.

## Chính sách kế toán quyết định bút toán

Các chính sách này đã được thiết lập ở bộ dữ liệu (ADR-021 đến ADR-023). Chứng từ đọc giá trị có hiệu lực tại ngày hạch toán.

| Chính sách | Ảnh hưởng đến chứng từ | Ghi chú |
| --- | --- | --- |
| **Chế độ (TT133, TT200, TT99)** | Quyết định TK nào tồn tại và có hiệu lực (kiểm theo ngày hạch toán), tên và cách chi tiết TK, các TK như 521, 611, 641, 1562. | Mỗi vai trò TK (vd. 'doanh thu hàng hóa', 'thuế đầu vào') map sang số TK theo chế độ. Không viết cứng số TK trong mã. |
| **Phương pháp thuế GTGT (Khấu trừ / Trực tiếp)** | Khấu trừ: tách dòng thuế vào 1331 (mua) và 33311 (bán). Trực tiếp: không có 1331, doanh thu gồm thuế, thuế tính cuối kỳ theo tỷ lệ % người dùng khai báo. | Đổi chỉ từ ngày đầu năm tài chính (ADR-021). Chứng từ hỏi chính sách tại ngày hạch toán (cần chốt D3). |
| **Hệ thống hàng tồn kho (Thường xuyên / Định kỳ)** | Thường xuyên: nhập kho Nợ 156, xuất kho sinh Nợ 632 / Có 156. Định kỳ: mua ghi 611, giá vốn ghi cuối kỳ. | TT99 chỉ có thường xuyên (ADR-023). |
| **Phương pháp tính giá xuất kho** | Quyết định giá trên dòng xuất kho. Bình quân tức thời, nhập trước xuất trước, đích danh: giá có ngay. Bình quân cuối kỳ: giá tạm, điều chỉnh khi chạy tính giá cuối kỳ. | Có thể chọn theo từng vật tư (ADR-022). |
| **Lĩnh vực kinh doanh (Thương mại, Dịch vụ, Sản xuất, Xây lắp)** | Quyết định loại chứng từ hiện ra, TK doanh thu mặc định (5111, 5112, 5113) và TK chi phí (641, 642, 627, 154…). | Có thể chọn nhiều lĩnh vực cho một bộ dữ liệu. |
| **Kỳ kê khai thuế (Tháng / Quý)** | Mỗi dòng thuế mang ngày hóa đơn và kỳ kê khai. Báo cáo bảng kê mua vào, bán ra lọc theo kỳ này. | Kỳ kê khai theo ngày hóa đơn, tách khỏi ngày hạch toán. |
| **Ngoại tệ** | Đợt đầu chỉ VND. Chừa cột loại tiền, tỷ giá. | Không có đánh giá lại, nhập khẩu. |

## Định khoản nghiệp vụ Mua

Mặc định là phương pháp khấu trừ, kê khai thường xuyên, trừ khi hàng có nhãn khác. Số TK là TK cấp 1 hoặc cấp 2 phổ biến, doanh nghiệp mở chi tiết thêm.

| # | Nghiệp vụ | Nợ | Có | Ghi chú, điều kiện, khác biệt chế độ |
| --- | --- | --- | --- | --- |
| M1 | Mua hàng hóa nhập kho, chưa trả tiền Khấu trừ | `156`Giá mua chưa thuế  `1331`Thuế GTGT đầu vào | `331`Tổng thanh toán, theo NCC | Một chứng từ sinh cả công nợ và nhập kho. Giá nhập kho lấy từ dòng hàng; thuế lấy từ dòng thuế. |
| M2 | Mua nguyên vật liệu, công cụ dụng cụ nhập kho Khấu trừ | `152 / 153`Theo loại vật tư  `1331`Thuế GTGT đầu vào | `331`Theo NCC | Giống M1, chỉ khác TK kho. TK kho lấy mặc định từ danh mục vật tư (chưa có), cho sửa trên dòng. |
| M3 | Mua hàng trả tiền ngay (tiền mặt / chuyển khoản) Khấu trừ [Cần chốt D1](#D1) | `156 / 152 / 153`  `1331` | `111 / 112`Theo phương thức trả | Chọn mô hình ghi thẳng tiền hay qua 331 rồi tự gạch nợ. |
| M4 | Mua dịch vụ ghi thẳng vào chi phí (điện, thuê, quảng cáo…) Khấu trừ TT133 TT200 TT99 [Cần chốt D2](#D2) | `6xx`641 / 642 (TT200, TT99); 6421 / 6422 (TT133); 627, 154… với sản xuất  `1331` | `331` | Không qua kho. TK chi phí chọn trên dòng, mặc định theo khoản mục chi phí. |
| M5 | Mua tài sản cố định Khấu trừ | `211`Nguyên giá chưa thuế  `1332`Thuế GTGT của TSCĐ | `331` | Sau khi ghi sổ, tạo thẻ TSCĐ ở phân hệ TSCĐ (làm sau). |
| M6 | Mua chi phí trả trước (bảo hiểm, thuê nhiều kỳ) Khấu trừ | `242`TT99 gọi là Chi phí chờ phân bổ  `1331` | `331 / 111 / 112` | Phân bổ định kỳ: Nợ 6xx / Có 242 (chứng từ phân bổ). |
| M7 | Chi phí mua hàng (vận chuyển, bốc dỡ) tính vào giá hàng Khấu trừ TT133 TT200 TT99 [Cần chốt D7](#D7) | `1562 / 156`1562 ở TT200; TT133, TT99 dùng 156  `1331` | `331 / 111 / 112` | TT200 có TK cấp 2 1562. TT133 không mở cấp 2; TT99 để doanh nghiệp tự chi tiết. Cách phân bổ cho hàng đã bán và hàng tồn cần chốt. |
| M8 | Hàng đang đi đường (có hóa đơn, chưa về kho) Khấu trừ | `151`  `1331` | `331` | Khi hàng về: Nợ 156 / Có 151 (phiếu nhập kho liên kết). |
| M9 | Giảm giá, chiết khấu thương mại nhận được, trả lại hàng mua Khấu trừ | `331`hoặc 111 / 112 nếu NCC hoàn tiền | `156 / 152 / 153`Giảm giá trị hàng  `1331`Giảm thuế đầu vào | Gắn với hóa đơn mua gốc để giảm công nợ đúng chứng từ. Trả lại hàng đi kèm phiếu xuất kho trả NCC. |
| M10 | Chiết khấu thanh toán được hưởng (trả sớm) | `331` | `515`Doanh thu hoạt động tài chính | Phát sinh khi lập phiếu chi, nên nằm trong lưới gạch nợ của phiếu chi. |
| M11 | Mua hàng, phương pháp thuế trực tiếp Trực tiếp | `156 / 6xx`Giá đã gồm thuế | `331`Tổng thanh toán | Không có dòng 1331. Thuế đầu vào tính vào giá trị hàng hoặc chi phí. |
| M12 | Mua hàng, thuế đầu vào không được khấu trừ Khấu trừ [Cần chốt D4](#D4) | `156 / 6xx`Giá + thuế không được khấu trừ | `331` | Mỗi dòng thuế có cờ 'được khấu trừ'. Điều kiện để một hóa đơn không được khấu trừ phải do chủ dự án cung cấp. |
| M13 | Mua hàng, phương pháp kiểm kê định kỳ Khấu trừ Kiểm kê định kỳ TT133 TT200 | `611`Mua hàng  `1331` | `331` | Chỉ TT133, TT200. Cuối kỳ kết chuyển tồn đầu kỳ (Nợ 611 / Có 156), tồn cuối kỳ (Nợ 156 / Có 611) và giá vốn (Nợ 632 / Có 611). TT99 không có. |
| M14 | Nhập khẩu hàng hóa [Cần chốt D11](#D11) | `—` | `—` | Ngoài phạm vi đợt này (chỉ hạch toán VND, ADR-022). Cần thuế nhập khẩu, VAT hàng nhập khẩu (33312), tỷ giá. |

## Định khoản nghiệp vụ Bán

Doanh thu và giá vốn luôn là hai bút toán đi cùng nhau khi bán hàng hóa hoặc thành phẩm.

| # | Nghiệp vụ | Nợ | Có | Ghi chú, điều kiện, khác biệt chế độ |
| --- | --- | --- | --- | --- |
| B1 | Bán hàng hóa chưa thu tiền Khấu trừ | `131`Tổng phải thu, theo KH | `511 (5111)`Doanh thu chưa thuế  `33311`Thuế GTGT đầu ra | Đồng thời sinh bút toán giá vốn (B2) khi xuất kho. |
| B2 | Giá vốn hàng bán (xuất kho khi bán) Khấu trừ | `632` | `156 / 155`Theo giá xuất kho | Giá xuất lấy theo phương pháp tính giá của bộ dữ liệu. Bình quân tức thời, nhập trước xuất trước, đích danh: biết ngay khi ghi sổ. Bình quân cuối kỳ: giá tạm, cập nhật khi chạy tính giá xuất kho cuối kỳ. |
| B3 | Bán hàng thu tiền ngay Khấu trừ [Cần chốt D1](#D1) | `111 / 112` | `511`  `33311` | Giống B1 nhưng bên Nợ là tiền. Cùng câu hỏi mô hình với M3. |
| B4 | Bán dịch vụ Khấu trừ [Cần chốt D2](#D2) | `131 / 111 / 112` | `511 (5113)`  `33311` | Không có giá vốn từ kho. Chi phí dịch vụ tập hợp qua 154 hoặc ghi thẳng 632 tùy lĩnh vực, cần chốt. |
| B5 | Bán thành phẩm (sản xuất) Khấu trừ | `131 / 111 / 112` | `511 (5112)`  `33311` | Giá vốn: Nợ 632 / Có 155. Giá thành thành phẩm do phân hệ Giá thành cấp (làm sau). |
| B6 | Bán hàng, phương pháp thuế trực tiếp Trực tiếp [Cần chốt D6](#D6) | `131 / 111 / 112`Tổng, đã gồm thuế | `511`Cả phần thuế | Cuối kỳ: Nợ 511 / Có 3331 với số thuế = cơ sở tính × tỷ lệ % (danh mục người dùng khai báo, ADR-022). Cơ sở tính và TK ghi nhận thuế cần chủ dự án xác nhận. |
| B7 | Chiết khấu thương mại, giảm giá, hàng bán bị trả lại Khấu trừ TT133 TT200 TT99 [Cần chốt D10](#D10) | `521x / 511`521x ở TT200, TT99; TT133 ghi thẳng 511  `33311` | `131 / 111 / 112` | TT133: workbook ghi TK 521 bãi bỏ, ghi thẳng vào 511. Hàng trả lại kèm nhập kho: Nợ 156 / Có 632 theo giá vốn lúc bán. Gắn với hóa đơn bán gốc. |
| B8 | Chiết khấu thanh toán cho khách hàng | `635`Chi phí tài chính | `131` | Nằm trong lưới gạch nợ của phiếu thu. |
| B9 | Hàng gửi đi bán, chưa xác nhận | `157` | `156` | Khi khách chấp nhận: ghi B1 và giá vốn Nợ 632 / Có 157. Có thể hoãn sang phiên bản sau. |
| B10 | Khách trả tiền trước (chưa xuất hóa đơn) [Cần chốt D8](#D8) | `111 / 112` | `131`Dư Có theo đối tượng | Khi xuất hóa đơn: ghi B1 rồi gạch khoản ứng trước vào hóa đơn, không phát sinh bút toán mới. Thời điểm lập hóa đơn khi nhận tiền trước cần theo quy định thuế. |
| B11 | Doanh thu nhận trước (cho thuê, dịch vụ nhiều kỳ) TT99 [Cần chốt D5](#D5) | `111 / 112` | `3387`TT99 gọi là Doanh thu chờ phân bổ | Phân bổ định kỳ: Nợ 3387 / Có 511. TT99 đổi tên TK; cần xác nhận cơ chế giữ nguyên. |
| B12 | Bán hàng, phương pháp kiểm kê định kỳ Kiểm kê định kỳ TT133 TT200 | `131 / 111 / 112` | `511`  `33311` | Chỉ TT133, TT200. Không có bút toán giá vốn theo từng lần bán; giá vốn ghi cuối kỳ qua 611. |

## Định khoản nghiệp vụ Thu, Chi tiền

Phiếu thu, phiếu chi dùng quỹ 111. Báo có, báo nợ dùng 112 theo tài khoản ngân hàng. Cùng một bảng định khoản, chỉ khác TK tiền.

| # | Nghiệp vụ | Nợ | Có | Ghi chú, điều kiện, khác biệt chế độ |
| --- | --- | --- | --- | --- |
| T1 | Thu tiền khách hàng | `111 / 112` | `131`Theo KH, gạch nợ vào hóa đơn | Lưới gạch nợ liệt kê hóa đơn còn nợ của KH. Phần thu thừa thành dư Có 131 (ứng trước). |
| T2 | Chi trả nhà cung cấp | `331`Theo NCC, gạch nợ vào hóa đơn | `111 / 112` | Phần chi thừa thành dư Nợ 331 (trả trước). Mockup Phiếu chi đã có khối 'Bút toán sẽ ghi sổ' và kiểm tra tồn quỹ sau chi. |
| T3 | Tạm ứng cho nhân viên | `141`Theo nhân viên | `111 / 112` | Mockup Phiếu chi, loại 'Tạm ứng cho nhân viên', cho đúng bút toán này. |
| T4 | Quyết toán tạm ứng | `6xx / 152 / 156 / 1331`Theo hồ sơ thanh toán | `141` | Chi thừa so với tạm ứng: Nợ 141 / Có 111. Hoàn lại phần chưa dùng: Nợ 111 / Có 141. |
| T5 | Chi lương, thanh toán cho nhân viên | `334` | `111 / 112` | TK công nợ mặc định của nhân viên là 334 (ADR-028). Tính lương ở phân hệ Tiền lương (làm sau). |
| T6 | Nộp thuế và các khoản nộp ngân sách | `333x`3331, 3334, 3335… | `111 / 112` |  |
| T7 | Chi phí trả bằng tiền, không qua công nợ Khấu trừ | `6xx`  `1331` | `111 / 112` | Giống M4 nhưng không có NCC công nợ. Nếu có hóa đơn đầu vào thì vẫn cần dòng thuế. |
| T8 | Thu khác (thanh lý, lãi, bồi thường…) | `111 / 112` | `711 / 515 / 3388 / 138x` | TK Có chọn trên dòng. |
| T9 | Rút tiền gửi nhập quỹ / nộp tiền mặt vào ngân hàng TT133 TT200 TT99 | `111 hoặc 112` | `112 hoặc 111` | Một chứng từ cho cả sổ quỹ và sổ ngân hàng. Tiền đang chuyển (113) chỉ TT200, TT99; TT133 không sử dụng. |
| T10 | Chuyển tiền giữa hai tài khoản ngân hàng | `112`TK ngân hàng nhận | `112`TK ngân hàng chuyển | Cùng TK 112 nhưng khác tài khoản ngân hàng chi tiết, nên chứng từ phải mang mã tài khoản ngân hàng. |
| T11 | Phí ngân hàng, lãi tiền gửi [Cần chốt D9](#D9) | `642 / 635`phí ngân hàng  `112`lãi tiền gửi | `112`phí ngân hàng  `515`lãi tiền gửi | TK ghi nhận phí ngân hàng do chủ dự án chọn. |
| T12 | Vay, trả nợ vay, góp vốn | `111 / 112`nhận vay, nhận vốn  `341`trả gốc  `635`lãi vay | `341`nhận vay  `411`góp vốn  `111 / 112`chi trả | Có thể làm sau. Cần để người dùng ghi tiền vào/ra mà không bị chặn. |
| T13 | Ký quỹ, ký cược TT133 TT200 TT99 | `244 / 1386`244 ở TT200, TT99; 1386 ở TT133 | `111 / 112` | Theo workbook, TT133 ghi ký quỹ vào 1386. Nhận ký quỹ: TT133 vào 3386, TT200 và TT99 dùng 344. |

## Công nợ: gạch nợ, bù trừ, thuế cuối kỳ

Công nợ không có chứng từ riêng ngoài bù trừ và chuyển nợ. Còn nợ của một hóa đơn là số gốc trừ các lần gạch.

| # | Nghiệp vụ | Nợ | Có | Ghi chú, điều kiện, khác biệt chế độ |
| --- | --- | --- | --- | --- |
| C1 | Gạch nợ (thanh toán một hay nhiều hóa đơn) [Cần chốt D8](#D8) | `—` | `—` | Không sinh bút toán. Chỉ ghi bảng liên kết giữa dòng thanh toán và dòng nợ, cùng đối tượng, cùng TK. |
| C2 | Bù trừ công nợ giữa khách hàng và nhà cung cấp là cùng một đối tượng [Cần chốt D10](#D10) | `331` | `131` | Chứng từ nghiệp vụ khác, đính kèm biên bản bù trừ. Gạch nợ cả hai phía. Phạm vi TK được bù trừ cần chốt. |
| C3 | Chuyển nợ giữa hai đối tượng (A trả thay B) | `331 hoặc 131`Đối tượng nhận | `331 hoặc 131`Đối tượng chuyển | Chứng từ nghiệp vụ khác, cùng TK, khác đối tượng. |
| C4 | Xử lý nợ phải thu khó đòi (trích dự phòng, xóa nợ) [Cần chốt D12](#D12) | `642 / 6422`trích dự phòng  `2293`xóa nợ | `2293`trích dự phòng  `131`xóa nợ | Cần thêm theo dõi ngoài bảng sau khi xóa nợ. Hoãn sang đợt sau. |
| C5 | Kết chuyển thuế GTGT cuối kỳ (khấu trừ) Khấu trừ | `33311` | `1331`Số được khấu trừ | Phần 1331 vượt đầu ra chuyển kỳ sau, không hạch toán. Nộp thuế: Nợ 3331 / Có 111 / 112 (T6). |
| C6 | Tính thuế GTGT cuối kỳ (trực tiếp) Trực tiếp [Cần chốt D6](#D6) | `511` | `3331` | Xem B6. |

## Gạch nợ nhiều-nhiều

Một phiếu chi trả nhiều hóa đơn, một hóa đơn trả nhiều lần. Bảng gạch nợ là cấu trúc duy nhất cần để tính còn nợ, tuổi nợ và đối chiếu.

Mỗi cạnh là một dòng bảng gạch nợ gồm dòng nợ, dòng thanh toán và số tiền. Ví dụ NCC A nợ ba hóa đơn tổng 38.500.000. Phiếu chi 30.000.000 gạch hết HĐ 0001 và một phần HĐ 0002; phiếu chi 8.500.000 gạch phần còn lại HĐ 0002 và HĐ 0003. Số liệu minh họa.

### Khoản ứng trước và trả trước

Thu tiền thừa thành dư Có 131, chi tiền thừa thành dư Nợ 331. Khi có hóa đơn mới, gạch khoản dư vào hóa đơn đó. Không cần bút toán vì cùng TK, cùng đối tượng.

### Số dư lưỡng tính trên báo cáo

Tổng dư Nợ của 131 và dư Có của 131 phải tách theo từng đối tượng khi lập báo cáo tình hình tài chính (dư Có 131 là nợ phải trả, dư Nợ 331 là tài sản). Cách map theo từng chế độ nằm trong mẫu báo cáo của gói chế độ.

### Báo cáo công nợ cần có

Sổ chi tiết theo đối tượng, tổng hợp công nợ, tuổi nợ theo hạn thanh toán, đối chiếu công nợ, nợ quá hạn và vượt hạn mức. Danh mục đối tượng đã có hạn nợ và hạn mức để dùng.

## Luồng nhập liệu

Cùng một khuôn nhập liệu cho mọi hóa đơn và phiếu. Màn hình Phiếu chi trong mockup đã có khung này (khối bút toán xem trước, kiểm tra theo chế độ, lịch sử).

### Hóa đơn mua / bán

1. Chọn loại (hàng nhập kho, dịch vụ, TSCĐ / bán hàng, dịch vụ).
2. Chọn đối tượng. TK 331 hoặc 131, hạn thanh toán lấy từ cài đặt vai trò của đối tượng, cho sửa.
3. Nhập thông tin hóa đơn: số, ký hiệu, ngày hóa đơn, MST.
4. Nhập dòng hàng: vật tư, kho, SL, đơn giá, %VAT. Tiền thuế tự tính, cho sửa.
5. Chọn thanh toán: chưa trả, tiền mặt, chuyển khoản (D1).
6. Xem bút toán sinh ra, xem kiểm tra, ghi sổ.

### Phiếu thu / chi, báo nợ / có

1. Chọn loại thu hoặc chi. Loại quyết định TK đối ứng mặc định.
2. Chọn đối tượng và quỹ hoặc tài khoản ngân hàng.
3. Với thu KH hoặc trả NCC: lưới liệt kê hóa đơn còn nợ, nhập số gạch từng hóa đơn.
4. Phần chưa gạch thành dư (ứng trước hay trả trước).
5. Xem bút toán, kiểm tra tồn quỹ, ghi sổ.

### Sửa, xóa, hủy ghi sổ

1. Chứng từ lưu tạm sửa tự do, chưa vào sổ cái.
2. Đã ghi sổ: bỏ ghi sổ rồi sửa, chỉ khi ngày chưa khóa sổ và chưa bị gạch nợ.
3. Mọi thay đổi ghi vào lịch sử chứng từ.
4. Xóa chỉ cho chứng từ lưu tạm, hoặc chứng từ ghi sổ sau khi bỏ ghi sổ.

## Các loại chứng từ

| Chứng từ | Nhập những gì | Sinh ra | Liên kết công nợ |
| --- | --- | --- | --- |
| **Hóa đơn mua hàng nhập kho** | NCC, số/ký hiệu/ngày HĐ, kho, dòng hàng (SL, đơn giá, %VAT), phương thức trả | Nợ kho, Nợ 1331, Có 331 (hoặc tiền); phiếu nhập kho | Dòng nợ 331 của NCC |
| **Hóa đơn mua dịch vụ / chi phí** | NCC, hóa đơn, dòng chi phí (TK, khoản mục, bộ phận), %VAT | Nợ 6xx, Nợ 1331, Có 331 | Dòng nợ 331 của NCC |
| **Hóa đơn mua TSCĐ** | NCC, hóa đơn, nguyên giá, %VAT, thông tin thẻ TSCĐ | Nợ 211, Nợ 1332, Có 331 | Dòng nợ 331 của NCC |
| **Hóa đơn bán hàng xuất kho** | KH, hóa đơn, kho, dòng hàng, %VAT, hạn thanh toán | Nợ 131, Có 511, Có 33311; Nợ 632 / Có 156; phiếu xuất kho | Dòng nợ 131 của KH |
| **Hóa đơn bán dịch vụ** | KH, hóa đơn, dòng dịch vụ, %VAT | Nợ 131, Có 511, Có 33311 | Dòng nợ 131 của KH |
| **Phiếu thu** | Loại thu (KH, tạm ứng hoàn, thu khác…), đối tượng, quỹ, lưới gạch nợ | Nợ 111, Có TK đối ứng (131…) | Gạch dòng 131 hoặc ghi dư Có |
| **Phiếu chi** | Loại chi (NCC, tạm ứng, lương, thuế, chi phí…), đối tượng, lưới gạch nợ | Nợ TK đối ứng (331, 141, 334, 333…), Có 111 | Gạch dòng 331 hoặc ghi dư Nợ |
| **Báo có, Báo nợ ngân hàng** | Giống phiếu thu, chi nhưng chọn tài khoản ngân hàng thay vì quỹ | Nợ 112 / Có 112 theo tài khoản ngân hàng | Như phiếu thu, chi |
| **Chứng từ nghiệp vụ khác** | Bút toán tự do nhiều dòng, đối tượng trên từng dòng | Theo người nhập | Dùng cho bù trừ, chuyển nợ, điều chỉnh |

## Khác biệt theo chế độ, đọc từ workbook v2

Chỉ ghi những điểm có trong workbook. Cột phải là chỗ bộ sinh bút toán bị ảnh hưởng.

| Điểm khác | TT133 | TT200 | TT99 | Ảnh hưởng |
| --- | --- | --- | --- | --- |
| **TK 611 Mua hàng, 631 Giá thành sản xuất** | Có | Có | Bãi bỏ | Mua hàng kiểm kê định kỳ chỉ còn ở TT133, TT200 |
| **TK 521 Giảm trừ doanh thu** | Bãi bỏ, ghi thẳng 511 | Có (5211, 5212, 5213) | Có (tự chi tiết) | Hóa đơn điều chỉnh, hàng trả lại (B7) |
| **TK 641 và 642** | Chỉ 642: 6421 bán hàng, 6422 quản lý doanh nghiệp | 641 bán hàng, 642 quản lý doanh nghiệp | 641, 642 (tự chi tiết) | TK chi phí mặc định trên dòng chi phí (M4) |
| **TK 156 Hàng hóa** | Không mở cấp 2 | 1561, 1562, 1567 | Tự chi tiết | Chi phí mua hàng (M7) |
| **TK 113 Tiền đang chuyển** | Không sử dụng | Có | Có | Chuyển tiền (T9, T10) |
| **Ký quỹ, ký cược** | 1386 (nhận: 3386) | 244 (nhận: 344) | 244 (nhận: 344) | T13 |
| **TK 3387** | Doanh thu chưa thực hiện | Doanh thu chưa thực hiện | Doanh thu chờ phân bổ | Doanh thu nhận trước (B11) |
| **TK 242** | Chi phí trả trước | Chi phí trả trước | Chi phí chờ phân bổ | Chi phí trả trước (M6) |
| **TK 511 chi tiết** | 5111, 5112, 5113 | 5111, 5112, 5113 | Tự chi tiết | Cần cho phép DN tự mở TK chi tiết và chọn trên dòng |

## Kiểm tra khi ghi sổ

- Tổng Nợ bằng tổng Có, chênh lệch làm tròn ở dòng thuế được xử lý theo quy tắc làm tròn của bộ dữ liệu.
- Ngày hạch toán phải sau ngày khóa sổ (ADR-008). Mọi TK trên chứng từ phải có hiệu lực theo chế độ tại ngày hạch toán.
- Đối tượng đang ngừng theo dõi bị chặn khi lập chứng từ mới. Chứng từ đầu tiên của đối tượng khóa mã đối tượng (ADR-026).
- Hóa đơn mua không được trùng bộ (NCC, ký hiệu, số hóa đơn).
- Xuất kho không được làm tồn âm. Phiếu chi tiền mặt cảnh báo khi tồn quỹ sau chi âm (mockup Phiếu chi có sẵn dòng này).
- Gạch nợ chỉ nối dòng cùng đối tượng, cùng TK, không vượt số còn lại của cả hai phía.
- Chứng từ đã bị gạch nợ không cho đổi đối tượng, TK công nợ hay giảm số tiền xuống dưới số đã gạch; phải bỏ gạch trước.
- Vượt hạn mức nợ hoặc quá hạn nợ của khách hàng: chặn hay cảnh báo (cần chốt, danh mục đối tượng đã có hạn nợ và hạn mức).
- Chứng từ ở trạng thái 'lưu tạm' không sinh sổ cái, chỉ 'ghi sổ' mới sinh bút toán (mockup đã có hai nút này).

## Mô hình dữ liệu và lộ trình đề xuất

Chỉ là hướng thiết kế để chủ dự án duyệt, chưa tạo bảng nào.

| Bảng | Nội dung |
| --- | --- |
| `voucher` | Một chứng từ: loại, số, ngày hạch toán, ngày chứng từ, đối tượng, trạng thái (lưu tạm / đã ghi sổ), phương thức thanh toán, liên kết chứng từ gốc. |
| `voucher_line` | Một dòng hạch toán: TK Nợ, TK Có, số tiền, đối tượng, vật tư, bộ phận, khoản mục. Là nguồn sinh sổ cái. |
| `vat_line` | Dòng thuế: chiều (mua vào, bán ra), số hóa đơn, ký hiệu, ngày hóa đơn, MST, tiền hàng, thuế suất, tiền thuế, cờ được khấu trừ, kỳ kê khai. |
| `inventory_line` | Dòng kho: kho, vật tư, SL, đơn giá, thành tiền, chiều nhập hay xuất, giá vốn (có cờ 'giá tạm' với bình quân cuối kỳ). |
| `settlement` | Bảng gạch nợ: dòng nợ gốc, dòng thanh toán, số tiền, ngày gạch. Hai dòng cùng đối tượng, cùng TK. |
| `ledger_entry` | Sổ cái sinh khi ghi sổ: ngày, TK, bên Nợ/Có, số tiền, đối tượng, chứng từ nguồn. Mọi báo cáo công nợ đọc từ đây cộng với settlement. |

| Bước | Nhóm | Nội dung |
| --- | --- | --- |
| 1 | **Nền sổ cái** | Bảng chứng từ, dòng, sổ cái; bộ sinh bút toán (hàm thuần, có test); khóa sổ; đăng ký nguồn tham chiếu đối tượng (IPartnerReferenceSource). |
| 2 | **Thu, chi tiền và gạch nợ** | Phiếu thu, phiếu chi, báo nợ/báo có, chứng từ khác, lưới gạch nợ. Nhỏ, độc lập, có mockup, và mở khóa số dư công nợ thật cho danh mục đối tượng. |
| 3 | **Mua, bán dịch vụ và chi phí** | Hóa đơn mua, bán không qua kho; dòng thuế; sổ chi tiết công nợ, tuổi nợ, đối chiếu. |
| 4 | **Kho và giá vốn** | Hàng hóa, nhập xuất kho, bốn phương pháp tính giá xuất, giá vốn tự sinh. |
| 5 | **Thuế và báo cáo** | Bảng kê mua, bán, kết chuyển thuế, thuế trực tiếp, các báo cáo công nợ. |

## Cần chủ dự án chốt

Nhãn đỏ là điểm chưa có nguồn để tự quyết, theo quy tắc không tự đặt dữ liệu pháp lý. Mỗi mục có đề xuất để duyệt nhanh.

D1

### Mua, bán thanh toán ngay: ghi thẳng tiền hay qua công nợ?

Cần trả lời trước khi code

**Vấn đề.** Chọn (a) ghi thẳng Nợ 156 / Có 111 trong một chứng từ, hoặc (b) ghi qua 331 / 131 rồi tự sinh phiếu chi / phiếu thu liên kết và gạch nợ.

**Đề xuất.** Khuyến nghị (a): ít chứng từ, ít thao tác, báo cáo mua bán theo đối tượng vẫn lấy từ dòng chứng từ. (b) cho công nợ đối tượng luôn đầy đủ nhưng nhân đôi chứng từ.

D2

### Chứng từ mua, bán có gộp nhập, xuất kho không?

Cần trả lời trước khi code

**Vấn đề.** Gộp: một chứng từ 'Mua hàng nhập kho' / 'Bán hàng xuất kho'. Tách: hóa đơn và phiếu kho là hai chứng từ riêng.

**Đề xuất.** Khuyến nghị gộp, kèm tùy chọn 'không qua kho' cho dịch vụ. Ngoài ra cần chốt TK chi phí mặc định theo lĩnh vực (641/642/627/154/632).

D3

### Chính sách (thuế, kho) áp theo ngày nào?

Cần trả lời trước khi code

**Vấn đề.** Ngày hạch toán hay ngày chứng từ / ngày hóa đơn.

**Đề xuất.** Khuyến nghị ngày hạch toán cho chính sách kế toán, còn kỳ kê khai thuế lấy theo ngày hóa đơn. Cả ba ngày cần có trên chứng từ.

D4

### Thuế đầu vào không được khấu trừ

Cần trả lời trước khi code

**Vấn đề.** Điều kiện hóa đơn bị loại, ngưỡng thanh toán không dùng tiền mặt, phân bổ khi vừa bán hàng chịu thuế vừa không chịu thuế.

**Đề xuất.** Không tự đặt quy tắc. Đợt đầu chỉ có cờ 'được khấu trừ' do người nhập chọn; hệ thống không tự kiểm.

D5

### Khác biệt hạch toán của TT99 so với TT200

Cần trả lời trước khi code

**Vấn đề.** Workbook v2 chỉ cho danh mục TK. Các bảng trên theo thông lệ khung TT200 và đã đối chiếu TK tồn tại trong từng chế độ.

**Đề xuất.** Cần chủ dự án xác nhận hoặc cấp tài liệu cho TT99 (3387, 242, giảm trừ doanh thu, các TK tự chi tiết). Thiết kế nên lưu 'vai trò TK' theo chế độ để đổi được mà không sửa mã.

D6

### Phương pháp thuế trực tiếp

Cần trả lời trước khi code

**Vấn đề.** Cơ sở tính (doanh thu có hay không có thuế), cách ghi bút toán cuối kỳ, TK ghi nhận số thuế phải nộp, cách tính khi hóa đơn có nhiều nhóm ngành.

**Đề xuất.** Tỷ lệ % do người dùng khai báo (ADR-022). Cần chủ dự án chốt công thức và bút toán.

D7

### Chi phí mua hàng tính vào giá hàng

Có mặc định, có thể hoãn

**Vấn đề.** TT200 có 1562; TT133 và TT99 không có TK riêng. Có phân bổ cho hàng tồn cuối kỳ hay tính hết vào giá vốn.

**Đề xuất.** Đợt đầu: tính thẳng vào giá nhập kho của dòng hàng (không phân bổ sau).

D8

### Gạch nợ và thanh toán trước

Cần trả lời trước khi code

**Vấn đề.** Tự động (hóa đơn cũ nhất trước) hay chọn tay; cho gạch khoản ứng trước vào hóa đơn mới thế nào; thời điểm lập hóa đơn khi nhận tiền trước.

**Đề xuất.** Khuyến nghị chọn tay, có nút 'gợi ý gạch theo hóa đơn cũ nhất'. Quy định thuế về thời điểm hóa đơn không tự đặt.

D9

### TK ghi phí ngân hàng

Có mặc định, có thể hoãn

**Vấn đề.** 642 hoặc 635 (hay TK khác).

**Đề xuất.** Để người dùng chọn trên dòng, mặc định do chủ dự án đặt.

D10

### Giảm trừ doanh thu và bù trừ công nợ

Có mặc định, có thể hoãn

**Vấn đề.** TT99 dùng 521 hay ghi thẳng 511; bù trừ giữa các TK nào (131, 331, 138, 338).

**Đề xuất.** Mặc định theo workbook (TT133 ghi 511, TT200 và TT99 dùng 521x). Bù trừ đợt đầu chỉ 131 và 331 cùng đối tượng.

D11

### Ngoại tệ và nhập khẩu

Có mặc định, có thể hoãn

**Vấn đề.** Đợt này chỉ VND (ADR-022).

**Đề xuất.** Hoãn. Thiết kế chừa cột loại tiền và tỷ giá, không cài logic.

D12

### Dự phòng và xóa nợ phải thu khó đòi

Có mặc định, có thể hoãn

**Vấn đề.** Cách trích, điều kiện, theo dõi ngoài bảng.

**Đề xuất.** Hoãn sang đợt báo cáo và cuối kỳ.