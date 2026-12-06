using Microsoft.EntityFrameworkCore;
using SlineBook.Application.Partners;
using SlineBook.Application.Persistence;

namespace SlineBook.Application.Vouchers;

/// <summary>
/// Vouchers reference partners on the header and on lines. A referenced partner keeps its code and cannot be
/// deleted (brief §7.3, ADR-026). Merging moves header, line and ledger references.
/// </summary>
public sealed class VoucherPartnerReferenceSource : IPartnerReferenceSource
{
    public string Name => "Chứng từ";

    public async Task<int> CountAsync(IDatasetDbContext db, Guid partnerId, CancellationToken cancellationToken)
    {
        var onHeader = db.Vouchers.Where(v => v.PartnerId == partnerId).Select(v => v.Id);
        var onLines = db.Vouchers.Where(v => v.Lines.Any(l => l.PartnerId == partnerId)).Select(v => v.Id);
        return await onHeader.Union(onLines).CountAsync(cancellationToken);
    }

    public async Task ReassignAsync(IDatasetDbContext db, Guid fromPartnerId, Guid toPartnerId, CancellationToken cancellationToken)
    {
        await db.Vouchers.Where(v => v.PartnerId == fromPartnerId)
            .ExecuteUpdateAsync(s => s.SetProperty(v => v.PartnerId, toPartnerId), cancellationToken);
        await db.VoucherLines.Where(l => l.PartnerId == fromPartnerId)
            .ExecuteUpdateAsync(s => s.SetProperty(l => l.PartnerId, toPartnerId), cancellationToken);
        await db.LedgerEntries.Where(e => e.PartnerId == fromPartnerId)
            .ExecuteUpdateAsync(s => s.SetProperty(e => e.PartnerId, toPartnerId), cancellationToken);
    }
}
