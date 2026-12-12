using SlineBook.Domain.EInvoices;

namespace SlineBook.UI.Shell;

/// <summary>
/// Tells the e-invoice lists that an invoice arrived from outside (the Chrome extension) and which one to open. Like
/// <see cref="NewRecordBroker"/>, the request waits until a list of that direction is on screen.
/// </summary>
public sealed class EInvoiceInbound
{
    private readonly Dictionary<EInvoiceDirection, (Guid Id, bool Correct)> _pending = [];
    private readonly Lock _gate = new();

    public event Action<EInvoiceDirection>? Arrived;

    public void Notify(EInvoiceDirection direction, Guid? open = null, bool correct = false)
    {
        if (open is { } id)
        {
            lock (_gate)
            {
                _pending[direction] = (id, correct);
            }
        }

        Arrived?.Invoke(direction);
    }

    public (Guid Id, bool Correct)? Take(EInvoiceDirection direction)
    {
        lock (_gate)
        {
            return _pending.Remove(direction, out var value) ? value : null;
        }
    }
}
