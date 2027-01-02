using System.Data;
using System.Security.Cryptography;
using System.Text;

using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

using RetailFlow.Application.Identity;
using RetailFlow.Application.Stores;
using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Identity;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Infrastructure.Stores;

public sealed class PlatformMerchantAccountService : IPlatformMerchantAccountService
{
    private const string TargetTypeMerchantAccount = "MerchantAccount";
    private const string InvitationProtectorPurpose = "RetailFlow.MerchantInvitation.Outbox.v1";
    private static readonly TimeSpan InvitationLifetime = TimeSpan.FromDays(7);

    private readonly RetailFlowDbContext _dbContext;
    private readonly IPlatformAuditLogService _auditLogService;
    private readonly IMerchantMembershipSystemProvisioning _membershipProvisioning;
    private readonly TimeProvider _timeProvider;
    private readonly ICurrentActorAccessor _currentActorAccessor;
    private readonly IDataProtectionProvider? _dataProtectionProvider;
    private readonly IAuthService? _authService;

    public PlatformMerchantAccountService(
        RetailFlowDbContext dbContext,
        IPlatformAuditLogService auditLogService,
        IMerchantMembershipService merchantMembershipService,
        TimeProvider timeProvider,
        ICurrentActorAccessor currentActorAccessor,
        IDataProtectionProvider? dataProtectionProvider = null,
        IAuthService? authService = null)
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        ArgumentNullException.ThrowIfNull(auditLogService);
        ArgumentNullException.ThrowIfNull(merchantMembershipService);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(currentActorAccessor);

