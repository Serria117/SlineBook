namespace SlineBook.Domain.Vouchers;

/// <summary>Kind of voucher ("loại chứng từ"). Stored as the member name (varchar), so never rename a member.</summary>
public enum VoucherType
{
    /// <summary>Hóa đơn mua hàng, dịch vụ, TSCĐ.</summary>
    PurchaseInvoice = 1,

    /// <summary>Hóa đơn bán hàng, dịch vụ.</summary>
    SalesInvoice = 2,

    /// <summary>Phiếu thu (tiền mặt).</summary>
    CashReceipt = 3,

    /// <summary>Phiếu chi (tiền mặt).</summary>
    CashPayment = 4,

    /// <summary>Báo có ngân hàng.</summary>
    BankCredit = 5,

    /// <summary>Báo nợ ngân hàng.</summary>
    BankDebit = 6,

    /// <summary>Chứng từ nghiệp vụ khác (bút toán tự do theo từng cặp Nợ/Có).</summary>
    General = 7,

    /// <summary>Bù trừ công nợ 131 ↔ 331 cùng đối tượng.</summary>
    Offset = 8,

    /// <summary>Số dư đầu kỳ.</summary>
    Opening = 9,

    /// <summary>Tính thuế GTGT trực tiếp cuối kỳ (Nợ 511 / Có 33311).</summary>
    VatDirectClosing = 10,

    /// <summary>Kết chuyển thuế GTGT cuối kỳ (Nợ 33311 / Có 1331, 1332).</summary>
    VatClosing = 11,

    /// <summary>Giảm giá, chiết khấu thương mại nhận được, trả lại hàng mua (giảm một hóa đơn mua).</summary>
    PurchaseAdjustment = 12,

    /// <summary>Chiết khấu thương mại, giảm giá, hàng bán bị trả lại (giảm một hóa đơn bán).</summary>
    SalesAdjustment = 13,

    /// <summary>Kết chuyển lãi lỗ cuối kỳ qua 911 về 4212.</summary>
    ProfitClosing = 14,

    /// <summary>Đầu năm tài chính: chuyển lợi nhuận 4212 sang 4211.</summary>
    ProfitCarryForward = 15,

    /// <summary>Phiếu nhập kho khác: goods received at a typed value against a chosen account (ADR-074).</summary>
    StockReceipt = 16,

    /// <summary>Phiếu xuất kho khác: goods issued at cost to a chosen account (ADR-074).</summary>
    StockIssue = 17,

    /// <summary>Phiếu chuyển kho: goods moved between warehouses at the cost of the source (ADR-075).</summary>
    StockTransfer = 18,
}

/// <summary>What an invoice or purchase voucher trades (owner decisions 2026-12-09): decides the accounts its lines may use.</summary>
public enum TradeKind
{
    /// <summary>Mua hoặc bán hàng hóa (mua: kho, nguyên vật liệu, công cụ; tài sản cố định khi tick).</summary>
    Goods = 1,

    /// <summary>Mua dịch vụ, chi phí hoặc bán dịch vụ.</summary>
    Services = 2,
}

/// <summary>Why an adjustment reduces its original invoice. Decides the revenue-deduction account of a sale.</summary>
public enum AdjustmentKind
{
    /// <summary>Chiết khấu thương mại.</summary>
    Discount = 1,

    /// <summary>Hàng bị trả lại.</summary>
    Return = 2,

    /// <summary>Giảm giá.</summary>
    Allowance = 3,

    /// <summary>Hóa đơn gốc lập sai: ghi giảm thẳng tài khoản của hóa đơn gốc.</summary>
    Correction = 4,
}

public enum VoucherStatus
{
    /// <summary>Lưu tạm: chưa vào sổ cái.</summary>
    Draft = 1,

    /// <summary>Đã ghi sổ.</summary>
    Posted = 2,
}

/// <summary>How an invoice is paid at the time it is entered (D1: always through 331/131 first).</summary>
public enum PaymentMethod
{
    /// <summary>Chưa thanh toán: toàn bộ là công nợ.</summary>
    None = 0,

    /// <summary>Tiền mặt: tự sinh phiếu thu/chi.</summary>
    Cash = 1,

    /// <summary>Chuyển khoản: tự sinh báo có/báo nợ.</summary>
    Bank = 2,
}

/// <summary>Role of a posting line inside its voucher.</summary>
public enum VoucherLineKind
{
    /// <summary>Dòng hạch toán chính (tiền hàng, tiền thu, tiền chi…).</summary>
    Main = 1,

    /// <summary>Dòng thuế GTGT (kèm một dòng <c>vat_line</c>).</summary>
    Tax = 2,

    /// <summary>Dòng giá vốn sinh tự động khi xuất kho; không tính vào tổng tiền chứng từ.</summary>
    Cost = 3,

    /// <summary>
    /// Entered line of a stock issue voucher: the account that takes the cost against the inventory account, with amount 0
    /// because the cost is only known from the stock costing. It never makes ledger rows (ADR-074).
    /// </summary>
    StockIssue = 4,

    /// <summary>
    /// Entered line of a warehouse transfer: the inventory account at the target (debit) and at the source (credit), which
    /// may be the same, with amount 0. It never makes ledger rows (ADR-075).
    /// </summary>
    StockTransfer = 5,
}
