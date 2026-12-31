using System.ComponentModel.DataAnnotations;

using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace RetailFlow.Infrastructure.Identity;

/// <summary>
/// Validates user email format and enforces tenant-scoped email uniqueness (StoreId + NormalizedEmail, or StoreId IS NULL + NormalizedEmail)
/// instead of Identity's default global email uniqueness.
/// </summary>
public sealed class RetailFlowUserValidator : IUserValidator<RetailFlowIdentityUser>
{
    private static readonly EmailAddressAttribute EmailValidator = new();

    public async Task<IdentityResult> ValidateAsync(
        UserManager<RetailFlowIdentityUser> manager,
        RetailFlowIdentityUser user)
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentNullException.ThrowIfNull(user);

        var errors = new List<IdentityError>();
        var describer = manager.ErrorDescriber;

        var email = await manager.GetEmailAsync(user);
        if (string.IsNullOrWhiteSpace(email) || !EmailValidator.IsValid(email))
        {
            errors.Add(describer.InvalidEmail(email));
        }
        else
        {
            var normalizedEmail = manager.NormalizeEmail(email);
            // manager.Users is already scoped by ScopedUserStore to the active StoreId, Company, or Platform scope.
            // ADR-024 Multiple Scoped Identities: enforce uniqueness per (StoreId, IdentityCategory, NormalizedEmail),
            // allowing Customer + StoreManager (or Customer + StoreStaff) in the same store as separate UserIds,
            // while forbidding StoreManager + StoreStaff dual identities with the same email in the same store.
            var duplicate = await manager.Users
                .AsNoTracking()
                .AnyAsync(u =>
                    u.NormalizedEmail == normalizedEmail &&
                    u.Id != user.Id &&
                    (u.IdentityCategory == user.IdentityCategory ||
                     (user.IdentityCategory == RetailFlow.Domain.Identity.IdentityCategory.StoreManager &&
                      u.IdentityCategory == RetailFlow.Domain.Identity.IdentityCategory.StoreStaff) ||
                     (user.IdentityCategory == RetailFlow.Domain.Identity.IdentityCategory.StoreStaff &&
                      u.IdentityCategory == RetailFlow.Domain.Identity.IdentityCategory.StoreManager)));

            if (duplicate)
            {
                errors.Add(describer.DuplicateEmail(email));
            }
        }

        if (string.IsNullOrWhiteSpace(user.DisplayName) || user.DisplayName.Length > 150)
        {
            errors.Add(new IdentityError
            {
                Code = "InvalidDisplayName",
                Description = "Display name is required and must not exceed 150 characters."
            });
        }

        return errors.Count == 0 ? IdentityResult.Success : IdentityResult.Failed([.. errors]);
    }
}
