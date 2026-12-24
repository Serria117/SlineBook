using Microsoft.EntityFrameworkCore;
using SlineBook.Application.Persistence;
using SlineBook.Domain.Accounts;
using SlineBook.Domain.Banking;
using SlineBook.Domain.Catalogs;
using SlineBook.Domain.Datasets;
using SlineBook.Domain.EInvoices;
using SlineBook.Domain.Inventory;
using SlineBook.Domain.Master;
using SlineBook.Domain.Partners;
using SlineBook.Domain.Policies;
using SlineBook.Domain.Vouchers;

namespace SlineBook.Infrastructure.Persistence.DatasetDb;

/// <summary>
/// One dataset database (<c>sline_c_*</c>): all accounting data of that dataset.
/// P1: upgrade log and lock date. P3: chart of accounts, business profile, accounting policies, direct-VAT rates.
/// Migrations live in <c>Persistence/DatasetDb/Migrations</c>.
/// </summary>
public sealed class CompanyDbContext(DbContextOptions<CompanyDbContext> options) : DbContext(options), IDatasetDbContext
{
    public DbSet<SchemaInfo> SchemaInfo => Set<SchemaInfo>();

    public DbSet<PeriodLock> PeriodLock => Set<PeriodLock>();

    public DbSet<PeriodLockChange> PeriodLockChanges => Set<PeriodLockChange>();

    public DbSet<Account> Accounts => Set<Account>();

    public DbSet<BusinessProfile> BusinessProfile => Set<BusinessProfile>();

    public DbSet<AccountingPolicy> AccountingPolicies => Set<AccountingPolicy>();

    public DbSet<VatDirectRate> VatDirectRates => Set<VatDirectRate>();

    public DbSet<Partner> Partners => Set<Partner>();

    public DbSet<PartnerRole> PartnerRoles => Set<PartnerRole>();

    public DbSet<PartnerGroup> PartnerGroups => Set<PartnerGroup>();

    public DbSet<CodeSequence> CodeSequences => Set<CodeSequence>();

    public DbSet<SavedFilter> SavedFilters => Set<SavedFilter>();

    public DbSet<CatalogItem> CatalogItems => Set<CatalogItem>();

    public DbSet<Item> Items => Set<Item>();

    public DbSet<StockMovement> StockMovements => Set<StockMovement>();

    public DbSet<OpeningStock> OpeningStocks => Set<OpeningStock>();

    public DbSet<Voucher> Vouchers => Set<Voucher>();

    public DbSet<VoucherLine> VoucherLines => Set<VoucherLine>();

    public DbSet<VatLine> VatLines => Set<VatLine>();

    public DbSet<LedgerEntry> LedgerEntries => Set<LedgerEntry>();

    public DbSet<VoucherHistory> VoucherHistories => Set<VoucherHistory>();

    public DbSet<Settlement> Settlements => Set<Settlement>();

    public DbSet<BankAccount> BankAccounts => Set<BankAccount>();

    public DbSet<EInvoice> EInvoices => Set<EInvoice>();

    public DbSet<EInvoiceFile> EInvoiceFiles => Set<EInvoiceFile>();

    public DbSet<EInvoiceVoucher> EInvoiceVouchers => Set<EInvoiceVoucher>();

    public DbSet<PortalFetchRun> PortalFetchRuns => Set<PortalFetchRun>();

    public DbSet<PortalPendingInvoice> PortalPendingInvoices => Set<PortalPendingInvoice>();

    public DbSet<InvoiceStoreState> InvoiceStoreStates => Set<InvoiceStoreState>();

    public DbSet<ItemMapping> ItemMappings => Set<ItemMapping>();

    public DbSet<PartnerImportDefault> PartnerImportDefaults => Set<PartnerImportDefault>();

    public DbSet<PostingRoleSetting> PostingRoleSettings => Set<PostingRoleSetting>();

    public DbSet<BankStatement> BankStatements => Set<BankStatement>();

    public DbSet<BankStatementLine> BankStatementLines => Set<BankStatementLine>();

    public Task<CodeSequence?> LockCodeSequenceAsync(string entityType, CancellationToken cancellationToken = default) =>
        CodeSequences.FromSql($"select * from code_sequence where entity_type = {entityType} for update")
            .SingleOrDefaultAsync(cancellationToken);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ConfigureSchemaInfo();

