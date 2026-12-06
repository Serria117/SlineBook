using SlineBook.Domain.Common;

namespace SlineBook.Domain.Catalogs;

/// <summary>
/// Generic catalog record stored per dataset (<c>catalog_item</c>) for catalogs without specialized schemas yet.
/// </summary>
public sealed class CatalogItem : AuditableEntity
{
    public const int TypeMaxLength = 50;
    public const int CodeMaxLength = 50;
    public const int NameMaxLength = 255;
    public const int DescriptionMaxLength = 1000;
    public const int SearchTextMaxLength = 1000;

    private CatalogItem()
    {
    }

    public string CatalogType { get; private set; } = string.Empty;

    public string Code { get; private set; } = string.Empty;

    public string CodeNormalized { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public string? Description { get; private set; }

    public bool IsActive { get; private set; } = true;

    public string SearchText { get; private set; } = string.Empty;

    public static CatalogItem Create(string catalogType, string code, string name, string? description = null)
    {
        var normalizedType = NormalizeType(catalogType);
        var (cleanCode, cleanName, cleanDescription) = ValidateFields(code, name, description);

        var item = new CatalogItem
        {
            CatalogType = normalizedType,
            Code = cleanCode,
            CodeNormalized = NormalizeCode(cleanCode),
            Name = cleanName,
            Description = cleanDescription,
            IsActive = true,
        };
        item.RefreshSearchText();
        return item;
    }

    public void Update(string code, string name, string? description, bool isActive)
    {
        var (cleanCode, cleanName, cleanDescription) = ValidateFields(code, name, description);
        Code = cleanCode;
        CodeNormalized = NormalizeCode(cleanCode);
        Name = cleanName;
        Description = cleanDescription;
        IsActive = isActive;
        RefreshSearchText();
    }

    public static string NormalizeCode(string code) => (code ?? string.Empty).Trim().ToUpperInvariant();

    private static string NormalizeType(string catalogType)
    {
        var cleanType = (catalogType ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(cleanType))
        {
            throw new DomainException("catalog.type_required", "Loại danh mục không được để trống.");
        }

        if (cleanType.Length > TypeMaxLength)
        {
            throw new DomainException("catalog.type_too_long", $"Loại danh mục tối đa {TypeMaxLength} ký tự.");
        }

        return cleanType;
    }

    private static (string Code, string Name, string? Description) ValidateFields(string code, string name, string? description)
    {
        var cleanCode = (code ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(cleanCode))
        {
            throw new DomainException("catalog.code_required", "Nhập mã.");
        }

        if (cleanCode.Length > CodeMaxLength)
        {
            throw new DomainException("catalog.code_too_long", $"Mã tối đa {CodeMaxLength} ký tự.");
        }

        var cleanName = (name ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(cleanName))
        {
            throw new DomainException("catalog.name_required", "Nhập tên.");
        }

        if (cleanName.Length > NameMaxLength)
        {
            throw new DomainException("catalog.name_too_long", $"Tên tối đa {NameMaxLength} ký tự.");
        }

        var cleanDescription = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        if (cleanDescription is not null && cleanDescription.Length > DescriptionMaxLength)
        {
            throw new DomainException("catalog.description_too_long", $"Mô tả tối đa {DescriptionMaxLength} ký tự.");
        }

        return (cleanCode, cleanName, cleanDescription);
    }

    private void RefreshSearchText()
    {
        var normalized = Common.SearchText.Normalize($"{Code} {Name} {Description}");
        SearchText = normalized.Length <= SearchTextMaxLength
            ? normalized
            : normalized[..SearchTextMaxLength];
    }
}
