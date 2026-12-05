using Microsoft.EntityFrameworkCore;
using SlineBook.Domain.Master;

namespace SlineBook.Infrastructure.Persistence;

internal static class SchemaInfoMapping
{
    /// <summary>Same <c>schema_info</c> table in master and dataset databases.</summary>
    public static void ConfigureSchemaInfo(this ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<SchemaInfo>(b =>
        {
            b.ToTable("schema_info");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).UseIdentityAlwaysColumn();
            b.Property(x => x.AppVersion).HasMaxLength(50).IsRequired();
            b.Property(x => x.LastMigration).HasMaxLength(150).IsRequired();
            b.Property(x => x.AppliedBy).HasMaxLength(100);
        });
    }
}
