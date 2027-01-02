using System.Data;
using System.Security.Cryptography;
using System.Text;

using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

using RetailFlow.Application.Identity;
using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Infrastructure.Identity;

public sealed class MerchantAccountInvitationService : IMerchantAccountInvitationService
{
    private const string DeliveryTokenProtectorPurpose = "RetailFlow.MerchantInvitation.Outbox.v1";
    private static readonly TimeSpan DefaultLifetime = TimeSpan.FromDays(7);

    private readonly RetailFlowDbContext _dbContext;
    private readonly IDataProtectionProvider _dataProtectionProvider;
    private readonly TimeProvider _timeProvider;
    private readonly IStoreMembershipLockedOperations _lockedStoreMembershipService;
    private readonly IMerchantMembershipSystemProvisioning _merchantMembershipProvisioning;

    public MerchantAccountInvitationService(
        RetailFlowDbContext dbContext,
        IDataProtectionProvider dataProtectionProvider,
        TimeProvider timeProvider,
        IStoreMembershipService? storeMembershipService = null)
    {
        _dbContext = dbContext;
        _dataProtectionProvider = dataProtectionProvider;
        _timeProvider = timeProvider;
        var resolved = storeMembershipService ?? new StoreMembershipService(dbContext, timeProvider);
        _lockedStoreMembershipService = resolved as IStoreMembershipLockedOperations
            ?? throw new InvalidOperationException(
                $"'{resolved.GetType().FullName}' must implement {nameof(IStoreMembershipLockedOperations)} to participate in locked invitation acceptance transactions.");
        _merchantMembershipProvisioning = new MerchantMembershipService(dbContext, timeProvider);
    }

    private MerchantAccountInvitationService(
        RetailFlowDbContext dbContext,
        IDataProtectionProvider dataProtectionProvider,
        TimeProvider timeProvider,
        IStoreMembershipLockedOperations lockedStoreMembershipService,
        IMerchantMembershipSystemProvisioning merchantMembershipProvisioning)
    {
        ArgumentNullException.ThrowIfNull(lockedStoreMembershipService);
        ArgumentNullException.ThrowIfNull(merchantMembershipProvisioning);
        _dbContext = dbContext;
        _dataProtectionProvider = dataProtectionProvider;
        _timeProvider = timeProvider;
        _lockedStoreMembershipService = lockedStoreMembershipService;
        _merchantMembershipProvisioning = merchantMembershipProvisioning;
    }

    internal static MerchantAccountInvitationService CreateWithLockedOperations(
        RetailFlowDbContext dbContext,
        IDataProtectionProvider dataProtectionProvider,
        TimeProvider timeProvider,
        IStoreMembershipLockedOperations lockedStoreMembershipService,
        IMerchantMembershipSystemProvisioning? merchantMembershipProvisioning = null) =>
        new(
            dbContext,
            dataProtectionProvider,
            timeProvider,
            lockedStoreMembershipService,
            merchantMembershipProvisioning ?? new MerchantMembershipService(dbContext, timeProvider));

    public async Task<MembershipOperationResult<CreatedMerchantAccountInvitation>> CreateAsync(
        Guid merchantAccountId,
        Guid invitedByUserId,
        CreateMerchantAccountInvitationRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (merchantAccountId == Guid.Empty || invitedByUserId == Guid.Empty)
        {
            return MembershipOperationResult<CreatedMerchantAccountInvitation>.Failure(
                "InvalidArgument",
                "MerchantAccountId and InvitedByUserId are required.");
        }

        if (string.IsNullOrWhiteSpace(request.Email))
        {
            return MembershipOperationResult<CreatedMerchantAccountInvitation>.Failure(
                "InvalidEmail",
                "A valid recipient email is required.");
        }

        if (request.Scope == MerchantInvitationScope.Store)
        {
            if (!request.StoreId.HasValue || request.StoreId.Value == Guid.Empty)
            {
                return MembershipOperationResult<CreatedMerchantAccountInvitation>.Failure(
                    "InvalidStoreId",
                    "StoreId is required for store-scoped invitations.");
            }

            if (!request.StoreMembershipRole.HasValue)
            {
                return MembershipOperationResult<CreatedMerchantAccountInvitation>.Failure(
                    "InvalidStoreRole",
                    "StoreMembershipRole is required for store-scoped invitations.");
            }

            // H23: Never allow runtime callers to forge legacy (Owner, StoreManager) store-scoped invitations.
            if (request.MerchantAccountRole == MerchantAccountMembershipRole.Owner &&
                request.StoreMembershipRole.Value == StoreMembershipRole.StoreManager)
            {
                return MembershipOperationResult<CreatedMerchantAccountInvitation>.Failure(
                    "ForbiddenLegacyCombination",
                    "Legacy (Owner, StoreManager) store-scoped invitation combination is forbidden for runtime creation.");
            }
        }

        // F03 + ADR-024: Validate and classify contract before opening any DB transaction or acquiring SQL locks.
        if (MerchantInvitationPolicy.ClassifyContract(
                request.Scope,
                request.MerchantAccountRole,
                request.StoreMembershipRole) is not { } contractKind)
        {
            return MembershipOperationResult<CreatedMerchantAccountInvitation>.Failure(
                "InvalidInvitationContract",
                "This invitation scope or role combination is not permitted.");
        }

        var normalizedEmail = request.Email.Trim().ToUpperInvariant();
        var nowUtc = _timeProvider.GetUtcNow();

        await using var tx = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);

        var accountRow = await _dbContext.MerchantAccounts
            .AsNoTracking()
            .Where(a => a.Id == merchantAccountId)
            .Select(a => new { a.Status, a.FoundingOwnerMembershipId })
            .SingleOrDefaultAsync(cancellationToken);

