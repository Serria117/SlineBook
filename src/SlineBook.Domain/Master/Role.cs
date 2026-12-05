using SlineBook.Domain.Common;

namespace SlineBook.Domain.Master;

public sealed class Role : AuditableEntity
{
    private readonly List<RolePermission> _permissions = [];

    private Role()
    {
    }

    public Role(string code, string name, bool isSystem)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        Code = code.Trim().ToUpperInvariant();
        Name = name;
        IsSystem = isSystem;
    }

    public string Code { get; private set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    /// <summary>Built-in roles cannot be deleted.</summary>
    public bool IsSystem { get; private set; }

    public IReadOnlyCollection<RolePermission> Permissions => _permissions;

    public void Grant(string permission)
    {
        if (_permissions.Any(p => p.Permission == permission))
        {
            return;
        }

        _permissions.Add(new RolePermission(Id, permission));
    }
}

/// <summary>Permission granted to a role. Permission codes come from <see cref="Security.Permissions"/>.</summary>
public sealed class RolePermission
{
    private RolePermission()
    {
    }

    public RolePermission(Guid roleId, string permission)
    {
        RoleId = roleId;
        Permission = permission;
    }

    public Guid RoleId { get; private set; }

    public string Permission { get; private set; } = string.Empty;
}
