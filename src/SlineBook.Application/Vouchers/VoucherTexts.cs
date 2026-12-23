namespace SlineBook.Application.Vouchers;

/// <summary>Vietnamese messages of the voucher use cases.</summary>
public static class VoucherTexts
{
    public const string RoleNeedsDetail = "Tài khoản {0} (vai trò {1}) có tài khoản con: hãy khai báo tài khoản lá cho vai trò này trước khi lập hóa đơn.";
    public const string RoleNotFound = "Chưa có tài khoản cho vai trò {0} trong chế độ kế toán của bộ dữ liệu.";
    public const string InvoicePartnerRequired = "Hóa đơn phải chọn đối tượng (nhà cung cấp hoặc khách hàng).";
    public const string InvoiceTypeInvalid = "Chỉ lập chứng từ mua hàng hoặc hóa đơn bán.";
    public const string InvoiceNoLines = "Hóa đơn chưa có dòng hàng hóa, dịch vụ.";
    public const string CounterAccountNotAllowed = "Dòng {0}: tài khoản {1} không dùng được cho {2}. Đổi tài khoản khác, hoặc thêm vào danh sách ở Tài khoản theo loại chứng từ.";

    public static string MoneyVoucherName(Domain.Vouchers.VoucherType type) => type switch
    {
        Domain.Vouchers.VoucherType.CashReceipt => "phiếu thu",
        Domain.Vouchers.VoucherType.CashPayment => "phiếu chi",
        Domain.Vouchers.VoucherType.BankCredit => "báo có",
        _ => "báo nợ",
    };

