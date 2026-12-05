using Microsoft.EntityFrameworkCore;
using SlineBook.Application.Persistence;
using SlineBook.Domain.Master;

namespace SlineBook.Infrastructure.Persistence.Master;

/// <summary>
/// <c>sline_master</c>: users, roles, permissions, companies, datasets, regime packages, shared catalogues.
/// Migrations live in <c>Persistence/Master/Migrations</c>.
/// </summary>
public sealed class MasterDbContext(DbContextOptions<MasterDbContext> options) : DbContext(options), IMasterDbContext
{
    public DbSet<AppUser> Users => Set<AppUser>();

    public DbSet<Role> Roles => Set<Role>();

    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();

    public DbSet<Company> Companies => Set<Company>();

    public DbSet<Dataset> Datasets => Set<Dataset>();

    public DbSet<DatasetRegimeHistory> DatasetRegimeHistory => Set<DatasetRegimeHistory>();

    public DbSet<UserDatasetRole> UserDatasetRoles => Set<UserDatasetRole>();

    public DbSet<RegimePackageRecord> RegimePackages => Set<RegimePackageRecord>();

    public DbSet<AdminUnit> AdminUnits => Set<AdminUnit>();

    public DbSet<Bank> Banks => Set<Bank>();

    public DbSet<Currency> Currencies => Set<Currency>();

    public DbSet<SystemSetting> SystemSettings => Set<SystemSetting>();

    public DbSet<SchemaInfo> SchemaInfo => Set<SchemaInfo>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<AppUser>(b =>
        {
            b.ToTable("app_user");
            b.ConfigureAuditable();
            b.Property(u => u.UserName).HasMaxLength(100).IsRequired();
            b.HasIndex(u => u.UserName).IsUnique();
            b.Property(u => u.DisplayName).HasMaxLength(200).IsRequired();
            b.Property(u => u.PasswordHash).HasMaxLength(500).IsRequired();
        });

        modelBuilder.Entity<Role>(b =>
        {
            b.ToTable("role");
            b.ConfigureAuditable();
            b.Property(r => r.Code).HasMaxLength(50).IsRequired();
            b.HasIndex(r => r.Code).IsUnique();
            b.Property(r => r.Name).HasMaxLength(200).IsRequired();
            b.HasMany(r => r.Permissions).WithOne().HasForeignKey(p => p.RoleId).OnDelete(DeleteBehavior.Cascade);
            b.Navigation(r => r.Permissions).UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        modelBuilder.Entity<RolePermission>(b =>
        {
            b.ToTable("role_permission");
            b.HasKey(p => new { p.RoleId, p.Permission });
            b.Property(p => p.Permission).HasMaxLength(100);
        });

        modelBuilder.Entity<Company>(b =>
        {
            b.ToTable("company");
            b.ConfigureAuditable();
            b.Property(c => c.Name).HasMaxLength(400).IsRequired();
            b.Property(c => c.TaxCode).HasMaxLength(14);
            b.HasIndex(c => c.TaxCode);
            b.Property(c => c.Address).HasMaxLength(500);
        });

        modelBuilder.Entity<Dataset>(b =>
        {
            b.ToTable("dataset");
            b.ConfigureAuditable();
            b.Property(d => d.Alias).HasMaxLength(Dataset.AliasMaxLength).IsRequired();
            b.Property(d => d.AliasKey).HasMaxLength(Dataset.AliasMaxLength).IsRequired();
            b.HasIndex(d => d.AliasKey).IsUnique();
            b.Property(d => d.DatabaseName).HasMaxLength(63).IsRequired();
            b.HasIndex(d => d.DatabaseName).IsUnique();
            b.Property(d => d.RegimeCode).HasMaxLength(20).IsRequired();
            b.Property(d => d.RegimeVersion).HasMaxLength(20).IsRequired();
            b.Property(d => d.Status).HasConversion<string>().HasMaxLength(20);
            b.Property(d => d.Sectors).HasDefaultValue(Domain.Policies.BusinessSector.Trade).HasSentinel(Domain.Policies.BusinessSector.None);
            b.Property(d => d.VatMethod).HasConversion<string>().HasMaxLength(20).HasDefaultValue(Domain.Policies.VatMethod.Deduction);
            b.HasOne<Company>().WithMany().HasForeignKey(d => d.CompanyId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<DatasetRegimeHistory>(b =>
        {
            b.ToTable("dataset_regime_history");
            b.HasKey(h => h.Id);
            b.Property(h => h.Id).ValueGeneratedNever();
            b.Property(h => h.RegimeCode).HasMaxLength(20).IsRequired();
            b.Property(h => h.RegimeVersion).HasMaxLength(20).IsRequired();
            b.HasIndex(h => new { h.DatasetId, h.FromDate }).IsUnique();
            b.HasOne<Dataset>().WithMany().HasForeignKey(h => h.DatasetId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<UserDatasetRole>(b =>
        {
            b.ToTable("user_dataset_role");
            b.HasKey(r => new { r.UserId, r.DatasetId, r.RoleId });
            b.HasOne<AppUser>().WithMany().HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne<Dataset>().WithMany().HasForeignKey(r => r.DatasetId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne<Role>().WithMany().HasForeignKey(r => r.RoleId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<RegimePackageRecord>(b =>
        {
            b.ToTable("regime_package");
            b.HasKey(p => p.Id);
            b.Property(p => p.Id).ValueGeneratedNever();
            b.Property(p => p.Code).HasMaxLength(20).IsRequired();
            b.Property(p => p.Version).HasMaxLength(20).IsRequired();
            b.Property(p => p.Name).HasMaxLength(200).IsRequired();
            b.Property(p => p.ContentJson).HasColumnType("jsonb").IsRequired();
            b.HasIndex(p => new { p.Code, p.Version }).IsUnique();
        });

        modelBuilder.Entity<AdminUnit>(b =>
        {
            b.ToTable("admin_unit");
            b.HasKey(u => new { u.Code, u.ValidFrom });
            b.Property(u => u.Code).HasMaxLength(20);
            b.Property(u => u.Name).HasMaxLength(200).IsRequired();
            b.Property(u => u.ParentCode).HasMaxLength(20);
            b.HasIndex(u => u.ParentCode);
        });

        modelBuilder.Entity<Bank>(b =>
        {
            b.ToTable("bank");
            b.HasKey(x => x.Code);
            b.Property(x => x.Code).HasMaxLength(20);
            b.Property(x => x.ShortName).HasMaxLength(50).IsRequired();
            b.Property(x => x.Name).HasMaxLength(300).IsRequired();
        });

        modelBuilder.Entity<Currency>(b =>
        {
            b.ToTable("currency");
            b.HasKey(x => x.Code);
            b.Property(x => x.Code).HasMaxLength(3);
            b.Property(x => x.Name).HasMaxLength(100).IsRequired();
        });

        modelBuilder.Entity<SystemSetting>(b =>
        {
            b.ToTable("system_setting");
            b.HasKey(x => x.Key);
            b.Property(x => x.Key).HasMaxLength(100);
            b.Property(x => x.Value).IsRequired();
        });

        modelBuilder.ConfigureSchemaInfo();
    }
}
