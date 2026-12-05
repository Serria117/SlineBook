namespace SlineBook.Domain.Common;

/// <summary>
/// Thrown when a domain invariant is violated. <see cref="Code"/> is a stable machine-readable key;
/// the UI maps it to a Vietnamese message.
/// </summary>
public sealed class DomainException : Exception
{
    public DomainException(string code, string message)
        : base(message)
    {
        Code = code;
    }

    public DomainException()
        : this("domain.error", "Domain rule violated.")
    {
    }

    public DomainException(string message)
        : this("domain.error", message)
    {
    }

    public DomainException(string message, Exception innerException)
        : base(message, innerException)
    {
        Code = "domain.error";
    }

    public string Code { get; }
}
