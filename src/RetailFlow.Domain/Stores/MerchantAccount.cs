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
    /// Replacement Boundary 1: Clears the current Founding Owner designation before revoking the previous membership
    /// (satisfies SQL Trigger 52121 when executed in its own SaveChangesAsync boundary inside one SQL transaction).
    /// </summary>
    public void ClearFoundingOwnerDesignationForReplacement(
        Guid expectedPreviousMembershipId,
        MerchantAccountMembership previousMembership)
    {
        if (expectedPreviousMembershipId == Guid.Empty)
        {
            throw new ArgumentException(
                "Expected previous Founding Owner membership id cannot be empty.",
                nameof(expectedPreviousMembershipId));
        }

        ArgumentNullException.ThrowIfNull(previousMembership);

        if (!FoundingOwnerMembershipId.HasValue || FoundingOwnerMembershipId.Value != expectedPreviousMembershipId)
        {
            throw new InvalidOperationException(
                "Expected previous Founding Owner membership id does not match the current designation.");
        }

        if (previousMembership.MerchantAccountId != Id)
        {
            throw new InvalidOperationException(
                "Previous Founding Owner membership must belong to this merchant account.");
        }

        if (previousMembership.Id != expectedPreviousMembershipId)
        {
            throw new InvalidOperationException(
                "Previous Founding Owner membership does not match the expected membership id.");
        }

        if (previousMembership.Role != MerchantAccountMembershipRole.Owner)
        {
            throw new InvalidOperationException(
                "Previous Founding Owner membership must have the Owner role.");
        }

        if (previousMembership.Status != MembershipStatus.Active)
        {
            throw new InvalidOperationException(
                "Previous Founding Owner membership must be active.");
        }

        FoundingOwnerMembershipId = null;
    }

    /// <summary>
    /// Replacement Boundary 2: Revokes the previous Founding Owner membership after the designation has been cleared
    /// (frees the filtered unique index slot UX_MerchantAccountMemberships_MerchantAccountId_ActiveOwner on save).
    /// </summary>
    public void RevokePreviousFoundingOwnerForReplacement(
        MerchantAccountMembership previousMembership,
        DateTimeOffset changedAtUtc,
        string reason)
    {
        ArgumentNullException.ThrowIfNull(previousMembership);

        if (FoundingOwnerMembershipId.HasValue)
        {
            throw new InvalidOperationException(
                "Founding Owner designation must be cleared before revoking the previous membership.");
        }

        if (previousMembership.MerchantAccountId != Id)
        {
            throw new InvalidOperationException(
                "Previous Founding Owner membership must belong to this merchant account.");
        }

        if (previousMembership.Role != MerchantAccountMembershipRole.Owner)
        {
            throw new InvalidOperationException(
                "Previous Founding Owner membership must have the Owner role.");
        }

        if (previousMembership.Status != MembershipStatus.Active)
        {
            throw new InvalidOperationException(
                "Previous Founding Owner membership must be active prior to revocation.");
        }

        previousMembership.RevokeForGovernanceReplacement(changedAtUtc, reason);
    }

    /// <summary>
    /// Replacement Boundary 3: Promotes an eligible candidate membership to Owner after the previous Owner is revoked
    /// (creates the active Owner row required by SQL Trigger 52120 before setting FoundingOwnerMembershipId).
    /// </summary>
    public void PromoteCandidateForFoundingOwnerReplacement(
        MerchantAccountMembership previousMembership,
        MerchantAccountMembership newMembership,
        DateTimeOffset changedAtUtc,
        string reason)
    {
        ArgumentNullException.ThrowIfNull(previousMembership);
        ArgumentNullException.ThrowIfNull(newMembership);

        if (FoundingOwnerMembershipId.HasValue)
        {
            throw new InvalidOperationException(
                "Founding Owner designation must be cleared before promoting the replacement candidate.");
        }

        if (previousMembership.MerchantAccountId != Id)
        {
            throw new InvalidOperationException(
                "Previous Founding Owner membership must belong to this merchant account.");
        }

        if (previousMembership.Status != MembershipStatus.Revoked)
        {
            throw new InvalidOperationException(
                "Previous Founding Owner membership must be revoked before promoting the replacement candidate.");
        }

        if (newMembership.MerchantAccountId != Id)
        {
            throw new InvalidOperationException(
                "Replacement candidate membership must belong to this merchant account.");
        }

        if (newMembership.Id == previousMembership.Id)
        {
            throw new InvalidOperationException(
                "Replacement candidate membership id must differ from the previous Founding Owner membership id.");
        }

        if (newMembership.UserId == previousMembership.UserId)
        {
            throw new InvalidOperationException(
                "Replacement candidate user id must differ from the previous Founding Owner user id.");
        }

        if (newMembership.Status != MembershipStatus.Active)
        {
            throw new InvalidOperationException(
                "Replacement candidate membership must be active.");
        }

        if (newMembership.Role is not (MerchantAccountMembershipRole.Admin or MerchantAccountMembershipRole.Member))
        {
            throw new InvalidOperationException(
                "Replacement candidate membership must have the Admin or Member role.");
        }

        newMembership.PromoteToOwnerForGovernanceReplacement(changedAtUtc, reason);
    }

    /// <summary>
    /// Replacement Boundary 4: Completes the Founding Owner designation pointing to the newly promoted active Owner
    /// (validated by SQL Trigger 52120 and protected by SQL Trigger 52121 on save).
    /// </summary>
    public void CompleteFoundingOwnerDesignationForReplacement(
        MerchantAccountMembership previousMembership,
        MerchantAccountMembership newMembership)
    {
        ArgumentNullException.ThrowIfNull(previousMembership);
        ArgumentNullException.ThrowIfNull(newMembership);

        if (FoundingOwnerMembershipId.HasValue)
        {
            throw new InvalidOperationException(
                "Founding Owner designation is already set.");
        }

        if (previousMembership.MerchantAccountId != Id)
        {
            throw new InvalidOperationException(
                "Previous Founding Owner membership must belong to this merchant account.");
        }

        if (previousMembership.Status != MembershipStatus.Revoked)
        {
            throw new InvalidOperationException(
                "Previous Founding Owner membership must be revoked before completing replacement.");
        }

        if (newMembership.MerchantAccountId != Id)
        {
            throw new InvalidOperationException(
                "Replacement Founding Owner membership must belong to this merchant account.");
        }

        if (newMembership.Id == previousMembership.Id)
        {
            throw new InvalidOperationException(
                "Replacement Founding Owner membership id must differ from the previous Founding Owner membership id.");
        }

        if (newMembership.UserId == previousMembership.UserId)
        {
            throw new InvalidOperationException(
                "Replacement Founding Owner user id must differ from the previous Founding Owner user id.");
        }

        if (newMembership.Status != MembershipStatus.Active)
        {
            throw new InvalidOperationException(
                "Replacement Founding Owner membership must be active.");
        }

        if (newMembership.Role != MerchantAccountMembershipRole.Owner)
        {
            throw new InvalidOperationException(
                "Replacement Founding Owner membership must have the Owner role.");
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
