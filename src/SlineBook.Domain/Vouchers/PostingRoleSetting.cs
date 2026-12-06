using SlineBook.Domain.Common;

namespace SlineBook.Domain.Vouchers;

/// <summary>
/// A dataset's override of the account of a <see cref="PostingRole"/> from a date (table
/// <c>posting_role_override</c>). Rows are only added, never edited (like <c>accounting_policy</c>).
/// </summary>
public sealed class PostingRoleSetting : Entity
{
    private PostingRoleSetting()
    {
    }

    public PostingRoleSetting(PostingRole role, Guid accountId, DateOnly effectiveFrom, string? createdBy)
    {
        if (!Enum.IsDefined(role) || accountId == Guid.Empty)
        {
            throw new DomainException("postingrole.invalid", "Vai trò hoặc tài khoản không hợp lệ.");
        }

        Role = role;
        AccountId = accountId;
        EffectiveFrom = effectiveFrom;
        CreatedAt = DateTimeOffset.UtcNow;
        CreatedBy = createdBy;
    }

    public PostingRole Role { get; private set; }

    public Guid AccountId { get; private set; }

    public DateOnly EffectiveFrom { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public string? CreatedBy { get; private set; }

    public PostingRoleOverride ToOverride() => new(Role, AccountId, EffectiveFrom);
}
