namespace SlineBook.UI.Shell;

public sealed record ToastMessage(Guid Id, string Text, ToastKind Kind);

/// <summary>Scoped per tab: short messages shown in the corner of the tab by <c>SbToastHost</c>.</summary>
public sealed class ToastService
{
    private readonly List<ToastMessage> _messages = [];

    public IReadOnlyList<ToastMessage> Messages => _messages;

    public event Action? Changed;

    public void Show(string text, ToastKind kind = ToastKind.Info, int milliseconds = 3500)
    {
        var message = new ToastMessage(Guid.NewGuid(), text, kind);
        _messages.Add(message);
        Changed?.Invoke();
        _ = DismissLaterAsync(message.Id, milliseconds);
    }

    /// <summary>Shows an error as a toast (nothing for null) and returns it, so an error field can report itself.</summary>
    public string? Report(string? error)
    {
        if (error is not null)
        {
            Show(error, ToastKind.Error, 6000);
        }

        return error;
    }

    public void Dismiss(Guid id)
    {
        if (_messages.RemoveAll(m => m.Id == id) > 0)
        {
            Changed?.Invoke();
        }
    }

    private async Task DismissLaterAsync(Guid id, int milliseconds)
    {
        await Task.Delay(milliseconds);
        Dismiss(id);
    }
}
