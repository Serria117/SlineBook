namespace SlineBook.UI;

/// <summary>Texts of the warehouse fields, the opening stock page and the stock report.</summary>
public static class StockPageTexts
{
    public const string NoStock = "Không qua kho";
    public const string Warehouse = "Kho";
    public const string ChooseWarehouse = "Chọn kho...";
    public const string SameWarehouse = "(Theo kho chung)";
    public const string NoWarehouseHint = "Chưa có kho. Thêm kho trong Danh mục › Kho.";
    public const string NeedWarehouse = "Chọn kho hoặc tích \"Không qua kho\".";
    public const string NeedItemAndQuantity = "Dòng {0}: hàng qua kho phải có mã hàng và số lượng.";

    public const string OpeningTitle = "Tồn kho đầu kỳ";
    public const string OpeningNew = "Thêm tồn đầu kỳ";
    public const string OpeningEdit = "Sửa tồn đầu kỳ";
    public const string Item = "Hàng hóa";
    public const string ItemCode = "Mã hàng";
    public const string ItemName = "Tên hàng";
    public const string Unit = "ĐVT";
    public const string Quantity = "Số lượng";
    public const string Value = "Giá trị";
    public const string Total = "Tổng cộng";
    public const string Mismatch = "Tổng giá trị tồn đầu {0} khác số dư đầu kỳ các TK 152, 153, 155, 156 là {1}.";
    public const string OpeningEmpty = "Chưa có tồn đầu kỳ";
    public const string OpeningEmptyDetail = "Bấm \"Thêm mới\" để nhập số lượng và giá trị tồn của từng mã hàng theo kho.";
    public const string ConfirmDeleteOpening = "Xóa tồn đầu của {0} tại kho {1}?";
    public const string NeedItem = "Chọn mã hàng và kho.";

    public const string ReportTitle = "Nhập - xuất - tồn";
    public const string From = "Từ ngày";
    public const string To = "Đến ngày";
    public const string AllWarehouses = "Tất cả kho";
    public const string View = "Xem";
    public const string Opening = "Tồn đầu";
    public const string Receipt = "Nhập";
    public const string Issue = "Xuất";
    public const string Closing = "Tồn cuối";
    public const string Provisional = "Giá tạm";
    public const string ReportEmpty = "Chưa có phát sinh kho";
    public const string ReportEmptyDetail = "Ghi sổ chứng từ mua, bán có chọn kho, hoặc nhập tồn đầu kỳ.";
    public const string CalculateCost = "Tính giá xuất kho";
    public const string ConfirmCalculate = "Tính giá xuất kho bình quân cuối kỳ cho tháng {0:00}/{1}?";
    public const string Calculated = "Đã tính giá cho {0} lượt xuất kho.";
    public const string CardTitle = "Thẻ kho: {0} · {1}";
    public const string Card = "Thẻ kho";
    public const string Date = "Ngày";
    public const string VoucherNumber = "Số chứng từ";
    public const string Description = "Diễn giải";
    public const string Balance = "Tồn";

    public const string AllowNegative = "Cho phép xuất quá tồn kho (chỉ cảnh báo)";
    public const string AllowNegativeHint = "Mặc định chặn ghi sổ khi số lượng xuất lớn hơn tồn.";
    public const string NegativeSaved = "Đã lưu thiết lập tồn kho.";
}