        if (accountRow is null || accountRow.Status != MerchantAccountStatus.Active)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return MembershipOperationResult<CreatedMerchantAccountInvitation>.Failure(
                "MerchantAccountNotActive",
                "Invitations can only be issued for an Active merchant account.");
        }

        if (request.Scope == MerchantInvitationScope.Store)
        {
            var storeBelongs = await _dbContext.Stores
                .AsNoTracking()
                .AnyAsync(s => s.Id == request.StoreId!.Value && s.MerchantAccountId == merchantAccountId, cancellationToken);

            if (!storeBelongs)
            {
                await tx.RollbackAsync(CancellationToken.None);
                return MembershipOperationResult<CreatedMerchantAccountInvitation>.Failure(
                    "StoreNotFound",
                    "Target store does not belong to this merchant account.");
            }

            if (request.MerchantAccountRole != MerchantAccountMembershipRole.Member)
            {
                await tx.RollbackAsync(CancellationToken.None);
                return MembershipOperationResult<CreatedMerchantAccountInvitation>.Failure(
                    "InvalidStoreAccountRole",
                    "Store-scoped invitations must use MerchantAccountMembershipRole.Member.");
            }
        }

        // Phase 2.3 / ADR-024 Governance:
        // Allow a FoundingOwner to invite their own email as StoreManager of their own company's store
        // (creates a separate StoreManager UserId). Block self-invitation for all other cases.
        var isOwnerSelfStoreManagerInvite =
            request.Scope == MerchantInvitationScope.Store &&
            request.MerchantAccountRole == MerchantAccountMembershipRole.Member &&
            request.StoreMembershipRole == StoreMembershipRole.StoreManager;

        var inviterEmail = await _dbContext.Users
            .AsNoTracking()
            .Where(u => u.Id == invitedByUserId)
            .Select(u => u.NormalizedEmail)
            .SingleOrDefaultAsync(cancellationToken);
        if (!isOwnerSelfStoreManagerInvite &&
            !string.IsNullOrEmpty(inviterEmail) &&
            string.Equals(inviterEmail, normalizedEmail, StringComparison.Ordinal))
        {
            await tx.RollbackAsync(CancellationToken.None);
            return MembershipOperationResult<CreatedMerchantAccountInvitation>.Failure(
                "SelfInvitationForbidden",
                "Users cannot invite themselves.");
        }

        var inviterMembership = await _dbContext.MerchantAccountMemberships
            .AsNoTracking()
            .Where(m =>
                m.MerchantAccountId == merchantAccountId &&
                m.UserId == invitedByUserId &&
                m.Status == MembershipStatus.Active)
            .Select(m => new { m.Id, m.Role })
            .SingleOrDefaultAsync(cancellationToken);

        if (inviterMembership is null || !HasIssuerRoleEligibility(inviterMembership.Role, contractKind))
        {
            await tx.RollbackAsync(CancellationToken.None);
            return MembershipOperationResult<CreatedMerchantAccountInvitation>.Failure(
                "Forbidden",
                "Inviter does not have active authority to issue this invitation.");
        }

        // Canonical lock order: L0 IdentityEmail (Exclusive) -> L2 Shared -> L3 Shared -> L4 Excl (if Store) -> L6 Shared.
        try
        {
            await AppLockResourceFactory.AcquireAsync(
                _dbContext,
                tx,
                AppLockResourceFactory.IdentityEmail(normalizedEmail),
                AppLockMode.Exclusive,
                cancellationToken);
        }
        catch (AppLockAcquisitionException ex)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return MembershipOperationResult<CreatedMerchantAccountInvitation>.Failure(
                ex.IsTimeout ? "IdentityLockTimeout" : "ConcurrencyConflict",
                "Could not acquire identity lock. Please retry.");
        }

        if (request.MerchantAccountRole == MerchantAccountMembershipRole.Owner ||
            request.Scope == MerchantInvitationScope.Store)
        {
            await AppLockResourceFactory.AcquireAsync(
                _dbContext,
                tx,
                AppLockResourceFactory.MerchantAccountOwnerSet(merchantAccountId),
                AppLockMode.Shared,
                cancellationToken);
        }

        await AppLockResourceFactory.AcquireAsync(
            _dbContext,
            tx,
            AppLockResourceFactory.MerchantAccountMembership(inviterMembership.Id),
            AppLockMode.Shared,
            cancellationToken);

        if (request.Scope == MerchantInvitationScope.Store)
        {
            await AppLockResourceFactory.AcquireAsync(
                _dbContext,
                tx,
                AppLockResourceFactory.StoreLifecycle(request.StoreId!.Value),
                AppLockMode.Exclusive,
                cancellationToken);
        }

        await AppLockResourceFactory.AcquireAsync(
            _dbContext,
            tx,
            AppLockResourceFactory.UserSession(invitedByUserId),
            AppLockMode.Shared,
            cancellationToken);

        // Re-check inviter authority and Founding Owner designation under lock.
        var lockedAccount = await _dbContext.MerchantAccounts
            .AsNoTracking()
            .Where(a => a.Id == merchantAccountId)
            .Select(a => new { a.Status, a.FoundingOwnerMembershipId })
            .SingleOrDefaultAsync(cancellationToken);

        var lockedInviter = await _dbContext.MerchantAccountMemberships
            .AsNoTracking()
            .Where(m => m.Id == inviterMembership.Id)
            .Select(m => new { m.Id, m.Status, m.Role })
            .SingleOrDefaultAsync(cancellationToken);

        var inviterUserIsActive = await _dbContext.Users
            .AsNoTracking()
            .AnyAsync(u => u.Id == invitedByUserId && u.IsActive, cancellationToken);

        if (lockedAccount is null ||
            lockedAccount.Status != MerchantAccountStatus.Active ||
            !inviterUserIsActive ||
            lockedInviter is null ||
            lockedInviter.Status != MembershipStatus.Active ||
            !HasIssuerRoleEligibility(lockedInviter.Role, contractKind))
        {
            await tx.RollbackAsync(CancellationToken.None);
            return MembershipOperationResult<CreatedMerchantAccountInvitation>.Failure(
                "Forbidden",
                "Inviter does not have active authority to issue this invitation.");
        }

        var authError = await AuthorizeInvitationAsync(
            merchantAccountId,
            invitedByUserId,
            lockedInviter.Id,
            lockedInviter.Role,
            lockedAccount.FoundingOwnerMembershipId,
            contractKind,
            request.StoreId,
            cancellationToken);
        if (authError is not null)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return authError;
        }

        if (request.Scope == MerchantInvitationScope.Store)
        {
            var isStaffInvite = request.StoreMembershipRole == StoreMembershipRole.StoreStaff;

            // ADR-024 Single-Company Exclusivity (2026-12-31):
            // - Allow same email if it belongs to Customer (any store) or another role inside THIS SAME company.
            // - Strictly block PlatformAdmin email reuse.
            // - Strictly block any email belonging to a DIFFERENT MerchantAccount.
            // - Strictly block StoreManager + StoreStaff dual role (or duplicate same role) in the SAME store.
            var targetCategory = isStaffInvite
                ? IdentityCategory.StoreStaff
                : IdentityCategory.StoreManager;
            var exclusivity = await IdentityExclusivityGuard.EnsureEmailAvailableForMerchantRoleAsync(
                _dbContext,
                normalizedEmail,
                merchantAccountId,
                request.StoreId!.Value,
                targetCategory,
                excludingUserId: null,
                cancellationToken);

            if (!exclusivity.Succeeded)
            {
                await tx.RollbackAsync(CancellationToken.None);
                return MembershipOperationResult<CreatedMerchantAccountInvitation>.Failure(
                    exclusivity.ErrorCode ?? "ConflictingStoreIdentity",
                    exclusivity.ErrorMessage ?? "This email cannot be invited for this store.");
            }

            // L4 Exclusive already acquired above in canonical order (L2 -> L3 -> L4 -> L6).
            var lockedStoreStatus = await _dbContext.Stores
                .AsNoTracking()
                .Where(s => s.Id == request.StoreId!.Value && s.MerchantAccountId == merchantAccountId)
                .Select(s => (StoreStatus?)s.Status)
                .SingleOrDefaultAsync(cancellationToken);

            if (lockedStoreStatus != StoreStatus.Active)
            {
                await tx.RollbackAsync(CancellationToken.None);
                return MembershipOperationResult<CreatedMerchantAccountInvitation>.Failure(
                    "StoreNotActive",
                    "Store invitations can only be issued for an Active store.");
            }

            var existingPendingManager = !isStaffInvite && await _dbContext.MerchantInvitations
                .AnyAsync(i =>
                    i.TargetMerchantAccountId == merchantAccountId &&
                    i.StoreId == request.StoreId!.Value &&
                    i.InvitationScope == MerchantInvitationScope.Store &&
                    i.StoreMembershipRole == StoreMembershipRole.StoreManager &&
                    i.Status == MerchantInvitationStatus.Pending &&
                    i.ExpiresAtUtc > nowUtc,
                    cancellationToken);

            if (existingPendingManager)
            {
                await tx.RollbackAsync(CancellationToken.None);
                return MembershipOperationResult<CreatedMerchantAccountInvitation>.Failure(
                    "PendingStoreManagerInvitationExists",
                    "At most one pending StoreManager invitation is allowed per store.");
            }
        }

        var duplicatePending = await _dbContext.MerchantInvitations
            .AnyAsync(i =>
                i.TargetMerchantAccountId == merchantAccountId &&
                i.StoreId == request.StoreId &&
                i.NormalizedEmail == normalizedEmail &&
                i.Status == MerchantInvitationStatus.Pending &&
                i.ExpiresAtUtc > nowUtc,
                cancellationToken);

        if (duplicatePending)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return MembershipOperationResult<CreatedMerchantAccountInvitation>.Failure(
                "DuplicatePendingInvitation",
                "An active pending invitation already exists for this email and scope.");
        }

        var (rawToken, tokenHash, protectedToken) = GenerateToken();
        MerchantInvitation invitation;
        try
        {
            invitation = request.Scope == MerchantInvitationScope.Account
                ? MerchantInvitation.CreateAccountScoped(
                    Guid.NewGuid(),
                    merchantAccountId,
                    request.MerchantAccountRole,
                    request.Email,
                    invitedByUserId,
                    tokenHash,
                    protectedToken,
                    nowUtc,
                    nowUtc.Add(DefaultLifetime))
                : MerchantInvitation.CreateStoreScoped(
                    Guid.NewGuid(),
                    merchantAccountId,
                    request.StoreId!.Value,
                    request.MerchantAccountRole,
                    request.StoreMembershipRole!.Value,
                    request.Email,
                    invitedByUserId,
                    tokenHash,
                    protectedToken,
                    nowUtc,
                    nowUtc.Add(DefaultLifetime));
        }
        catch (ArgumentException ex)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return MembershipOperationResult<CreatedMerchantAccountInvitation>.Failure("InvalidArgument", ex.Message);
        }

        _dbContext.MerchantInvitations.Add(invitation);
        if (request.Scope == MerchantInvitationScope.Store)
        {
            var outboxStampHash = SHA256.HashData(tokenHash);
            _dbContext.EmailOutboxMessages.Add(EmailOutboxMessage.CreatePending(
                Guid.NewGuid(),
                invitation.Id,
                request.StoreId!.Value,
                EmailCooldownPurpose.MerchantInvitation,
                outboxStampHash,
                nowUtc));
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
        await tx.CommitAsync(cancellationToken);

        return MembershipOperationResult<CreatedMerchantAccountInvitation>.Success(
            new CreatedMerchantAccountInvitation(MapSummary(invitation), rawToken));
    }

    public async Task<MembershipOperationResult<CreatedMerchantAccountInvitation>> ResendAsync(
        Guid merchantAccountId,
        Guid invitationId,
        Guid actorUserId,
        CancellationToken cancellationToken)
    {
        var nowUtc = _timeProvider.GetUtcNow();
        await using var tx = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);

        var accountStatus = await _dbContext.MerchantAccounts
            .AsNoTracking()
            .Where(a => a.Id == merchantAccountId)
            .Select(a => (MerchantAccountStatus?)a.Status)
            .SingleOrDefaultAsync(cancellationToken);

        if (accountStatus != MerchantAccountStatus.Active)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return MembershipOperationResult<CreatedMerchantAccountInvitation>.Failure(
                "MerchantAccountNotActive",
                "Invitations can only be resent for an Active merchant account.");
        }

        var actorMembership = await _dbContext.MerchantAccountMemberships
            .AsNoTracking()
            .Where(m =>
                m.MerchantAccountId == merchantAccountId &&
                m.UserId == actorUserId &&
                m.Status == MembershipStatus.Active)
            .Select(m => new { m.Id, m.Role })
            .SingleOrDefaultAsync(cancellationToken);

        if (actorMembership is null)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return MembershipOperationResult<CreatedMerchantAccountInvitation>.Failure("Forbidden", "Actor lacks active authority.");
        }

        await AppLockResourceFactory.AcquireAsync(
            _dbContext, tx, AppLockResourceFactory.MerchantAccountOwnerSet(merchantAccountId), AppLockMode.Shared, cancellationToken);
        await AppLockResourceFactory.AcquireAsync(
            _dbContext, tx, AppLockResourceFactory.MerchantAccountMembership(actorMembership.Id), AppLockMode.Shared, cancellationToken);
        await AppLockResourceFactory.AcquireAsync(
            _dbContext, tx, AppLockResourceFactory.UserSession(actorUserId), AppLockMode.Shared, cancellationToken);

        var lockedAccount = await _dbContext.MerchantAccounts
            .AsNoTracking()
            .Where(a => a.Id == merchantAccountId)
            .Select(a => new { a.Status, a.FoundingOwnerMembershipId })
            .SingleOrDefaultAsync(cancellationToken);

        var lockedActor = await _dbContext.MerchantAccountMemberships
            .AsNoTracking()
            .Where(m => m.Id == actorMembership.Id)
            .Select(m => new { m.Id, m.Status, m.Role })
            .SingleOrDefaultAsync(cancellationToken);

        var resendActorUserIsActive = await _dbContext.Users
            .AsNoTracking()
            .AnyAsync(u => u.Id == actorUserId && u.IsActive, cancellationToken);

        if (lockedAccount is null ||
            lockedAccount.Status != MerchantAccountStatus.Active ||
            !resendActorUserIsActive ||
            lockedActor is null ||
            lockedActor.Status != MembershipStatus.Active)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return MembershipOperationResult<CreatedMerchantAccountInvitation>.Failure("Forbidden", "Actor lacks active authority.");
        }

        var invitation = await _dbContext.MerchantInvitations
            .SingleOrDefaultAsync(i => i.Id == invitationId && i.TargetMerchantAccountId == merchantAccountId, cancellationToken);

        if (invitation is null)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return MembershipOperationResult<CreatedMerchantAccountInvitation>.Failure("NotFound", "Invitation was not found.");
        }

        if (!MerchantInvitationPolicy.IsAllowedContract(
                invitation.InvitationScope,
                invitation.MerchantAccountRole,
                invitation.StoreMembershipRole))
        {
            await tx.RollbackAsync(CancellationToken.None);
            return MembershipOperationResult<CreatedMerchantAccountInvitation>.Failure(
                "ForbiddenInvitationContract",
                "This invitation contract is no longer permitted.");
        }

        if (invitation.MerchantAccountRole.HasValue && !HasIssuerAuthority(lockedActor.Role, invitation.MerchantAccountRole.Value))
        {
            await tx.RollbackAsync(CancellationToken.None);
            return MembershipOperationResult<CreatedMerchantAccountInvitation>.Failure("Forbidden", "Actor lacks authority to resend this invitation.");
        }

        var actorIsFoundingOwner =
            lockedActor.Role == MerchantAccountMembershipRole.Owner &&
            lockedAccount.FoundingOwnerMembershipId.HasValue &&
            lockedActor.Id == lockedAccount.FoundingOwnerMembershipId.Value;

        if (invitation.MerchantAccountRole == MerchantAccountMembershipRole.Owner)
        {
            if (!lockedAccount.FoundingOwnerMembershipId.HasValue)
            {
                await tx.RollbackAsync(CancellationToken.None);
                return MembershipOperationResult<CreatedMerchantAccountInvitation>.Failure(
                    MerchantGovernanceErrors.FoundingOwnerDesignationMissing,
                    "A Founding Owner must be designated for this merchant account before resending Owner invitations.");
            }

            if (!actorIsFoundingOwner)
            {
                await tx.RollbackAsync(CancellationToken.None);
                return MembershipOperationResult<CreatedMerchantAccountInvitation>.Failure(
                    MerchantGovernanceErrors.FoundingOwnerRequired,
                    "Only the designated Founding Owner may resend Owner invitations.");
            }
        }

        // IA-05: Only the designated Founding Owner may resend StoreManager invitations.
        if (invitation.InvitationScope == MerchantInvitationScope.Store &&
            invitation.StoreId.HasValue &&
            !actorIsFoundingOwner)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return MembershipOperationResult<CreatedMerchantAccountInvitation>.Failure(
                MerchantGovernanceErrors.FoundingOwnerRequired,
                "Only the designated Founding Owner may resend StoreManager invitations.");
        }

        if (invitation.Status != MerchantInvitationStatus.Pending)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return MembershipOperationResult<CreatedMerchantAccountInvitation>.Failure("InvalidStatus", $"Cannot resend invitation in status '{invitation.Status}'.");
        }

        var (rawToken, tokenHash, protectedToken) = GenerateToken();
        invitation.RefreshForResend(tokenHash, protectedToken, nowUtc, nowUtc.Add(DefaultLifetime));

        // IA-05: Enqueue a new EmailOutboxMessage inside the same transaction so the rotated token is actually delivered.
        var outboxStampHash = SHA256.HashData(tokenHash);
        _dbContext.EmailOutboxMessages.Add(EmailOutboxMessage.CreatePending(
            Guid.NewGuid(),
            invitation.Id,
            invitation.StoreId,
            EmailCooldownPurpose.MerchantInvitation,
            outboxStampHash,
            nowUtc));

        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return MembershipOperationResult<CreatedMerchantAccountInvitation>.Failure(
                "ConcurrencyConflict",
                "Invitation was modified concurrently.");
        }

        return MembershipOperationResult<CreatedMerchantAccountInvitation>.Success(
            new CreatedMerchantAccountInvitation(MapSummary(invitation), rawToken));
    }

    public Task<MembershipOperationResult<MerchantAccountInvitationSummary>> RevokeAsync(
        Guid merchantAccountId,
        Guid invitationId,
        Guid actorUserId,
        CancellationToken cancellationToken) =>
        RevokeCoreAsync(merchantAccountId, expectedStoreId: null, invitationId, actorUserId, cancellationToken);

    public Task<MembershipOperationResult<MerchantAccountInvitationSummary>> RevokeStoreInvitationAsync(
        Guid merchantAccountId,
        Guid expectedStoreId,
        Guid invitationId,
        Guid actorUserId,
        CancellationToken cancellationToken)
    {
        if (expectedStoreId == Guid.Empty)
        {
            return Task.FromResult(MembershipOperationResult<MerchantAccountInvitationSummary>.Failure(
                "InvalidStoreId",
                "Expected StoreId is required to revoke a store-scoped invitation."));
        }

        return RevokeCoreAsync(merchantAccountId, expectedStoreId, invitationId, actorUserId, cancellationToken);
    }

    private async Task<MembershipOperationResult<MerchantAccountInvitationSummary>> RevokeCoreAsync(
        Guid merchantAccountId,
        Guid? expectedStoreId,
        Guid invitationId,
        Guid actorUserId,
        CancellationToken cancellationToken)
    {
        var nowUtc = _timeProvider.GetUtcNow();
        await using var tx = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);

        var actorMembership = await _dbContext.MerchantAccountMemberships
            .AsNoTracking()
            .Where(m =>
                m.MerchantAccountId == merchantAccountId &&
                m.UserId == actorUserId &&
                m.Status == MembershipStatus.Active)
            .Select(m => new { m.Id, m.Role })
            .SingleOrDefaultAsync(cancellationToken);

        if (actorMembership is null)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return MembershipOperationResult<MerchantAccountInvitationSummary>.Failure("Forbidden", "Actor lacks active authority.");
        }

        // Read minimal invitation metadata first so L5 StoreMembership lock (if needed for StoreStaff)
        // is acquired strictly BEFORE L6 UserSession, preserving L1 -> L2 -> L2b -> L3 -> L4 -> L5 -> L6.
        var invitationMeta = await _dbContext.MerchantInvitations
            .AsNoTracking()
            .Where(i => i.Id == invitationId && i.TargetMerchantAccountId == merchantAccountId)
            .Select(i => new
            {
                i.Id,
                i.InvitationScope,
                i.StoreId,
                i.MerchantAccountRole,
                i.StoreMembershipRole
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (invitationMeta is null)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return MembershipOperationResult<MerchantAccountInvitationSummary>.Failure("NotFound", "Invitation was not found.");
        }

        if (expectedStoreId.HasValue &&
            (invitationMeta.InvitationScope != MerchantInvitationScope.Store ||
             invitationMeta.StoreId != expectedStoreId.Value))
        {
            await tx.RollbackAsync(CancellationToken.None);
            return MembershipOperationResult<MerchantAccountInvitationSummary>.Failure("NotFound", "Invitation was not found for this store.");
        }

        var isStoreStaffInviteMeta =
            invitationMeta.InvitationScope == MerchantInvitationScope.Store &&
            invitationMeta.StoreId.HasValue &&
            invitationMeta.MerchantAccountRole == MerchantAccountMembershipRole.Member &&
            invitationMeta.StoreMembershipRole == StoreMembershipRole.StoreStaff;

        Guid? actorStoreMembershipId = null;
        if (isStoreStaffInviteMeta)
        {
            actorStoreMembershipId = await _dbContext.StoreMemberships
                .AsNoTracking()
                .Where(sm =>
                    sm.MerchantAccountId == merchantAccountId &&
                    sm.StoreId == invitationMeta.StoreId!.Value &&
                    sm.MerchantAccountMembershipId == actorMembership.Id &&
                    sm.Role == StoreMembershipRole.StoreManager &&
                    sm.Status == MembershipStatus.Active)
                .Select(sm => (Guid?)sm.Id)
                .SingleOrDefaultAsync(cancellationToken);
        }

        await AppLockResourceFactory.AcquireAsync(
            _dbContext, tx, AppLockResourceFactory.MerchantAccountOwnerSet(merchantAccountId), AppLockMode.Shared, cancellationToken);
        await AppLockResourceFactory.AcquireAsync(
            _dbContext, tx, AppLockResourceFactory.MerchantAccountMembership(actorMembership.Id), AppLockMode.Shared, cancellationToken);
        if (actorStoreMembershipId.HasValue)
        {
            await AppLockResourceFactory.AcquireAsync(
                _dbContext, tx, AppLockResourceFactory.StoreMembership(actorStoreMembershipId.Value), AppLockMode.Shared, cancellationToken);
        }
        await AppLockResourceFactory.AcquireAsync(
            _dbContext, tx, AppLockResourceFactory.UserSession(actorUserId), AppLockMode.Shared, cancellationToken);

        var lockedAccount = await _dbContext.MerchantAccounts
            .AsNoTracking()
            .Where(a => a.Id == merchantAccountId)
            .Select(a => new { a.FoundingOwnerMembershipId })
            .SingleOrDefaultAsync(cancellationToken);

        var lockedActor = await _dbContext.MerchantAccountMemberships
            .AsNoTracking()
            .Where(m => m.Id == actorMembership.Id)
            .Select(m => new { m.Id, m.Status, m.Role })
            .SingleOrDefaultAsync(cancellationToken);

        var revokeActorUserIsActive = await _dbContext.Users
            .AsNoTracking()
            .AnyAsync(u => u.Id == actorUserId && u.IsActive, cancellationToken);

        if (!revokeActorUserIsActive || lockedActor is null || lockedActor.Status != MembershipStatus.Active)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return MembershipOperationResult<MerchantAccountInvitationSummary>.Failure("Forbidden", "Actor lacks active authority.");
        }

        var invitation = await _dbContext.MerchantInvitations
            .SingleOrDefaultAsync(i => i.Id == invitationId && i.TargetMerchantAccountId == merchantAccountId, cancellationToken);

        if (invitation is null)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return MembershipOperationResult<MerchantAccountInvitationSummary>.Failure("NotFound", "Invitation was not found.");
        }

        var isStoreStaffInvite =
            invitation.InvitationScope == MerchantInvitationScope.Store &&
            invitation.StoreId.HasValue &&
            invitation.MerchantAccountRole == MerchantAccountMembershipRole.Member &&
            invitation.StoreMembershipRole == StoreMembershipRole.StoreStaff;

        var isStoreManagerInvite =
            invitation.InvitationScope == MerchantInvitationScope.Store &&
            invitation.StoreId.HasValue &&
            invitation.MerchantAccountRole == MerchantAccountMembershipRole.Member &&
            invitation.StoreMembershipRole == StoreMembershipRole.StoreManager;

        var isOwnerInvite =
            invitation.InvitationScope == MerchantInvitationScope.Account &&
            !invitation.StoreId.HasValue &&
            invitation.MerchantAccountRole == MerchantAccountMembershipRole.Owner &&
            !invitation.StoreMembershipRole.HasValue;

        var actorIsFoundingOwner =
            lockedActor.Role == MerchantAccountMembershipRole.Owner &&
            lockedAccount?.FoundingOwnerMembershipId.HasValue == true &&
            lockedActor.Id == lockedAccount.FoundingOwnerMembershipId.Value;

        if (isStoreStaffInvite)
        {
            // ADR-024: Only the active StoreManager (MerchantAccountMembershipRole.Member) of the exact Store
            // may revoke StoreStaff invitations. FoundingOwner without StoreManager membership is rejected.
            if (lockedActor.Role != MerchantAccountMembershipRole.Member || !actorStoreMembershipId.HasValue)
            {
                await tx.RollbackAsync(CancellationToken.None);
                return MembershipOperationResult<MerchantAccountInvitationSummary>.Failure(
                    "Forbidden",
                    "Only the active StoreManager for this store may revoke StoreStaff invitations.");
            }

            var lockedStoreManagerValid = await _dbContext.StoreMemberships
                .AsNoTracking()
                .AnyAsync(sm =>
                    sm.Id == actorStoreMembershipId.Value &&
                    sm.MerchantAccountId == merchantAccountId &&
                    sm.StoreId == invitation.StoreId!.Value &&
                    sm.MerchantAccountMembershipId == lockedActor.Id &&
                    sm.Role == StoreMembershipRole.StoreManager &&
                    sm.Status == MembershipStatus.Active,
                    cancellationToken);

            if (!lockedStoreManagerValid)
            {
                await tx.RollbackAsync(CancellationToken.None);
                return MembershipOperationResult<MerchantAccountInvitationSummary>.Failure(
                    "Forbidden",
                    "Only the active StoreManager for this store may revoke StoreStaff invitations.");
            }
        }
        else if (isOwnerInvite)
        {
            if (invitation.MerchantAccountRole.HasValue && !HasIssuerAuthority(lockedActor.Role, invitation.MerchantAccountRole.Value))
            {
                await tx.RollbackAsync(CancellationToken.None);
                return MembershipOperationResult<MerchantAccountInvitationSummary>.Failure("Forbidden", "Actor lacks authority to revoke this invitation.");
            }

            if (lockedAccount?.FoundingOwnerMembershipId.HasValue != true)
            {
                await tx.RollbackAsync(CancellationToken.None);
                return MembershipOperationResult<MerchantAccountInvitationSummary>.Failure(
                    MerchantGovernanceErrors.FoundingOwnerDesignationMissing,
                    "A Founding Owner must be designated for this merchant account before revoking Owner invitations.");
            }

            if (!actorIsFoundingOwner)
            {
                await tx.RollbackAsync(CancellationToken.None);
                return MembershipOperationResult<MerchantAccountInvitationSummary>.Failure(
                    MerchantGovernanceErrors.FoundingOwnerRequired,
                    "Only the designated Founding Owner may revoke Owner invitations.");
            }
        }
        else if (isStoreManagerInvite)
        {
            // IA-08: Only the designated Founding Owner may revoke StoreManager invitations.
            if (!HasIssuerAuthority(lockedActor.Role, MerchantAccountMembershipRole.Member) || !actorIsFoundingOwner)
            {
                await tx.RollbackAsync(CancellationToken.None);
                return MembershipOperationResult<MerchantAccountInvitationSummary>.Failure(
                    MerchantGovernanceErrors.FoundingOwnerRequired,
                    "Only the designated Founding Owner may revoke StoreManager invitations.");
            }
        }
        else
        {
            await tx.RollbackAsync(CancellationToken.None);
            return MembershipOperationResult<MerchantAccountInvitationSummary>.Failure(
                "Forbidden",
                "Actor lacks authority to revoke this invitation.");
        }

        if (invitation.Status != MerchantInvitationStatus.Pending)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return MembershipOperationResult<MerchantAccountInvitationSummary>.Failure("InvalidStatus", $"Cannot revoke invitation in status '{invitation.Status}'.");
        }

        invitation.Revoke(nowUtc);
        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return MembershipOperationResult<MerchantAccountInvitationSummary>.Failure(
                "ConcurrencyConflict",
                "Invitation was modified concurrently.");
        }

        return MembershipOperationResult<MerchantAccountInvitationSummary>.Success(MapSummary(invitation));
    }

    public async Task<MembershipOperationResult<MerchantInvitationAcceptanceResult>> AcceptForExistingUserAsync(
        string rawToken,
        Guid inviteeUserId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(rawToken) || inviteeUserId == Guid.Empty)
        {
            return MembershipOperationResult<MerchantInvitationAcceptanceResult>.Failure(
                "InvalidArgument",
                "Invitation token and invitee user id are required.");
        }

        var tokenHash = SHA256.HashData(Encoding.UTF8.GetBytes(rawToken.Trim()));
        var meta = await _dbContext.MerchantInvitations
            .AsNoTracking()
            .Where(i => i.TokenHash == tokenHash)
            .Select(i => new
            {
                i.Id,
                i.TargetMerchantAccountId,
                i.InvitationScope,
                i.StoreId,
                i.MerchantAccountRole,
                i.StoreMembershipRole,
                i.InvitedByUserId,
                i.Status,
                i.ExpiresAtUtc,
                i.NormalizedEmail
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (meta is null || !meta.TargetMerchantAccountId.HasValue || !meta.MerchantAccountRole.HasValue)
        {
            return MembershipOperationResult<MerchantInvitationAcceptanceResult>.Failure(
                "NotFound",
                "Invalid or expired invitation token.");
        }

        // Single authoritative contract check: ONLY AccountScoped(Owner, null) and StoreScoped(Member, StoreManager).
        if (!MerchantInvitationPolicy.IsAllowedContract(
                meta.InvitationScope,
                meta.MerchantAccountRole,
                meta.StoreMembershipRole))
        {
            return MembershipOperationResult<MerchantInvitationAcceptanceResult>.Failure(
                "ForbiddenInvitationContract",
                "This invitation scope or role combination is disabled and cannot be accepted.");
        }

        var merchantAccountId = meta.TargetMerchantAccountId.Value;
        var invitedAccountRole = meta.MerchantAccountRole.Value;

        const int maxLockScopeAttempts = 3;
        for (var attempt = 1; attempt <= maxLockScopeAttempts; attempt++)
        {
            var inviterMembershipId = await _dbContext.MerchantAccountMemberships
                .AsNoTracking()
                .Where(m => m.MerchantAccountId == merchantAccountId && m.UserId == meta.InvitedByUserId)
                .Select(m => (Guid?)m.Id)
                .SingleOrDefaultAsync(cancellationToken);

            var existingInviteeMembershipId = await _dbContext.MerchantAccountMemberships
                .AsNoTracking()
                .Where(m => m.MerchantAccountId == merchantAccountId && m.UserId == inviteeUserId)
                .Select(m => (Guid?)m.Id)
                .SingleOrDefaultAsync(cancellationToken);

            var existingStoreMembershipId = existingInviteeMembershipId.HasValue && meta.StoreId.HasValue
                ? await _dbContext.StoreMemberships
                    .AsNoTracking()
                    .Where(sm => sm.StoreId == meta.StoreId.Value && sm.MerchantAccountMembershipId == existingInviteeMembershipId.Value)
                    .Select(sm => (Guid?)sm.Id)
                    .SingleOrDefaultAsync(cancellationToken)
                : null;

            await using var tx = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);

            // Canonical lock order: L0 IdentityEmail (Exclusive) -> L2 -> L2b -> L3 (GUID-sorted) -> L4 -> L5 -> L6
            try
            {
                await AppLockResourceFactory.AcquireAsync(
                    _dbContext,
                    tx,
                    AppLockResourceFactory.IdentityEmail(meta.NormalizedEmail),
                    AppLockMode.Exclusive,
                    cancellationToken);
            }
            catch (AppLockAcquisitionException ex)
            {
                await tx.RollbackAsync(CancellationToken.None);
                return MembershipOperationResult<MerchantInvitationAcceptanceResult>.Failure(
                    ex.IsTimeout ? "IdentityLockTimeout" : "ConcurrencyConflict",
                    "Could not acquire identity lock. Please retry.");
            }

            await AppLockResourceFactory.AcquireAsync(
                _dbContext,
                tx,
                AppLockResourceFactory.MerchantAccountOwnerSet(merchantAccountId),
                invitedAccountRole == MerchantAccountMembershipRole.Owner
                    ? AppLockMode.Exclusive
                    : AppLockMode.Shared,
                cancellationToken);

            // L2b Exclusive: serializes creation/reactivation for (merchantAccountId, inviteeUserId).
            await AppLockResourceFactory.AcquireAsync(
                _dbContext,
                tx,
                AppLockResourceFactory.MerchantAccountUser(merchantAccountId, inviteeUserId),
                AppLockMode.Exclusive,
                cancellationToken);

            // L3 Shared for inviter and existing invitee in deterministic sorted GUID order (strictly before L4).
            var l3Ids = new[] { inviterMembershipId, existingInviteeMembershipId }
                .Where(id => id.HasValue)
                .Select(id => id!.Value)
                .Distinct()
                .OrderBy(id => id);
            foreach (var l3Id in l3Ids)
            {
                await AppLockResourceFactory.AcquireAsync(
                    _dbContext,
                    tx,
                    AppLockResourceFactory.MerchantAccountMembership(l3Id),
                    AppLockMode.Shared,
                    cancellationToken);
            }

            if (meta.StoreId.HasValue)
            {
                await AppLockResourceFactory.AcquireAsync(
                    _dbContext,
                    tx,
                    AppLockResourceFactory.StoreLifecycle(meta.StoreId.Value),
                    AppLockMode.Shared,
                    cancellationToken);
            }

            // IA-03: Pre-load active StoreManager membership IDs to replace and lock ALL L5 targets in ascending GUID order before L6.
            var previousManagerIds = meta.StoreId.HasValue
                ? await _dbContext.StoreMemberships
                    .AsNoTracking()
                    .Where(sm =>
                        sm.StoreId == meta.StoreId.Value &&
                        sm.MerchantAccountId == merchantAccountId &&
                        sm.Role == StoreMembershipRole.StoreManager &&
                        sm.Status == MembershipStatus.Active &&
                        (!existingStoreMembershipId.HasValue || sm.Id != existingStoreMembershipId.Value))
                    .Select(sm => sm.Id)
                    .ToListAsync(cancellationToken)
                : new List<Guid>();

            var lockedL5Ids = previousManagerIds
                .Concat(existingStoreMembershipId.HasValue ? new[] { existingStoreMembershipId.Value } : Array.Empty<Guid>())
                .Distinct()
                .OrderBy(id => id)
                .ToList();

            foreach (var l5Id in lockedL5Ids)
            {
                await AppLockResourceFactory.AcquireAsync(
                    _dbContext,
                    tx,
                    AppLockResourceFactory.StoreMembership(l5Id),
                    AppLockMode.Exclusive,
                    cancellationToken);
            }

            // L6 Shared on invitee UserSession.
            await AppLockResourceFactory.AcquireAsync(
                _dbContext,
                tx,
                AppLockResourceFactory.UserSession(inviteeUserId),
                AppLockMode.Shared,
                cancellationToken);

            var nowUtc = _timeProvider.GetUtcNow();
            var invitation = await _dbContext.MerchantInvitations
                .SingleOrDefaultAsync(i => i.Id == meta.Id, cancellationToken);

            if (invitation is null || !CryptographicOperations.FixedTimeEquals(invitation.TokenHash, tokenHash))
            {
                await tx.RollbackAsync(CancellationToken.None);
                return MembershipOperationResult<MerchantInvitationAcceptanceResult>.Failure("NotFound", "Invalid or expired invitation token.");
            }

            if (invitation.Status != MerchantInvitationStatus.Pending)
            {
                await tx.RollbackAsync(CancellationToken.None);
                return MembershipOperationResult<MerchantInvitationAcceptanceResult>.Failure(
                    "ConcurrencyConflict",
                    "This invitation has already been accepted or revoked.");
            }

            // Re-verify authoritative contract after lock/reload.
            if (!MerchantInvitationPolicy.IsAllowedContract(
                    invitation.InvitationScope,
                    invitation.MerchantAccountRole,
                    invitation.StoreMembershipRole))
            {
                await tx.RollbackAsync(CancellationToken.None);
                return MembershipOperationResult<MerchantInvitationAcceptanceResult>.Failure(
                    "ForbiddenInvitationContract",
                    "This invitation scope or role combination is disabled and cannot be accepted.");
            }

            if (invitation.ExpiresAtUtc <= nowUtc)
            {
                invitation.MarkExpired();
                await _dbContext.SaveChangesAsync(cancellationToken);
                await tx.CommitAsync(cancellationToken);
                return MembershipOperationResult<MerchantInvitationAcceptanceResult>.Failure("Expired", "This invitation has expired.");
            }

            var accountRow = await _dbContext.MerchantAccounts
                .AsNoTracking()
                .Where(a => a.Id == merchantAccountId)
                .Select(a => new { a.Status, a.FoundingOwnerMembershipId })
                .SingleOrDefaultAsync(cancellationToken);

            if (accountRow is null || accountRow.Status != MerchantAccountStatus.Active)
            {
                await tx.RollbackAsync(CancellationToken.None);
                return MembershipOperationResult<MerchantInvitationAcceptanceResult>.Failure(
                    "MerchantAccountNotActive",
                    "Invitations can only be accepted for an Active merchant account.");
            }

            if (invitation.InvitationScope == MerchantInvitationScope.Store && invitation.StoreId.HasValue)
            {
                // IA-07: Verify store both belongs to this merchant account AND is currently Active.
                var storeRow = await _dbContext.Stores
                    .AsNoTracking()
                    .Where(s => s.Id == invitation.StoreId.Value && s.MerchantAccountId == merchantAccountId)
                    .Select(s => new { s.Status })
                    .SingleOrDefaultAsync(cancellationToken);

                if (storeRow is null)
                {
                    await tx.RollbackAsync(CancellationToken.None);
                    return MembershipOperationResult<MerchantInvitationAcceptanceResult>.Failure(
                        "StoreNotFound",
                        "Target store does not belong to this merchant account.");
                }

                if (storeRow.Status != StoreStatus.Active)
                {
                    await tx.RollbackAsync(CancellationToken.None);
                    return MembershipOperationResult<MerchantInvitationAcceptanceResult>.Failure(
                        "StoreNotActive",
                        "StoreManager invitations can only be accepted while the store is Active.");
                }
            }

            var invitee = await _dbContext.Users
                .AsNoTracking()
                .Where(u => u.Id == inviteeUserId)
                .Select(u => new
                {
                    u.IsActive,
                    u.EmailConfirmed,
                    u.NormalizedEmail,
                    u.IdentityCategory,
                    u.StoreId
                })
                .SingleOrDefaultAsync(cancellationToken);

            if (invitee is null || !invitee.IsActive)
            {
                await tx.RollbackAsync(CancellationToken.None);
                return MembershipOperationResult<MerchantInvitationAcceptanceResult>.Failure(
                    "Forbidden",
                    "Invitee account is not active.");
            }

            // IA-06: Require verified email before granting any membership via invitation acceptance.
            if (!invitee.EmailConfirmed)
            {
                await tx.RollbackAsync(CancellationToken.None);
                return MembershipOperationResult<MerchantInvitationAcceptanceResult>.Failure(
                    "EmailNotVerified",
                    "You must verify your email address before accepting this invitation.");
            }

            if (!string.Equals(invitee.NormalizedEmail, invitation.NormalizedEmail, StringComparison.Ordinal))
            {
                await tx.RollbackAsync(CancellationToken.None);
                return MembershipOperationResult<MerchantInvitationAcceptanceResult>.Failure(
                    "EmailMismatch",
                    "This invitation was issued for a different email address.");
            }

            // ADR-024: Validate invitee IdentityCategory & StoreId strictly match invitation contract,
            // and re-check Single-Company Exclusivity inside the L0-locked transaction.
            IdentityCategory expectedInviteeCategory;
            bool categoryAndScopeValid;
            if (MerchantInvitationPolicy.IsInitialFoundingOwnerContract(
                    invitation.InvitationScope,
                    invitation.MerchantAccountRole,
                    invitation.StoreMembershipRole))
            {
                expectedInviteeCategory = IdentityCategory.FoundingOwner;
                categoryAndScopeValid =
                    invitee.IdentityCategory == IdentityCategory.FoundingOwner &&
                    !invitee.StoreId.HasValue;
            }
            else if (MerchantInvitationPolicy.IsStoreStaffInvitationContract(
                    invitation.InvitationScope,
                    invitation.MerchantAccountRole,
                    invitation.StoreMembershipRole))
            {
                expectedInviteeCategory = IdentityCategory.StoreStaff;
                categoryAndScopeValid =
                    invitee.IdentityCategory == IdentityCategory.StoreStaff &&
                    invitation.StoreId.HasValue &&
                    invitee.StoreId == invitation.StoreId.Value;
            }
            else
            {
                expectedInviteeCategory = IdentityCategory.StoreManager;
                categoryAndScopeValid =
                    invitee.IdentityCategory == IdentityCategory.StoreManager &&
                    invitation.StoreId.HasValue &&
                    invitee.StoreId == invitation.StoreId.Value;
            }

            if (!categoryAndScopeValid)
            {
                await tx.RollbackAsync(CancellationToken.None);
                return MembershipOperationResult<MerchantInvitationAcceptanceResult>.Failure(
                    "IdentityCategoryMismatch",
                    $"Invitee identity category '{invitee.IdentityCategory}' and store scope do not match this invitation contract.");
            }

            var acceptExclusivity = await IdentityExclusivityGuard.EnsureEmailAvailableForMerchantRoleAsync(
                _dbContext,
                invitation.NormalizedEmail,
                merchantAccountId,
                invitation.StoreId,
                expectedInviteeCategory,
                excludingUserId: inviteeUserId,
                cancellationToken);

            if (!acceptExclusivity.Succeeded)
            {
                await tx.RollbackAsync(CancellationToken.None);
                return MembershipOperationResult<MerchantInvitationAcceptanceResult>.Failure(
                    acceptExclusivity.ErrorCode ?? "CrossCompanyIdentityConflict",
                    acceptExclusivity.ErrorMessage ?? "Invitee email cannot accept this invitation due to company exclusivity.");
            }

            // Re-verify issuer authority strictly by invitation contract under L2/L3 locks.
            var isInitialFoundingOwnerInvite = MerchantInvitationPolicy.IsInitialFoundingOwnerContract(
                invitation.InvitationScope,
                invitation.MerchantAccountRole,
                invitation.StoreMembershipRole);

            var inviter = inviterMembershipId.HasValue
                ? await _dbContext.MerchantAccountMemberships
                    .AsNoTracking()
                    .Where(m => m.Id == inviterMembershipId.Value)
                    .Select(m => new { m.Id, m.Status, m.Role })
                    .SingleOrDefaultAsync(cancellationToken)
                : null;

            bool issuerAuthorized;
            if (isInitialFoundingOwnerInvite)
            {
                // Initial Founding Owner invitations are issued by an active PlatformAdmin (no MerchantAccountMembership required).
                issuerAuthorized = await MerchantGovernanceAuthorization.IsActivePlatformAdminAsync(
                    _dbContext,
                    invitation.InvitedByUserId,
                    cancellationToken);

                if (issuerAuthorized && accountRow.FoundingOwnerMembershipId.HasValue)
                {
                    await tx.RollbackAsync(CancellationToken.None);
                    return MembershipOperationResult<MerchantInvitationAcceptanceResult>.Failure(
                        "AdditionalOwnerDisabled",
                        "This merchant account already has an active Founding Owner.");
                }
            }
            else if (MerchantInvitationPolicy.IsStoreStaffInvitationContract(
                invitation.InvitationScope,
                invitation.MerchantAccountRole,
                invitation.StoreMembershipRole))
            {
                // ADR-024: StoreScoped (Member, StoreStaff) invitations MUST be issued by an active StoreManager
                // of that exact StoreId whose user account is also active.
                var inviterUserIsActive = await _dbContext.Users
                    .AsNoTracking()
                    .AnyAsync(u => u.Id == invitation.InvitedByUserId && u.IsActive, cancellationToken);
                issuerAuthorized =
                    inviterUserIsActive &&
                    inviter is not null &&
                    inviter.Status == MembershipStatus.Active &&
                    invitation.StoreId.HasValue &&
                    await _dbContext.StoreMemberships
                        .AsNoTracking()
                        .AnyAsync(sm =>
                            sm.StoreId == invitation.StoreId.Value &&
                            sm.MerchantAccountId == merchantAccountId &&
                            sm.MerchantAccountMembershipId == inviter.Id &&
                            sm.Role == StoreMembershipRole.StoreManager &&
                            sm.Status == MembershipStatus.Active,
                            cancellationToken);
            }
            else
            {
                // StoreScoped (Member, StoreManager) invitations MUST be issued by the active designated Founding Owner
                // whose user account is also currently active (IA-12).
                var inviterUserIsActive = await _dbContext.Users
                    .AsNoTracking()
                    .AnyAsync(u => u.Id == invitation.InvitedByUserId && u.IsActive, cancellationToken);
                issuerAuthorized =
                    inviterUserIsActive &&
                    inviter is not null &&
                    inviter.Status == MembershipStatus.Active &&
                    inviter.Role == MerchantAccountMembershipRole.Owner &&
                    accountRow.FoundingOwnerMembershipId.HasValue &&
                    inviter.Id == accountRow.FoundingOwnerMembershipId.Value;
            }

            if (!issuerAuthorized)
            {
                // H12: Auto-revoke pending invitation when issuer lost authority.
                invitation.Revoke(nowUtc);
                if (inviter is not null)
                {
                    _dbContext.MembershipAuditLogs.Add(MembershipAuditLog.Create(
                        Guid.NewGuid(),
                        merchantAccountId,
                        storeId: invitation.StoreId,
                        merchantAccountMembershipId: inviter.Id,
                        storeMembershipId: null,
                        actorUserId: inviteeUserId,
                        action: "InvitationAutoRevoked",
                        previousRole: (short)invitedAccountRole,
                        newRole: null,
                        previousStatus: null,
                        newStatus: null,
                        reason: "IssuerAuthorityLost",
                        createdAtUtc: nowUtc));
                }

                await _dbContext.SaveChangesAsync(cancellationToken);
                await tx.CommitAsync(cancellationToken);
                return MembershipOperationResult<MerchantInvitationAcceptanceResult>.Failure(
                    "IssuerAuthorityLost",
                    "This invitation was revoked because the issuer no longer has authority.");
            }

            // B-12: Branch initial Founding Owner invitation BEFORE generic membership upsert.
            MerchantAccountMembership? accountMembership;
            if (invitation.InvitationScope == MerchantInvitationScope.Account &&
                invitedAccountRole == MerchantAccountMembershipRole.Owner)
            {
                if (!await MerchantGovernanceAuthorization.IsActivePlatformAdminAsync(_dbContext, invitation.InvitedByUserId, cancellationToken))
                {
                    await tx.RollbackAsync(CancellationToken.None);
                    return MembershipOperationResult<MerchantInvitationAcceptanceResult>.Failure(
                        "IssuerAuthorityLost",
                        "This Founding Owner invitation is no longer valid because the issuer is not an active PlatformAdmin.");
                }

                var preExisting = await _dbContext.MerchantAccountMemberships
                    .AsNoTracking()
                    .AnyAsync(
                        m => m.MerchantAccountId == merchantAccountId && m.UserId == inviteeUserId,
                        cancellationToken);
                if (preExisting)
                {
                    await tx.RollbackAsync(CancellationToken.None);
                    return MembershipOperationResult<MerchantInvitationAcceptanceResult>.Failure(
                        "Conflict",
                        "Invitee already has a membership in this merchant account. Explicit governance reconciliation is required.");
                }

                var provisioned = await _merchantMembershipProvisioning
                    .ProvisionInitialFoundingOwnerWithinLockedTransactionAsync(
                        tx.TransactionId,
                        merchantAccountId,
                        inviteeUserId,
                        invitation.InvitedByUserId,
                        reason: "PlatformAdminAccountInvitationAccepted",
                        cancellationToken);
                if (!provisioned.Succeeded)
                {
                    await tx.RollbackAsync(CancellationToken.None);
                    return MembershipOperationResult<MerchantInvitationAcceptanceResult>.Failure(
                        provisioned.ErrorCode ?? "Conflict",
                        provisioned.ErrorMessage ?? "Failed to provision initial Founding Owner membership.");
                }

                accountMembership = provisioned.Value!;
            }
            else
            {
                // Non-downgrading account membership upsert (Admin=2 < Member=3).
                accountMembership = await _dbContext.MerchantAccountMemberships
                    .SingleOrDefaultAsync(
                        m => m.MerchantAccountId == merchantAccountId && m.UserId == inviteeUserId,
                        cancellationToken);

                // If a concurrent tx created MerchantAccountMembership after our pre-query, rollback and
                // re-acquire L3 (and L5 if applicable) in canonical order rather than proceeding unlocked.
                if (accountMembership is not null && existingInviteeMembershipId != accountMembership.Id)
                {
                    await tx.RollbackAsync(CancellationToken.None);
                    _dbContext.ChangeTracker.Clear();
                    continue;
                }

                if (accountMembership is null)
                {
                    accountMembership = MerchantAccountMembership.Create(
                        Guid.NewGuid(),
                        merchantAccountId,
                        inviteeUserId,
                        invitedAccountRole,
                        nowUtc);
                    _dbContext.MerchantAccountMemberships.Add(accountMembership);
                    _dbContext.MembershipAuditLogs.Add(MembershipAuditLog.Create(
                        Guid.NewGuid(),
                        merchantAccountId,
                        storeId: null,
                        merchantAccountMembershipId: accountMembership.Id,
                        storeMembershipId: null,
                        actorUserId: inviteeUserId,
                        action: "MerchantMembershipCreatedByInvitation",
                        previousRole: null,
                        newRole: (short)invitedAccountRole,
                        previousStatus: null,
                        newStatus: MembershipStatus.Active,
                        reason: null,
                        createdAtUtc: nowUtc));
                }
                else
                {
                    // Phase 2.3 Governance: Accepting an invitation MUST NOT silently reactivate
                    // a Revoked or Suspended MerchantAccountMembership.
                    if (accountMembership.Status != MembershipStatus.Active)
                    {
                        await tx.RollbackAsync(CancellationToken.None);
                        return MembershipOperationResult<MerchantInvitationAcceptanceResult>.Failure(
                            "MerchantMembershipRevoked",
                            "A revoked or suspended merchant account membership cannot be reactivated automatically by accepting an invitation.");
                    }

                    var prevStatus = accountMembership.Status;
                    var prevRole = accountMembership.Role;

                    // Never downgrade: only upgrade when invited role has higher privilege (smaller numeric value).
                    if (invitedAccountRole < accountMembership.Role)
                    {
                        accountMembership.ChangeRole(invitedAccountRole, nowUtc, "InvitationAccepted");
                    }

                    if (prevStatus != accountMembership.Status || prevRole != accountMembership.Role)
                    {
                        _dbContext.MembershipAuditLogs.Add(MembershipAuditLog.Create(
                            Guid.NewGuid(),
                            merchantAccountId,
                            storeId: null,
                            merchantAccountMembershipId: accountMembership.Id,
                            storeMembershipId: null,
                            actorUserId: inviteeUserId,
                            action: "MerchantMembershipUpgradedByInvitation",
                            previousRole: (short)prevRole,
                            newRole: (short)accountMembership.Role,
                            previousStatus: prevStatus,
                            newStatus: accountMembership.Status,
                            reason: "InvitationAccepted",
                            createdAtUtc: nowUtc));
                    }
                }
            }

            // Non-downgrading store membership upsert (StoreManager=1 < StoreStaff=2).
            StoreMembership? storeMembership = null;
            if (invitation.InvitationScope == MerchantInvitationScope.Store &&
                invitation.StoreId.HasValue &&
                invitation.StoreMembershipRole.HasValue)
            {
                var storeId = invitation.StoreId.Value;
                var invitedStoreRole = invitation.StoreMembershipRole.Value;

                // F01B-09 (2026-12-30 Owner Decision): Atomic StoreManager replacement on acceptance.
                // Revoke any other active StoreManager membership for this store (never convert to StoreStaff).
                if (invitedStoreRole == StoreMembershipRole.StoreManager)
                {
                    var previousManagers = await _dbContext.StoreMemberships
                        .Where(sm =>
                            sm.StoreId == storeId &&
                            sm.MerchantAccountId == merchantAccountId &&
                            sm.MerchantAccountMembershipId != accountMembership.Id &&
                            sm.Role == StoreMembershipRole.StoreManager &&
                            sm.Status == MembershipStatus.Active)
                        .OrderBy(sm => sm.Id)
                        .ToListAsync(cancellationToken);

                    // IA-03: Ensure we hold L5 Exclusive on every previous StoreManager membership we are about to revoke.
                    if (previousManagers.Any(pm => !lockedL5Ids.Contains(pm.Id)))
                    {
                        await tx.RollbackAsync(CancellationToken.None);
                        _dbContext.ChangeTracker.Clear();
                        continue;
                    }

                    foreach (var previousManager in previousManagers)
                    {
                        previousManager.Revoke("ReplacedByAcceptedStoreManagerInvitation", nowUtc);
                        _dbContext.MembershipAuditLogs.Add(MembershipAuditLog.Create(
                            id: Guid.NewGuid(),
                            merchantAccountId: merchantAccountId,
                            storeId: storeId,
                            merchantAccountMembershipId: previousManager.MerchantAccountMembershipId,
                            storeMembershipId: previousManager.Id,
                            actorUserId: invitation.InvitedByUserId,
                            action: "StoreManagerReplacedByInvitation",
                            previousRole: (short)StoreMembershipRole.StoreManager,
                            newRole: null,
                            previousStatus: MembershipStatus.Active,
                            newStatus: MembershipStatus.Revoked,
                            reason: "ReplacedByAcceptedStoreManagerInvitation",
                            createdAtUtc: nowUtc));
                    }

                    if (previousManagers.Count > 0)
                    {
                        await _dbContext.SaveChangesAsync(cancellationToken);
                    }
                }

                storeMembership = await _dbContext.StoreMemberships
                    .SingleOrDefaultAsync(
                        sm => sm.StoreId == storeId && sm.MerchantAccountMembershipId == accountMembership.Id,
                        cancellationToken);

                // If a StoreMembership appeared (or changed ID) after the pre-query, we do NOT hold its L5 lock.
                // Roll back and re-enter from the pre-query so L5 Exclusive is acquired strictly before L6.
                if (storeMembership is not null && existingStoreMembershipId != storeMembership.Id)
                {
                    await tx.RollbackAsync(CancellationToken.None);
                    _dbContext.ChangeTracker.Clear();
                    continue;
                }

                var lockedScope = new LockedStoreMembershipScope(
                    existingInviteeMembershipId,
                    storeId,
                    existingStoreMembershipId,
                    tx.TransactionId);

                if (storeMembership is null)
                {
                    // Persist newly created or reactivated parent accountMembership within the active
                    // transaction so StoreMembershipService validation (AsNoTracking) observes it.
                    await _dbContext.SaveChangesAsync(cancellationToken);

                    var assignResult = await _lockedStoreMembershipService.AssignWithinLockedTransactionAsync(
                        lockedScope,
                        merchantAccountId,
                        storeId,
                        accountMembership.Id,
                        invitedStoreRole,
                        invitation.InvitedByUserId,
                        "InvitationAccepted",
                        cancellationToken);
                    if (!assignResult.Succeeded)
                    {
                        await tx.RollbackAsync(CancellationToken.None);
                        return MembershipOperationResult<MerchantInvitationAcceptanceResult>.Failure(
                            assignResult.ErrorCode ?? "StoreMembershipAssignFailed",
                            assignResult.ErrorMessage ?? "Failed to create store membership from invitation.");
                    }

                    storeMembership = assignResult.Value!;
                }
                else
                {
                    if (storeMembership.Status != MembershipStatus.Active)
                    {
                        await tx.RollbackAsync(CancellationToken.None);
                        return MembershipOperationResult<MerchantInvitationAcceptanceResult>.Failure(
                            "StoreMembershipRevoked",
                            "A revoked or suspended store membership cannot be reactivated automatically by accepting an invitation.");
                    }

                    // Never downgrade StoreManager -> StoreStaff.
                    if (invitedStoreRole < storeMembership.Role)
                    {
                        var roleResult = await _lockedStoreMembershipService.ChangeRoleWithinLockedTransactionAsync(
                            lockedScope,
                            storeMembership.Id,
                            invitedStoreRole,
                            invitation.InvitedByUserId,
                            "InvitationAccepted",
                            cancellationToken);
                        if (!roleResult.Succeeded)
                        {
                            await tx.RollbackAsync(CancellationToken.None);
                            return MembershipOperationResult<MerchantInvitationAcceptanceResult>.Failure(
                                roleResult.ErrorCode ?? "StoreMembershipRoleChangeFailed",
                                roleResult.ErrorMessage ?? "Failed to update store membership role from invitation.");
                        }

                        storeMembership = roleResult.Value!;
                    }
                }
            }

            invitation.Accept(inviteeUserId, nowUtc);

            try
            {
                await _dbContext.SaveChangesAsync(cancellationToken);
                await tx.CommitAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                await tx.RollbackAsync(CancellationToken.None);
                return MembershipOperationResult<MerchantInvitationAcceptanceResult>.Failure(
                    "ConcurrencyConflict",
                    "This invitation has already been accepted or modified concurrently.");
            }
            catch (DbUpdateException ex) when (ex.InnerException is SqlException sqlEx && sqlEx.Number is 2601 or 2627)
            {
                await tx.RollbackAsync(CancellationToken.None);
                return MembershipOperationResult<MerchantInvitationAcceptanceResult>.Failure(
                    "ConcurrencyConflict",
                    "A concurrent membership update conflicted with this acceptance. Please retry.");
            }

            return MembershipOperationResult<MerchantInvitationAcceptanceResult>.Success(
                new MerchantInvitationAcceptanceResult(
                    invitation.Id,
                    merchantAccountId,
                    invitation.StoreId,
                    accountMembership,
                    storeMembership));
        }

        return MembershipOperationResult<MerchantInvitationAcceptanceResult>.Failure(
            "ConcurrencyConflict",
            "A concurrent membership update changed the required lock scope. Please retry.");
    }

    private static bool HasIssuerRoleEligibility(
        MerchantAccountMembershipRole inviterRole,
        MerchantInvitationContractKind contractKind) =>
        contractKind switch
        {
            MerchantInvitationContractKind.InitialFoundingOwner =>
                inviterRole == MerchantAccountMembershipRole.Owner,
            MerchantInvitationContractKind.StoreManagerAppointment =>
                inviterRole is MerchantAccountMembershipRole.Owner or MerchantAccountMembershipRole.Admin,
            MerchantInvitationContractKind.StoreStaffInvitation =>
                inviterRole is MerchantAccountMembershipRole.Member or MerchantAccountMembershipRole.Owner,
            _ => false
        };

    private async Task<MembershipOperationResult<CreatedMerchantAccountInvitation>?> AuthorizeInvitationAsync(
        Guid merchantAccountId,
        Guid invitedByUserId,
        Guid inviterMembershipId,
        MerchantAccountMembershipRole inviterRole,
        Guid? foundingOwnerMembershipId,
        MerchantInvitationContractKind contractKind,
        Guid? storeId,
        CancellationToken cancellationToken)
    {
        switch (contractKind)
        {
            case MerchantInvitationContractKind.InitialFoundingOwner:
            {
                if (foundingOwnerMembershipId.HasValue)
                {
                    return MembershipOperationResult<CreatedMerchantAccountInvitation>.Failure(
                        "AdditionalOwnerDisabled",
                        "Additional Owner invitations are permanently disabled. Each merchant account has exactly one Founding Owner.");
                }

                return await MerchantGovernanceAuthorization.IsActivePlatformAdminAsync(_dbContext, invitedByUserId, cancellationToken)
                    ? null
                    : MembershipOperationResult<CreatedMerchantAccountInvitation>.Failure(
                        "Forbidden",
                        "Only an active PlatformAdmin may issue the initial Founding Owner invitation.");
            }
            case MerchantInvitationContractKind.StoreManagerAppointment:
            {
                var inviterIsFoundingOwner =
                    inviterRole == MerchantAccountMembershipRole.Owner &&
                    foundingOwnerMembershipId.HasValue &&
                    inviterMembershipId == foundingOwnerMembershipId.Value;

                return inviterIsFoundingOwner
                    ? null
                    : MembershipOperationResult<CreatedMerchantAccountInvitation>.Failure(
                        MerchantGovernanceErrors.FoundingOwnerRequired,
                        "Only the designated Founding Owner may invite a StoreManager.");
            }
            case MerchantInvitationContractKind.StoreStaffInvitation:
            {
                var inviterIsStoreManager = await _dbContext.StoreMemberships
                    .AsNoTracking()
                    .AnyAsync(sm =>
                        sm.StoreId == storeId!.Value &&
                        sm.MerchantAccountId == merchantAccountId &&
                        sm.MerchantAccountMembershipId == inviterMembershipId &&
                        sm.Role == StoreMembershipRole.StoreManager &&
                        sm.Status == MembershipStatus.Active,
                        cancellationToken);

                return inviterIsStoreManager
                    ? null
                    : MembershipOperationResult<CreatedMerchantAccountInvitation>.Failure(
                        "Forbidden",
                        "Only an active StoreManager of this store may invite StoreStaff.");
            }
            default:
                return MembershipOperationResult<CreatedMerchantAccountInvitation>.Failure(
                    "InvalidInvitationContract",
                    "This invitation scope or role combination is not permitted.");
        }
    }

    private static bool HasIssuerAuthority(
        MerchantAccountMembershipRole issuerRole,
        MerchantAccountMembershipRole targetRole) =>
        issuerRole switch
        {
            MerchantAccountMembershipRole.Owner => true,
            MerchantAccountMembershipRole.Admin => targetRole != MerchantAccountMembershipRole.Owner,
            _ => false
        };

    private (string RawToken, byte[] TokenHash, string ProtectedDeliveryToken) GenerateToken()
    {
        var rawToken = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');
        var tokenHash = SHA256.HashData(Encoding.UTF8.GetBytes(rawToken));
        var protectedToken = _dataProtectionProvider
            .CreateProtector(DeliveryTokenProtectorPurpose)
            .Protect(rawToken);
        return (rawToken, tokenHash, protectedToken);
    }

    private static MerchantAccountInvitationSummary MapSummary(MerchantInvitation invitation) =>
        new(
            invitation.Id,
            invitation.InvitationScope,
            invitation.TargetMerchantAccountId,
            invitation.StoreId,
            invitation.MerchantAccountRole,
            invitation.StoreMembershipRole,
            invitation.IntendedEmail,
            invitation.InvitedByUserId,
            invitation.Status,
            invitation.CreatedAtUtc,
            invitation.ExpiresAtUtc,
            invitation.AcceptedAtUtc,
            invitation.AcceptedUserId,
            invitation.RevokedAtUtc);
}
