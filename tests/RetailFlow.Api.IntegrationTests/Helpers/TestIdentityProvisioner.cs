using System.Data;

using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using RetailFlow.Application.Identity;
using RetailFlow.Application.Stores;
using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Identity;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Api.IntegrationTests.Helpers;

/// <summary>
/// Test-only identity fixture provisioner replacing the retired <c>IAuthService.CreateMerchantOwnerAsync</c>.
/// Never registered in production DI and never referenced from <c>src/</c>.
/// Still enforces L0 IdentityEmail locking and <see cref="IdentityExclusivityGuard"/>.
/// </summary>
internal static class TestIdentityProvisioner
{
    public static Task<AuthenticatedUserDto> CreateMerchantOwnerAsync(
        IServiceProvider services,
        Guid storeId,
        CreateMerchantUserCommand command,
        CancellationToken cancellationToken = default) =>
        CreateMerchantOwnerAsync(services, storeId, command, actor: null, cancellationToken);

    public static async Task<AuthenticatedUserDto> CreateMerchantOwnerAsync(
        IServiceProvider services,
        Guid storeId,
        CreateMerchantUserCommand command,
        PlatformAuditActor? actor,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(command);

        if (storeId == Guid.Empty)
        {
            throw new ArgumentException("StoreId is required.", nameof(storeId));
        }

        if (string.IsNullOrWhiteSpace(command.Password) ||
            command.Password.Length > RetailFlowPasswordHasher.MaxPasswordLength)
        {
            throw new IdentityOperationException("Password length is invalid.");
        }

        var dbContext = services.GetRequiredService<RetailFlowDbContext>();
        var userManager = services.GetRequiredService<UserManager<RetailFlowIdentityUser>>();
        var roleManager = services.GetRequiredService<RoleManager<RetailFlowIdentityRole>>();
        var scopeAccessor = services.GetRequiredService<IIdentityLookupScopeAccessor>();
        var timeProvider = services.GetRequiredService<TimeProvider>();
        var auditLogService = services.GetService<IPlatformAuditLogService>();

        var merchantMembershipProvisioning =
            services.GetRequiredService<IMerchantMembershipService>() as IMerchantMembershipSystemProvisioning
            ?? new MerchantMembershipService(dbContext, timeProvider);
        var storeMembershipProvisioning =
            services.GetRequiredService<IStoreMembershipService>() as IStoreMembershipSystemProvisioning
            ?? new StoreMembershipService(dbContext, timeProvider);

        var previousScope = scopeAccessor.Current;
        scopeAccessor.SetCurrent(IdentityLookupScope.ForStore(storeId));

        try
        {
            foreach (var roleName in new[] { IdentityRoleNames.Customer, IdentityRoleNames.MerchantOwner, IdentityRoleNames.PlatformAdmin })
            {
                if (!await roleManager.RoleExistsAsync(roleName))
                {
                    await roleManager.CreateAsync(new RetailFlowIdentityRole
                    {
                        Id = Guid.NewGuid(),
                        Name = roleName
                    });
                }
            }

            var trimmedEmail = command.Email?.Trim() ?? string.Empty;
            var normalizedEmail = trimmedEmail.ToUpperInvariant();
            var userId = Guid.NewGuid();
            var user = new RetailFlowIdentityUser
            {
                Id = userId,
                UserName = userId.ToString("N"),
                Email = trimmedEmail,
                DisplayName = command.DisplayName?.Trim() ?? string.Empty,
                StoreId = storeId,
                IdentityCategory = IdentityCategory.StoreManager,
                IsActive = true,
                EmailConfirmed = false,
                CreatedAtUtc = timeProvider.GetUtcNow(),
                MfaEnrollmentStatus = MfaEnrollmentStatus.NotEnrolled
            };

            await using var tx = await dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
            if (!string.IsNullOrWhiteSpace(normalizedEmail))
            {
                await AppLockResourceFactory.AcquireAsync(
                    dbContext,
                    tx,
                    AppLockResourceFactory.IdentityEmail(normalizedEmail),
                    AppLockMode.Exclusive,
                    cancellationToken);
            }

            var merchantAccountId = await dbContext.Stores
                .AsNoTracking()
                .Where(s => s.Id == storeId)
                .Select(s => (Guid?)s.MerchantAccountId)
                .SingleOrDefaultAsync(cancellationToken)
                ?? throw new InvalidOperationException($"Store '{storeId}' was not found.");

            var exclusivity = await IdentityExclusivityGuard.EnsureEmailAvailableForMerchantRoleAsync(
                dbContext,
                normalizedEmail,
                merchantAccountId,
                storeId,
                IdentityCategory.StoreManager,
                excludingUserId: null,
                cancellationToken);
            if (!exclusivity.Succeeded)
            {
                await tx.RollbackAsync(CancellationToken.None);
                throw new IdentityOperationException(
                    exclusivity.ErrorMessage ?? "Email conflicts with an existing identity.",
                    isConflict: true);
            }

            var createResult = await userManager.CreateAsync(user, command.Password);
            if (!createResult.Succeeded)
            {
                if (createResult.Errors.Any(e => string.Equals(e.Code, "PasswordScreeningUnavailable", StringComparison.Ordinal)))
                {
                    await tx.RollbackAsync(CancellationToken.None);
                    throw new PasswordScreeningUnavailableException();
                }

                await tx.RollbackAsync(CancellationToken.None);
                throw new IdentityOperationException(
                    string.Join("; ", createResult.Errors.Select(e => e.Description)));
            }

            var roleResult = await userManager.AddToRoleAsync(user, IdentityRoleNames.MerchantOwner);
            if (!roleResult.Succeeded)
            {
                await tx.RollbackAsync(CancellationToken.None);
                throw new IdentityOperationException(
                    string.Join("; ", roleResult.Errors.Select(e => e.Description)));
            }

            // StoreManager identity receives Member parent membership (never FoundingOwner Owner role),
            // preserving MembershipAuditLog attribution via CreateForSystemProvisioningAsync.
            var accountMembershipResult = await merchantMembershipProvisioning.CreateForSystemProvisioningAsync(
                merchantAccountId,
                user.Id,
                MerchantAccountMembershipRole.Member,
                actor?.UserId,
                reason: null,
                cancellationToken);
            if (!accountMembershipResult.Succeeded)
            {
                await tx.RollbackAsync(CancellationToken.None);
                throw new InvalidOperationException(
                    $"Failed to provision MerchantAccountMembership ({accountMembershipResult.ErrorCode}): {accountMembershipResult.ErrorMessage}");
            }

            var storeMembershipResult = await storeMembershipProvisioning.AssignForSystemProvisioningAsync(
                merchantAccountId,
                storeId,
                accountMembershipResult.Value!.Id,
                StoreMembershipRole.StoreManager,
                actor?.UserId,
                reason: null,
                cancellationToken);
            if (!storeMembershipResult.Succeeded)
            {
                await tx.RollbackAsync(CancellationToken.None);
                throw new InvalidOperationException(
                    $"Failed to provision StoreMembership ({storeMembershipResult.ErrorCode}): {storeMembershipResult.ErrorMessage}");
            }

            if (auditLogService is not null)
            {
                await auditLogService.RecordAsync(
                    new RecordPlatformAuditLogCommand(
                        Action: "LegacyMerchantOwnerCreated",
                        Summary: $"Created test merchant owner {user.Id} for store {storeId}.",
                        ActorUserId: actor?.UserId,
                        ActorEmail: actor?.Email,
                        TargetStoreId: storeId,
                        TargetStoreSlug: null,
                        CorrelationId: actor?.CorrelationId,
                        IpAddress: actor?.IpAddress,
                        TargetType: PlatformAuditLog.TargetTypeMerchantUser,
                        TargetId: storeId.ToString(),
                        Outcome: PlatformAuditLog.OutcomeSucceeded),
                    cancellationToken);
            }

            await tx.CommitAsync(cancellationToken);

            return new AuthenticatedUserDto(user.Id, user.StoreId, user.Email!, user.DisplayName, AppRole.MerchantOwner);
        }
        finally
        {
            if (previousScope is not null)
            {
                scopeAccessor.SetCurrent(previousScope);
            }
            else
            {
                scopeAccessor.Clear();
            }
        }
    }

