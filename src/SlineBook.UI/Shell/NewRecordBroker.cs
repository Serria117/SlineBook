using SlineBook.Domain.Vouchers;

namespace SlineBook.UI.Shell;

/// <summary>
/// Hands a "create a new voucher" request from the shell (quick-create menu) to the voucher list that hosts the
/// modal form. The list may not be on screen yet: the request stays pending until a list of that type consumes it.
/// </summary>
public sealed class NewRecordBroker
{
    private readonly HashSet<VoucherType> _pending = [];
    private readonly object _gate = new();

    /// <summary>Raised when a request is made; a mounted list of that type takes it via <see cref="TryConsume"/>.</summary>
    public event Action<VoucherType>? Requested;

    public void Request(VoucherType type)
    {
        lock (_gate)
        {
            _pending.Add(type);
        }

        Requested?.Invoke(type);
    }

    public bool TryConsume(VoucherType type)
    {
        lock (_gate)
        {
            return _pending.Remove(type);
        }
    }
}
