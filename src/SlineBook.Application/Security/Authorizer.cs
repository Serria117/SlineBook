using SlineBook.Application.Common;
using SlineBook.Application.Datasets;

namespace SlineBook.Application.Security;

/// <summary>
/// Permission checks used at the top of every handler (brief §7.5: enforce in Application, not just in the UI).
/// System administrators pass every check. Dataset permissions come from the roles assigned on the open dataset.
/// </summary>
public sealed class Authorizer(ICurrentSession session, IDatasetContext? datasetContext = null)
{
    public Error? RequireSignedIn() =>
        session.IsSignedIn ? null : new Error("auth.not_signed_in", AppMessages.NotSignedIn);

    /// <summary>Global action (e.g. creating datasets): system administrators only.</summary>
    public Error? RequireSystemAdmin()
    {
        if (RequireSignedIn() is { } error)
        {
            return error;
        }

        return session.User!.IsSystemAdmin ? null : new Error("auth.forbidden", AppMessages.Forbidden);
    }

    /// <summary>Action on the dataset open in the current scope.</summary>
    public Error? Require(string permission)
    {
        if (RequireSignedIn() is { } error)
        {
            return error;
        }

        if (session.User!.IsSystemAdmin)
        {
            return null;
        }

        var granted = datasetContext?.Session?.Permissions.Contains(permission) ?? false;
        return granted ? null : new Error("auth.forbidden", AppMessages.Forbidden);
    }
}
