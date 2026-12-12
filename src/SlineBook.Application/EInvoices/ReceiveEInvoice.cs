using Microsoft.EntityFrameworkCore;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Datasets;
using SlineBook.Application.Persistence;
using SlineBook.Domain.Common;
using SlineBook.Domain.EInvoices;

namespace SlineBook.Application.EInvoices;

/// <summary>One invoice sent by the Chrome extension: the portal's detail JSON and, when there is one, its XML or ZIP.</summary>
public sealed record ReceiveEInvoiceCommand(byte[] Detail, byte[]? Original, bool OriginalIsZip);

public enum ReceivedEInvoiceState
{
    Added,
    Updated,
    AlreadyThere,
}

/// <summary>What the user can do with the invoice now, as the list itself offers it.</summary>
public enum ReceivedEInvoiceNext
{
    Nothing,
    CreateVoucher,
    Correct,
}

public sealed record ReceivedEInvoice(
    Guid Id, EInvoiceDirection Direction, string Series, string InvoiceNo,
    ReceivedEInvoiceState State, ReceivedEInvoiceNext Next);

/// <summary>Imports through the same path as a file or a portal fetch, then says which invoice it was.</summary>
public sealed class ReceiveEInvoiceHandler(
    IDatasetDbContextFactory dbFactory,
    IDatasetContext dataset,
    IEInvoiceReader reader,
    ICommandHandler<ImportEInvoicesCommand, Result<ImportEInvoicesResult>> import,
    IQueryHandler<ListEInvoicesQuery, Result<IReadOnlyList<EInvoiceListItem>>> list)
    : ICommandHandler<ReceiveEInvoiceCommand, Result<ReceivedEInvoice>>
{
    private const string Name = "tien-ich-chrome";

    public async Task<Result<ReceivedEInvoice>> HandleAsync(ReceiveEInvoiceCommand command, CancellationToken cancellationToken = default)
    {
        var detail = new EInvoiceSourceFile(Name + ".json", command.Detail);
        var read = reader.Read(detail) is [var single] ? single : null;
        if (read?.Content is not { } content)
        {
            return new Error("einvoice.unreadable", read?.Error ?? EInvoiceTexts.Unreadable);
        }

        List<EInvoiceSourceFile> files = [detail];
        if (command.Original is { Length: > 0 })
        {
            files.Add(new EInvoiceSourceFile(Name + (command.OriginalIsZip ? ".zip" : ".xml"), command.Original));
        }

        var imported = await import.HandleAsync(new ImportEInvoicesCommand(files), cancellationToken);
        if (imported.IsFailure)
        {
            return imported.Error!;
        }

        // The import accepted it, so the company is on one side of the invoice.
        var direction = EInvoice.NormalizeTaxCode(content.BuyerTaxCode) == EInvoice.NormalizeTaxCode(dataset.Session?.TaxCode)
            ? EInvoiceDirection.Purchase
            : EInvoiceDirection.Sale;
        EInvoice wanted;
        try
        {
            wanted = EInvoice.Create(direction, content, read.Kind);
        }
        catch (DomainException ex)
        {
            return new Error("einvoice.unreadable", ex.Message);
        }

        await using var db = dbFactory.Create();
        var id = await db.EInvoices
            .Where(x => x.SellerTaxCode == wanted.SellerTaxCode && x.Series == wanted.Series && x.InvoiceNo == wanted.InvoiceNo)
            .OrderByDescending(x => x.TemplateCode == wanted.TemplateCode)
            .Select(x => (Guid?)x.Id)
            .FirstOrDefaultAsync(cancellationToken);
        if (id is null)
        {
            var reason = imported.Value.Rejected is [var first, ..] ? first.Reason : EInvoiceTexts.OtherCompany;
            return new Error("einvoice.rejected", reason);
        }

        var state = imported.Value.Added + imported.Value.AddedSales > 0 ? ReceivedEInvoiceState.Added
            : imported.Value.Updated > 0 ? ReceivedEInvoiceState.Updated
            : ReceivedEInvoiceState.AlreadyThere;
        var rows = await list.HandleAsync(new ListEInvoicesQuery(null, null, null, true, direction), cancellationToken);
        var row = rows.IsSuccess ? rows.Value.FirstOrDefault(x => x.Id == id) : null;
        var next = ReceivedEInvoiceNext.Nothing;
        if (row is { LinkedVouchers: null, EnteredOnVouchers: null, Status: EInvoiceStatus.New })
        {
            next = EInvoicePosting.CanGenerate(row.Issues) ? ReceivedEInvoiceNext.CreateVoucher
                : EInvoicePosting.CanCorrect(row.Relation, row.Issues) ? ReceivedEInvoiceNext.Correct
                : ReceivedEInvoiceNext.Nothing;
        }

        return Result.Success(new ReceivedEInvoice(id.Value, direction, wanted.Series, wanted.InvoiceNo, state, next));
    }
}
