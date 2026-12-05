using Microsoft.EntityFrameworkCore;
using SlineBook.Domain.Datasets;
using SlineBook.Domain.Master;

namespace SlineBook.Infrastructure.Persistence.DatasetDb;

/// <summary>
/// One dataset database (<c>sline_c_*</c>): all accounting data of that dataset.
/// P1 holds only the upgrade log and the lock date; the chart of accounts (P3) and partners (P4) follow.
/// Migrations live in <c>Persistence/Company/Migrations</c>.
/// </summary>
public sealed class CompanyDbContext(DbContextOptions<CompanyDbContext> options) : DbContext(options)
{
    public DbSet<SchemaInfo> SchemaInfo => Set<SchemaInfo>();

    public DbSet<PeriodLock> PeriodLock => Set<PeriodLock>();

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
    }
}
