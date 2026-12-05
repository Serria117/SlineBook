using Microsoft.EntityFrameworkCore;
using SlineBook.Application.Persistence;
using SlineBook.Domain.Accounts;
using SlineBook.Domain.Datasets;
using SlineBook.Domain.Master;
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
    }
}
