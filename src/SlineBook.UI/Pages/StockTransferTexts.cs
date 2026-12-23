namespace SlineBook.UI;

/// <summary>Texts of the warehouse transfer voucher form (ADR-075).</summary>
public static class StockTransferTexts
{
    public const string FromWarehouse = "Từ kho";
    public const string ToWarehouse = "Đến kho";
    public const string Lines = "Hàng chuyển kho";
    public const string MovedValue = "Giá trị chuyển";
    public const string CostAtPosting = "Giá trị được tính theo giá vốn kho xuất khi ghi sổ.";
    public const string EstimatedValue = "Giá trị chuyển dự tính: {0}";
    public const string NoEntry = "Hai kho dùng chung TK kho nên không phát sinh bút toán.";
    public const string NeedTwoWarehouses = "Cần ít nhất hai kho đang sử dụng để chuyển kho. Thêm kho trong danh mục Kho.";
}
