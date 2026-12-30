using RetailFlow.Domain.Identity;

namespace RetailFlow.Domain.Stores;

/// <summary>
/// Top-level commercial ownership and tenant boundary (Model C Stage 1).
/// Every <see cref="Store"/> belongs to exactly one <see cref="MerchantAccount"/>.
/// </summary>
public sealed class MerchantAccount
{
    public const int MaxNameLength = 200;
    public const int MaxSlugLength = 100;
    public const int MaxLogoUrlLength = 500;
    public const int MinStatusReasonLength = 5;
    public const int MaxStatusReasonLength = 500;

    private MerchantAccount()
    {
        Name = string.Empty;
        Slug = string.Empty;
    }

    public Guid Id { get; private set; }

    public string Name { get; private set; }

    public string Slug { get; private set; }

    public string? LogoUrl { get; private set; }

    public MerchantAccountStatus Status { get; private set; } = MerchantAccountStatus.Active;

    /// <summary>
    /// Designated Founding Owner membership (<see cref="Identity.MerchantAccountMembership"/>)
    /// belonging to this account. Nullable during legacy transition and two-step atomic bootstrap.
    /// </summary>
    public Guid? FoundingOwnerMembershipId { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public static MerchantAccount Create(
        Guid id,
        string name,
        DateTimeOffset createdAtUtc,
        MerchantAccountStatus status = MerchantAccountStatus.Active,
        string? slug = null,
        string? logoUrl = null)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("MerchantAccount id cannot be empty.", nameof(id));
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("MerchantAccount name is required.", nameof(name));
        }

        var trimmedName = name.Trim();
        if (trimmedName.Length > MaxNameLength)
        {
            throw new ArgumentException(
                $"MerchantAccount name cannot exceed {MaxNameLength} characters.",
                nameof(name));
        }

        if (!Enum.IsDefined(status))
        {
            throw new ArgumentException("Invalid merchant account status.", nameof(status));
        }

        var normalizedSlug = string.IsNullOrWhiteSpace(slug)
            ? $"company-{id.ToString("N")[..12]}"
            : NormalizeSlug(slug);
        var normalizedLogoUrl = NormalizeLogoUrl(logoUrl);