    public const string InvoiceAccountNotAllowed = "Dòng {0}: tài khoản {1} không dùng được cho chứng từ {2}.";
    public const string InvoiceServicesFixedAsset = "Chứng từ mua dịch vụ không dùng cho tài sản cố định. Chọn loại mua hàng hóa hoặc bỏ dấu tick tài sản cố định.";
    public const string InvoiceDuplicateWarning = "Hóa đơn {0} đã có ở chứng từ {1} (tiền hàng {2:N0}). Nếu bạn đang tách một hóa đơn thành nhiều chứng từ thì bỏ qua cảnh báo này.";
    public const string InvoiceLineInvalid = "Dòng {0}: chưa chọn tài khoản hoặc số tiền không hợp lệ.";
    public const string VatDirectionMismatch = "Dòng thuế {0}: loại thuế không khớp loại hóa đơn.";
    public const string VatGoodsMismatch = "Tổng tiền hàng của các dòng thuế ({0:N0}) phải bằng tổng tiền hàng của hóa đơn ({1:N0}).";
    public const string PaymentBankMissing = "Thanh toán ngay bằng chuyển khoản phải chọn tài khoản ngân hàng.";
    public const string PaymentDescription = "Thanh toán hóa đơn {0}";
    public const string PaymentVoucherMissing = "Hóa đơn thanh toán ngay chưa có phiếu thu/chi tự sinh, hãy lưu lại hóa đơn.";
    public const string AdjustmentTypeInvalid = "Chỉ lập giảm trừ cho chứng từ mua hàng hoặc hóa đơn bán.";
    public const string AdjustmentOriginalInvalid = "Chọn hóa đơn gốc đã ghi sổ, cùng loại mua hoặc bán.";
    public const string AdjustmentBeforeOriginal = "Ngày hạch toán của chứng từ giảm trừ không được trước hóa đơn gốc.";
    public const string AdjustmentExceedsOriginal = "Số tiền giảm trừ vượt giá trị còn lại của hóa đơn gốc ({0:N0}).";
    public const string DiscountAmountInvalid = "Số tiền chiết khấu phải lớn hơn 0.";
    public const string DiscountEntryInvalid = "Chỉ chiết khấu thanh toán cho khoản phải trả (331) hoặc phải thu (131).";
    public const string DiscountExceedsOpen = "Chiết khấu vượt số còn nợ ({0:N0}).";
    public const string DiscountBeforeDebt = "Ngày chiết khấu không được trước ngày phát sinh khoản nợ.";
    public const string DiscountDescription = "Chiết khấu thanh toán";
    public const string VatClosingDirectMethod = "Đơn vị tính thuế theo phương pháp trực tiếp, không kết chuyển thuế khấu trừ.";
    public const string VatClosingExists = "Đã có chứng từ kết chuyển {0} cho kỳ này hoặc kỳ sau; hủy chứng từ đó trước.";
    public const string VatClosingNothing = "Kỳ này không có số thuế để bù trừ.";
    public const string VatClosingDescription = "Kết chuyển thuế GTGT kỳ {0:dd/MM/yyyy} - {1:dd/MM/yyyy}";
    public const string Settled = "Chứng từ đã được gạch nợ, bỏ gạch nợ trước khi bỏ ghi sổ.";
    public const string NoVatLinesWarning = "Chứng từ chưa có dòng thuế GTGT nên sẽ không lên bảng kê thuế. Hàng không chịu thuế thì thêm dòng thuế loại KCT hoặc KKKNT.";
    public const string NoCostWarning = "Có dòng bán hàng hóa không qua kho: tồn kho không giảm và giá vốn không được ghi tự động.";
    public const string OverCreditLimitWarning = "Công nợ của khách hàng sau hóa đơn này là {0:N0}, vượt hạn mức {1:N0} số tiền {2:N0}.";
    public const string OverdueDebtWarning = "Khách hàng đang có nợ quá hạn {0:N0} tính đến ngày {1:dd/MM/yyyy}.";
    public const string DirectVatWarning = "Dữ liệu này kê khai thuế GTGT theo phương pháp trực tiếp, phần mềm chưa hỗ trợ phương pháp này trên hóa đơn: chứng từ vẫn tách tiền thuế vào tài khoản thuế GTGT (133 / 3331).";
    public const string CashNegativeWarning = "Quỹ tiền mặt {0} sẽ âm {1:N0} vào ngày {2:dd/MM/yyyy}.";
    public const string ReturnOutsideStockWarning = "Có dòng trả lại hàng mua không qua kho: số dư tài khoản hàng giảm nhưng tồn kho không giảm. Hãy chọn hàng trả từ hóa đơn gốc.";
    public const string SalesReturnOutsideStockWarning = "Có dòng hàng bán bị trả lại không lấy từ hóa đơn gốc: hàng không được nhập lại kho và giá vốn không được giảm. Hãy chọn hàng trả từ hóa đơn gốc.";
    public const string AllowanceOutsideStockWarning = "Có dòng giảm giá không lấy từ hóa đơn gốc: số dư tài khoản hàng giảm nhưng giá trị tồn kho không giảm. Hãy chọn hàng từ hóa đơn gốc.";
    public const string CorrectionOutsideStockWarning = "Chứng từ điều chỉnh làm giảm tài khoản hàng nhưng tồn kho không đổi. Nếu tồn kho cần giảm theo, hãy dùng lý do trả lại hoặc giảm giá và chọn hàng từ hóa đơn gốc.";
    public const string AdjustmentSourceNotAllowed = "Chỉ chứng từ trả lại hàng, hoặc giảm giá, chiết khấu hàng mua, mới lấy hàng từ dòng của hóa đơn gốc.";
    public const string AdjustmentAmountTooMuch = "Dòng {0}: số tiền giảm vượt giá trị còn lại của hàng này trên hóa đơn gốc ({1:N0}).";
    public const string AdjustmentSourceInvalid = "Dòng {0}: hàng này không còn trên hóa đơn gốc. Hãy chọn lại hàng từ hóa đơn gốc.";
    public const string AdjustmentReturnQuantityRequired = "Dòng {0}: nhập số lượng trả lớn hơn 0.";
    public const string AdjustmentReturnTooMany = "Dòng {0}: {1} chỉ còn trả được {2:#,##0.####}.";
    public const string HasPostedAdjustments = "Chứng từ đang có giảm trừ đã ghi sổ ({0}). Bỏ ghi sổ các chứng từ giảm trừ đó trước.";
    public const string CashLineAccount = "Dòng {0}: phiếu thu, phiếu chi phải có một vế là tài khoản tiền mặt (111).";
    public const string OffsetAccounts = "Dòng {0}: bù trừ công nợ phải Nợ 331 và Có 131.";
    public const string OffsetPartner = "Dòng {0}: bù trừ công nợ phải chọn đối tượng, cùng một đối tượng trên cả chứng từ.";
    public const string NotFound = "Không tìm thấy chứng từ.";
    public const string NumberTaken = "Số chứng từ đã được dùng cho loại chứng từ này.";
    public const string SequenceNotFound = "Chưa cấu hình dãy số cho loại chứng từ này.";
    public const string TypeChanged = "Không đổi được loại chứng từ.";
    public const string PartnerNotFound = "Không tìm thấy đối tượng của chứng từ.";
    public const string AutoGeneratedLocked = "Chứng từ này do hệ thống tự sinh từ hóa đơn. Sửa, ghi sổ, bỏ ghi sổ hoặc xóa trên hóa đơn gốc.";
    public const string DeleteNeedsDraft = "Chỉ xóa được chứng từ lưu tạm. Bỏ ghi sổ trước khi xóa.";
    public const string NotPosted = "Chứng từ chưa được ghi sổ.";

