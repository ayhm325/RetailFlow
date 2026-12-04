using System.Net;
using System.Net.Http.Json;

using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

using RetailFlow.Application.Identity;
using RetailFlow.Infrastructure.Identity;

namespace RetailFlow.Api.IntegrationTests;

internal static class TestAuthRegistrationHelper
{
    public static async Task<AuthenticatedUserDto> RegisterConfirmAndLoginCustomerAsync(
        CatalogSqlTestFixture fixture,
        HttpClient client,
        string storeSlug,
        string email,
        string displayName,
        string password)
    {
        Guid storeId;
        await using (var db = fixture.CreateDbContext())
        {
            storeId = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.SingleAsync(
                db.Stores.Where(s => s.Slug == storeSlug).Select(s => s.Id));
        }

        return await RegisterConfirmAndLoginCustomerAsync(
            fixture,
            client,
            storeSlug,
            storeId,
            email,
            displayName,
            password);
    }

    public static async Task<AuthenticatedUserDto> RegisterConfirmAndLoginCustomerAsync(
        CatalogSqlTestFixture fixture,
        HttpClient client,
        string storeSlug,
        Guid storeId,
        string email,
        string displayName,
        string password)
    {
        using var scope = fixture.CreateAsyncScope();
        return await RegisterConfirmAndLoginCustomerAsync(
            scope.ServiceProvider,
            client,
            storeSlug,
            storeId,
            email,
            displayName,
            password);
    }

    public static async Task<AuthenticatedUserDto> RegisterConfirmAndLoginCustomerAsync(
        IServiceProvider rootServices,
        HttpClient client,
        string storeSlug,
        Guid storeId,
        string email,
        string displayName,
        string password)
    {
        using var regResp = await client.PostAsJsonAsync(
            $"/api/stores/{storeSlug}/auth/register",
            new RegisterCustomerCommand(email, displayName, password));
        Assert.Equal(HttpStatusCode.OK, regResp.StatusCode);

        await ConfirmEmailByAddressAsync(rootServices, storeId, email);

        using var loginResp = await client.PostAsJsonAsync(
            $"/api/stores/{storeSlug}/auth/login",
            new LoginCommand(email, password));
        Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);

        var dto = await loginResp.Content.ReadFromJsonAsync<AuthenticatedUserDto>();
        Assert.NotNull(dto);
        return dto!;
    }

    public static async Task ConfirmEmailByAddressAsync(
        IServiceProvider rootServices,
        Guid? storeId,
        string email)
    {
        await using var scope = rootServices.CreateAsyncScope();
        var scopeAccessor = scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>();
        scopeAccessor.SetCurrent(storeId.HasValue
            ? IdentityLookupScope.ForStore(storeId.Value)
            : IdentityLookupScope.ForPlatform());

        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<RetailFlowIdentityUser>>();
        var user = await userManager.FindByEmailAsync(email.Trim());
        Assert.NotNull(user);

        if (!user!.EmailConfirmed)
        {
            var token = await userManager.GenerateEmailConfirmationTokenAsync(user);
            var confirmResult = await userManager.ConfirmEmailAsync(user, token);
            Assert.True(confirmResult.Succeeded);
        }
    }
}
