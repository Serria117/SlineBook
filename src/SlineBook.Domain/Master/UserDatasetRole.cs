namespace SlineBook.Domain.Master;

/// <summary>Grants a role to a user on one dataset. System administrators need no rows here.</summary>
public sealed class UserDatasetRole
{
    private UserDatasetRole()
    {
    }

    public UserDatasetRole(Guid userId, Guid datasetId, Guid roleId)
    {
        UserId = userId;
        DatasetId = datasetId;
        RoleId = roleId;
    }

    public Guid UserId { get; private set; }

    public Guid DatasetId { get; private set; }

    public Guid RoleId { get; private set; }
}
