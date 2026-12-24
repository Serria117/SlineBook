using Microsoft.EntityFrameworkCore;
using SlineBook.Domain.Accounts;
using SlineBook.Domain.Banking;
using SlineBook.Domain.Catalogs;
using SlineBook.Domain.Datasets;
using SlineBook.Domain.EInvoices;
using SlineBook.Domain.Inventory;
using SlineBook.Domain.Partners;
using SlineBook.Domain.Policies;
using SlineBook.Domain.Vouchers;

namespace SlineBook.Application.Persistence;

/// <summary>
/// The database of the dataset open in the current tab, as seen by use cases (same approach as
/// <see cref="IMasterDbContext"/>, ADR-010). Create one per operation with <see cref="IDatasetDbContextFactory"/>.
/// </summary>
public interface IDatasetDbContext : IAsyncDisposable, IDisposable
{
    DbSet<Account> Accounts { get; }

    DbSet<BusinessProfile> BusinessProfile { get; }

    DbSet<AccountingPolicy> AccountingPolicies { get; }

    DbSet<VatDirectRate> VatDirectRates { get; }

    DbSet<PeriodLock> PeriodLock { get; }

    DbSet<PeriodLockChange> PeriodLockChanges { get; }

    DbSet<Partner> Partners { get; }

    DbSet<PartnerRole> PartnerRoles { get; }

    DbSet<PartnerGroup> PartnerGroups { get; }

    DbSet<CodeSequence> CodeSequences { get; }

    DbSet<SavedFilter> SavedFilters { get; }

    DbSet<CatalogItem> CatalogItems { get; }

    DbSet<Item> Items { get; }

    DbSet<StockMovement> StockMovements { get; }

    DbSet<OpeningStock> OpeningStocks { get; }

    DbSet<Voucher> Vouchers { get; }

    DbSet<VoucherLine> VoucherLines { get; }

    DbSet<LedgerEntry> LedgerEntries { get; }

    DbSet<VoucherHistory> VoucherHistories { get; }

    DbSet<Settlement> Settlements { get; }

    DbSet<BankAccount> BankAccounts { get; }

    DbSet<EInvoice> EInvoices { get; }

    DbSet<EInvoiceFile> EInvoiceFiles { get; }

    DbSet<EInvoiceVoucher> EInvoiceVouchers { get; }

    DbSet<PortalFetchRun> PortalFetchRuns { get; }

    DbSet<PortalPendingInvoice> PortalPendingInvoices { get; }

    DbSet<InvoiceStoreState> InvoiceStoreStates { get; }

    DbSet<ItemMapping> ItemMappings { get; }

    DbSet<PartnerImportDefault> PartnerImportDefaults { get; }

    DbSet<PostingRoleSetting> PostingRoleSettings { get; }

    DbSet<BankStatement> BankStatements { get; }

    DbSet<BankStatementLine> BankStatementLines { get; }

    /// <summary>Transactions (code numbering, group default changes).</summary>
    Microsoft.EntityFrameworkCore.Infrastructure.DatabaseFacade Database { get; }

    /// <summary>
    /// Reads and row-locks (<c>SELECT … FOR UPDATE</c>) the code sequence of an entity type; call inside a transaction.
    /// Concurrent saves wait for each other, so two partners never get the same automatic number.
    /// </summary>
    Task<CodeSequence?> LockCodeSequenceAsync(string entityType, CancellationToken cancellationToken = default);

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);

    /// <summary>Change-tracking entry, used to apply the row version the user edited (optimistic concurrency).</summary>
    Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry<TEntity> Entry<TEntity>(TEntity entity)
        where TEntity : class;
}

/// <summary>Scoped per tab: opens the dataset of the tab's <c>IDatasetContext</c>.</summary>
public interface IDatasetDbContextFactory
{
    IDatasetDbContext Create();
}
