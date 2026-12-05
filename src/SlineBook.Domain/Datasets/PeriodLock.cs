namespace SlineBook.Domain.Datasets;

/// <summary>
/// Single-row table in each dataset database holding the lock date ("ngày khóa sổ"):
/// vouchers dated on or before it cannot be added, changed or deleted.
/// </summary>
public sealed class PeriodLock
{
    public const int SingletonId = 1;

    public int Id { get; set; } = SingletonId;

    public DateOnly? LockDate { get; set; }

    public DateTimeOffset? UpdatedAt { get; set; }

    public string? UpdatedBy { get; set; }
}