    /// <summary>
    /// Seeds a designated FoundingOwner user + MerchantAccountMembership directly for integration tests
    /// without bypassing <c>ScopedUserStore.CreateAsync</c>'s block on creating FoundingOwner inside Company scope.
    /// </summary>
    public static async Task<(Guid UserId, Guid MembershipId)> SeedDesignatedFoundingOwnerAsync(
        IServiceProvider services,
        MerchantAccount account,
        string email,
        string displayName,
        string password,
        bool emailConfirmed = true,
        bool isActive = true,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(account);

        var db = services.GetRequiredService<RetailFlowDbContext>();
        var roleManager = services.GetRequiredService<RoleManager<RetailFlowIdentityRole>>();
        var hasher = services.GetRequiredService<IPasswordHasher<RetailFlowIdentityUser>>();
        var now = DateTimeOffset.UtcNow;

        if (!await roleManager.RoleExistsAsync(IdentityRoleNames.MerchantOwner))
        {
            await roleManager.CreateAsync(new RetailFlowIdentityRole
            {
                Id = RetailFlowIdentityRole.GetSystemRoleId(AppRole.MerchantOwner),
                Name = IdentityRoleNames.MerchantOwner,
                NormalizedName = IdentityRoleNames.MerchantOwner.ToUpperInvariant()
            });
        }

        var roleId = await db.Roles
            .AsNoTracking()
            .Where(r => r.NormalizedName == IdentityRoleNames.MerchantOwner.ToUpperInvariant())
            .Select(r => r.Id)
            .SingleAsync(cancellationToken);

        var userId = Guid.NewGuid();
        var trimmedEmail = email.Trim();
        var user = new RetailFlowIdentityUser
        {
            Id = userId,
            UserName = userId.ToString("N"),
            NormalizedUserName = userId.ToString("N").ToUpperInvariant(),
            Email = trimmedEmail,
            NormalizedEmail = trimmedEmail.ToUpperInvariant(),
            DisplayName = displayName,
            StoreId = null,
            IdentityCategory = IdentityCategory.FoundingOwner,
            IsActive = isActive,
            EmailConfirmed = emailConfirmed,
            SecurityStamp = Guid.NewGuid().ToString("N"),
            ConcurrencyStamp = Guid.NewGuid().ToString(),
            CreatedAtUtc = now,
            MfaEnrollmentStatus = MfaEnrollmentStatus.NotEnrolled
        };
        user.PasswordHash = hasher.HashPassword(user, password);

        db.Users.Add(user);
        db.UserRoles.Add(new IdentityUserRole<Guid>
        {
            UserId = userId,
            RoleId = roleId
        });

        if (account.FoundingOwnerMembershipId.HasValue)
        {
            throw new InvalidOperationException(
                $"Cannot seed a second FoundingOwner on MerchantAccount '{account.Id}': FoundingOwnerMembershipId is already '{account.FoundingOwnerMembershipId.Value}'.");
        }

        var mam = MerchantAccountMembership.CreateInitialFoundingOwner(
            Guid.NewGuid(),
            account.Id,
            userId,
            now);
        db.MerchantAccountMemberships.Add(mam);
        await db.SaveChangesAsync(cancellationToken);

        account.DesignateInitialFoundingOwner(mam);
        await db.SaveChangesAsync(cancellationToken);

        return (userId, mam.Id);
    }
}