        _dbContext = dbContext;
        _auditLogService = auditLogService;
        _membershipProvisioning = merchantMembershipService as IMerchantMembershipSystemProvisioning
            ?? new MerchantMembershipService(dbContext, timeProvider, currentActorAccessor);
        _timeProvider = timeProvider;
        _currentActorAccessor = currentActorAccessor;
        _dataProtectionProvider = dataProtectionProvider;
        _authService = authService;
    }

    private async Task<Guid> RequireActivePlatformAdminAsync(CancellationToken cancellationToken)
    {
        var (actorId, actorError) = MerchantGovernanceAuthorization.ResolvePlatformAdminActor(
            _currentActorAccessor,
            claimedActorUserId: null);
        if (actorError.HasValue || !actorId.HasValue)
        {
            throw new UnauthorizedAccessException(
                actorError?.ErrorMessage ?? "An authenticated PlatformAdmin actor is required.");
        }

        if (!await MerchantGovernanceAuthorization.IsActivePlatformAdminAsync(
                _dbContext,
                actorId.Value,
                cancellationToken))
        {
            throw new UnauthorizedAccessException("An active PlatformAdmin actor is required.");
        }

        return actorId.Value;
    }

    private async Task<PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>?> EnsureFreshPlatformMfaAsync(
        Guid actorUserId,
        string? twoFactorCode,
        CancellationToken cancellationToken)
    {
        if (_authService is null)
        {
            return PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>.Failure(
                "MfaVerificationUnavailable",
                "Platform step-up MFA verification service is not configured.");
        }

        var status = await _authService.VerifyFreshTotpForPlatformOperationAsync(
            actorUserId,
            twoFactorCode,
            cancellationToken);

        return status switch
        {
            FreshTotpVerificationStatus.Succeeded => null,
            FreshTotpVerificationStatus.MfaNotEnrolled => PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>.Failure(
                "MfaNotEnrolled",
                "PlatformAdmin MFA enrollment is required for this governance operation."),
            FreshTotpVerificationStatus.LockedOut => PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>.Failure(
                "TotpLockedOut",
                "Too many invalid verification attempts. Please try again later."),
            FreshTotpVerificationStatus.Replayed => PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>.Failure(
                "TotpReplayed",
                "This verification code was already used. Wait for the next code and try again."),
            FreshTotpVerificationStatus.InvalidCode => PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>.Failure(
                "InvalidTotpCode",
                "A valid fresh verification code is required for this governance operation."),
            _ => PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>.Failure(
                "Forbidden",
                "Actor is not authorized to perform this governance operation.")
        };
    }

    public async Task<IReadOnlyList<PlatformMerchantAccountSummaryDto>> ListAsync(
        CancellationToken cancellationToken)
    {
        // F05: Fail-closed trusted PlatformAdmin actor enforcement before any company/store data read.
        await RequireActivePlatformAdminAsync(cancellationToken);

        var accounts = await _dbContext.MerchantAccounts
            .AsNoTracking()
            .OrderByDescending(a => a.CreatedAtUtc)
            .ThenBy(a => a.Id)
            .Select(a => new
            {
                a.Id,
                a.Name,
                a.Slug,
                a.LogoUrl,
                a.Status,
                a.FoundingOwnerMembershipId,
                a.CreatedAtUtc,
                StoreCount = _dbContext.Stores.Count(s => s.MerchantAccountId == a.Id),
                ActiveStoreCount = _dbContext.Stores.Count(s => s.MerchantAccountId == a.Id && s.Status == StoreStatus.Active),
                PendingStoreCount = _dbContext.Stores.Count(s => s.MerchantAccountId == a.Id && s.Status == StoreStatus.PendingApproval),
                SuspendedStoreCount = _dbContext.Stores.Count(s => s.MerchantAccountId == a.Id && s.Status == StoreStatus.Suspended)
            })
            .ToListAsync(cancellationToken);

        var foIds = accounts
            .Where(a => a.FoundingOwnerMembershipId.HasValue)
            .Select(a => a.FoundingOwnerMembershipId!.Value)
            .Distinct()
            .ToList();

        var foLookup = await LoadFoundingOwnerLookupAsync(foIds, cancellationToken);

        return accounts
            .Select(a => new PlatformMerchantAccountSummaryDto(
                a.Id,
                a.Name,
                a.Status,
                a.FoundingOwnerMembershipId,
                a.FoundingOwnerMembershipId.HasValue && foLookup.TryGetValue(a.FoundingOwnerMembershipId.Value, out var fo) ? fo : null,
                a.StoreCount,
                a.ActiveStoreCount,
                a.PendingStoreCount,
                a.SuspendedStoreCount,
                a.CreatedAtUtc,
                a.Slug,
                a.LogoUrl))
            .ToList();
    }

    public async Task<PlatformMerchantAccountDetailDto?> GetByIdAsync(
        Guid merchantAccountId,
        CancellationToken cancellationToken)
    {
        // F05: Fail-closed trusted PlatformAdmin actor enforcement before any company/store data read.
        await RequireActivePlatformAdminAsync(cancellationToken);

        if (merchantAccountId == Guid.Empty)
        {
            return null;
        }

        var account = await _dbContext.MerchantAccounts
            .AsNoTracking()
            .Where(a => a.Id == merchantAccountId)
            .Select(a => new
            {
                a.Id,
                a.Name,
                a.Slug,
                a.LogoUrl,
                a.Status,
                a.FoundingOwnerMembershipId,
                a.CreatedAtUtc
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (account is null)
        {
            return null;
        }

        var stores = await _dbContext.Stores
            .AsNoTracking()
            .Where(s => s.MerchantAccountId == merchantAccountId)
            .OrderByDescending(s => s.CreatedAtUtc)
            .ThenBy(s => s.Id)
            .Select(s => new PlatformMerchantAccountStoreDto(
                s.Id,
                s.Name,
                s.Slug,
                s.StoreType,
                s.Status,
                s.SuspensionKind,
                s.CreatedAtUtc))
            .ToListAsync(cancellationToken);

        PlatformFoundingOwnerSummaryDto? fo = null;
        if (account.FoundingOwnerMembershipId.HasValue)
        {
            var foLookup = await LoadFoundingOwnerLookupAsync([account.FoundingOwnerMembershipId.Value], cancellationToken);
            foLookup.TryGetValue(account.FoundingOwnerMembershipId.Value, out fo);
        }

        var pendingInvitationId = await _dbContext.MerchantInvitations
            .AsNoTracking()
            .Where(i => i.TargetMerchantAccountId == merchantAccountId &&
                        i.InvitationScope == MerchantInvitationScope.Account &&
                        i.MerchantAccountRole == MerchantAccountMembershipRole.Owner &&
                        i.Status == MerchantInvitationStatus.Pending)
            .OrderByDescending(i => i.CreatedAtUtc)
            .Select(i => (Guid?)i.Id)
            .FirstOrDefaultAsync(cancellationToken);

        return new PlatformMerchantAccountDetailDto(
            account.Id,
            account.Name,
            account.Status,
            account.FoundingOwnerMembershipId,
            fo,
            stores,
            account.CreatedAtUtc,
            pendingInvitationId,
            account.Slug,
            account.LogoUrl);
    }

    public async Task<PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>> CreateAsync(
        CreatePlatformMerchantAccountCommand command,
        PlatformAuditActor? actor,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var (resolvedActorId, actorError) = MerchantGovernanceAuthorization.ResolvePlatformAdminActor(
            _currentActorAccessor,
            actor?.UserId);
        if (actorError.HasValue || !resolvedActorId.HasValue)
        {
            return PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>.Failure(
                "Forbidden",
                actorError?.ErrorMessage ?? "An authenticated PlatformAdmin actor is required.");
        }

        var accountId = Guid.NewGuid();
        var nowUtc = _timeProvider.GetUtcNow();
        var resolvedName = string.IsNullOrWhiteSpace(command.Name)
            ? $"Company-{accountId.ToString("N")[..6].ToUpperInvariant()}"
            : command.Name.Trim();

        MerchantAccount account;
        try
        {
            account = MerchantAccount.Create(
                accountId,
                resolvedName,
                nowUtc,
                slug: command.Slug,
                logoUrl: command.LogoUrl);
        }
        catch (ArgumentException ex)
        {
            return PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>.Failure("InvalidArgument", ex.Message);
        }

        Guid? targetFoundingOwnerUserId = command.FoundingOwnerUserId.HasValue && command.FoundingOwnerUserId.Value != Guid.Empty
            ? command.FoundingOwnerUserId.Value
            : null;
        string? normalizedEmail = string.IsNullOrWhiteSpace(command.FoundingOwnerEmail)
            ? null
            : command.FoundingOwnerEmail.Trim().ToUpperInvariant();

        // B-03 / B-07: Enforce PlatformAdmin Fresh MFA before opening the transaction
        // whenever a Founding Owner is assigned directly or invited by email.
        if (targetFoundingOwnerUserId.HasValue || normalizedEmail is not null)
        {
            var mfaFailure = await EnsureFreshPlatformMfaAsync(
                resolvedActorId.Value,
                command.TwoFactorCode,
                cancellationToken);
            if (mfaFailure is not null)
            {
                return mfaFailure;
            }
        }

        // Pre-read email ONLY to determine L0 lock resource key before beginning the transaction.
        // All identity checks and values are re-read inside the transaction AFTER acquiring L0.
        string? preReadLockEmail = normalizedEmail;
        if (targetFoundingOwnerUserId.HasValue && preReadLockEmail is null)
        {
            preReadLockEmail = await _dbContext.Users
                .AsNoTracking()
                .Where(u => u.Id == targetFoundingOwnerUserId.Value)
                .Select(u => u.NormalizedEmail)
                .SingleOrDefaultAsync(cancellationToken);
        }

        await using var tx = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        try
        {
            // Canonical lock order: L0 IdentityEmail (Exclusive) -> L2 Exclusive -> L2b Exclusive.
            if (!string.IsNullOrWhiteSpace(preReadLockEmail))
            {
                await AppLockResourceFactory.AcquireAsync(
                    _dbContext,
                    tx,
                    AppLockResourceFactory.IdentityEmail(preReadLockEmail),
                    AppLockMode.Exclusive,
                    cancellationToken);
            }

            await AppLockResourceFactory.AcquireAsync(
                _dbContext,
                tx,
                AppLockResourceFactory.MerchantAccountOwnerSet(accountId),
                AppLockMode.Exclusive,
                cancellationToken);
        }
        catch (AppLockAcquisitionException ex)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>.Failure(
                ex.IsTimeout ? "IdentityLockTimeout" : "ConcurrencyConflict",
                "Could not acquire identity lock for company creation. Please retry.");
        }

        if (!await MerchantGovernanceAuthorization.IsActivePlatformAdminAsync(_dbContext, resolvedActorId.Value, cancellationToken))
        {
            await tx.RollbackAsync(CancellationToken.None);
            return PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>.Failure(
                "Forbidden",
                "Actor must be an active PlatformAdmin.");
        }

        if (targetFoundingOwnerUserId.HasValue)
        {
            var userCheck = await IdentityExclusivityGuard.EnsureExistingUserMatchesMerchantMembershipAsync(
                _dbContext,
                targetFoundingOwnerUserId.Value,
                accountId,
                lockedNormalizedEmail: preReadLockEmail,
                expectedCategory: IdentityCategory.FoundingOwner,
                requireNullStoreId: true,
                requireEmailConfirmed: true,
                cancellationToken);

            if (!userCheck.Succeeded)
            {
                await tx.RollbackAsync(CancellationToken.None);
                return PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>.Failure(
                    userCheck.ErrorCode ?? "InvalidFoundingOwner",
                    userCheck.ErrorMessage ?? "The specified Founding Owner user is not eligible.");
            }

            if (normalizedEmail is not null &&
                !string.Equals(preReadLockEmail, normalizedEmail, StringComparison.Ordinal))
            {
                await tx.RollbackAsync(CancellationToken.None);
                return PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>.Failure(
                    "EmailMismatch",
                    "Provided FoundingOwnerEmail does not match the specified FoundingOwnerUserId.");
            }
        }
        else if (normalizedEmail is not null)
        {
            // ADR-024 (v3 Contract):
            // - PlatformAdmin email -> reject.
            // - Any email with non-Revoked MerchantAccountMembership in another company -> reject.
            // - Existing FoundingOwner (StoreId == null): if active & confirmed -> direct assign; otherwise reject.
            // - Customer-only or brand-new email -> issue AccountScoped invitation to create a separate FoundingOwner identity.
            var exclusivity = await IdentityExclusivityGuard.EnsureEmailAvailableForMerchantRoleAsync(
                _dbContext,
                normalizedEmail,
                accountId,
                targetStoreId: null,
                IdentityCategory.FoundingOwner,
                excludingUserId: null,
                cancellationToken);

            if (!exclusivity.Succeeded)
            {
                await tx.RollbackAsync(CancellationToken.None);
                return PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>.Failure(
                    exclusivity.ErrorCode ?? "FoundingOwnerCategoryConflict",
                    exclusivity.ErrorMessage ?? "This email cannot be used as Founding Owner.");
            }

            var existingFounder = await _dbContext.Users
                .AsNoTracking()
                .Where(u =>
                    u.NormalizedEmail == normalizedEmail &&
                    u.StoreId == null &&
                    u.IdentityCategory == IdentityCategory.FoundingOwner)
                .Select(u => new { u.Id, u.IsActive, u.EmailConfirmed })
                .SingleOrDefaultAsync(cancellationToken);

            if (existingFounder is not null)
            {
                if (!existingFounder.IsActive || !existingFounder.EmailConfirmed)
                {
                    await tx.RollbackAsync(CancellationToken.None);
                    return PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>.Failure(
                        "FoundingOwnerNotEligible",
                        "An existing FoundingOwner account with this email is inactive or unconfirmed and cannot be assigned directly.");
                }

                targetFoundingOwnerUserId = existingFounder.Id;
            }
        }

        if (targetFoundingOwnerUserId.HasValue)
        {
            await AppLockResourceFactory.AcquireAsync(
                _dbContext,
                tx,
                AppLockResourceFactory.MerchantAccountUser(accountId, targetFoundingOwnerUserId.Value),
                AppLockMode.Exclusive,
                cancellationToken);
        }

        _dbContext.MerchantAccounts.Add(account);
        await _dbContext.SaveChangesAsync(cancellationToken);

        Guid? designatedMembershipId = null;
        Guid? pendingInvitationId = null;
        if (targetFoundingOwnerUserId.HasValue)
        {
            // B-02 / B-08: Always route through atomic ProvisionInitialFoundingOwnerWithinLockedTransactionAsync
            // regardless of whether targetFoundingOwnerUserId came from FoundingOwnerUserId or FoundingOwnerEmail.
            var membershipResult = await _membershipProvisioning.ProvisionInitialFoundingOwnerWithinLockedTransactionAsync(
                tx.TransactionId,
                accountId,
                targetFoundingOwnerUserId.Value,
                resolvedActorId.Value,
                command.Reason ?? "InitialFoundingOwnerAssignedByPlatformAdmin",
                cancellationToken);

            if (!membershipResult.Succeeded)
            {
                await tx.RollbackAsync(CancellationToken.None);
                return PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>.Failure(
                    membershipResult.ErrorCode ?? "MembershipProvisioningFailed",
                    membershipResult.ErrorMessage ?? "Failed to provision initial Founding Owner membership.");
            }

            designatedMembershipId = membershipResult.Value!.Id;
        }
        else if (normalizedEmail is not null)
        {
            var rawToken = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
                .Replace('+', '-')
                .Replace('/', '_')
                .TrimEnd('=');
            var tokenHash = SHA256.HashData(Encoding.UTF8.GetBytes(rawToken));
            var protectedToken = _dataProtectionProvider?
                .CreateProtector(InvitationProtectorPurpose)
                .Protect(rawToken);

            MerchantInvitation invitation;
            try
            {
                invitation = MerchantInvitation.CreateAccountScoped(
                    Guid.NewGuid(),
                    accountId,
                    MerchantAccountMembershipRole.Owner,
                    command.FoundingOwnerEmail!.Trim(),
                    resolvedActorId.Value,
                    tokenHash,
                    protectedToken,
                    nowUtc,
                    nowUtc.Add(InvitationLifetime));
            }
            catch (ArgumentException ex)
            {
                await tx.RollbackAsync(CancellationToken.None);
                return PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>.Failure("InvalidArgument", ex.Message);
            }

            _dbContext.MerchantInvitations.Add(invitation);
            var outboxStampHash = SHA256.HashData(tokenHash);
            _dbContext.EmailOutboxMessages.Add(EmailOutboxMessage.CreatePending(
                Guid.NewGuid(),
                invitation.Id,
                storeId: null,
                EmailCooldownPurpose.MerchantInvitation,
                outboxStampHash,
                nowUtc));
            await _dbContext.SaveChangesAsync(cancellationToken);
            pendingInvitationId = invitation.Id;
        }

        await _auditLogService.RecordAsync(
            new RecordPlatformAuditLogCommand(
                Action: "MerchantAccountCreated",
                Summary: designatedMembershipId.HasValue
                    ? $"Created merchant account '{account.Name}' ({account.Id}) with initial Founding Owner membership {designatedMembershipId.Value}."
                    : pendingInvitationId.HasValue
                        ? $"Created merchant account '{account.Name}' ({account.Id}) with pending Founding Owner invitation {pendingInvitationId.Value}."
                        : $"Created merchant account '{account.Name}' ({account.Id}) awaiting Founding Owner designation.",
                ActorUserId: resolvedActorId.Value,
                ActorEmail: actor?.Email,
                Reason: command.Reason,
                CorrelationId: actor?.CorrelationId,
                IpAddress: actor?.IpAddress,
                TargetType: TargetTypeMerchantAccount,
                TargetId: account.Id.ToString(),
                Outcome: PlatformAuditLog.OutcomeSucceeded),
            cancellationToken);

        await tx.CommitAsync(cancellationToken);

        var detail = await GetByIdAsync(account.Id, cancellationToken);
        return PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>.Success(detail!);
    }

    public async Task<PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>> DesignateInitialFoundingOwnerAsync(
        Guid merchantAccountId,
        Guid membershipId,
        string reason,
        PlatformAuditActor? actor,
        CancellationToken cancellationToken,
        string? twoFactorCode = null)
    {
        if (merchantAccountId == Guid.Empty || membershipId == Guid.Empty)
        {
            return PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>.Failure(
                "InvalidArgument",
                "MerchantAccountId and MembershipId are required.");
        }

        var (resolvedActorId, actorError) = MerchantGovernanceAuthorization.ResolvePlatformAdminActor(
            _currentActorAccessor,
            actor?.UserId);
        if (actorError.HasValue || !resolvedActorId.HasValue)
        {
            return PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>.Failure(
                "Forbidden",
                actorError?.ErrorMessage ?? "An authenticated PlatformAdmin actor is required.");
        }

        var mfaFailure = await EnsureFreshPlatformMfaAsync(
            resolvedActorId.Value,
            twoFactorCode,
            cancellationToken);
        if (mfaFailure is not null)
        {
            return mfaFailure;
        }

        // Pre-read email ONLY to determine L0 lock resource key. Re-read after acquiring L0.
        var preReadTarget = await (
            from m in _dbContext.MerchantAccountMemberships.AsNoTracking()
            join u in _dbContext.Users.AsNoTracking() on m.UserId equals u.Id
            where m.Id == membershipId && m.MerchantAccountId == merchantAccountId
            select new { m.UserId, u.NormalizedEmail })
            .SingleOrDefaultAsync(cancellationToken);

        await using var tx = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        try
        {
            // Canonical lock order: L0 Exclusive -> L2 Exclusive -> L3 Shared.
            if (!string.IsNullOrWhiteSpace(preReadTarget?.NormalizedEmail))
            {
                await AppLockResourceFactory.AcquireOrderedIdentityEmailsAsync(
                    _dbContext,
                    tx,
                    [preReadTarget.NormalizedEmail],
                    AppLockMode.Exclusive,
                    cancellationToken);
            }

            await AppLockResourceFactory.AcquireAsync(
                _dbContext,
                tx,
                AppLockResourceFactory.MerchantAccountOwnerSet(merchantAccountId),
                AppLockMode.Exclusive,
                cancellationToken);
            await AppLockResourceFactory.AcquireAsync(
                _dbContext,
                tx,
                AppLockResourceFactory.MerchantAccountMembership(membershipId),
                AppLockMode.Shared,
                cancellationToken);
        }
        catch (AppLockAcquisitionException ex)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>.Failure(
                ex.IsTimeout ? "IdentityLockTimeout" : "ConcurrencyConflict",
                "Could not acquire governance locks. Please retry.");
        }

        if (!await MerchantGovernanceAuthorization.IsActivePlatformAdminAsync(_dbContext, resolvedActorId.Value, cancellationToken))
        {
            await tx.RollbackAsync(CancellationToken.None);
            return PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>.Failure(
                "Forbidden",
                "Actor must be an active PlatformAdmin.");
        }

        var account = await _dbContext.MerchantAccounts
            .SingleOrDefaultAsync(a => a.Id == merchantAccountId, cancellationToken);
        if (account is null)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>.Failure(
                "NotFound",
                "Merchant account was not found.");
        }

        var membership = await _dbContext.MerchantAccountMemberships
            .AsNoTracking()
            .SingleOrDefaultAsync(m => m.Id == membershipId && m.MerchantAccountId == merchantAccountId, cancellationToken);
        if (membership is null)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>.Failure(
                MerchantGovernanceErrors.InvalidFoundingOwnerDesignation,
                "The specified membership does not belong to this merchant account.");
        }

        // OWN-01 verification under L0 -> L2 -> L3.
        var targetUser = await _dbContext.Users
            .AsNoTracking()
            .Where(u => u.Id == membership.UserId)
            .Select(u => new
            {
                u.Id,
                u.IsActive,
                u.StoreId,
                u.EmailConfirmed,
                u.NormalizedEmail,
                u.IdentityCategory
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (targetUser is null ||
            !targetUser.IsActive ||
            targetUser.StoreId.HasValue ||
            !targetUser.EmailConfirmed ||
            targetUser.IdentityCategory != IdentityCategory.FoundingOwner ||
            string.IsNullOrWhiteSpace(targetUser.NormalizedEmail) ||
            !string.Equals(targetUser.NormalizedEmail, preReadTarget?.NormalizedEmail, StringComparison.Ordinal))
        {
            await tx.RollbackAsync(CancellationToken.None);
            return PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>.Failure(
                MerchantGovernanceErrors.InvalidFoundingOwnerDesignation,
                "The target user does not meet Founding Owner identity eligibility requirements.");
        }

        var exclusivity = await IdentityExclusivityGuard.EnsureExistingUserMatchesMerchantMembershipAsync(
            _dbContext,
            targetUser.Id,
            merchantAccountId,
            lockedNormalizedEmail: targetUser.NormalizedEmail,
            expectedCategory: IdentityCategory.FoundingOwner,
            requireNullStoreId: true,
            requireEmailConfirmed: true,
            cancellationToken);
        if (!exclusivity.Succeeded)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>.Failure(
                exclusivity.ErrorCode ?? "CrossCompanyIdentityConflict",
                exclusivity.ErrorMessage ?? "Target user violates identity exclusivity rules.");
        }

        // B-04: Must have EXACTLY ONE active Owner membership and it must be membershipId (zero auto-revoke).
        var activeOwnerIds = await _dbContext.MerchantAccountMemberships
            .AsNoTracking()
            .Where(m =>
                m.MerchantAccountId == merchantAccountId &&
                m.Role == MerchantAccountMembershipRole.Owner &&
                m.Status == MembershipStatus.Active)
            .Select(m => m.Id)
            .ToListAsync(cancellationToken);

        if (activeOwnerIds.Count != 1 || activeOwnerIds[0] != membershipId)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>.Failure(
                "Conflict",
                "Exactly one active Owner membership matching the target membershipId must exist. Manual reconciliation is required.");
        }

        try
        {
            account.DesignateInitialFoundingOwner(membership);
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (InvalidOperationException ex)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>.Failure(
                MerchantGovernanceErrors.InvalidFoundingOwnerDesignation,
                ex.Message);
        }
        catch (ArgumentException ex)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>.Failure(
                MerchantGovernanceErrors.InvalidFoundingOwnerDesignation,
                ex.Message);
        }
        catch (DbUpdateException ex) when (MerchantGovernanceAuthorization.TryMapGovernanceSqlError(ex, out var code, out var message))
        {
            await tx.RollbackAsync(CancellationToken.None);
            return PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>.Failure(code, message);
        }

        await _auditLogService.RecordAsync(
            new RecordPlatformAuditLogCommand(
                Action: "FoundingOwnerDesignated",
                Summary: $"Designated initial Founding Owner membership {membership.Id} for merchant account {account.Id}.",
                ActorUserId: resolvedActorId.Value,
                ActorEmail: actor?.Email,
                Reason: reason,
                CorrelationId: actor?.CorrelationId,
                IpAddress: actor?.IpAddress,
                TargetType: TargetTypeMerchantAccount,
                TargetId: account.Id.ToString(),
                Outcome: PlatformAuditLog.OutcomeSucceeded),
            cancellationToken);

        await tx.CommitAsync(cancellationToken);

        var detail = await GetByIdAsync(account.Id, cancellationToken);
        return PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>.Success(detail!);
    }

    public async Task<PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>> ReplaceFoundingOwnerAsync(
        Guid merchantAccountId,
        Guid expectedPreviousMembershipId,
        Guid newMembershipId,
        string reason,
        PlatformAuditActor? actor,
        CancellationToken cancellationToken,
        string? twoFactorCode = null)
    {
        if (merchantAccountId == Guid.Empty || expectedPreviousMembershipId == Guid.Empty || newMembershipId == Guid.Empty)
        {
            return PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>.Failure(
                "InvalidArgument",
                "MerchantAccountId, ExpectedPreviousMembershipId, and NewMembershipId are required.");
        }

        var (resolvedActorId, actorError) = MerchantGovernanceAuthorization.ResolvePlatformAdminActor(
            _currentActorAccessor,
            actor?.UserId);
        if (actorError.HasValue || !resolvedActorId.HasValue)
        {
            return PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>.Failure(
                "Forbidden",
                actorError?.ErrorMessage ?? "An authenticated PlatformAdmin actor is required.");
        }

        var mfaFailure = await EnsureFreshPlatformMfaAsync(
            resolvedActorId.Value,
            twoFactorCode,
            cancellationToken);
        if (mfaFailure is not null)
        {
            return mfaFailure;
        }

        // Pre-read emails ONLY to compute deterministic L0 lock keys. Re-read after acquiring L0.
        var preReadPairs = await (
            from m in _dbContext.MerchantAccountMemberships.AsNoTracking()
            join u in _dbContext.Users.AsNoTracking() on m.UserId equals u.Id
            where m.MerchantAccountId == merchantAccountId &&
                  (m.Id == expectedPreviousMembershipId || m.Id == newMembershipId)
            select new { m.Id, m.UserId, u.NormalizedEmail })
            .ToListAsync(cancellationToken);

        var prePrev = preReadPairs.SingleOrDefault(p => p.Id == expectedPreviousMembershipId);
        var preNew = preReadPairs.SingleOrDefault(p => p.Id == newMembershipId);

        await using var tx = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        try
        {
            // Canonical lock order: L0 Exclusive (sorted) -> L2 Exclusive -> GUID-sorted L3 Exclusive.
            var emailsToLock = new[] { prePrev?.NormalizedEmail, preNew?.NormalizedEmail }
                .Where(e => !string.IsNullOrWhiteSpace(e))
                .Select(e => e!)
                .ToArray();
            if (emailsToLock.Length > 0)
            {
                await AppLockResourceFactory.AcquireOrderedIdentityEmailsAsync(
                    _dbContext,
                    tx,
                    emailsToLock,
                    AppLockMode.Exclusive,
                    cancellationToken);
            }

            await AppLockResourceFactory.AcquireAsync(
                _dbContext,
                tx,
                AppLockResourceFactory.MerchantAccountOwnerSet(merchantAccountId),
                AppLockMode.Exclusive,
                cancellationToken);

            var firstL3 = expectedPreviousMembershipId.CompareTo(newMembershipId) < 0 ? expectedPreviousMembershipId : newMembershipId;
            var secondL3 = firstL3 == expectedPreviousMembershipId ? newMembershipId : expectedPreviousMembershipId;
            await AppLockResourceFactory.AcquireAsync(
                _dbContext,
                tx,
                AppLockResourceFactory.MerchantAccountMembership(firstL3),
                AppLockMode.Exclusive,
                cancellationToken);
            if (secondL3 != firstL3)
            {
                await AppLockResourceFactory.AcquireAsync(
                    _dbContext,
                    tx,
                    AppLockResourceFactory.MerchantAccountMembership(secondL3),
                    AppLockMode.Exclusive,
                    cancellationToken);
            }
        }
        catch (AppLockAcquisitionException ex)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>.Failure(
                ex.IsTimeout ? "IdentityLockTimeout" : "ConcurrencyConflict",
                "Could not acquire governance locks. Please retry.");
        }

        if (!await MerchantGovernanceAuthorization.IsActivePlatformAdminAsync(_dbContext, resolvedActorId.Value, cancellationToken))
        {
            await tx.RollbackAsync(CancellationToken.None);
            return PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>.Failure(
                "Forbidden",
                "Actor must be an active PlatformAdmin.");
        }

        // B-05: Load account, previousMembership, and newMembership TRACKED (no AsNoTracking()).
        var account = await _dbContext.MerchantAccounts
            .SingleOrDefaultAsync(a => a.Id == merchantAccountId, cancellationToken);
        if (account is null)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>.Failure(
                "NotFound",
                "Merchant account was not found.");
        }

        var previousMembership = await _dbContext.MerchantAccountMemberships
            .SingleOrDefaultAsync(m => m.Id == expectedPreviousMembershipId && m.MerchantAccountId == merchantAccountId, cancellationToken);
        var newMembership = await _dbContext.MerchantAccountMemberships
            .SingleOrDefaultAsync(m => m.Id == newMembershipId && m.MerchantAccountId == merchantAccountId, cancellationToken);

        if (previousMembership is null || newMembership is null)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>.Failure(
                MerchantGovernanceErrors.InvalidFoundingOwnerDesignation,
                "The specified memberships must belong to this merchant account.");
        }

        // Re-read both emails after L0 and verify OWN-01 (all 10 criteria).
        var lockedUsers = await _dbContext.Users
            .AsNoTracking()
            .Where(u => u.Id == previousMembership.UserId || u.Id == newMembership.UserId)
            .Select(u => new
            {
                u.Id,
                u.IsActive,
                u.StoreId,
                u.EmailConfirmed,
                u.NormalizedEmail,
                u.IdentityCategory
            })
            .ToListAsync(cancellationToken);

        var prevUser = lockedUsers.SingleOrDefault(u => u.Id == previousMembership.UserId);
        var newUser = lockedUsers.SingleOrDefault(u => u.Id == newMembership.UserId);

        if (prevUser is null ||
            string.IsNullOrWhiteSpace(prevUser.NormalizedEmail) ||
            !string.Equals(prevUser.NormalizedEmail, prePrev?.NormalizedEmail, StringComparison.Ordinal))
        {
            await tx.RollbackAsync(CancellationToken.None);
            return PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>.Failure(
                "ConcurrencyConflict",
                "Previous Founding Owner email changed concurrently. Retry the operation.");
        }

        if (newUser is null ||
            !newUser.IsActive ||
            newUser.StoreId.HasValue ||
            !newUser.EmailConfirmed ||
            newUser.IdentityCategory != IdentityCategory.FoundingOwner ||
            string.IsNullOrWhiteSpace(newUser.NormalizedEmail) ||
            !string.Equals(newUser.NormalizedEmail, preNew?.NormalizedEmail, StringComparison.Ordinal))
        {
            await tx.RollbackAsync(CancellationToken.None);
            return PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>.Failure(
                MerchantGovernanceErrors.InvalidFoundingOwnerDesignation,
                "The replacement candidate user does not meet Founding Owner identity eligibility requirements.");
        }

        var exclusivity = await IdentityExclusivityGuard.EnsureExistingUserMatchesMerchantMembershipAsync(
            _dbContext,
            newUser.Id,
            merchantAccountId,
            lockedNormalizedEmail: newUser.NormalizedEmail,
            expectedCategory: IdentityCategory.FoundingOwner,
            requireNullStoreId: true,
            requireEmailConfirmed: true,
            cancellationToken);
        if (!exclusivity.Succeeded)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>.Failure(
                exclusivity.ErrorCode ?? "CrossCompanyIdentityConflict",
                exclusivity.ErrorMessage ?? "Replacement candidate violates identity exclusivity rules.");
        }

        var nowUtc = _timeProvider.GetUtcNow();
        var prevCandidateRole = newMembership.Role;
        try
        {
            // Boundary 1: Clear previous FoundingOwnerMembershipId (unblocks Trigger 52121).
            account.ClearFoundingOwnerDesignationForReplacement(expectedPreviousMembershipId, previousMembership);
            await _dbContext.SaveChangesAsync(cancellationToken);

            // Boundary 2: Revoke previous Owner + auto-revoke invitations + cascade non-revoked StoreMemberships under L5.
            account.RevokePreviousFoundingOwnerForReplacement(previousMembership, nowUtc, reason);
            _dbContext.MembershipAuditLogs.Add(MembershipAuditLog.Create(
                Guid.NewGuid(),
                merchantAccountId,
                storeId: null,
                merchantAccountMembershipId: previousMembership.Id,
                storeMembershipId: null,
                actorUserId: resolvedActorId.Value,
                action: "MerchantMembershipRevokedByFounderReplacement",
                previousRole: (short)MerchantAccountMembershipRole.Owner,
                newRole: (short)MerchantAccountMembershipRole.Owner,
                previousStatus: MembershipStatus.Active,
                newStatus: MembershipStatus.Revoked,
                reason: reason,
                createdAtUtc: nowUtc));

            await _membershipProvisioning.RevokeDependentStateWithinLockedTransactionAsync(
                tx.TransactionId,
                merchantAccountId,
                previousMembership.Id,
                previousMembership.UserId,
                resolvedActorId.Value,
                nowUtc,
                cancellationToken);
            await _dbContext.SaveChangesAsync(cancellationToken);

            // Boundary 3: Promote candidate membership to Owner (creates active Owner row & holds index slot).
            account.PromoteCandidateForFoundingOwnerReplacement(previousMembership, newMembership, nowUtc, reason);
            await _dbContext.SaveChangesAsync(cancellationToken);

            // Boundary 4: Complete FoundingOwnerMembershipId designation + Phase B audit logs (Triggers 52120/52121).
            account.CompleteFoundingOwnerDesignationForReplacement(previousMembership, newMembership);
            _dbContext.MembershipAuditLogs.Add(MembershipAuditLog.Create(
                Guid.NewGuid(),
                merchantAccountId,
                storeId: null,
                merchantAccountMembershipId: newMembership.Id,
                storeMembershipId: null,
                actorUserId: resolvedActorId.Value,
                action: "FoundingOwnerReplaced",
                previousRole: (short)prevCandidateRole,
                newRole: (short)MerchantAccountMembershipRole.Owner,
                previousStatus: MembershipStatus.Active,
                newStatus: newMembership.Status,
                reason: reason,
                createdAtUtc: nowUtc));

            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (AppLockAcquisitionException ex)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>.Failure(
                ex.IsTimeout ? "IdentityLockTimeout" : "ConcurrencyConflict",
                "Could not acquire store membership locks during replacement. Please retry.");
        }
        catch (InvalidOperationException ex)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>.Failure(
                MerchantGovernanceErrors.InvalidFoundingOwnerDesignation,
                ex.Message);
        }
        catch (ArgumentException ex)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>.Failure(
                MerchantGovernanceErrors.InvalidFoundingOwnerDesignation,
                ex.Message);
        }
        catch (DbUpdateException ex) when (MerchantGovernanceAuthorization.TryMapGovernanceSqlError(ex, out var code, out var message))
        {
            await tx.RollbackAsync(CancellationToken.None);
            return PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>.Failure(code, message);
        }

        await _auditLogService.RecordAsync(
            new RecordPlatformAuditLogCommand(
                Action: "FoundingOwnerReplaced",
                Summary: $"Replaced Founding Owner for merchant account {account.Id} from {expectedPreviousMembershipId} to {newMembership.Id}.",
                ActorUserId: resolvedActorId.Value,
                ActorEmail: actor?.Email,
                Reason: reason,
                CorrelationId: actor?.CorrelationId,
                IpAddress: actor?.IpAddress,
                TargetType: TargetTypeMerchantAccount,
                TargetId: account.Id.ToString(),
                Outcome: PlatformAuditLog.OutcomeSucceeded),
            cancellationToken);

        await tx.CommitAsync(cancellationToken);

        var detail = await GetByIdAsync(account.Id, cancellationToken);
        return PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>.Success(detail!);
    }

    public Task<PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>> SuspendAsync(
        Guid merchantAccountId,
        string reason,
        PlatformAuditActor? actor,
        CancellationToken cancellationToken) =>
        TransitionLifecycleAsync(merchantAccountId, suspend: true, reason, actor, cancellationToken);

    public Task<PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>> ReactivateAsync(
        Guid merchantAccountId,
        string reason,
        PlatformAuditActor? actor,
        CancellationToken cancellationToken) =>
        TransitionLifecycleAsync(merchantAccountId, suspend: false, reason, actor, cancellationToken);

    private async Task<PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>> TransitionLifecycleAsync(
        Guid merchantAccountId,
        bool suspend,
        string reason,
        PlatformAuditActor? actor,
        CancellationToken cancellationToken)
    {
        if (merchantAccountId == Guid.Empty)
        {
            return PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>.Failure(
                "InvalidArgument",
                "MerchantAccountId is required.");
        }

        var (resolvedActorId, actorError) = MerchantGovernanceAuthorization.ResolvePlatformAdminActor(
            _currentActorAccessor,
            actor?.UserId);
        if (actorError.HasValue || !resolvedActorId.HasValue)
        {
            return PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>.Failure(
                "Forbidden",
                actorError?.ErrorMessage ?? "An authenticated PlatformAdmin actor is required.");
        }

        await using var tx = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        // Canonical lock order: L1 Exclusive (MerchantAccountLifecycle).
        await AppLockResourceFactory.AcquireAsync(
            _dbContext,
            tx,
            AppLockResourceFactory.MerchantAccountLifecycle(merchantAccountId),
            AppLockMode.Exclusive,
            cancellationToken);

        if (!await MerchantGovernanceAuthorization.IsActivePlatformAdminAsync(_dbContext, resolvedActorId.Value, cancellationToken))
        {
            await tx.RollbackAsync(CancellationToken.None);
            return PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>.Failure(
                "Forbidden",
                "Actor must be an active PlatformAdmin.");
        }

        var account = await _dbContext.MerchantAccounts
            .SingleOrDefaultAsync(a => a.Id == merchantAccountId, cancellationToken);
        if (account is null)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>.Failure(
                "NotFound",
                "Merchant account was not found.");
        }

        try
        {
            if (suspend)
            {
                account.Suspend(reason);
            }
            else
            {
                account.Reactivate();
            }

            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (InvalidOperationException ex)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>.Failure("InvalidTransition", ex.Message);
        }
        catch (ArgumentException ex)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>.Failure("InvalidArgument", ex.Message);
        }

        await _auditLogService.RecordAsync(
            new RecordPlatformAuditLogCommand(
                Action: suspend ? "MerchantAccountSuspended" : "MerchantAccountReactivated",
                Summary: suspend
                    ? $"Suspended merchant account '{account.Name}' ({account.Id}); all child stores are blocked while memberships and user accounts are preserved."
                    : $"Reactivated merchant account '{account.Name}' ({account.Id}).",
                ActorUserId: resolvedActorId.Value,
                ActorEmail: actor?.Email,
                Reason: reason,
                CorrelationId: actor?.CorrelationId,
                IpAddress: actor?.IpAddress,
                TargetType: TargetTypeMerchantAccount,
                TargetId: account.Id.ToString(),
                Outcome: PlatformAuditLog.OutcomeSucceeded),
            cancellationToken);

        await tx.CommitAsync(cancellationToken);

        var detail = await GetByIdAsync(account.Id, cancellationToken);
        return PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>.Success(detail!);
    }

    private async Task<Dictionary<Guid, PlatformFoundingOwnerSummaryDto>> LoadFoundingOwnerLookupAsync(
        IReadOnlyCollection<Guid> membershipIds,
        CancellationToken cancellationToken)
    {
        if (membershipIds.Count == 0)
        {
            return new Dictionary<Guid, PlatformFoundingOwnerSummaryDto>();
        }

        var rows = await (
            from m in _dbContext.MerchantAccountMemberships.AsNoTracking()
            join u in _dbContext.Users.AsNoTracking() on m.UserId equals u.Id into users
            from u in users.DefaultIfEmpty()
            where membershipIds.Contains(m.Id)
            select new PlatformFoundingOwnerSummaryDto(
                m.Id,
                m.UserId,
                u != null ? u.Email : null,
                u != null ? u.DisplayName : null,
                m.Status))
            .ToListAsync(cancellationToken);

        return rows.ToDictionary(r => r.MembershipId);
    }
}
