using SlineBook.Application.Vouchers;
using SlineBook.Domain.Vouchers;

namespace SlineBook.UI;

/// <summary>Editable state of one VAT line in <see cref="VatLinesEditor"/>.</summary>
public sealed class VatLineRow
{
    public VatDirection Direction { get; set; } = VatDirection.Input;

    public string? InvoiceSeries { get; set; }

    public string? InvoiceNo { get; set; }

    public DateOnly? InvoiceDate { get; set; }

    public string? PartnerTaxCode { get; set; }

    public decimal? GoodsAmount { get; set; }

    public decimal? VatRatePercent { get; set; }

    public decimal? VatAmount { get; set; }

    public bool IsVatAmountManual { get; set; }

    public bool IsDeductible { get; set; } = true;

    public DateOnly? FilingPeriodStart { get; set; }

    public Guid? DirectRateId { get; set; }

    public VatCategory Category { get; set; } = VatCategory.Rate;

    public static VatLineRow From(VatLineDto dto) => new()
    {
        Direction = dto.Direction,
        InvoiceSeries = dto.InvoiceSeries,
        InvoiceNo = dto.InvoiceNo,
        InvoiceDate = dto.InvoiceDate,
        PartnerTaxCode = dto.PartnerTaxCode,
        GoodsAmount = dto.GoodsAmount,
        VatRatePercent = dto.VatRatePercent,
        VatAmount = dto.VatAmount,
        IsVatAmountManual = dto.IsVatAmountManual,
        IsDeductible = dto.IsDeductible,
        FilingPeriodStart = dto.FilingPeriodStart,
        DirectRateId = dto.DirectRateId,
        Category = dto.Category,
    };

    /// <summary>KCT and KKKNT lines have no rate and no tax.</summary>
    public void ChangeCategory(VatCategory category)
    {
        Category = category;
        if (category != VatCategory.Rate)
        {
            VatRatePercent = 0m;
            VatAmount = 0m;
            IsVatAmountManual = false;
        }

        Recalculate();
    }

    /// <summary>Recomputes the tax amount from goods amount and rate unless it is being typed by hand.</summary>
    public void Recalculate()
    {
        if (!IsVatAmountManual)
        {
            VatAmount = MoneyRounding.PercentOf(GoodsAmount ?? 0m, VatRatePercent ?? 0m, 0);
        }
    }

    public VatLineInput ToInput() => new(
        Direction,
        GoodsAmount ?? 0m,
        VatRatePercent ?? 0m,
        VatAmount ?? 0m,
        IsVatAmountManual,
        IsDeductible,
        InvoiceSeries,
        InvoiceNo,
        InvoiceDate,
        PartnerTaxCode,
        FilingPeriodStart,
        DirectRateId,
        Category);
}
