using SlineBook.Domain.Common;

namespace SlineBook.Domain.Vouchers;

/// <summary>How a debt was settled ("gạch nợ").</summary>
public enum SettlementKind
{
    Manual = 1,
    Fifo = 2,
    AutoImmediate = 3,
    Advance = 4,
    Offset = 5,

    /// <summary>A return, discount or allowance set against its original invoice.</summary>
    Adjustment = 6,

    /// <summary>Chiết khấu thanh toán (515 or 635) set against the invoice it was granted on.</summary>
    PaymentDiscount = 7,
}

/// <summary>
/// Links the ledger entry that created a debt (<see cref="IncreaseEntryId"/>: debit on 131, credit on 331) to the
/// entry that paid it (<see cref="DecreaseEntryId"/>) for part or all of the amount. It writes no ledger rows. That
/// both entries belong to <see cref="PartnerId"/> and <see cref="AccountId"/> and that the amount does not exceed
/// what is left is checked by the Application, which can see the ledger.
/// </summary>
public sealed class Settlement : Entity
{
    private Settlement()
    {
    }

    public Guid PartnerId { get; private set; }

    public Guid AccountId { get; private set; }

    public Guid IncreaseEntryId { get; private set; }

    public Guid DecreaseEntryId { get; private set; }

    public decimal Amount { get; private set; }

    public DateOnly SettledOn { get; private set; }

    public SettlementKind Kind { get; private set; }

    public static Settlement Create(Guid partnerId, Guid accountId, Guid increaseEntryId, Guid decreaseEntryId, decimal amount, DateOnly settledOn, SettlementKind kind)
    {
        if (partnerId == Guid.Empty || accountId == Guid.Empty || increaseEntryId == Guid.Empty || decreaseEntryId == Guid.Empty)
        {
            throw new DomainException("settlement.reference_required", "Gạch nợ cần đối tượng, tài khoản và hai dòng sổ cái.");
        }

        if (increaseEntryId == decreaseEntryId)
        {
            throw new DomainException("settlement.same_entry", "Không gạch một dòng sổ cái với chính nó.");
        }

        if (amount <= 0m)
        {
            throw new DomainException("settlement.amount_invalid", "Số tiền gạch nợ phải lớn hơn 0.");
        }

        if (settledOn == default || !Enum.IsDefined(kind))
        {
            throw new DomainException("settlement.invalid", "Ngày hoặc kiểu gạch nợ không hợp lệ.");
        }

        return new Settlement
        {
            PartnerId = partnerId,
            AccountId = accountId,
            IncreaseEntryId = increaseEntryId,
            DecreaseEntryId = decreaseEntryId,
            Amount = amount,
            SettledOn = settledOn,
            Kind = kind,
        };
    }
}
