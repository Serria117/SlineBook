using SlineBook.Domain.EInvoices;

namespace SlineBook.Application.EInvoices;

/// <summary>A file the user picked: one XML invoice, a ZIP of them, or a SlineEtax workbook.</summary>
public sealed record EInvoiceSourceFile(string FileName, byte[] Content);

/// <summary>
/// One invoice found in a source file, or why it could not be read. <see cref="Xml"/> holds the original XML and
/// nothing else, because only that file is legal evidence (ADR-056); the other sources keep their raw bytes in
/// <see cref="RawSource"/> so the text can be read again without asking the portal (ADR-062).
/// </summary>
public sealed record ReadEInvoice(
    string FileName,
    byte[] Xml,
    EInvoiceContent? Content,
    string? Error,
    EInvoiceSourceKind Kind = EInvoiceSourceKind.Xml,
    byte[]? RawSource = null);

public interface IEInvoiceReader
{
    IReadOnlyList<ReadEInvoice> Read(EInvoiceSourceFile file);
}