    public const string NoLines = "Chứng từ chưa có dòng hạch toán.";
    public const string TypeNotSupported = "Loại chứng từ này chưa hỗ trợ ghi sổ ở bước hiện tại.";
    public const string ImmediatePaymentPending = "Thanh toán ngay chưa hỗ trợ ghi sổ ở bước hiện tại. Chọn \"Chưa thanh toán\".";
    public const string PeriodLocked = "Ngày hạch toán {0:dd/MM/yyyy} đã khóa sổ (khóa đến {1:dd/MM/yyyy}).";
    public const string PartnerInactive = "Đối tượng {0} đã ngừng theo dõi hoặc không tồn tại.";
    public const string AccountMissing = "Dòng {0}: tài khoản không tồn tại.";
    public const string AccountInactive = "Dòng {0}: tài khoản {1} đã ngừng sử dụng.";
    public const string AccountNotPostable = "Dòng {0}: tài khoản {1} còn tài khoản chi tiết đang dùng. Chọn tài khoản chi tiết.";
    public const string PartnerRequired = "Dòng {0}: tài khoản công nợ {1} cần chọn đối tượng.";
    public const string BankAccountMissing = "Không tìm thấy tài khoản ngân hàng của chứng từ.";
    public const string BankAccountInactive = "Tài khoản ngân hàng {0} đã ngừng sử dụng.";
    public const string BankLineAccount = "Dòng {0}: chứng từ ngân hàng phải có một bên là tài khoản kế toán {1} của tài khoản ngân hàng đã chọn.";
    public const string BankGlUnbound = "Dòng {0}: tài khoản {1} thuộc nhóm tiền gửi nhưng chưa gắn tài khoản ngân hàng nào.";
    public const string BankGlUnboundWarning = "Tài khoản {0} thuộc nhóm tiền gửi nhưng chưa gắn tài khoản ngân hàng nào, số dư theo từng tài khoản ngân hàng sẽ không đầy đủ.";
    public const string BankMismatch = "Dòng {0}: tài khoản ngân hàng không khớp với tài khoản kế toán {1}.";

    public const string ActionCreated = "Tạo";
    public const string ActionEdited = "Sửa";
    public const string StockFormOnly = "Phiếu nhập kho, xuất kho chỉ được lập và sửa trên màn hình phiếu kho.";
    public const string ActionPosted = "Ghi sổ";
    public const string ActionUnposted = "Bỏ ghi sổ";
}
