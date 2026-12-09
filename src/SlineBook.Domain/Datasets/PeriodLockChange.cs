using SlineBook.Domain.Common;

namespace SlineBook.Domain.Datasets;

/// <summary>History of the lock date: every lock and unlock, who did it and why.</summary>
public sealed class PeriodLockChange : Entity
{
    public const int ReasonMaxLength = 500;

    private PeriodLockChange()
    {
    }

    public PeriodLockChange(DateOnly? oldDate, DateOnly? newDate, string? reason, DateTimeOffset changedAt, string? changedBy)
    {
        OldDate = oldDate;
        NewDate = newDate;
        Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        if (Reason is { Length: > ReasonMaxLength })
        {
            throw new DomainException("period.reason_too_long", $"Lý do tối đa {ReasonMaxLength} ký tự.");
        }

        ChangedAt = changedAt;
        ChangedBy = changedBy;
    }

    public DateOnly? OldDate { get; private set; }

    public DateOnly? NewDate { get; private set; }

    public string? Reason { get; private set; }

    public DateTimeOffset ChangedAt { get; private set; }

    public string? ChangedBy { get; private set; }
}
