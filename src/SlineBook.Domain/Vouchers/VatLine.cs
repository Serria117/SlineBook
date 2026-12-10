using SlineBook.Domain.Common;

namespace SlineBook.Domain.Vouchers;

/// <summary>Direction of a VAT line: tax paid on purchases (input) or charged on sales (output).</summary>
public enum VatDirection
{
    /// <summary>Thuế GTGT đầu vào (hóa đơn mua).</summary>
    Input = 1,

    /// <summary>Thuế GTGT đầu ra (hóa đơn bán).</summary>
    Output = 2,
}

/// <summary>
/// Values of one VAT line, as entered. The rate is whatever the user typed; none is built in (global rule 3).
/// When <see cref="IsVatAmountManual"/> is false the tax amount is recomputed as goods amount × rate, rounded.
/// </summary>
/// <summary>How a VAT line is taxed (ADR-055). Only <see cref="Rate"/> carries a rate and a tax amount.</summary>
public enum VatCategory
{
    Rate = 1,

    /// <summary>KCT on the invoice: not subject to VAT.</summary>
    Exempt = 2,

    /// <summary>KKKNT on the invoice: not declared, not paid.</summary>
    NotDeclared = 3,
}

public sealed record VatLineInput(
    VatDirection Direction,
    decimal GoodsAmount,
    decimal VatRatePercent,
    decimal VatAmount,
    bool IsVatAmountManual = false,
    bool IsDeductible = true,
    string? InvoiceSeries = null,
    string? InvoiceNo = null,
    DateOnly? InvoiceDate = null,
    string? PartnerTaxCode = null,
    DateOnly? FilingPeriodStart = null,
    Guid? DirectRateId = null,
    VatCategory Category = VatCategory.Rate);

/// <summary>
/// One tax-rate line of an invoice ("dòng thuế"): an invoice may carry several rates, each with its own goods amount
/// and tax amount (the tax amount may be corrected by hand to absorb rounding differences, as on the printed
/// invoice). The three dates of the voucher decide the filing period: <see cref="FilingPeriodStart"/> is the first day
/// of the month in which the tax is declared (ADR-035, ADR-044).
/// </summary>
public sealed class VatLine : Entity
{
    public const int SeriesMaxLength = 20;
    public const int InvoiceNoMaxLength = 30;
    public const int TaxCodeMaxLength = 20;

    private VatLine()
    {
    }

    public Guid VoucherId { get; private set; }

    public int LineNo { get; private set; }

    public VatDirection Direction { get; private set; }

    public string? InvoiceSeries { get; private set; }

    public string? InvoiceNo { get; private set; }

    public DateOnly? InvoiceDate { get; private set; }

    public string? PartnerTaxCode { get; private set; }

    /// <summary>Amount the tax is charged on (giá chưa thuế).</summary>
    public decimal GoodsAmount { get; private set; }

    public decimal VatRatePercent { get; private set; }

    public decimal VatAmount { get; private set; }

    /// <summary>True when the tax amount was typed in rather than computed from the rate.</summary>
    public bool IsVatAmountManual { get; private set; }

    /// <summary>False for input tax that may not be claimed (goes to cost instead of 133).</summary>
    public bool IsDeductible { get; private set; }

    public DateOnly? FilingPeriodStart { get; private set; }

    /// <summary>Rate group of the direct method (<c>vat_direct_rate</c>), when the voucher uses it.</summary>
    public Guid? DirectRateId { get; private set; }

    public VatCategory Category { get; private set; } = VatCategory.Rate;

    internal static VatLine Create(Guid voucherId, int lineNo, VatLineInput input, int decimals)
    {
        if (!Enum.IsDefined(input.Direction))
        {
            throw new DomainException("vat.direction_invalid", $"Dòng thuế {lineNo}: loại thuế (đầu vào/đầu ra) không hợp lệ.");
        }

        if (input.GoodsAmount < 0m)
        {
            throw new DomainException("vat.goods_amount_invalid", $"Dòng thuế {lineNo}: tiền hàng không được âm.");
        }

        if (input.VatRatePercent is < 0m or > 100m)
        {
            throw new DomainException("vat.rate_invalid", $"Dòng thuế {lineNo}: thuế suất phải từ 0 đến 100%.");
        }

        if (!Enum.IsDefined(input.Category))
        {
            throw new DomainException("vat.category_invalid", $"Dòng thuế {lineNo}: loại thuế suất không hợp lệ.");
        }

        if (input.Category != VatCategory.Rate && (input.VatRatePercent != 0m || (input.IsVatAmountManual && input.VatAmount != 0m)))
        {
            throw new DomainException("vat.category_has_tax", $"Dòng thuế {lineNo}: dòng KCT, KKKNT không có thuế suất và tiền thuế.");
        }

        var vatAmount = input.IsVatAmountManual
            ? input.VatAmount
            : MoneyRounding.PercentOf(input.GoodsAmount, input.VatRatePercent, decimals);
        if (vatAmount < 0m)
        {
            throw new DomainException("vat.amount_invalid", $"Dòng thuế {lineNo}: tiền thuế không được âm.");
        }

        if (input.FilingPeriodStart is { Day: not 1 })
        {
            // A month or a calendar quarter (ADR-045): either way it starts on the first of a month.
            throw new DomainException("vat.period_invalid", $"Dòng thuế {lineNo}: kỳ kê khai phải bắt đầu từ ngày mùng 1.");
        }

        var series = Clean(input.InvoiceSeries, SeriesMaxLength, "vat.series_too_long", $"Dòng thuế {lineNo}: ký hiệu hóa đơn");
        var invoiceNo = Clean(input.InvoiceNo, InvoiceNoMaxLength, "vat.invoice_no_too_long", $"Dòng thuế {lineNo}: số hóa đơn");
        var taxCode = Clean(input.PartnerTaxCode, TaxCodeMaxLength, "vat.tax_code_too_long", $"Dòng thuế {lineNo}: mã số thuế");

        return new VatLine
        {
            VoucherId = voucherId,
            LineNo = lineNo,
            Direction = input.Direction,
            InvoiceSeries = series,
            InvoiceNo = invoiceNo,
            InvoiceDate = input.InvoiceDate,
            PartnerTaxCode = taxCode,
            GoodsAmount = input.GoodsAmount,
            VatRatePercent = input.VatRatePercent,
            VatAmount = vatAmount,
            IsVatAmountManual = input.IsVatAmountManual,
            IsDeductible = input.IsDeductible,
            FilingPeriodStart = input.FilingPeriodStart,
            DirectRateId = input.DirectRateId,
            Category = input.Category,
        };
    }

    private static string? Clean(string? value, int maxLength, string code, string label)
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        if (text.Length > maxLength)
        {
            throw new DomainException(code, $"{label} tối đa {maxLength} ký tự.");
        }

        return text;
    }
}
