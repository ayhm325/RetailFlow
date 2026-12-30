using System.Data;
using System.Net.Mail;
using System.Security.Cryptography;

using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

using RetailFlow.Application.Identity;
using RetailFlow.Application.Stores;
using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Identity;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Infrastructure.Stores;

/// <summary>
/// Merchant-side (Founding Owner / active Owner) store owner listing and invitation service.
/// Strictly separated from PlatformAdmin-only <see cref="PlatformStoreService"/> (ADR-022 / OD-1 / F01B-03).
/// </summary>
public sealed class MerchantStoreOwnerInvitationService : IMerchantStoreOwnerInvitationService
{
    private readonly RetailFlowDbContext _dbContext;
    private readonly IDataProtectionProvider _dataProtectionProvider;
    private readonly IPlatformAuditLogService _auditLogService;
    private readonly ICurrentActorAccessor _currentActorAccessor;
    private readonly TimeProvider _timeProvider;

    public MerchantStoreOwnerInvitationService(
        RetailFlowDbContext dbContext,
        IDataProtectionProvider dataProtectionProvider,
        IPlatformAuditLogService auditLogService,
        ICurrentActorAccessor currentActorAccessor,
        TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        ArgumentNullException.ThrowIfNull(dataProtectionProvider);
        ArgumentNullException.ThrowIfNull(auditLogService);
        ArgumentNullException.ThrowIfNull(currentActorAccessor);

        _dbContext = dbContext;
        _dataProtectionProvider = dataProtectionProvider;
        _auditLogService = auditLogService;
        _currentActorAccessor = currentActorAccessor;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public async Task<IReadOnlyList<PlatformMerchantAccountDto>?> ListStoreMerchantsAsync(
        Guid storeId,
        CancellationToken cancellationToken)
    {
        var actorUserId = ResolveInteractiveActorOrThrow(claimedActorUserId: Guid.Empty);
        if (storeId == Guid.Empty)
        {
            return null;
        }

        var store = await _dbContext.Stores
            .AsNoTracking()
            .Where(s => s.Id == storeId)
            .Select(s => new { s.Id, s.MerchantAccountId })
            .SingleOrDefaultAsync(cancellationToken);

        if (store is null)
        {
            return null;
        }

        await RequireActiveOwnerAsync(store.MerchantAccountId, actorUserId, cancellationToken);
        return await PlatformStoreService.QueryStoreMerchantsCoreAsync(_dbContext, storeId, cancellationToken);
    }

    public async Task<IReadOnlyList<PlatformMerchantInvitationDto>?> ListStoreInvitationsAsync(
        Guid storeId,
        CancellationToken cancellationToken)
    {
        var actorUserId = ResolveInteractiveActorOrThrow(claimedActorUserId: Guid.Empty);
        if (storeId == Guid.Empty)
        {
            return null;
        }

        var store = await _dbContext.Stores
            .AsNoTracking()
            .Where(s => s.Id == storeId)
            .Select(s => new { s.Id, s.MerchantAccountId })
            .SingleOrDefaultAsync(cancellationToken);

        if (store is null)
        {
            return null;
        }

        await RequireActiveOwnerAsync(store.MerchantAccountId, actorUserId, cancellationToken);
        return await PlatformStoreService.QueryStoreInvitationsCoreAsync(_dbContext, storeId, _timeProvider.GetUtcNow(), cancellationToken);
    }

    public Task<PlatformMerchantInvitationDto?> CreateMerchantInvitationAsync(
        Guid storeId,
        Guid invitedByUserId,
        CreateMerchantInvitationCommand command,
        PlatformAuditActor? actor,
        CancellationToken cancellationToken) =>
        throw new StoreOperationException(
            "LEGACY_MERCHANT_OWNER_INVITATION_DISABLED: Legacy Merchant Owner invitations are permanently disabled.",
            isConflict: true);

    public Task<PlatformMerchantInvitationDto?> ResendMerchantInvitationAsync(
        Guid storeId,
        Guid invitationId,
        PlatformAuditActor? actor,
        CancellationToken cancellationToken) =>
        throw new StoreOperationException(
            "LEGACY_MERCHANT_OWNER_INVITATION_DISABLED: Resending legacy Merchant Owner invitations is permanently disabled.",
            isConflict: true);

    public async Task<bool> RevokeMerchantInvitationAsync(
        Guid storeId,
        Guid invitationId,
        PlatformAuditActor? actor,
        CancellationToken cancellationToken)
    {
        var actorUserId = ResolveInteractiveActorOrThrow(actor?.UserId ?? Guid.Empty);
        if (storeId == Guid.Empty || invitationId == Guid.Empty)
        {
            return false;
        }

        await using var tx = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        await StoreLifecycleLockHelper.AcquireTransactionLockAsync(_dbContext, tx, storeId, cancellationToken);

        var lockedStore = await _dbContext.Stores
            .AsNoTracking()
            .Where(s => s.Id == storeId)
            .Select(s => new { s.MerchantAccountId })
            .SingleOrDefaultAsync(cancellationToken);

        if (lockedStore is null)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return false;
        }

        var authError = await MerchantGovernanceAuthorization.AuthorizeMerchantMembershipMutationAsync(
            _dbContext,
            lockedStore.MerchantAccountId,
            actorUserId,
            requiresFoundingOwner: true,
            cancellationToken);
        if (authError.HasValue)
        {
            await tx.RollbackAsync(CancellationToken.None);
            throw new UnauthorizedAccessException(authError.Value.ErrorMessage);
        }

        var invitation = await _dbContext.MerchantInvitations
            .SingleOrDefaultAsync(i => i.Id == invitationId && i.StoreId == storeId, cancellationToken);

        if (invitation is null)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return false;
        }

