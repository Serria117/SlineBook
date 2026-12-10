using SlineBook.Domain.EInvoices;

namespace SlineBook.Application.EInvoices;

/// <summary>A file the user picked: one XML invoice or a ZIP of them.</summary>
public sealed record EInvoiceSourceFile(string FileName, byte[] Content);

/// <summary>One XML found in a source file: the invoice it holds, or why it could not be read.</summary>
public sealed record ReadEInvoice(string FileName, byte[] Xml, EInvoiceContent? Content, string? Error);

public interface IEInvoiceReader
{
    IReadOnlyList<ReadEInvoice> Read(EInvoiceSourceFile file);
}