        return new MerchantAccount
        {
            Id = id,
            Name = trimmedName,
            Slug = normalizedSlug,
            LogoUrl = normalizedLogoUrl,
            Status = status,
            CreatedAtUtc = createdAtUtc.ToUniversalTime()
        };
    }

    public static string NormalizeSlug(string slug)
    {
        if (string.IsNullOrWhiteSpace(slug))
        {
            throw new ArgumentException("MerchantAccount slug is required.", nameof(slug));
        }

        var normalized = slug.Trim().ToLowerInvariant();
        if (normalized.Length > MaxSlugLength)
        {
            throw new ArgumentException(
                $"MerchantAccount slug cannot exceed {MaxSlugLength} characters.",
                nameof(slug));
        }

        if (!System.Text.RegularExpressions.Regex.IsMatch(normalized, "^[a-z0-9]+(?:-[a-z0-9]+)*$"))
        {
            throw new ArgumentException(
                "MerchantAccount slug may contain only lowercase letters, digits, and single hyphens.",
                nameof(slug));
        }

        return normalized;
    }

    public static string? NormalizeLogoUrl(string? logoUrl)
    {
        if (string.IsNullOrWhiteSpace(logoUrl))
        {
            return null;
        }

        var normalized = logoUrl.Trim();
        if (normalized.Length > MaxLogoUrlLength ||
            !Uri.TryCreate(normalized, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
        {
            throw new ArgumentException(
                $"LogoUrl must be a valid HTTP/HTTPS URL up to {MaxLogoUrlLength} characters.",
                nameof(logoUrl));
        }

        return normalized;
    }

    public void UpdateProfile(string name, string slug, string? logoUrl)
    {
        if (Status != MerchantAccountStatus.Active)
        {
            throw new InvalidOperationException(
                $"Cannot update merchant account profile from status '{Status}'.");
        }

        Rename(name);
        Slug = NormalizeSlug(slug);
        LogoUrl = NormalizeLogoUrl(logoUrl);
    }

    public void Suspend(string reason)
    {
        if (Status != MerchantAccountStatus.Active)
        {
            throw new InvalidOperationException(
                $"Cannot suspend merchant account from status '{Status}'.");
        }

        _ = ValidateStatusReason(reason);
        Status = MerchantAccountStatus.Suspended;
    }

    public void Close(string reason)
    {
        if (Status == MerchantAccountStatus.Closed)
        {
            throw new InvalidOperationException(
                "Merchant account is already closed.");
        }

        _ = ValidateStatusReason(reason);
        Status = MerchantAccountStatus.Closed;
    }

    public void Reactivate()
    {
        if (Status != MerchantAccountStatus.Suspended)
        {
            throw new InvalidOperationException(
                $"Cannot reactivate merchant account from status '{Status}'.");
        }

        Status = MerchantAccountStatus.Active;
    }

    public void Rename(string name)
    {
        if (Status != MerchantAccountStatus.Active)
        {
            throw new InvalidOperationException(
                $"Cannot rename merchant account from status '{Status}'.");
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("MerchantAccount name is required.", nameof(name));
        }

        var trimmedName = name.Trim();
        if (trimmedName.Length > MaxNameLength)
        {
            throw new ArgumentException(
                $"MerchantAccount name cannot exceed {MaxNameLength} characters.",
                nameof(name));
        }

        Name = trimmedName;
    }

    /// <summary>
    /// Sets the initial Founding Owner membership when none is currently designated.
    /// Validates same-account, active, <c>Owner</c> role invariants in the domain.
    /// Callers must execute under the canonical transaction lock (<c>L2</c>);
    /// SQL Server composite FK and triggers enforce the invariant at persistence time.
    /// </summary>
    public void DesignateInitialFoundingOwner(MerchantAccountMembership membership)
    {
        ValidateEligibleFoundingOwner(membership, nameof(membership));

        if (FoundingOwnerMembershipId.HasValue)
        {
            throw new InvalidOperationException(
                "A Founding Owner is already designated for this merchant account. Use ReplaceFoundingOwner instead.");
        }

        FoundingOwnerMembershipId = membership.Id;
    }

    /// <summary>
    /// Replaces the currently designated Founding Owner membership after verifying the expected previous id.
    /// Validates same-account, active, <c>Owner</c> role invariants in the domain.
    /// Callers must execute under the canonical transaction lock (<c>L2</c>);
    /// SQL Server composite FK and triggers enforce the invariant at persistence time.
    /// </summary>
    public void ReplaceFoundingOwner(
        Guid expectedPreviousMembershipId,
        MerchantAccountMembership newMembership)
    {
        if (expectedPreviousMembershipId == Guid.Empty)
        {
            throw new ArgumentException(
                "Expected previous Founding Owner membership id cannot be empty.",
                nameof(expectedPreviousMembershipId));
        }

        ValidateEligibleFoundingOwner(newMembership, nameof(newMembership));

        if (!FoundingOwnerMembershipId.HasValue)
        {
            throw new InvalidOperationException(
                "No Founding Owner is currently designated for this merchant account. Use DesignateInitialFoundingOwner instead.");
        }

        if (FoundingOwnerMembershipId.Value != expectedPreviousMembershipId)
        {
            throw new InvalidOperationException(
                "Expected previous Founding Owner membership id does not match the current designation.");
        }

        if (newMembership.Id == FoundingOwnerMembershipId.Value)
        {
            throw new InvalidOperationException(
                "New Founding Owner membership id must be different from the current designation.");
        }

        FoundingOwnerMembershipId = newMembership.Id;
    }

    /// <summary>
    /// Returns <c>true</c> only when <see cref="FoundingOwnerMembershipId"/> is set and matches
    /// an active <see cref="MerchantAccountMembershipRole.Owner"/> membership belonging to this account.
    /// Returns <c>false</c> when no Founding Owner is designated (transitional NULL state).
    /// </summary>
    public bool IsFoundingOwner(MerchantAccountMembership? membership) =>
        FoundingOwnerMembershipId.HasValue &&
        membership is not null &&
        membership.Id != Guid.Empty &&
        membership.Id == FoundingOwnerMembershipId.Value &&
        membership.MerchantAccountId == Id &&
        membership.Role == MerchantAccountMembershipRole.Owner &&
        membership.Status == MembershipStatus.Active;

    /// <summary>
    /// Returns <c>true</c> only when <see cref="FoundingOwnerMembershipId"/> is set and equals
    /// <paramref name="membershipId"/>. Callers must still verify same-account, active status,
    /// and <see cref="MerchantAccountMembershipRole.Owner"/> role.
    /// </summary>
    public bool IsFoundingOwner(Guid membershipId) =>
        FoundingOwnerMembershipId.HasValue &&
        membershipId != Guid.Empty &&
        FoundingOwnerMembershipId.Value == membershipId;

    private void ValidateEligibleFoundingOwner(MerchantAccountMembership membership, string paramName)
    {
        ArgumentNullException.ThrowIfNull(membership, paramName);

        if (membership.Id == Guid.Empty)
        {
            throw new ArgumentException(
                "Founding Owner membership id cannot be empty.",
                paramName);
        }

        if (membership.MerchantAccountId != Id)
        {
            throw new InvalidOperationException(
                "Founding Owner membership must belong to this merchant account.");
        }

        if (membership.Role != MerchantAccountMembershipRole.Owner)
        {
            throw new InvalidOperationException(
                "Founding Owner membership must have the Owner role.");
        }

        if (membership.Status != MembershipStatus.Active)
        {
            throw new InvalidOperationException(
                "Founding Owner membership must be active.");
        }
    }

    public static string ValidateStatusReason(string? reason)
    {
        var trimmed = reason?.Trim() ?? string.Empty;
        if (trimmed.Length < MinStatusReasonLength || trimmed.Length > MaxStatusReasonLength)
        {
            throw new ArgumentException(
                $"Status reason must be between {MinStatusReasonLength} and {MaxStatusReasonLength} characters.",
                nameof(reason));
        }

        return trimmed;
    }
}
