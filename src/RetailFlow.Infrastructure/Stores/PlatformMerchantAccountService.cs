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
    private readonly ICurrentActorAccessor? _currentActorAccessor;
    private readonly IDataProtectionProvider? _dataProtectionProvider;

    public PlatformMerchantAccountService(
        RetailFlowDbContext dbContext,
        IPlatformAuditLogService auditLogService,
        IMerchantMembershipService merchantMembershipService,
        TimeProvider timeProvider,
        ICurrentActorAccessor? currentActorAccessor = null,
        IDataProtectionProvider? dataProtectionProvider = null)
    {
        _dbContext = dbContext;
        _auditLogService = auditLogService;
        _membershipProvisioning = merchantMembershipService as IMerchantMembershipSystemProvisioning
            ?? new MerchantMembershipService(dbContext, timeProvider, currentActorAccessor);
        _timeProvider = timeProvider;
        _currentActorAccessor = currentActorAccessor;
        _dataProtectionProvider = dataProtectionProvider;
    }

    public async Task<IReadOnlyList<PlatformMerchantAccountSummaryDto>> ListAsync(
        CancellationToken cancellationToken)
    {
        // F05: Enforce trusted PlatformAdmin actor at service layer when an actor accessor is wired.
        if (_currentActorAccessor is not null)
        {
            var (actorId, actorError) = MerchantGovernanceAuthorization.ResolvePlatformAdminActor(
                _currentActorAccessor,
                claimedActorUserId: null);
            if (actorError.HasValue || !actorId.HasValue ||
                !await MerchantGovernanceAuthorization.IsActivePlatformAdminAsync(_dbContext, actorId.Value, cancellationToken))
            {
                throw new UnauthorizedAccessException(
                    actorError?.ErrorMessage ?? "An active PlatformAdmin actor is required.");
            }
        }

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
        // F05: Enforce trusted PlatformAdmin actor at service layer when an actor accessor is wired.
        if (_currentActorAccessor is not null)
        {
            var (actorId, actorError) = MerchantGovernanceAuthorization.ResolvePlatformAdminActor(
                _currentActorAccessor,
                claimedActorUserId: null);
            if (actorError.HasValue || !actorId.HasValue ||
                !await MerchantGovernanceAuthorization.IsActivePlatformAdminAsync(_dbContext, actorId.Value, cancellationToken))
            {
                throw new UnauthorizedAccessException(
                    actorError?.ErrorMessage ?? "An active PlatformAdmin actor is required.");
            }
        }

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
            var membershipResult = await _membershipProvisioning.CreateForSystemProvisioningWithinLockedTransactionAsync(
                tx.TransactionId,
                accountId,
                targetFoundingOwnerUserId.Value,
                MerchantAccountMembershipRole.Owner,
                resolvedActorId.Value,
                command.Reason ?? "InitialFoundingOwnerAssignedByPlatformAdmin",
                cancellationToken);

            if (!membershipResult.Succeeded)
            {
                await tx.RollbackAsync(CancellationToken.None);
                return PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>.Failure(
                    membershipResult.ErrorCode ?? "MembershipProvisioningFailed",
                    membershipResult.ErrorMessage ?? "Failed to create initial Founding Owner membership.");
            }

            account.DesignateInitialFoundingOwner(membershipResult.Value!);
            designatedMembershipId = membershipResult.Value!.Id;

            try
            {
                await _dbContext.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException ex) when (MerchantGovernanceAuthorization.TryMapGovernanceSqlError(ex, out var code, out var message))
            {
                await tx.RollbackAsync(CancellationToken.None);
                return PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>.Failure(code, message);
            }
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
        CancellationToken cancellationToken)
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

        await using var tx = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        // Canonical lock order: L2 Exclusive -> L3 Shared.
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
        CancellationToken cancellationToken)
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

        await using var tx = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        // Canonical lock order: L2 Exclusive -> GUID-ordered L3 Shared.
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
            AppLockMode.Shared,
            cancellationToken);
        if (secondL3 != firstL3)
        {
            await AppLockResourceFactory.AcquireAsync(
                _dbContext,
                tx,
                AppLockResourceFactory.MerchantAccountMembership(secondL3),
                AppLockMode.Shared,
                cancellationToken);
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

        var newMembership = await _dbContext.MerchantAccountMemberships
            .AsNoTracking()
            .SingleOrDefaultAsync(m => m.Id == newMembershipId && m.MerchantAccountId == merchantAccountId, cancellationToken);
        if (newMembership is null)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return PlatformMerchantAccountOperationResult<PlatformMerchantAccountDetailDto>.Failure(
                MerchantGovernanceErrors.InvalidFoundingOwnerDesignation,
                "The replacement membership does not belong to this merchant account.");
        }

        try
        {
            account.ReplaceFoundingOwner(expectedPreviousMembershipId, newMembership);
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
