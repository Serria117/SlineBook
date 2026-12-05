namespace SlineBook.Domain.Common;

/// <summary>Entity with audit columns. Optimistic concurrency uses PostgreSQL's <c>xmin</c>, mapped in Infrastructure.</summary>
public abstract class AuditableEntity : Entity, IAuditable
{
    public DateTimeOffset CreatedAt { get; set; }
    public string? CreatedBy { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }

    /// <summary>Row version (PostgreSQL <c>xmin</c>). Set by EF Core; never assign manually.</summary>
    public uint RowVersion { get; set; }
}