        if (invitation.Status != MerchantInvitationStatus.Pending)
        {
            await tx.RollbackAsync(CancellationToken.None);
            throw new StoreOperationException(
                $"Cannot revoke invitation in status '{invitation.Status}'.",
                isConflict: true);
        }

        invitation.Revoke(_timeProvider.GetUtcNow());
        await _dbContext.SaveChangesAsync(cancellationToken);

        await _auditLogService.RecordAsync(
            new RecordPlatformAuditLogCommand(
                Action: "MerchantInvitationRevoked",
                Summary: $"Revoked merchant invitation {invitationId} for store {storeId}.",
                ActorUserId: actorUserId,
                ActorEmail: actor?.Email,
                TargetStoreId: storeId,
                TargetStoreSlug: null,
                CorrelationId: actor?.CorrelationId,
                IpAddress: actor?.IpAddress,
                TargetType: PlatformAuditLog.TargetTypeInvitation,
                TargetId: invitation.Id.ToString(),
                Outcome: PlatformAuditLog.OutcomeSucceeded),
            cancellationToken);

        await tx.CommitAsync(cancellationToken);
        return true;
    }

    private Guid ResolveInteractiveActorOrThrow(Guid claimedActorUserId)
    {
        var (actorUserId, error) = MerchantGovernanceAuthorization.ResolveInteractiveActor(
            _currentActorAccessor,
            claimedActorUserId);
        if (error.HasValue || !actorUserId.HasValue)
        {
            throw new UnauthorizedAccessException(
                error?.ErrorMessage ?? "An authenticated merchant actor is required for this operation.");
        }

        return actorUserId.Value;
    }

    private async Task RequireActiveOwnerAsync(
        Guid merchantAccountId,
        Guid actorUserId,
        CancellationToken cancellationToken)
    {
        var authError = await MerchantGovernanceAuthorization.AuthorizeMerchantMembershipMutationAsync(
            _dbContext,
            merchantAccountId,
            actorUserId,
            requiresFoundingOwner: false,
            cancellationToken);
        if (authError.HasValue)
        {
            throw new UnauthorizedAccessException(authError.Value.ErrorMessage);
        }
    }
}
