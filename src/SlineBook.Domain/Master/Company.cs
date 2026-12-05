using SlineBook.Domain.Common;
using SlineBook.Domain.TaxCodes;

namespace SlineBook.Domain.Master;

/// <summary>
/// A legal entity. One company can own several <see cref="Dataset"/>s (e.g. one per regime or a test copy).
/// </summary>
public sealed class Company : AuditableEntity
{
    private Company()
    {
    }

    public Company(string name, TaxCode? taxCode, string? address)
    {
        Rename(name);
        TaxCode = taxCode?.Value;
        Address = string.IsNullOrWhiteSpace(address) ? null : address.Trim();
        IsActive = true;
    }

    public string Name { get; private set; } = string.Empty;

    /// <summary>Normalized tax code (MST), or null when the company has none yet.</summary>
    public string? TaxCode { get; private set; }

    public string? Address { get; set; }

    public bool IsActive { get; set; }

    public void Rename(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new DomainException("company.name_required", "Company name is required.");
        }

        Name = name.Trim();
    }
}
