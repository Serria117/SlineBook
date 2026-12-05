namespace SlineBook.Application.Security;

public sealed record SignedInUser(Guid Id, string UserName, string DisplayName, bool IsSystemAdmin);

/// <summary>The user signed in to this application instance (singleton).</summary>
public interface ICurrentSession
{
    SignedInUser? User { get; }

    bool IsSignedIn { get; }

    void SignIn(SignedInUser user);

    void SignOut();
}

public sealed class CurrentSession : ICurrentSession
{
    public SignedInUser? User { get; private set; }

    public bool IsSignedIn => User is not null;

    public void SignIn(SignedInUser user) => User = user ?? throw new ArgumentNullException(nameof(user));

    public void SignOut() => User = null;
}
