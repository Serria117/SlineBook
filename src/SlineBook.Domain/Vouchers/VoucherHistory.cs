using SlineBook.Domain.Common;

namespace SlineBook.Domain.Vouchers;

/// <summary>One line of a voucher's history (created, edited, posted, unposted).</summary>
public sealed class VoucherHistory : Entity
{
    public const int ActionMaxLength = 30;
    public const int SummaryMaxLength = 1000;

    private VoucherHistory()
    {
    }

    public VoucherHistory(Guid voucherId, DateTimeOffset at, string? by, string action, string? summary = null)
    {
        if (string.IsNullOrWhiteSpace(action) || action.Length > ActionMaxLength)
        {
            throw new DomainException("history.action_invalid", $"Hành động lịch sử từ 1 đến {ActionMaxLength} ký tự.");
        }

        VoucherId = voucherId;
        At = at;
        By = by;
        Action = action.Trim();
        Summary = summary is { Length: > SummaryMaxLength } ? summary[..SummaryMaxLength] : summary;
    }

    public Guid VoucherId { get; private set; }

    public DateTimeOffset At { get; private set; }

    public string? By { get; private set; }

    public string Action { get; private set; } = string.Empty;

    public string? Summary { get; private set; }
}
