using SlineBook.Domain.EInvoices;

namespace SlineBook.Application.EInvoices;

/// <summary>A file the user picked: one XML invoice, a ZIP of them, or a SlineEtax workbook.</summary>
public sealed record EInvoiceSourceFile(string FileName, byte[] Content);

/// <summary>One invoice found in a source file, or why it could not be read. Xml is empty when the source is not the original.</summary>
public sealed record ReadEInvoice(string FileName, byte[] Xml, EInvoiceContent? Content, string? Error);

public interface IEInvoiceReader
{
    IReadOnlyList<ReadEInvoice> Read(EInvoiceSourceFile file);
}
