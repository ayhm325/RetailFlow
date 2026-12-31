using System.Data;
using System.Globalization;
using System.Linq.Expressions;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Encodings.Web;

using Microsoft.AspNetCore.Authentication;

using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using RetailFlow.Application.Identity;
using RetailFlow.Application.Stores;
using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Infrastructure.Identity;

public sealed partial class AuthService
{
    public async Task<Guid?> EnsurePlatformAdminAsync(
        string email,
        string displayName,
        string password,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(password) || password.Length > RetailFlowPasswordHasher.MaxPasswordLength)
        {
            throw new ArgumentException("PlatformAdmin bootstrap password length is invalid.", nameof(password));
        }

        var previousScope = _scopeAccessor.Current;
        _scopeAccessor.SetCurrent(IdentityLookupScope.ForSystemProvisioning());

        try
        {
            await using var tx = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
            try
            {
                // Canonical lock order: L0 IdentityEmail (Exclusive) -> PlatformBootstrap.
                await AppLockResourceFactory.AcquireAsync(
                    _dbContext,
                    tx,
                    AppLockResourceFactory.IdentityEmail(email),
                    AppLockMode.Exclusive,
                    cancellationToken);

                await PlatformAppLockHelper.AcquireTransactionLockAsync(
                    _dbContext,
                    tx,
                    "RetailFlow:PlatformBootstrap",
                    cancellationToken);

                await EnsureSystemRolesSeededAsync();

                var hasPlatformAdmin = await (
                    from userRole in _dbContext.UserRoles.AsNoTracking()
                    join role in _dbContext.Roles.AsNoTracking() on userRole.RoleId equals role.Id
                    where role.NormalizedName == IdentityRoleNames.PlatformAdmin.ToUpperInvariant()
                    select userRole.UserId)
                    .AnyAsync(cancellationToken);

                if (hasPlatformAdmin)
                {
                    await tx.CommitAsync(cancellationToken);
                    return null;
                }

                // ADR-024 Two-way PlatformAdmin exclusivity (Direction 2: existing user -> PlatformAdmin).
                var exclusivity = await IdentityExclusivityGuard.EnsureEmailAvailableForPlatformAdminAsync(
                    _dbContext,
                    email,
                    excludingUserId: null,
                    cancellationToken);
                if (!exclusivity.Succeeded)
                {
                    await tx.RollbackAsync(CancellationToken.None);
                    throw new InvalidOperationException(exclusivity.ErrorMessage ?? "PlatformAdmin email is not globally exclusive.");
                }

                var adminId = Guid.NewGuid();
                var admin = new RetailFlowIdentityUser
                {
                    Id = adminId,
                    UserName = adminId.ToString("N"),
                    Email = email.Trim(),
                    DisplayName = displayName.Trim(),
                    StoreId = null,
                    IdentityCategory = IdentityCategory.PlatformAdmin,
                    IsActive = true,
                    EmailConfirmed = false,
                    CreatedAtUtc = _timeProvider.GetUtcNow(),
                    MfaEnrollmentStatus = MfaEnrollmentStatus.NotEnrolled
                };

                var createResult = await _userManager.CreateAsync(admin, password);
                if (!createResult.Succeeded)
                {
                    if (HasPasswordScreeningUnavailable(createResult))
                    {
                        await tx.RollbackAsync(CancellationToken.None);
                        throw new PasswordScreeningUnavailableException();
                    }

                    throw new InvalidOperationException(BuildSafeIdentityError(createResult));
                }

                var roleResult = await _userManager.AddToRoleAsync(admin, IdentityRoleNames.PlatformAdmin);
                if (!roleResult.Succeeded)
                {
                    throw new InvalidOperationException(BuildSafeIdentityError(roleResult));
                }

                await tx.CommitAsync(cancellationToken);
                return admin.Id;
            }
            catch (DbUpdateException ex) when (ex.InnerException is SqlException sqlEx && (sqlEx.Number == 2601 || sqlEx.Number == 2627))
            {
                _logger.LogInformation("PlatformAdmin already provisioned concurrently; skipping bootstrap.");
                await tx.RollbackAsync(cancellationToken);
                return null;
            }
        }
        finally
        {
            if (previousScope is not null)
            {
                _scopeAccessor.SetCurrent(previousScope);
            }
            else
            {
                _scopeAccessor.Clear();
            }
        }
    }

    // F01B-02: Removed from public IAuthService contract; retained internally for low-level session-revocation tests only.
    // Production callers must use DeactivateMerchantOwnerAsync or DeactivatePlatformAdminAsync.
    internal async Task<bool> DeactivateUserAsync(Guid userId, CancellationToken cancellationToken)
    {
        await using var tx = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        await UserSessionLockHelper.AcquireTransactionLockAsync(_dbContext, tx, userId, cancellationToken);

        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return false;
        }

        user.IsActive = false;
        var updateResult = await _userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return false;
        }

        var stampResult = await _userManager.UpdateSecurityStampAsync(user);
        if (!stampResult.Succeeded)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return false;
        }

        await _dbContext.SessionTickets
            .Where(t => t.UserId == user.Id)
            .ExecuteDeleteAsync(cancellationToken);

        await tx.CommitAsync(cancellationToken);
        return true;
    }

    public async Task<AccountGovernanceStatus> DeactivateMerchantOwnerAsync(
        Guid storeId,
        Guid userId,
        Guid? actorUserId,
        string? actorEmail,
        CancellationToken cancellationToken,
        string? reason = null,
        string? correlationId = null,
        string? ipAddress = null)
    {
        if (storeId == Guid.Empty || userId == Guid.Empty)
        {
            return AccountGovernanceStatus.NotFound;
        }

        // F-01: Require authenticated active PlatformAdmin actor (no untrusted caller-supplied ID).
        var (resolvedActorId, actorError) = MerchantGovernanceAuthorization.ResolvePlatformAdminActor(
            _currentActorAccessor,
            actorUserId);
        if (actorError.HasValue || !resolvedActorId.HasValue)
        {
            return AccountGovernanceStatus.Forbidden;
        }

        actorUserId = resolvedActorId.Value;

        if (actorUserId.Value == userId)
        {
            return AccountGovernanceStatus.SelfDeactivationBlocked;
        }

        var storeRow = await _dbContext.Stores
            .AsNoTracking()
            .Where(s => s.Id == storeId)
            .Select(s => new { s.MerchantAccountId, s.Status, s.Slug })
            .SingleOrDefaultAsync(cancellationToken);

        if (storeRow is null)
        {
            return AccountGovernanceStatus.NotFound;
        }

        await using var tx = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        // Canonical lock order: L2 MerchantAccountOwnerSet -> L4 StoreLifecycle -> L6 UserSession.
        await AppLockResourceFactory.AcquireAsync(
            _dbContext,
            tx,
            AppLockResourceFactory.MerchantAccountOwnerSet(storeRow.MerchantAccountId),
            AppLockMode.Exclusive,
            cancellationToken);
        await StoreLifecycleLockHelper.AcquireTransactionLockAsync(_dbContext, tx, storeId, cancellationToken);
        await UserSessionLockHelper.AcquireTransactionLockAsync(_dbContext, tx, userId, cancellationToken);

        if (!await MerchantGovernanceAuthorization.IsActivePlatformAdminAsync(_dbContext, actorUserId.Value, cancellationToken))
        {
            return AccountGovernanceStatus.Forbidden;
        }

        var target = await _dbContext.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new { u.Id, u.StoreId, u.IsActive })
            .SingleOrDefaultAsync(cancellationToken);

        if (target is null)
        {
            return AccountGovernanceStatus.NotFound;
        }

        var roleNames = await (
            from ur in _dbContext.UserRoles.AsNoTracking()
            join r in _dbContext.Roles.AsNoTracking() on ur.RoleId equals r.Id
            where ur.UserId == userId && r.Name != null
            select r.Name!)
            .ToListAsync(cancellationToken);

        if (roleNames.Contains(IdentityRoleNames.PlatformAdmin, StringComparer.OrdinalIgnoreCase))
        {
            return AccountGovernanceStatus.Forbidden;
        }

        if (target.StoreId != storeId)
        {
            return AccountGovernanceStatus.NotFound;
        }

        if (!roleNames.Contains(IdentityRoleNames.MerchantOwner, StringComparer.OrdinalIgnoreCase))
        {
            return AccountGovernanceStatus.Forbidden;
        }

        // Phase 2.3: Never allow legacy Identity deactivation to invalidate the designated Founding Owner.
        var isFoundingOwner = await (
            from ma in _dbContext.MerchantAccounts.AsNoTracking()
            join mam in _dbContext.MerchantAccountMemberships.AsNoTracking()
                on ma.FoundingOwnerMembershipId equals (Guid?)mam.Id
            where ma.Id == storeRow.MerchantAccountId
                  && ma.FoundingOwnerMembershipId != null
                  && mam.MerchantAccountId == storeRow.MerchantAccountId
                  && mam.UserId == userId
            select mam.Id)
            .AnyAsync(cancellationToken);

        if (isFoundingOwner)
        {
            return AccountGovernanceStatus.FoundingOwnerProtected;
        }

        // ADR-021 D-02: An Active Store must never lose its last active MerchantOwner.
        storeRow = await _dbContext.Stores
            .AsNoTracking()
            .Where(s => s.Id == storeId)
            .Select(s => new { s.MerchantAccountId, s.Status, s.Slug })
            .SingleOrDefaultAsync(cancellationToken);

        if (storeRow is null)
        {
            return AccountGovernanceStatus.NotFound;
        }

        if (target.IsActive && storeRow.Status == StoreStatus.Active)
        {
            var activeOwnerCount = await (
                from u in _dbContext.Users.AsNoTracking()
                join ur in _dbContext.UserRoles.AsNoTracking() on u.Id equals ur.UserId
                join r in _dbContext.Roles.AsNoTracking() on ur.RoleId equals r.Id
                where u.StoreId == storeId
                      && u.IsActive
                      && r.NormalizedName == IdentityRoleNames.MerchantOwner.ToUpperInvariant()
                select u.Id)
                .CountAsync(cancellationToken);

            if (activeOwnerCount <= 1)
            {
                return AccountGovernanceStatus.LastActiveOwnerBlocked;
            }
        }

        var previousScope = _scopeAccessor.Current;
        _scopeAccessor.SetCurrent(IdentityLookupScope.ForStore(storeId));
        try
        {
            var user = await _userManager.FindByIdAsync(userId.ToString());
            if (user is null)
            {
                return AccountGovernanceStatus.NotFound;
            }

            user.IsActive = false;
            var updateResult = await _userManager.UpdateAsync(user);
            if (!updateResult.Succeeded)
            {
                throw new InvalidOperationException(BuildSafeIdentityError(updateResult));
            }

            var stampResult = await _userManager.UpdateSecurityStampAsync(user);
            if (!stampResult.Succeeded)
            {
                throw new InvalidOperationException(BuildSafeIdentityError(stampResult));
            }

            // Store-scoped deactivation revokes only tickets for this store, keeping other stores alive.
            await _dbContext.SessionTickets
                .Where(t => t.UserId == user.Id && t.StoreId == storeId)
                .ExecuteDeleteAsync(cancellationToken);

            var storeSlug = await _dbContext.Stores
                .AsNoTracking()
                .Where(s => s.Id == storeId)
                .Select(s => s.Slug)
                .SingleOrDefaultAsync(cancellationToken);

            await _auditLogService.RecordAsync(
                new RecordPlatformAuditLogCommand(
                    Action: "MerchantOwnerDeactivated",
                    Summary: $"Deactivated merchant owner {userId} for store {storeId}.",
                    ActorUserId: actorUserId,
                    ActorEmail: actorEmail,
                    TargetStoreId: storeId,
                    TargetStoreSlug: storeSlug,
                    Reason: reason,
                    CorrelationId: correlationId,
                    IpAddress: ipAddress,
                    TargetType: PlatformAuditLog.TargetTypeMerchantUser,
                    TargetId: userId.ToString(),
                    Outcome: PlatformAuditLog.OutcomeSucceeded),
                cancellationToken);

            await tx.CommitAsync(cancellationToken);
            return AccountGovernanceStatus.Succeeded;
        }
        finally
        {
            if (previousScope is not null)
            {
                _scopeAccessor.SetCurrent(previousScope);
            }
            else
            {
                _scopeAccessor.Clear();
            }
        }
    }

    public async Task<AccountGovernanceStatus> ReactivateMerchantOwnerAsync(
        Guid storeId,
        Guid userId,
        Guid? actorUserId,
        string? actorEmail,
        CancellationToken cancellationToken,
        string? reason = null,
        string? correlationId = null,
        string? ipAddress = null)
    {
        if (storeId == Guid.Empty || userId == Guid.Empty)
        {
            return AccountGovernanceStatus.NotFound;
        }

        // F-01: Require authenticated active PlatformAdmin actor.
        var (resolvedActorId, actorError) = MerchantGovernanceAuthorization.ResolvePlatformAdminActor(
            _currentActorAccessor,
            actorUserId);
        if (actorError.HasValue || !resolvedActorId.HasValue)
        {
            return AccountGovernanceStatus.Forbidden;
        }

        actorUserId = resolvedActorId.Value;

        await using var tx = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        // Consistent lock ordering: always acquire StoreLifecycle BEFORE UserSession.
        await StoreLifecycleLockHelper.AcquireTransactionLockAsync(_dbContext, tx, storeId, cancellationToken);
        await UserSessionLockHelper.AcquireTransactionLockAsync(_dbContext, tx, userId, cancellationToken);

        if (!await MerchantGovernanceAuthorization.IsActivePlatformAdminAsync(_dbContext, actorUserId.Value, cancellationToken))
        {
            return AccountGovernanceStatus.Forbidden;
        }

        var target = await _dbContext.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new { u.Id, u.StoreId })
            .SingleOrDefaultAsync(cancellationToken);

        if (target is null)
        {
            return AccountGovernanceStatus.NotFound;
        }

        var roleNames = await (
            from ur in _dbContext.UserRoles.AsNoTracking()
            join r in _dbContext.Roles.AsNoTracking() on ur.RoleId equals r.Id
            where ur.UserId == userId && r.Name != null
            select r.Name!)
            .ToListAsync(cancellationToken);

        if (roleNames.Contains(IdentityRoleNames.PlatformAdmin, StringComparer.OrdinalIgnoreCase))
        {
            return AccountGovernanceStatus.Forbidden;
        }

        if (target.StoreId != storeId)
        {
            return AccountGovernanceStatus.NotFound;
        }

        if (!roleNames.Contains(IdentityRoleNames.MerchantOwner, StringComparer.OrdinalIgnoreCase))
        {
            return AccountGovernanceStatus.Forbidden;
        }

        var previousScope = _scopeAccessor.Current;
        _scopeAccessor.SetCurrent(IdentityLookupScope.ForStore(storeId));
        try
        {
            var user = await _userManager.FindByIdAsync(userId.ToString());
            if (user is null)
            {
                return AccountGovernanceStatus.NotFound;
            }

            user.IsActive = true;
            var updateResult = await _userManager.UpdateAsync(user);
            if (!updateResult.Succeeded)
            {
                throw new InvalidOperationException(BuildSafeIdentityError(updateResult));
            }

            var storeSlug = await _dbContext.Stores
                .AsNoTracking()
                .Where(s => s.Id == storeId)
                .Select(s => s.Slug)
                .SingleOrDefaultAsync(cancellationToken);

            await _auditLogService.RecordAsync(
                new RecordPlatformAuditLogCommand(
                    Action: "MerchantOwnerReactivated",
                    Summary: $"Reactivated merchant owner {userId} for store {storeId}.",
                    ActorUserId: actorUserId,
                    ActorEmail: actorEmail,
                    TargetStoreId: storeId,
                    TargetStoreSlug: storeSlug,
                    Reason: reason,
                    CorrelationId: correlationId,
                    IpAddress: ipAddress,
                    TargetType: PlatformAuditLog.TargetTypeMerchantUser,
                    TargetId: userId.ToString(),
                    Outcome: PlatformAuditLog.OutcomeSucceeded),
                cancellationToken);

            await tx.CommitAsync(cancellationToken);
            return AccountGovernanceStatus.Succeeded;
        }
        finally
        {
            if (previousScope is not null)
            {
                _scopeAccessor.SetCurrent(previousScope);
            }
            else
            {
                _scopeAccessor.Clear();
            }
        }
    }

    public async Task<AccountGovernanceStatus> DeactivatePlatformAdminAsync(
        Guid userId,
        Guid? actorUserId,
        string? actorEmail,
        CancellationToken cancellationToken,
        string? reason = null,
        string? correlationId = null,
        string? ipAddress = null)
    {
        if (userId == Guid.Empty)
        {
            return AccountGovernanceStatus.NotFound;
        }

        // F-01: Require authenticated active PlatformAdmin actor.
        var (resolvedActorId, actorError) = MerchantGovernanceAuthorization.ResolvePlatformAdminActor(
            _currentActorAccessor,
            actorUserId);
        if (actorError.HasValue || !resolvedActorId.HasValue)
        {
            return AccountGovernanceStatus.Forbidden;
        }

        actorUserId = resolvedActorId.Value;

        if (actorUserId.Value == userId)
        {
            return AccountGovernanceStatus.SelfDeactivationBlocked;
        }

        await using var tx = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        await PlatformAppLockHelper.AcquireTransactionLockAsync(
            _dbContext,
            tx,
            "RetailFlow:PlatformAdminDeactivate",
            cancellationToken);

        await UserSessionLockHelper.AcquireTransactionLockAsync(_dbContext, tx, userId, cancellationToken);

        if (!await MerchantGovernanceAuthorization.IsActivePlatformAdminAsync(_dbContext, actorUserId.Value, cancellationToken))
        {
            return AccountGovernanceStatus.Forbidden;
        }

        var target = await _dbContext.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new { u.Id, u.StoreId })
            .SingleOrDefaultAsync(cancellationToken);

        if (target is null)
        {
            return AccountGovernanceStatus.NotFound;
        }

        var roleNames = await (
            from ur in _dbContext.UserRoles.AsNoTracking()
            join r in _dbContext.Roles.AsNoTracking() on ur.RoleId equals r.Id
            where ur.UserId == userId && r.Name != null
            select r.Name!)
            .ToListAsync(cancellationToken);

        if (target.StoreId is not null ||
            !roleNames.Contains(IdentityRoleNames.PlatformAdmin, StringComparer.OrdinalIgnoreCase))
        {
            return AccountGovernanceStatus.WrongScopeOrRole;
        }

        var otherActivePlatformAdminCount = await (
            from u in _dbContext.Users.AsNoTracking()
            join ur in _dbContext.UserRoles.AsNoTracking() on u.Id equals ur.UserId
            join r in _dbContext.Roles.AsNoTracking() on ur.RoleId equals r.Id
            where u.Id != userId
                  && u.IsActive
                  && u.StoreId == null
                  && r.NormalizedName == IdentityRoleNames.PlatformAdmin.ToUpperInvariant()
            select u.Id)
            .CountAsync(cancellationToken);

        if (otherActivePlatformAdminCount == 0)
        {
            return AccountGovernanceStatus.LastPlatformAdminBlocked;
        }

        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return AccountGovernanceStatus.NotFound;
        }

        user.IsActive = false;
        var updateResult = await _userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
        {
            throw new InvalidOperationException(BuildSafeIdentityError(updateResult));
        }

        var stampResult = await _userManager.UpdateSecurityStampAsync(user);
        if (!stampResult.Succeeded)
        {
            throw new InvalidOperationException(BuildSafeIdentityError(stampResult));
        }

        await _dbContext.SessionTickets
            .Where(t => t.UserId == user.Id)
            .ExecuteDeleteAsync(cancellationToken);

        await _auditLogService.RecordAsync(
            new RecordPlatformAuditLogCommand(
                Action: "PlatformAdminDeactivated",
                Summary: $"Deactivated platform admin account {userId}.",
                ActorUserId: actorUserId,
                ActorEmail: actorEmail,
                Reason: reason,
                CorrelationId: correlationId,
                IpAddress: ipAddress,
                TargetType: PlatformAuditLog.TargetTypePlatformUser,
                TargetId: userId.ToString(),
                Outcome: PlatformAuditLog.OutcomeSucceeded),
            cancellationToken);

        await tx.CommitAsync(cancellationToken);
        return AccountGovernanceStatus.Succeeded;
    }

    public async Task<AuthenticatedUserDto> AcceptMerchantInvitationAsync(
        Guid storeId,
        AcceptMerchantInvitationCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (storeId == Guid.Empty)
        {
            throw new ArgumentException("StoreId is required.", nameof(storeId));
        }

        var rawToken = command.Token?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(rawToken) || rawToken.Length > 512)
        {
            throw new IdentityOperationException("Invalid or expired invitation token.");
        }

        var displayName = command.DisplayName?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(displayName) || displayName.Length > 150)
        {
            throw new IdentityOperationException("DisplayName is required and cannot exceed 150 characters.");
        }

        if (string.IsNullOrWhiteSpace(command.Password) ||
            command.Password.Length > RetailFlowPasswordHasher.MaxPasswordLength)
        {
            throw new IdentityOperationException("Password length is invalid.");
        }

        var store = await _dbContext.Stores
            .AsNoTracking()
            .Where(s => s.Id == storeId)
            .Select(s => new { s.Id, s.Status })
            .SingleOrDefaultAsync(cancellationToken);

        if (store is null)
        {
            throw new IdentityOperationException("Invalid or expired invitation token.");
        }

        if (store.Status != StoreStatus.Active)
        {
            throw new IdentityOperationException(
                "Invitations cannot be accepted while the store is not Active.",
                isConflict: true);
        }

        var tokenHash = SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(rawToken));
        var invitation = await _dbContext.MerchantInvitations
            .SingleOrDefaultAsync(
                i => i.StoreId == storeId && i.TokenHash == tokenHash,
                cancellationToken);

        if (invitation is null || !CryptographicOperations.FixedTimeEquals(invitation.TokenHash, tokenHash))
        {
            throw new IdentityOperationException("Invalid or expired invitation token.");
        }

        if (invitation.Status != MerchantInvitationStatus.Pending)
        {
            throw new IdentityOperationException(
                "This invitation has already been used or revoked.",
                isConflict: true);
        }

        // ADR-024 (2026-12-30/31 Owner Decision): Single authoritative contract check.
        // Store-scoped auth/accept-invitation permits:
        // 1. StoreScoped (Member, StoreManager) — issued by active Founding Owner.
        // 2. StoreScoped (Member, StoreStaff)   — issued by active StoreManager of that exact StoreId.
        var isStoreManagerInvite = MerchantInvitationPolicy.IsStoreManagerAppointmentContract(
            invitation.InvitationScope,
            invitation.MerchantAccountRole,
            invitation.StoreMembershipRole);
        var isStoreStaffInvite = MerchantInvitationPolicy.IsStoreStaffInvitationContract(
            invitation.InvitationScope,
            invitation.MerchantAccountRole,
            invitation.StoreMembershipRole);

        if (!isStoreManagerInvite && !isStoreStaffInvite)
        {
            throw new IdentityOperationException(
                "This invitation scope or role combination is disabled and cannot be accepted here.",
                isConflict: true);
        }

        var nowUtc = _timeProvider.GetUtcNow();
        // F01B-07: Do NOT persist MarkExpired() before acquiring L2 -> L2b -> L4 locks;
        // expiration is re-read and persisted strictly inside the locked transaction.
        var previousScope = _scopeAccessor.Current;
        _scopeAccessor.SetCurrent(IdentityLookupScope.ForStore(storeId));

        try
        {
            await EnsureSystemRolesSeededAsync();

            var storeAccountId = await _dbContext.Stores
                .AsNoTracking()
                .Where(s => s.Id == storeId)
                .Select(s => (Guid?)s.MerchantAccountId)
                .SingleOrDefaultAsync(cancellationToken);

            var preReadNormalizedEmail = invitation.NormalizedEmail;
            var userId = Guid.NewGuid();
            var user = new RetailFlowIdentityUser
            {
                Id = userId,
                UserName = userId.ToString("N"),
                Email = invitation.IntendedEmail,
                DisplayName = displayName,
                StoreId = storeId,
                IdentityCategory = isStoreStaffInvite
                    ? IdentityCategory.StoreStaff
                    : IdentityCategory.StoreManager,
                IsActive = true,
                EmailConfirmed = true,
                CreatedAtUtc = nowUtc,
                MfaEnrollmentStatus = MfaEnrollmentStatus.NotEnrolled
            };

            await using var tx = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
            try
            {
                // Canonical lock order: L0 IdentityEmail (Exclusive) -> L2 -> L2b -> L4.
                await AppLockResourceFactory.AcquireAsync(
                    _dbContext,
                    tx,
                    AppLockResourceFactory.IdentityEmail(preReadNormalizedEmail),
                    AppLockMode.Exclusive,
                    cancellationToken);

                if (storeAccountId.HasValue)
                {
                    await AppLockResourceFactory.AcquireAsync(
                        _dbContext,
                        tx,
                        AppLockResourceFactory.MerchantAccountOwnerSet(storeAccountId.Value),
                        AppLockMode.Exclusive,
                        cancellationToken);
                    await AppLockResourceFactory.AcquireAsync(
                        _dbContext,
                        tx,
                        AppLockResourceFactory.MerchantAccountUser(storeAccountId.Value, userId),
                        AppLockMode.Exclusive,
                        cancellationToken);
                }

                await StoreLifecycleLockHelper.AcquireTransactionLockAsync(_dbContext, tx, storeId, cancellationToken);
            }
            catch (AppLockAcquisitionException ex)
            {
                await tx.RollbackAsync(CancellationToken.None);
                throw new IdentityOperationException(
                    ex.IsTimeout
                        ? "Could not acquire identity lock in time. Please retry."
                        : "Concurrent identity update detected. Please retry.",
                    isConflict: true);
            }

            var lockedStore = await _dbContext.Stores
                .AsNoTracking()
                .Where(s => s.Id == storeId)
                .Select(s => new { s.Status, s.MerchantAccountId })
                .SingleOrDefaultAsync(cancellationToken);

            if (lockedStore is null || lockedStore.Status != StoreStatus.Active)
            {
                await tx.RollbackAsync(CancellationToken.None);
                throw new IdentityOperationException(
                    "Invitations cannot be accepted while the store is not Active.",
                    isConflict: true);
            }

            await _dbContext.Entry(invitation).ReloadAsync(cancellationToken);
            if (!CryptographicOperations.FixedTimeEquals(invitation.TokenHash, tokenHash))
            {
                await tx.RollbackAsync(CancellationToken.None);
                throw new IdentityOperationException("Invalid or expired invitation token.");
            }

            if (!string.Equals(invitation.NormalizedEmail, preReadNormalizedEmail, StringComparison.Ordinal))
            {
                await tx.RollbackAsync(CancellationToken.None);
                throw new IdentityOperationException("Invitation email changed concurrently. Please retry.", isConflict: true);
            }

            if (invitation.Status != MerchantInvitationStatus.Pending)
            {
                await tx.RollbackAsync(CancellationToken.None);
                throw new IdentityOperationException(
                    "This invitation has already been used or revoked.",
                    isConflict: true);
            }

            var lockedIsManager = MerchantInvitationPolicy.IsStoreManagerAppointmentContract(
                invitation.InvitationScope,
                invitation.MerchantAccountRole,
                invitation.StoreMembershipRole);
            var lockedIsStaff = MerchantInvitationPolicy.IsStoreStaffInvitationContract(
                invitation.InvitationScope,
                invitation.MerchantAccountRole,
                invitation.StoreMembershipRole);

            if (!lockedIsManager && !lockedIsStaff)
            {
                await tx.RollbackAsync(CancellationToken.None);
                throw new IdentityOperationException(
                    "This invitation scope or role combination is disabled and cannot be accepted here.",
                    isConflict: true);
            }

            // ADR-024 Single-Company Exclusivity re-check STRICTLY INSIDE transaction AFTER L0 lock.
            var lockedTargetCategory = lockedIsStaff
                ? IdentityCategory.StoreStaff
                : IdentityCategory.StoreManager;
            var exclusivity = await IdentityExclusivityGuard.EnsureEmailAvailableForMerchantRoleAsync(
                _dbContext,
                invitation.NormalizedEmail,
                lockedStore.MerchantAccountId,
                storeId,
                lockedTargetCategory,
                excludingUserId: null,
                cancellationToken);
            if (!exclusivity.Succeeded)
            {
                await tx.RollbackAsync(CancellationToken.None);
                throw new IdentityOperationException(
                    exclusivity.ErrorMessage ?? "This email cannot accept an invitation for this store.",
                    isConflict: true);
            }

            // Revalidate issuer authority under lock (IA-12 / SS-02):
            // - StoreManager invite: active designated Founding Owner (u.IsActive).
            // - StoreStaff invite:   active StoreManager of that exact StoreId (u.IsActive).
            bool inviterAuthorized;
            if (lockedIsManager)
            {
                inviterAuthorized = await (
                    from ma in _dbContext.MerchantAccounts.AsNoTracking()
                    join mam in _dbContext.MerchantAccountMemberships.AsNoTracking()
                        on ma.FoundingOwnerMembershipId equals (Guid?)mam.Id
                    join u in _dbContext.Users.AsNoTracking() on mam.UserId equals u.Id
                    where ma.Id == lockedStore.MerchantAccountId
                          && ma.FoundingOwnerMembershipId != null
                          && mam.MerchantAccountId == lockedStore.MerchantAccountId
                          && mam.UserId == invitation.InvitedByUserId
                          && mam.Role == MerchantAccountMembershipRole.Owner
                          && mam.Status == MembershipStatus.Active
                          && u.IsActive
                    select mam.Id)
                    .AnyAsync(cancellationToken);
            }
            else
            {
                inviterAuthorized = await (
                    from sm in _dbContext.StoreMemberships.AsNoTracking()
                    join mam in _dbContext.MerchantAccountMemberships.AsNoTracking()
                        on sm.MerchantAccountMembershipId equals mam.Id
                    join u in _dbContext.Users.AsNoTracking() on mam.UserId equals u.Id
                    where sm.StoreId == storeId
                          && sm.MerchantAccountId == lockedStore.MerchantAccountId
                          && sm.Role == StoreMembershipRole.StoreManager
                          && sm.Status == MembershipStatus.Active
                          && mam.Status == MembershipStatus.Active
                          && mam.UserId == invitation.InvitedByUserId
                          && u.IsActive
                    select sm.Id)
                    .AnyAsync(cancellationToken);
            }

            if (!inviterAuthorized)
            {
                invitation.Revoke(_timeProvider.GetUtcNow());
                await _dbContext.SaveChangesAsync(cancellationToken);
                await tx.CommitAsync(cancellationToken);
                throw new IdentityOperationException(
                    lockedIsManager
                        ? "This invitation was revoked because the issuer does not have active Founding Owner authority."
                        : "This invitation was revoked because the issuer does not have active StoreManager authority.",
                    isConflict: true);
            }

            nowUtc = _timeProvider.GetUtcNow();
            if (invitation.ExpiresAtUtc <= nowUtc)
            {
                invitation.MarkExpired();
                await _dbContext.SaveChangesAsync(cancellationToken);
                await tx.CommitAsync(cancellationToken);
                throw new IdentityOperationException("This invitation has expired.");
            }

            var createResult = await _userManager.CreateAsync(user, command.Password);
            if (!createResult.Succeeded)
            {
                await tx.RollbackAsync(CancellationToken.None);
                if (HasPasswordScreeningUnavailable(createResult))
                {
                    throw new PasswordScreeningUnavailableException();
                }

                throw BuildIdentityOperationException(createResult);
            }

            var roleResult = await _userManager.AddToRoleAsync(user, IdentityRoleNames.MerchantOwner);
            if (!roleResult.Succeeded)
            {
                await tx.RollbackAsync(CancellationToken.None);
                throw BuildIdentityOperationException(roleResult);
            }

            var invitedStoreId = invitation.StoreId
                ?? throw new InvalidOperationException($"Invitation '{invitation.Id}' is missing StoreId.");
            var merchantAccountId = await _dbContext.Stores
                .AsNoTracking()
                .Where(s => s.Id == invitedStoreId)
                .Select(s => (Guid?)s.MerchantAccountId)
                .SingleOrDefaultAsync(cancellationToken);
            if (!merchantAccountId.HasValue)
            {
                await tx.RollbackAsync(CancellationToken.None);
                throw new InvalidOperationException($"Store '{invitedStoreId}' was not found.");
            }

            // SS-02: Only StoreManager appointment invitations atomically replace previous active StoreManagers.
            // StoreStaff invitations MUST NEVER revoke an existing StoreManager or sibling StoreStaff membership.
            if (lockedIsManager)
            {
                // Lock all active StoreManager memberships to be atomically replaced (ascending GUID order, L5 Exclusive).
                var previousManagers = await _dbContext.StoreMemberships
                    .Where(sm =>
                        sm.StoreId == invitedStoreId &&
                        sm.MerchantAccountId == merchantAccountId.Value &&
                        sm.Role == StoreMembershipRole.StoreManager &&
                        sm.Status == MembershipStatus.Active)
                    .OrderBy(sm => sm.Id)
                    .ToListAsync(cancellationToken);

                foreach (var previousManager in previousManagers)
                {
                    await AppLockResourceFactory.AcquireAsync(
                        _dbContext,
                        tx,
                        AppLockResourceFactory.StoreMembership(previousManager.Id),
                        AppLockMode.Exclusive,
                        cancellationToken);
                }

                foreach (var previousManager in previousManagers)
                {
                    await _dbContext.Entry(previousManager).ReloadAsync(cancellationToken);
                    if (previousManager.Status == MembershipStatus.Active &&
                        previousManager.Role == StoreMembershipRole.StoreManager)
                    {
                        previousManager.Revoke("ReplacedByAcceptedStoreManagerInvitation", nowUtc);
                        _dbContext.MembershipAuditLogs.Add(MembershipAuditLog.Create(
                            id: Guid.NewGuid(),
                            merchantAccountId: merchantAccountId.Value,
                            storeId: invitedStoreId,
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
                }

                if (previousManagers.Count > 0)
                {
                    await _dbContext.SaveChangesAsync(cancellationToken);
                }
            }

            // H-02 / F01B-09: Provision MerchantAccountMembership using the invitation's validated role
            // (Member for StoreManager appointment — NEVER Owner!).
            var accountMembershipResult = await _merchantMembershipProvisioning
                .CreateForSystemProvisioningWithinLockedTransactionAsync(
                    tx.TransactionId,
                    merchantAccountId.Value,
                    user.Id,
                    invitation.MerchantAccountRole!.Value,
                    invitation.InvitedByUserId,
                    reason: "InvitationAccepted",
                    cancellationToken);
            if (!accountMembershipResult.Succeeded)
            {
                await tx.RollbackAsync(CancellationToken.None);
                throw new InvalidOperationException(
                    $"Failed to provision MerchantAccountMembership ({accountMembershipResult.ErrorCode}): {accountMembershipResult.ErrorMessage}");
            }

            var lockedScope = new LockedStoreMembershipScope(
                MerchantAccountMembershipId: accountMembershipResult.Value!.Id,
                StoreId: invitedStoreId,
                StoreMembershipId: null,
                TransactionId: tx.TransactionId);

            var storeMembershipResult = await _storeMembershipProvisioning
                .AssignForSystemProvisioningWithinLockedTransactionAsync(
                    lockedScope,
                    merchantAccountId.Value,
                    invitedStoreId,
                    accountMembershipResult.Value!.Id,
                    invitation.StoreMembershipRole!.Value,
                    invitation.InvitedByUserId,
                    reason: "InvitationAccepted",
                    cancellationToken);
            if (!storeMembershipResult.Succeeded)
            {
                await tx.RollbackAsync(CancellationToken.None);
                throw new InvalidOperationException(
                    $"Failed to provision StoreMembership ({storeMembershipResult.ErrorCode}): {storeMembershipResult.ErrorMessage}");
            }

            await _dbContext.Entry(invitation).ReloadAsync(cancellationToken);
            if (invitation.Status != MerchantInvitationStatus.Pending)
            {
                await tx.RollbackAsync(CancellationToken.None);
                throw new IdentityOperationException(
                    "This invitation has already been accepted or modified concurrently.",
                    isConflict: true);
            }

            invitation.Accept(user.Id, nowUtc);
            try
            {
                await _dbContext.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                await tx.RollbackAsync(CancellationToken.None);
                throw new IdentityOperationException(
                    "This invitation has already been accepted or modified concurrently.",
                    isConflict: true);
            }

            await tx.CommitAsync(cancellationToken);

            return new AuthenticatedUserDto(
                user.Id,
                user.StoreId,
                user.Email!,
                user.DisplayName,
                AppRole.MerchantOwner);
        }
        finally
        {
            if (previousScope is not null)
            {
                _scopeAccessor.SetCurrent(previousScope);
            }
            else
            {
                _scopeAccessor.Clear();
            }
        }
    }

    private static readonly TimeSpan MfaChallengeLifetime = TimeSpan.FromMinutes(10);
}