        modelBuilder.Entity<PeriodLock>(b =>
        {
            b.ToTable("period_lock", t => t.HasCheckConstraint("ck_period_lock_singleton", "id = 1"));
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.UpdatedBy).HasMaxLength(100);
            b.HasData(new PeriodLock { Id = Domain.Datasets.PeriodLock.SingletonId });
        });

        modelBuilder.Entity<PeriodLockChange>(b =>
        {
            b.ToTable("period_lock_change");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Reason).HasMaxLength(Domain.Datasets.PeriodLockChange.ReasonMaxLength);
            b.Property(x => x.ChangedBy).HasMaxLength(100);
        });

        modelBuilder.Entity<Account>(b =>
        {
            b.ToTable("account");
            b.ConfigureAuditable();
            b.Property(a => a.Number).HasMaxLength(Account.NumberMaxLength).IsRequired();
            b.HasIndex(a => a.Number).IsUnique();
            b.Property(a => a.Name).HasMaxLength(Account.NameMaxLength).IsRequired();
            b.Property(a => a.BalanceNature).HasConversion<string>().HasMaxLength(10);
            b.Property(a => a.Category).HasConversion<string>().HasMaxLength(20);
            b.Property(a => a.Origin).HasConversion<string>().HasMaxLength(10);
            b.HasOne<Account>().WithMany().HasForeignKey(a => a.ParentId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(a => a.ParentId);
        });

        modelBuilder.Entity<BusinessProfile>(b =>
        {
            b.ToTable("business_profile", t => t.HasCheckConstraint("ck_business_profile_singleton", "id = 1"));
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.AccountingCurrency).HasMaxLength(3).IsFixedLength();
            b.Property(x => x.UpdatedBy).HasMaxLength(100);
        });

        modelBuilder.Entity<AccountingPolicy>(b =>
        {
            b.ToTable("accounting_policy");
            b.ConfigureAuditable();
            b.Property(p => p.Kind).HasConversion<string>().HasMaxLength(40);
            b.Property(p => p.Value).HasMaxLength(40).IsRequired();
            b.Property(p => p.Note).HasMaxLength(AccountingPolicy.NoteMaxLength);
            b.HasIndex(p => new { p.Kind, p.EffectiveFrom }).IsUnique();
        });

        modelBuilder.Entity<VatDirectRate>(b =>
        {
            b.ToTable("vat_direct_rate");
            b.ConfigureAuditable();
            b.Property(r => r.Code).HasMaxLength(VatDirectRate.CodeMaxLength).IsRequired();
            b.Property(r => r.Name).HasMaxLength(VatDirectRate.NameMaxLength).IsRequired();
            b.Property(r => r.RatePercent).HasPrecision(5, 2);
            b.Property(r => r.Note).HasMaxLength(500);
            b.HasIndex(r => new { r.Code, r.EffectiveFrom }).IsUnique();
        });

        modelBuilder.Entity<Partner>(b =>
        {
            b.ToTable("partner");
            b.ConfigureAuditable();
            b.Property(p => p.Code).HasMaxLength(Partner.CodeMaxLength).IsRequired();
            b.Property(p => p.CodeNormalized).HasMaxLength(Partner.CodeMaxLength).IsRequired();
            b.HasIndex(p => p.CodeNormalized).IsUnique();
            b.Property(p => p.Kind).HasConversion<string>().HasMaxLength(20);
            b.Property(p => p.Name).HasMaxLength(Partner.NameMaxLength).IsRequired();
            b.Property(p => p.ShortName).HasMaxLength(100);
            b.Property(p => p.TaxCode).HasMaxLength(14);
            b.HasIndex(p => p.TaxCode);
            b.Property(p => p.BudgetUnitCode).HasMaxLength(20);
            b.Property(p => p.Address).HasMaxLength(500);
            b.Property(p => p.ProvinceCode).HasMaxLength(20);
            b.Property(p => p.WardCode).HasMaxLength(20);
            b.Property(p => p.Phone).HasMaxLength(50);
            b.Property(p => p.Email).HasMaxLength(200);
            b.Property(p => p.InvoiceEmail).HasMaxLength(200);
            b.Property(p => p.Website).HasMaxLength(200);
            b.Property(p => p.Note).HasMaxLength(2000);
            b.Property(p => p.SearchText).HasMaxLength(1000);
            b.HasMany(p => p.Roles).WithOne().HasForeignKey(r => r.PartnerId).OnDelete(DeleteBehavior.Cascade);
            b.HasMany(p => p.Contacts).WithOne().HasForeignKey(c => c.PartnerId).OnDelete(DeleteBehavior.Cascade);
            b.HasMany(p => p.BankAccounts).WithOne().HasForeignKey(a => a.PartnerId).OnDelete(DeleteBehavior.Cascade);
            b.HasMany(p => p.DeliveryAddresses).WithOne().HasForeignKey(a => a.PartnerId).OnDelete(DeleteBehavior.Cascade);
            b.Navigation(p => p.Roles).UsePropertyAccessMode(PropertyAccessMode.Field);
            b.Navigation(p => p.Contacts).UsePropertyAccessMode(PropertyAccessMode.Field);
            b.Navigation(p => p.BankAccounts).UsePropertyAccessMode(PropertyAccessMode.Field);
            b.Navigation(p => p.DeliveryAddresses).UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        modelBuilder.Entity<PartnerRole>(b =>
        {
            b.ToTable("partner_role");
            b.HasKey(r => r.Id);
            b.Property(r => r.Id).ValueGeneratedNever();
            b.Property(r => r.Role).HasConversion<string>().HasMaxLength(20);
            b.HasIndex(r => new { r.PartnerId, r.Role }).IsUnique();
            b.Property(r => r.AccountCode).HasMaxLength(Account.NumberMaxLength);
            b.Property(r => r.CreditLimit).HasPrecision(18, 2);
            b.HasOne<PartnerGroup>().WithMany().HasForeignKey(r => r.GroupId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Partner>().WithMany().HasForeignKey(r => r.EmployeeInChargeId).OnDelete(DeleteBehavior.SetNull);
            b.HasIndex(r => r.GroupId);
        });

        modelBuilder.Entity<PartnerGroup>(b =>
        {
            b.ToTable("partner_group", t => t.HasCheckConstraint("ck_partner_group_level", "level between 1 and 3"));
            b.ConfigureAuditable();
            b.Property(g => g.RoleType).HasConversion<string>().HasMaxLength(20);
            b.Property(g => g.Code).HasMaxLength(PartnerGroup.CodeMaxLength).IsRequired();
            b.Property(g => g.CodeNormalized).HasMaxLength(PartnerGroup.CodeMaxLength).IsRequired();
            b.HasIndex(g => new { g.RoleType, g.CodeNormalized }).IsUnique();
            b.Property(g => g.Name).HasMaxLength(200).IsRequired();
            b.Property(g => g.DefaultAccountCode).HasMaxLength(Account.NumberMaxLength);
            b.Property(g => g.DefaultCreditLimit).HasPrecision(18, 2);
            b.HasOne<PartnerGroup>().WithMany().HasForeignKey(g => g.ParentId).OnDelete(DeleteBehavior.Restrict);
            b.Ignore(g => g.Defaults);
        });

        modelBuilder.Entity<PartnerContact>(b =>
        {
            b.ToTable("partner_contact");
            b.HasKey(c => c.Id);
            b.Property(c => c.Id).ValueGeneratedNever();
            b.Property(c => c.FullName).HasMaxLength(200).IsRequired();
            b.Property(c => c.Position).HasMaxLength(100);
            b.Property(c => c.Phone).HasMaxLength(50);
            b.Property(c => c.Email).HasMaxLength(200);
        });

        modelBuilder.Entity<PartnerBankAccount>(b =>
        {
            b.ToTable("partner_bank_account");
            b.HasKey(a => a.Id);
            b.Property(a => a.Id).ValueGeneratedNever();
            b.Property(a => a.AccountNumber).HasMaxLength(50).IsRequired();
            b.Property(a => a.BankCode).HasMaxLength(20);
            b.Property(a => a.BankName).HasMaxLength(300);
            b.Property(a => a.Branch).HasMaxLength(200);
            b.Property(a => a.AccountHolder).HasMaxLength(200);
        });

        modelBuilder.Entity<PartnerDeliveryAddress>(b =>
        {
            b.ToTable("partner_delivery_address");
            b.HasKey(a => a.Id);
            b.Property(a => a.Id).ValueGeneratedNever();
            b.Property(a => a.Address).HasMaxLength(500).IsRequired();
            b.Property(a => a.ProvinceCode).HasMaxLength(20);
            b.Property(a => a.WardCode).HasMaxLength(20);
            b.Property(a => a.Recipient).HasMaxLength(200);
            b.Property(a => a.Phone).HasMaxLength(50);
        });

        modelBuilder.Entity<CodeSequence>(b =>
        {
            b.ToTable("code_sequence");
            b.HasKey(s => s.EntityType);
            b.Property(s => s.EntityType).HasMaxLength(50);
            b.Property(s => s.Prefix).HasMaxLength(10);
            b.HasData(CodeSequence.Defaults().Concat(CodeSequence.VoucherDefaults()));
        });

        modelBuilder.Entity<SavedFilter>(b =>
        {
            b.ToTable("saved_filter");
            b.HasKey(f => f.Id);
            b.Property(f => f.Id).ValueGeneratedNever();
            b.Property(f => f.Screen).HasMaxLength(50).IsRequired();
            b.Property(f => f.Owner).HasMaxLength(100).IsRequired();
            b.Property(f => f.Name).HasMaxLength(100).IsRequired();
            b.Property(f => f.Json).HasColumnType("jsonb").IsRequired();
            b.HasIndex(f => new { f.Screen, f.Owner, f.Name }).IsUnique();
        });

        modelBuilder.Entity<CatalogItem>(b =>
        {
            b.ToTable("catalog_item");
            b.ConfigureAuditable();
            b.Property(x => x.CatalogType).HasMaxLength(CatalogItem.TypeMaxLength).IsRequired();
            b.Property(x => x.Code).HasMaxLength(CatalogItem.CodeMaxLength).IsRequired();
            b.Property(x => x.CodeNormalized).HasMaxLength(CatalogItem.CodeMaxLength).IsRequired();
            b.Property(x => x.Name).HasMaxLength(CatalogItem.NameMaxLength).IsRequired();
            b.Property(x => x.Description).HasMaxLength(CatalogItem.DescriptionMaxLength);
            b.Property(x => x.SearchText).HasMaxLength(CatalogItem.SearchTextMaxLength).IsRequired();
            b.HasIndex(x => new { x.CatalogType, x.CodeNormalized }).IsUnique();
            b.HasIndex(x => new { x.CatalogType, x.IsActive });
        });

        modelBuilder.Entity<Item>(b =>
        {
            b.ToTable("item");
            b.ConfigureAuditable();
            b.Property(x => x.Code).HasMaxLength(Item.CodeMaxLength).IsRequired();
            b.Property(x => x.CodeNormalized).HasMaxLength(Item.CodeMaxLength).IsRequired();
            b.HasIndex(x => x.CodeNormalized).IsUnique();
            b.Property(x => x.Name).HasMaxLength(Item.NameMaxLength).IsRequired();
            b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.DefaultVatRate).HasPrecision(5, 2);
            b.Property(x => x.Note).HasMaxLength(Item.NoteMaxLength);
            b.Property(x => x.SearchText).HasMaxLength(Item.SearchTextMaxLength).IsRequired();
            b.HasIndex(x => new { x.Kind, x.IsActive });
            b.HasOne<Account>().WithMany().HasForeignKey(x => x.PurchaseAccountId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Account>().WithMany().HasForeignKey(x => x.SalesAccountId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<EInvoice>(b =>
        {
            b.ToTable("einvoice");
            b.ConfigureAuditable();
            b.Property(x => x.Direction).HasConversion<string>().HasMaxLength(10);
            b.Property(x => x.SellerTaxCode).HasMaxLength(EInvoice.TaxCodeMaxLength).IsRequired();
            b.Property(x => x.TemplateCode).HasMaxLength(EInvoice.TemplateMaxLength).IsRequired();
            b.Property(x => x.Series).HasMaxLength(EInvoice.SeriesMaxLength).IsRequired();
            b.Property(x => x.InvoiceNo).HasMaxLength(EInvoice.InvoiceNoMaxLength).IsRequired();
            b.Property(x => x.SellerName).HasMaxLength(EInvoice.NameMaxLength).IsRequired();
            b.Property(x => x.SellerAddress).HasMaxLength(EInvoice.AddressMaxLength);
            b.Property(x => x.BuyerTaxCode).HasMaxLength(EInvoice.TaxCodeMaxLength);
            b.Property(x => x.BuyerName).HasMaxLength(EInvoice.NameMaxLength);
            b.Property(x => x.BuyerAddress).HasMaxLength(EInvoice.AddressMaxLength);
            b.Ignore(x => x.PartyTaxCode);
            b.Ignore(x => x.PartyName);
            b.Ignore(x => x.PartyAddress);
            b.Property(x => x.TaxAuthorityCode).HasMaxLength(100);
            b.Property(x => x.XmlVersion).HasMaxLength(20);
            b.Property(x => x.Currency).HasMaxLength(3).IsRequired();
            b.Property(x => x.ExchangeRate).HasPrecision(18, 6);
            b.Property(x => x.PaymentMethodText).HasMaxLength(100);
            b.Property(x => x.TotalBeforeTax).HasPrecision(20, 2);
            b.Property(x => x.TotalTax).HasPrecision(20, 2);
            b.Property(x => x.TotalFee).HasPrecision(20, 2);
            b.Property(x => x.TotalAmount).HasPrecision(20, 2);
            b.Property(x => x.Relation).HasConversion<string>().HasMaxLength(15);
            b.Property(x => x.IsCashRegister);
            b.Property(x => x.RelatedTemplateCode).HasMaxLength(EInvoice.TemplateMaxLength);
            b.Property(x => x.RelatedSeries).HasMaxLength(EInvoice.SeriesMaxLength);
            b.Property(x => x.RelatedInvoiceNo).HasMaxLength(EInvoice.InvoiceNoMaxLength);
            b.Property(x => x.Status).HasConversion<string>().HasMaxLength(15);
            b.Property(x => x.SourceKind).HasConversion<string>().HasMaxLength(15)
                .HasDefaultValue(EInvoiceSourceKind.Spreadsheet);
            b.Property(x => x.SearchText).HasMaxLength(EInvoice.SearchTextMaxLength).IsRequired();
            b.HasIndex(x => new { x.Direction, x.SellerTaxCode, x.TemplateCode, x.Series, x.InvoiceNo }).IsUnique();
            b.HasIndex(x => new { x.Direction, x.InvoiceDate });
            b.HasMany(x => x.Lines).WithOne().HasForeignKey(l => l.EInvoiceId).OnDelete(DeleteBehavior.Cascade);
            b.HasMany(x => x.Taxes).WithOne().HasForeignKey(t => t.EInvoiceId).OnDelete(DeleteBehavior.Cascade);
            b.Navigation(x => x.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);
            b.Navigation(x => x.Taxes).UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        modelBuilder.Entity<EInvoiceLine>(b =>
        {
            b.ToTable("einvoice_line");
            b.HasKey(l => l.Id);
            b.Property(l => l.Id).ValueGeneratedNever();
            b.Property(l => l.SellerItemCode).HasMaxLength(EInvoiceLine.CodeMaxLength);
            b.Property(l => l.ItemName).HasMaxLength(EInvoiceLine.ItemNameMaxLength).IsRequired();
            b.Property(l => l.UnitName).HasMaxLength(EInvoiceLine.UnitMaxLength);
            b.Property(l => l.Quantity).HasPrecision(24, 8);
            b.Property(l => l.UnitPrice).HasPrecision(24, 8);
            b.Property(l => l.DiscountRate).HasPrecision(12, 6);
            b.Property(l => l.DiscountAmount).HasPrecision(20, 2);
            b.Property(l => l.Amount).HasPrecision(20, 2);
            b.Property(l => l.VatRateText).HasMaxLength(EInvoiceLine.VatRateMaxLength);
        });

        modelBuilder.Entity<EInvoiceTax>(b =>
        {
            b.ToTable("einvoice_tax");
            b.HasKey(t => t.Id);
            b.Property(t => t.Id).ValueGeneratedNever();
            b.Property(t => t.VatRateText).HasMaxLength(EInvoiceLine.VatRateMaxLength).IsRequired();
            b.Property(t => t.Amount).HasPrecision(20, 2);
            b.Property(t => t.TaxAmount).HasPrecision(20, 2);
        });

        modelBuilder.Entity<EInvoiceFile>(b =>
        {
            b.ToTable("einvoice_file");
            b.HasKey(f => f.Id);
            b.Property(f => f.Id).ValueGeneratedNever();
            b.Property(f => f.FileName).HasMaxLength(260).IsRequired();
            b.Property(f => f.Sha256).HasMaxLength(64).IsRequired();
            b.Property(f => f.Content).IsRequired();
            b.Property(f => f.Kind).HasConversion<string>().HasMaxLength(EInvoiceFile.KindMaxLength)
                .HasDefaultValue(EInvoiceSourceKind.Xml);
            b.HasIndex(f => f.EInvoiceId);
            // One detail JSON per invoice, replaced on every fetch; the original XML may have more than one.
            // The column pair keeps this apart from the plain index above, which EF would otherwise merge it with.
            b.HasIndex(f => new { f.EInvoiceId, f.Kind })
                .HasFilter("kind = 'PortalJson'")
                .IsUnique()
                .HasDatabaseName("ix_einvoice_file_portal_json");
            b.HasOne<EInvoice>().WithMany().HasForeignKey(f => f.EInvoiceId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PortalPendingInvoice>(b =>
        {
            b.ToTable("portal_pending_invoice");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Direction).HasConversion<string>().HasMaxLength(10);
            b.Property(x => x.SellerTaxCode).HasMaxLength(PortalPendingInvoice.TaxCodeMaxLength).IsRequired();
            b.Property(x => x.TemplateCode).HasMaxLength(PortalPendingInvoice.TemplateMaxLength).IsRequired();
            b.Property(x => x.Series).HasMaxLength(PortalPendingInvoice.SeriesMaxLength).IsRequired();
            b.Property(x => x.InvoiceNo).HasMaxLength(PortalPendingInvoice.InvoiceNoMaxLength).IsRequired();
            b.Property(x => x.LastError).HasMaxLength(PortalPendingInvoice.ErrorMaxLength);
            b.HasIndex(x => new { x.Direction, x.IsCashRegister, x.SellerTaxCode, x.TemplateCode, x.Series, x.InvoiceNo })
                .IsUnique()
                .HasDatabaseName("ix_portal_pending_invoice_key");
            b.HasIndex(x => x.LastFailedAt);
        });

        modelBuilder.Entity<PortalFetchRun>(b =>
        {
            b.ToTable("portal_fetch_run");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Outcome).HasConversion<string>().HasMaxLength(15);
            b.Property(x => x.Error).HasMaxLength(PortalFetchRun.ErrorMaxLength);
            b.HasIndex(x => x.StartedAt);
        });

        modelBuilder.Entity<InvoiceStoreState>(b =>
        {
            b.ToTable("invoice_store_state");
            b.ConfigureAuditable();
            b.Property(x => x.ServerUrl).HasMaxLength(InvoiceStoreState.ServerUrlMaxLength).IsRequired();
            b.Property(x => x.OwnerMst).HasMaxLength(EInvoice.TaxCodeMaxLength).IsRequired();
            b.Property(x => x.LastError).HasMaxLength(InvoiceStoreState.ErrorMaxLength);
            b.HasIndex(x => new { x.ServerUrl, x.OwnerMst }).IsUnique();
        });

        modelBuilder.Entity<EInvoiceVoucher>(b =>
        {
            b.ToTable("einvoice_voucher");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(15);
            b.HasIndex(x => new { x.EInvoiceId, x.VoucherId }).IsUnique();
            b.HasOne<EInvoice>().WithMany().HasForeignKey(x => x.EInvoiceId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne<Voucher>().WithMany().HasForeignKey(x => x.VoucherId).OnDelete(DeleteBehavior.Cascade);
        });

        // Remembered choices are only hints: they go away with the partner, item or account they point at.
        modelBuilder.Entity<ItemMapping>(b =>
        {
            b.ToTable("item_mapping");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Direction).HasConversion<string>().HasMaxLength(10);
            b.Property(x => x.KeyKind).HasConversion<string>().HasMaxLength(10);
            b.Property(x => x.Key).HasMaxLength(ItemMapping.KeyMaxLength).IsRequired();
            b.Property(x => x.UnitKey).HasMaxLength(ItemMapping.UnitKeyMaxLength).IsRequired();
            b.Property(x => x.UnitFactor).HasPrecision(18, 6);
            b.Property(x => x.LastItemName).HasMaxLength(ItemMapping.ItemNameMaxLength).IsRequired();
            b.HasIndex(x => new { x.PartnerId, x.Direction, x.KeyKind, x.Key, x.UnitKey }).IsUnique();
            b.HasOne<Partner>().WithMany().HasForeignKey(x => x.PartnerId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne<Item>().WithMany().HasForeignKey(x => x.ItemId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne<Account>().WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PartnerImportDefault>(b =>
        {
            b.ToTable("partner_import_default");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Direction).HasConversion<string>().HasMaxLength(10);
            b.Property(x => x.SellerTaxCode).HasMaxLength(EInvoice.TaxCodeMaxLength).IsRequired();
            b.HasIndex(x => new { x.PartnerId, x.Direction }).IsUnique();
            b.HasIndex(x => new { x.Direction, x.SellerTaxCode });
            b.HasOne<Partner>().WithMany().HasForeignKey(x => x.PartnerId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne<Account>().WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.SetNull);
            b.HasOne<CatalogItem>().WithMany().HasForeignKey(x => x.WarehouseId).OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<StockMovement>(b =>
        {
            b.ToTable("stock_movement");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Quantity).HasPrecision(20, 4);
            b.Property(x => x.Amount).HasPrecision(20, 2);
            b.Property(x => x.ReturnValue).HasPrecision(20, 2);
            b.Property(x => x.AllowanceQuantity).HasPrecision(20, 4);
            b.HasIndex(x => new { x.ItemId, x.WarehouseId, x.PostingDate });
            b.HasIndex(x => x.VoucherId);
            b.HasIndex(x => x.SourceMovementId);
            b.HasIndex(x => x.TransferMovementId);
            b.HasOne<StockMovement>().WithMany().HasForeignKey(x => x.TransferMovementId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<StockMovement>().WithMany().HasForeignKey(x => x.SourceMovementId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Voucher>().WithMany().HasForeignKey(x => x.VoucherId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne<Item>().WithMany().HasForeignKey(x => x.ItemId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Account>().WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<OpeningStock>(b =>
        {
            b.ToTable("opening_stock");
            b.ConfigureAuditable();
            b.Property(x => x.Quantity).HasPrecision(20, 4);
            b.Property(x => x.Amount).HasPrecision(20, 2);
            b.HasIndex(x => new { x.ItemId, x.WarehouseId }).IsUnique();
            b.HasOne<Item>().WithMany().HasForeignKey(x => x.ItemId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<BankAccount>(b =>
        {
            b.ToTable("bank_account");
            b.ConfigureAuditable();
            b.Property(x => x.Code).HasMaxLength(BankAccount.CodeMaxLength).IsRequired();
            b.Property(x => x.CodeNormalized).HasMaxLength(BankAccount.CodeMaxLength).IsRequired();
            b.HasIndex(x => x.CodeNormalized).IsUnique();
            b.Property(x => x.AccountNumber).HasMaxLength(BankAccount.AccountNumberMaxLength).IsRequired();
            b.Property(x => x.AccountHolder).HasMaxLength(200);
            b.Property(x => x.BankCode).HasMaxLength(20);
            b.Property(x => x.BankName).HasMaxLength(300);
            b.Property(x => x.Branch).HasMaxLength(200);
            b.Property(x => x.SearchText).HasMaxLength(1000).IsRequired();
            b.HasOne<Account>().WithMany().HasForeignKey(x => x.GlAccountId).OnDelete(DeleteBehavior.Restrict);
            // ADR-041: one bank account per leaf account.
            b.HasIndex(x => x.GlAccountId).IsUnique();
        });

        modelBuilder.Entity<BankStatement>(b =>
        {
            b.ToTable("bank_statement");
            b.ConfigureAuditable();
            b.Property(x => x.LayoutCode).HasMaxLength(BankStatement.LayoutMaxLength).IsRequired();
            b.Property(x => x.FileName).HasMaxLength(BankStatement.FileNameMaxLength).IsRequired();
            b.Property(x => x.OpeningBalance).HasPrecision(18, 2);
            b.Property(x => x.ClosingBalance).HasPrecision(18, 2);
            b.HasOne<BankAccount>().WithMany().HasForeignKey(x => x.BankAccountId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.BankAccountId, x.PeriodTo });
        });

        modelBuilder.Entity<BankStatementLine>(b =>
        {
            b.ToTable("bank_statement_line");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Reference).HasMaxLength(BankStatementLine.ReferenceMaxLength);
            b.Property(x => x.CounterBank).HasMaxLength(BankStatementLine.CounterMaxLength);
            b.Property(x => x.CounterAccount).HasMaxLength(BankStatementLine.CounterMaxLength);
            b.Property(x => x.CounterName).HasMaxLength(BankStatementLine.CounterMaxLength);
            b.Property(x => x.Description).HasMaxLength(BankStatementLine.DescriptionMaxLength).IsRequired();
            b.Property(x => x.Fingerprint).HasMaxLength(BankStatementLine.FingerprintLength).IsRequired();
            b.Property(x => x.SearchText).IsRequired();
            b.Property(x => x.MoneyIn).HasPrecision(18, 2);
            b.Property(x => x.MoneyOut).HasPrecision(18, 2);
            b.Property(x => x.Fee).HasPrecision(18, 2);
            b.Property(x => x.FeeVat).HasPrecision(18, 2);
            b.Property(x => x.Balance).HasPrecision(18, 2);
            b.HasOne<BankStatement>().WithMany().HasForeignKey(x => x.StatementId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne<BankAccount>().WithMany().HasForeignKey(x => x.BankAccountId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.StatementId, x.Seq });
            b.HasIndex(x => new { x.BankAccountId, x.Fingerprint }).IsUnique();
        });

        modelBuilder.Entity<PostingRoleSetting>(b =>
        {
            b.ToTable("posting_role_override");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Role).HasConversion<string>().HasMaxLength(40);
            b.Property(x => x.CreatedBy).HasMaxLength(100);
            b.HasOne<Account>().WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.Role, x.EffectiveFrom }).IsUnique();
        });

        modelBuilder.Entity<Voucher>(b =>
        {
            b.ToTable("voucher", t =>
            {
                t.HasCheckConstraint("ck_voucher_amounts", "total_amount >= 0 and payment_amount >= 0");
                t.HasCheckConstraint("ck_voucher_currency", "currency_code = 'VND' and exchange_rate = 1");
            });
            b.ConfigureAuditable();
            b.Property(v => v.Type).HasConversion<string>().HasMaxLength(30);
            b.Property(v => v.Number).HasMaxLength(Voucher.NumberMaxLength).IsRequired();
            b.HasIndex(v => new { v.Type, v.Number }).IsUnique();
            b.Property(v => v.Description).HasMaxLength(Voucher.DescriptionMaxLength);
            b.Property(v => v.Status).HasConversion<string>().HasMaxLength(10);
            b.Property(v => v.PaymentMethod).HasConversion<string>().HasMaxLength(10);
            b.Property(v => v.PaymentAmount).HasPrecision(20, 2);
            b.Property(v => v.TotalAmount).HasPrecision(20, 2);
            b.Property(v => v.CurrencyCode).HasMaxLength(3).IsFixedLength().IsRequired();
            b.Property(v => v.ExchangeRate).HasPrecision(18, 6);
            b.Property(v => v.PostedBy).HasMaxLength(100);
            b.Property(v => v.AdjustmentKind).HasConversion<string>().HasMaxLength(20);
            b.Property(v => v.TradeKind).HasConversion<string>().HasMaxLength(10);
            b.Property(v => v.SearchText).HasMaxLength(Voucher.SearchTextMaxLength).IsRequired();
            b.HasOne<Partner>().WithMany().HasForeignKey(v => v.PartnerId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<BankAccount>().WithMany().HasForeignKey(v => v.BankAccountId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Voucher>().WithMany().HasForeignKey(v => v.ParentVoucherId).OnDelete(DeleteBehavior.Restrict);
            b.HasMany(v => v.Lines).WithOne().HasForeignKey(l => l.VoucherId).OnDelete(DeleteBehavior.Cascade);
            b.Navigation(v => v.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);
            b.HasMany(v => v.VatLines).WithOne().HasForeignKey(l => l.VoucherId).OnDelete(DeleteBehavior.Cascade);
            b.Navigation(v => v.VatLines).UsePropertyAccessMode(PropertyAccessMode.Field);
            b.HasIndex(v => v.PostingDate);
            b.HasIndex(v => v.PartnerId);
            b.HasIndex(v => v.ParentVoucherId);
            b.HasIndex(v => new { v.Status, v.PostingDate });
        });

        modelBuilder.Entity<VoucherLine>(b =>
        {
            b.ToTable("voucher_line", t =>
            {
                // The entered line of a stock issue or transfer has no amount: it is on the Cost lines (ADR-074, ADR-075).
                t.HasCheckConstraint("ck_voucher_line_amount", "amount > 0 or (kind in ('StockIssue', 'StockTransfer') and amount = 0)");
                // Warehouses that keep the goods on the same account give a transfer line that account on both sides.
                t.HasCheckConstraint("ck_voucher_line_accounts", "debit_account_id <> credit_account_id or kind = 'StockTransfer'");
            });
            b.HasKey(l => l.Id);
            b.Property(l => l.Id).ValueGeneratedNever();
            b.Property(l => l.Kind).HasConversion<string>().HasMaxLength(20);
            b.Property(l => l.ItemName).HasMaxLength(VoucherLine.ItemNameMaxLength);
            b.Property(l => l.Quantity).HasPrecision(20, 4);
            b.Property(l => l.UnitPrice).HasPrecision(20, 4);
            b.Property(l => l.UnitName).HasMaxLength(VoucherLine.UnitNameMaxLength);
            b.Property(l => l.VatKey).HasMaxLength(VatCost.KeyMaxLength);
            b.Property(l => l.Amount).HasPrecision(20, 2);
            b.Property(l => l.DiscountRate).HasPrecision(7, 4);
            b.Property(l => l.DiscountAmount).HasPrecision(20, 2);
            b.Property(l => l.Description).HasMaxLength(VoucherLine.DescriptionMaxLength);
            b.HasOne<Account>().WithMany().HasForeignKey(l => l.DebitAccountId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Account>().WithMany().HasForeignKey(l => l.CreditAccountId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Partner>().WithMany().HasForeignKey(l => l.PartnerId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<BankAccount>().WithMany().HasForeignKey(l => l.DebitBankAccountId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<BankAccount>().WithMany().HasForeignKey(l => l.CreditBankAccountId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<VatLine>().WithMany().HasForeignKey(l => l.VatLineId).OnDelete(DeleteBehavior.SetNull);
            b.HasOne<VoucherLine>().WithMany().HasForeignKey(l => l.SourceLineId).OnDelete(DeleteBehavior.SetNull);
            b.HasIndex(l => new { l.VoucherId, l.LineNo }).IsUnique();
            b.HasIndex(l => l.DebitAccountId);
            b.HasIndex(l => l.CreditAccountId);
            b.HasIndex(l => l.SourceLineId);
            b.HasIndex(l => l.PartnerId);
        });

        modelBuilder.Entity<VatLine>(b =>
        {
            b.ToTable("vat_line", t =>
            {
                t.HasCheckConstraint("ck_vat_line_amounts", "goods_amount >= 0 and vat_amount >= 0");
                t.HasCheckConstraint("ck_vat_line_rate", "vat_rate_percent >= 0 and vat_rate_percent <= 100");
                t.HasCheckConstraint("ck_vat_line_category", "category = 'Rate' or (vat_rate_percent = 0 and vat_amount = 0)");
            });
            b.HasKey(l => l.Id);
            b.Property(l => l.Id).ValueGeneratedNever();
            b.Property(l => l.Direction).HasConversion<string>().HasMaxLength(10);
            b.Property(l => l.InvoiceSeries).HasMaxLength(VatLine.SeriesMaxLength);
            b.Property(l => l.InvoiceNo).HasMaxLength(VatLine.InvoiceNoMaxLength);
            b.Property(l => l.PartnerTaxCode).HasMaxLength(VatLine.TaxCodeMaxLength);
            b.Property(l => l.GoodsAmount).HasPrecision(20, 2);
            b.Property(l => l.VatRatePercent).HasPrecision(5, 2);
            b.Property(l => l.Category).HasConversion<string>().HasMaxLength(15).HasDefaultValue(VatCategory.Rate).HasSentinel(VatCategory.Rate);
            b.Property(l => l.VatAmount).HasPrecision(20, 2);
            b.HasOne<VatDirectRate>().WithMany().HasForeignKey(l => l.DirectRateId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(l => new { l.VoucherId, l.LineNo }).IsUnique();
            b.HasIndex(l => new { l.Direction, l.FilingPeriodStart });
        });

        modelBuilder.Entity<LedgerEntry>(b =>
        {
            b.ToTable("ledger_entry", t =>
            {
                t.HasCheckConstraint("ck_ledger_entry_amount", "amount > 0");
                t.HasCheckConstraint("ck_ledger_entry_counter", "is_opening or counter_account_id is not null");
            });
            b.HasKey(e => e.Id);
            b.Property(e => e.Id).ValueGeneratedNever();
            b.Property(e => e.Side).HasConversion<string>().HasMaxLength(6);
            b.Property(e => e.Amount).HasPrecision(20, 2);
            b.Property(e => e.RefNumber).HasMaxLength(LedgerEntry.RefNumberMaxLength);
            b.HasOne<Voucher>().WithMany().HasForeignKey(e => e.VoucherId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne<VoucherLine>().WithMany().HasForeignKey(e => e.VoucherLineId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne<Account>().WithMany().HasForeignKey(e => e.AccountId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Account>().WithMany().HasForeignKey(e => e.CounterAccountId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Partner>().WithMany().HasForeignKey(e => e.PartnerId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<BankAccount>().WithMany().HasForeignKey(e => e.BankAccountId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(e => new { e.AccountId, e.PostingDate });
            b.HasIndex(e => new { e.PartnerId, e.AccountId });
            b.HasIndex(e => new { e.BankAccountId, e.PostingDate });
            b.HasIndex(e => e.VoucherId);
        });

        modelBuilder.Entity<Settlement>(b =>
        {
            b.ToTable("settlement", t => t.HasCheckConstraint("ck_settlement_amount", "amount > 0"));
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Amount).HasPrecision(20, 2);
            b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
            b.HasOne<Partner>().WithMany().HasForeignKey(x => x.PartnerId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Account>().WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<LedgerEntry>().WithMany().HasForeignKey(x => x.IncreaseEntryId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<LedgerEntry>().WithMany().HasForeignKey(x => x.DecreaseEntryId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => x.IncreaseEntryId);
            b.HasIndex(x => x.DecreaseEntryId);
            b.HasIndex(x => new { x.PartnerId, x.AccountId });
        });

        modelBuilder.Entity<VoucherHistory>(b =>
        {
            b.ToTable("voucher_history");
            b.HasKey(h => h.Id);
            b.Property(h => h.Id).ValueGeneratedNever();
            b.Property(h => h.By).HasMaxLength(100);
            b.Property(h => h.Action).HasMaxLength(VoucherHistory.ActionMaxLength).IsRequired();
            b.Property(h => h.Summary).HasMaxLength(VoucherHistory.SummaryMaxLength);
            b.HasOne<Voucher>().WithMany().HasForeignKey(h => h.VoucherId).OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(h => new { h.VoucherId, h.At });
        });
    }
}
