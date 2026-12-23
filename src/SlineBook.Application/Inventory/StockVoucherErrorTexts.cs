namespace SlineBook.Application.Inventory;

internal static class StockVoucherErrorTexts
{
    public const string TypeInvalid = "Loại chứng từ không phải phiếu nhập kho, xuất kho.";
    public const string NoLines = "Phiếu chưa có dòng hàng nào.";
    public const string NeedItem = "Dòng {0}: chọn mã hàng.";
    public const string NeedWarehouse = "Dòng {0}: chọn kho đang sử dụng.";
    public const string NeedQuantity = "Dòng {0}: nhập số lượng lớn hơn 0.";
    public const string CounterAccount = "TK đối ứng";
    public const string CostAccount = "TK chi phí";
    public const string NeedAccount = "Dòng {0}: chọn {1}.";
    public const string AccountUnusable = "Dòng {0}: TK {1} đã ngừng sử dụng hoặc là TK tổng hợp.";

    public const string StockAccountAsCounterpart =
        "Dòng {0}: {1} không được là TK kho {2}. Chuyển giữa các kho thì lập phiếu chuyển kho; đổi mã hàng thì hạch toán qua TK 154.";

    public const string NeedAmount = "Dòng {0}: nhập thành tiền lớn hơn 0.";
    public const string NeedSourceWarehouse = "Chọn kho chuyển đi đang sử dụng.";
    public const string NeedTargetWarehouse = "Chọn kho chuyển đến đang sử dụng.";
    public const string SameWarehouse = "Kho chuyển đến phải khác kho chuyển đi.";
    public const string NeedInventoryAccount = "Dòng {0}: TK kho phải là TK 152, 153, 155, 156 hoặc TK chi tiết của chúng.";
}
