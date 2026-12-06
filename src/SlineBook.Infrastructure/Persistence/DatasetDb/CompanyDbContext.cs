using Microsoft.EntityFrameworkCore;
using SlineBook.Application.Persistence;
using SlineBook.Domain.Accounts;
using SlineBook.Domain.Catalogs;
using SlineBook.Domain.Datasets;
using SlineBook.Domain.Master;
using SlineBook.Domain.Partners;
using SlineBook.Domain.Policies;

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
            b.HasData(CodeSequence.Defaults());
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
    }
}
