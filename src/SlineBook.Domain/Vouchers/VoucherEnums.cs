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
}
