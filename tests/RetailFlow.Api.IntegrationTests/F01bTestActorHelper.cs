using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

using RetailFlow.Application.Identity;
using RetailFlow.Domain.Identity;
using RetailFlow.Infrastructure.Identity;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Api.IntegrationTests;

internal static class F01bTestActorHelper
{
    public static TestCurrentActorAccessor ForPlatformAdmin(Guid userId, Guid? homeStoreId = null) =>
        new(new AuthenticatedActor(userId, ActorKind.PlatformAdmin, homeStoreId));

    public static TestCurrentActorAccessor ForInteractiveUser(Guid userId, Guid? homeStoreId = null) =>
        new(new AuthenticatedActor(userId, ActorKind.InteractiveUser, homeStoreId));

    public static async Task<Guid> EnsureActivePlatformAdminAsync(
        RetailFlowDbContext db,
        Guid? userId = null,
        string? email = null,
        CancellationToken cancellationToken = default)
    {
        var adminId = userId ?? Guid.NewGuid();
        var adminEmail = email ?? $"pa-{adminId:N}@retailflow.test";

        var role = await db.Roles
            .FirstOrDefaultAsync(r => r.NormalizedName == IdentityRoleNames.PlatformAdmin.ToUpperInvariant(), cancellationToken);
        if (role is null)
        {
            role = new RetailFlowIdentityRole
            {
                Id = Guid.NewGuid(),
                Name = IdentityRoleNames.PlatformAdmin,
                NormalizedName = IdentityRoleNames.PlatformAdmin.ToUpperInvariant(),
                ConcurrencyStamp = Guid.NewGuid().ToString("N")
            };
            db.Roles.Add(role);
            await db.SaveChangesAsync(cancellationToken);
        }

        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == adminId, cancellationToken);
        if (user is null)
        {
            user = new RetailFlowIdentityUser
            {
                Id = adminId,
                UserName = adminId.ToString("N"),
                NormalizedUserName = adminId.ToString("N").ToUpperInvariant(),
                Email = adminEmail,
                NormalizedEmail = adminEmail.ToUpperInvariant(),
                DisplayName = "Test Platform Admin",
                StoreId = null,
                IdentityCategory = IdentityCategory.PlatformAdmin,
                IsActive = true,
                EmailConfirmed = true,
                CreatedAtUtc = DateTimeOffset.UtcNow,
                SecurityStamp = Guid.NewGuid().ToString("N"),
                ConcurrencyStamp = Guid.NewGuid().ToString("N")
            };
            db.Users.Add(user);
            await db.SaveChangesAsync(cancellationToken);
        }

        var hasRole = await db.UserRoles
            .AnyAsync(ur => ur.UserId == adminId && ur.RoleId == role.Id, cancellationToken);
        if (!hasRole)
        {
            db.UserRoles.Add(new IdentityUserRole<Guid>
            {
                UserId = adminId,
                RoleId = role.Id
            });
            await db.SaveChangesAsync(cancellationToken);
        }

        return adminId;
    }

    public static async Task<RetailFlow.Infrastructure.Stores.PlatformStoreService> CreateAuthenticatedPlatformStoreServiceAsync(
        IServiceProvider serviceProvider,
        CancellationToken cancellationToken = default)
    {
        var db = Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<RetailFlowDbContext>(serviceProvider);
        var adminId = await EnsureActivePlatformAdminAsync(db, cancellationToken: cancellationToken);
        var dataProtection = Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<Microsoft.AspNetCore.DataProtection.IDataProtectionProvider>(serviceProvider);
        var auditLog = Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<RetailFlow.Application.Stores.IPlatformAuditLogService>(serviceProvider);
        var timeProvider = Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetService<TimeProvider>(serviceProvider) ?? TimeProvider.System;
        return new RetailFlow.Infrastructure.Stores.PlatformStoreService(
            db,
            dataProtection,
            auditLog,
            ForPlatformAdmin(adminId),
            timeProvider);
    }
}
