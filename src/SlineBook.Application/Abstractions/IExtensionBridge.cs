namespace SlineBook.Application.Abstractions;

/// <summary>An invoice the Chrome extension sends from the tax portal: the detail JSON and, when there is one, the original file.</summary>
public sealed record ExtensionInvoice(byte[] Detail, byte[]? Original, bool OriginalIsZip, bool OpenVoucher);

public sealed record ExtensionReply(bool Ok, string Message);

/// <summary>What the running app does with the requests of the extension.</summary>
public interface IExtensionBridgeHost
{
    Task<ExtensionReply> PingAsync(CancellationToken cancellationToken);

    Task<ExtensionReply> ReceiveAsync(ExtensionInvoice invoice, CancellationToken cancellationToken);
}

/// <summary>
/// The local connection the extension sends to (ADR-065). Off until the user turns it on; every request needs the
/// connection code shown in the app.
/// </summary>
public interface IExtensionBridge
{
    bool Enabled { get; }

    bool IsListening { get; }

    string Code { get; }

    /// <summary>Why the connection could not be opened, if it could not.</summary>
    string? Error { get; }

    void Start(IExtensionBridgeHost host);

    void SetEnabled(bool enabled);

    void NewCode();
}
