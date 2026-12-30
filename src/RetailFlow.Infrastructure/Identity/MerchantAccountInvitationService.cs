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
    private const string DeliveryTokenProtectorPurpose = "RetailFlow.MerchantInvitation.DeliveryToken.v1";
    private static readonly TimeSpan DefaultLifetime = TimeSpan.FromDays(7);

    private readonly RetailFlowDbContext _dbContext;
    private readonly IDataProtectionProvider _dataProtectionProvider;
    private readonly TimeProvider _timeProvider;
    private readonly IStoreMembershipLockedOperations _lockedStoreMembershipService;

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
    }

    private MerchantAccountInvitationService(
        RetailFlowDbContext dbContext,
        IDataProtectionProvider dataProtectionProvider,
        TimeProvider timeProvider,
        IStoreMembershipLockedOperations lockedStoreMembershipService)
    {
        ArgumentNullException.ThrowIfNull(lockedStoreMembershipService);
        _dbContext = dbContext;
        _dataProtectionProvider = dataProtectionProvider;
        _timeProvider = timeProvider;
        _lockedStoreMembershipService = lockedStoreMembershipService;
    }

    internal static MerchantAccountInvitationService CreateWithLockedOperations(
        RetailFlowDbContext dbContext,
        IDataProtectionProvider dataProtectionProvider,
        TimeProvider timeProvider,
        IStoreMembershipLockedOperations lockedStoreMembershipService) =>
        new(dbContext, dataProtectionProvider, timeProvider, lockedStoreMembershipService);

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

            // Delegated ordinary inviters may only invite StoreStaff (never StoreManager) to avoid privilege escalation.
            if (request.StoreMembershipRole!.Value != StoreMembershipRole.StoreStaff)
            {
                await tx.RollbackAsync(CancellationToken.None);
                return MembershipOperationResult<CreatedMerchantAccountInvitation>.Failure(
                    "StoreManagerGrantForbidden",
                    "Delegated store invitations cannot grant StoreManager role.");
            }
        }

        // Phase 2.3 Governance: Self-invitation is forbidden across both Account and Store scopes.
        var inviterEmail = await _dbContext.Users
            .AsNoTracking()
            .Where(u => u.Id == invitedByUserId)
            .Select(u => u.NormalizedEmail)
            .SingleOrDefaultAsync(cancellationToken);
        if (!string.IsNullOrEmpty(inviterEmail) &&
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

        if (inviterMembership is null || !HasIssuerAuthority(inviterMembership.Role, request.MerchantAccountRole))
        {
            await tx.RollbackAsync(CancellationToken.None);
            return MembershipOperationResult<CreatedMerchantAccountInvitation>.Failure(
                "Forbidden",
                "Inviter does not have active authority to issue this invitation.");
        }

        // Canonical lock order: L2 Shared (serializes Founding Owner designation checks) -> L3 Shared -> L6 Shared.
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

        if (lockedAccount is null ||
            lockedAccount.Status != MerchantAccountStatus.Active ||
            lockedInviter is null ||
            lockedInviter.Status != MembershipStatus.Active ||
            !HasIssuerAuthority(lockedInviter.Role, request.MerchantAccountRole))
        {
            await tx.RollbackAsync(CancellationToken.None);
            return MembershipOperationResult<CreatedMerchantAccountInvitation>.Failure(
                "Forbidden",
                "Inviter does not have active authority to issue this invitation.");
        }

        var inviterIsFoundingOwner =
            lockedInviter.Role == MerchantAccountMembershipRole.Owner &&
            lockedAccount.FoundingOwnerMembershipId.HasValue &&
            lockedInviter.Id == lockedAccount.FoundingOwnerMembershipId.Value;

        if (request.MerchantAccountRole == MerchantAccountMembershipRole.Owner)
        {
            if (!lockedAccount.FoundingOwnerMembershipId.HasValue)
            {
                await tx.RollbackAsync(CancellationToken.None);
                return MembershipOperationResult<CreatedMerchantAccountInvitation>.Failure(
                    MerchantGovernanceErrors.FoundingOwnerDesignationMissing,
                    "A Founding Owner must be designated for this merchant account before issuing Owner invitations.");
            }

            if (!inviterIsFoundingOwner)
            {
                await tx.RollbackAsync(CancellationToken.None);
                return MembershipOperationResult<CreatedMerchantAccountInvitation>.Failure(
                    MerchantGovernanceErrors.FoundingOwnerRequired,
                    "Only the designated Founding Owner may issue Owner invitations.");
            }
        }

        if (request.Scope == MerchantInvitationScope.Store && !inviterIsFoundingOwner)
        {
            var hasInviterStoreManager = await _dbContext.StoreMemberships
                .AsNoTracking()
                .AnyAsync(sm =>
                    sm.StoreId == request.StoreId!.Value &&
                    sm.MerchantAccountMembershipId == inviterMembership.Id &&
                    sm.Status == MembershipStatus.Active &&
                    sm.Role == StoreMembershipRole.StoreManager,
                    cancellationToken);
            if (!hasInviterStoreManager)
            {
                await tx.RollbackAsync(CancellationToken.None);
                return MembershipOperationResult<CreatedMerchantAccountInvitation>.Failure(
                    "Forbidden",
                    "Inviter must be the Founding Owner or hold active StoreManager membership on the target store.");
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

        if (lockedAccount is null ||
            lockedAccount.Status != MerchantAccountStatus.Active ||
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

        if (invitation.InvitationScope == MerchantInvitationScope.Store &&
            invitation.StoreId.HasValue &&
            !actorIsFoundingOwner &&
            !await _dbContext.StoreMemberships
                .AsNoTracking()
                .AnyAsync(sm =>
                    sm.StoreId == invitation.StoreId.Value &&
                    sm.MerchantAccountMembershipId == actorMembership.Id &&
                    sm.Status == MembershipStatus.Active &&
                    sm.Role == StoreMembershipRole.StoreManager,
                    cancellationToken))
        {
            await tx.RollbackAsync(CancellationToken.None);
            return MembershipOperationResult<CreatedMerchantAccountInvitation>.Failure(
                "Forbidden",
                "Actor must be the Founding Owner or hold active StoreManager membership on the target store to resend this invitation.");
        }

        if (invitation.Status != MerchantInvitationStatus.Pending)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return MembershipOperationResult<CreatedMerchantAccountInvitation>.Failure("InvalidStatus", $"Cannot resend invitation in status '{invitation.Status}'.");
        }

        var (rawToken, tokenHash, protectedToken) = GenerateToken();
        invitation.RefreshForResend(tokenHash, protectedToken, nowUtc, nowUtc.Add(DefaultLifetime));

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

    public async Task<MembershipOperationResult<MerchantAccountInvitationSummary>> RevokeAsync(
        Guid merchantAccountId,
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

        await AppLockResourceFactory.AcquireAsync(
            _dbContext, tx, AppLockResourceFactory.MerchantAccountOwnerSet(merchantAccountId), AppLockMode.Shared, cancellationToken);
        await AppLockResourceFactory.AcquireAsync(
            _dbContext, tx, AppLockResourceFactory.MerchantAccountMembership(actorMembership.Id), AppLockMode.Shared, cancellationToken);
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

        if (lockedActor is null || lockedActor.Status != MembershipStatus.Active)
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

        if (invitation.MerchantAccountRole.HasValue && !HasIssuerAuthority(lockedActor.Role, invitation.MerchantAccountRole.Value))
        {
            await tx.RollbackAsync(CancellationToken.None);
            return MembershipOperationResult<MerchantAccountInvitationSummary>.Failure("Forbidden", "Actor lacks authority to revoke this invitation.");
        }

        var actorIsFoundingOwner =
            lockedActor.Role == MerchantAccountMembershipRole.Owner &&
            lockedAccount?.FoundingOwnerMembershipId.HasValue == true &&
            lockedActor.Id == lockedAccount.FoundingOwnerMembershipId.Value;

        if (invitation.MerchantAccountRole == MerchantAccountMembershipRole.Owner)
        {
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

        if (invitation.InvitationScope == MerchantInvitationScope.Store &&
            invitation.StoreId.HasValue &&
            !actorIsFoundingOwner &&
            !await _dbContext.StoreMemberships
                .AsNoTracking()
                .AnyAsync(sm =>
                    sm.StoreId == invitation.StoreId.Value &&
                    sm.MerchantAccountMembershipId == actorMembership.Id &&
                    sm.Status == MembershipStatus.Active &&
                    sm.Role == StoreMembershipRole.StoreManager,
                    cancellationToken))
        {
            await tx.RollbackAsync(CancellationToken.None);
            return MembershipOperationResult<MerchantAccountInvitationSummary>.Failure(
                "Forbidden",
                "Actor must be the Founding Owner or hold active StoreManager membership on the target store to revoke this invitation.");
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

            // Canonical 7-level lock order: L2 -> L2b -> L3 (GUID-sorted) -> L4 -> L5 -> L6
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

            // L5 Exclusive for existing StoreMembership strictly before L6 (avoids L6 -> L5 inversion).
            if (existingStoreMembershipId.HasValue)
            {
                await AppLockResourceFactory.AcquireAsync(
                    _dbContext,
                    tx,
                    AppLockResourceFactory.StoreMembership(existingStoreMembershipId.Value),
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
                var storeBelongs = await _dbContext.Stores
                    .AsNoTracking()
                    .AnyAsync(s => s.Id == invitation.StoreId.Value && s.MerchantAccountId == merchantAccountId, cancellationToken);

                if (!storeBelongs)
                {
                    await tx.RollbackAsync(CancellationToken.None);
                    return MembershipOperationResult<MerchantInvitationAcceptanceResult>.Failure(
                        "StoreNotFound",
                        "Target store does not belong to this merchant account.");
                }
            }

            var invitee = await _dbContext.Users
                .AsNoTracking()
                .Where(u => u.Id == inviteeUserId)
                .Select(u => new { u.IsActive, u.NormalizedEmail })
                .SingleOrDefaultAsync(cancellationToken);

            if (invitee is null || !invitee.IsActive)
            {
                await tx.RollbackAsync(CancellationToken.None);
                return MembershipOperationResult<MerchantInvitationAcceptanceResult>.Failure(
                    "Forbidden",
                    "Invitee account is not active.");
            }

            if (!string.Equals(invitee.NormalizedEmail, invitation.NormalizedEmail, StringComparison.Ordinal))
            {
                await tx.RollbackAsync(CancellationToken.None);
                return MembershipOperationResult<MerchantInvitationAcceptanceResult>.Failure(
                    "EmailMismatch",
                    "This invitation was issued for a different email address.");
            }

            // Re-verify inviter authority under L2/L3 locks.
            var inviter = inviterMembershipId.HasValue
                ? await _dbContext.MerchantAccountMemberships
                    .AsNoTracking()
                    .Where(m => m.Id == inviterMembershipId.Value)
                    .Select(m => new { m.Id, m.Status, m.Role })
                    .SingleOrDefaultAsync(cancellationToken)
                : null;

            var inviterIsFoundingOwner =
                inviter is not null &&
                inviter.Status == MembershipStatus.Active &&
                inviter.Role == MerchantAccountMembershipRole.Owner &&
                accountRow.FoundingOwnerMembershipId.HasValue &&
                inviter.Id == accountRow.FoundingOwnerMembershipId.Value;

            var inviterAuthorizedForOwner =
                invitedAccountRole != MerchantAccountMembershipRole.Owner || inviterIsFoundingOwner;

            var inviterAuthorizedForStore =
                invitation.InvitationScope != MerchantInvitationScope.Store ||
                !invitation.StoreId.HasValue ||
                inviterIsFoundingOwner ||
                (inviter is not null && await _dbContext.StoreMemberships
                    .AsNoTracking()
                    .AnyAsync(
                        sm => sm.StoreId == invitation.StoreId.Value &&
                              sm.MerchantAccountMembershipId == inviter.Id &&
                              sm.Status == MembershipStatus.Active &&
                              sm.Role == StoreMembershipRole.StoreManager,
                        cancellationToken));

            if (inviter is null ||
                inviter.Status != MembershipStatus.Active ||
                !HasIssuerAuthority(inviter.Role, invitedAccountRole) ||
                !inviterAuthorizedForOwner ||
                !inviterAuthorizedForStore)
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

            // Non-downgrading account membership upsert (Owner=1 < Admin=2 < Member=3).
            var accountMembership = await _dbContext.MerchantAccountMemberships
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

            // If a PlatformAdmin-issued account-scoped Owner invitation is accepted for a company
            // that has no Founding Owner yet, designate the accepted Owner membership atomically.
            if (invitation.InvitationScope == MerchantInvitationScope.Account &&
                invitedAccountRole == MerchantAccountMembershipRole.Owner &&
                accountMembership.Status == MembershipStatus.Active &&
                await MerchantGovernanceAuthorization.IsActivePlatformAdminAsync(_dbContext, invitation.InvitedByUserId, cancellationToken))
            {
                var trackedAccount = await _dbContext.MerchantAccounts
                    .SingleOrDefaultAsync(a => a.Id == merchantAccountId, cancellationToken);
                if (trackedAccount is not null && !trackedAccount.FoundingOwnerMembershipId.HasValue)
                {
                    await _dbContext.SaveChangesAsync(cancellationToken);
                    trackedAccount.DesignateInitialFoundingOwner(accountMembership);
                    _dbContext.MembershipAuditLogs.Add(MembershipAuditLog.Create(
                        Guid.NewGuid(),
                        merchantAccountId,
                        storeId: null,
                        merchantAccountMembershipId: accountMembership.Id,
                        storeMembershipId: null,
                        actorUserId: invitation.InvitedByUserId,
                        action: "InitialFoundingOwnerDesignatedByInvitation",
                        previousRole: null,
                        newRole: (short)MerchantAccountMembershipRole.Owner,
                        previousStatus: null,
                        newStatus: accountMembership.Status,
                        reason: "PlatformAdminAccountInvitationAccepted",
                        createdAtUtc: nowUtc));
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
