namespace SlineBook.Domain.Common;

/// <summary>
/// Base class for entities with an application-generated UUIDv7 primary key (brief §4.5).
/// UUIDv7 is time-ordered, so inserts stay index-friendly in PostgreSQL.
/// </summary>
public abstract class Entity
{
    protected Entity()
    {
        Id = Guid.CreateVersion7();
    }

    public Guid Id { get; protected set; }
}
