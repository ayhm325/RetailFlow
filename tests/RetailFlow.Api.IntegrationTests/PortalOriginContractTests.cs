using System.Security.Claims;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

using RetailFlow.Api.Auth;
using RetailFlow.Domain.Identity;
using RetailFlow.Infrastructure.Identity;

namespace RetailFlow.Api.IntegrationTests;

public sealed class PortalOriginContractTests
{
    private static PortalOriginsOptions CreateOrigins() => new()
    {
        Platform = "platform.retailflow.test",
        Company = "company.retailflow.test",
        Merchant = "merchant.retailflow.test",
        Storefront = "storefront.retailflow.test"
    };

    [Theory]
    [InlineData(IdentityCategory.PlatformAdmin, "platform")]
    [InlineData(IdentityCategory.FoundingOwner, "company")]
    [InlineData(IdentityCategory.StoreManager, "merchant")]
    [InlineData(IdentityCategory.StoreStaff, "merchant")]
    [InlineData(IdentityCategory.Customer, "storefront")]
    public void IdentityCategory_MapsToExactlyOnePortal(IdentityCategory category, string expected)
    {
        Assert.Equal(expected, IdentityPortalClaim.For(category));
        Assert.Equal(expected, PortalOriginContract.ClaimValue(PortalOriginContract.For(category)));
    }

    [Fact]
    public void PortalOriginsOptionsValidator_RequiresFourUniqueExactHostsAndAllowedHostEntries()
    {
        var environment = new TestHostEnvironment("Production");
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["AllowedHosts"] = "platform.retailflow.test;company.retailflow.test;merchant.retailflow.test;storefront.retailflow.test"
            })
            .Build();
        var validator = new PortalOriginsOptionsValidator(environment, configuration);

        Assert.True(validator.Validate(null, CreateOrigins()).Succeeded);

        var duplicate = CreateOrigins();
        duplicate.Merchant = duplicate.Company;
        Assert.True(validator.Validate(null, duplicate).Failed);

        var invalid = CreateOrigins();
        invalid.Storefront = "*.retailflow.test";
        Assert.True(validator.Validate(null, invalid).Failed);

        var extraAllowedHost = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["AllowedHosts"] = "platform.retailflow.test;company.retailflow.test;merchant.retailflow.test;storefront.retailflow.test;extra.retailflow.test"
            })
            .Build();
        Assert.True(new PortalOriginsOptionsValidator(environment, extraAllowedHost).Validate(null, CreateOrigins()).Failed);

        var wrongLabel = CreateOrigins();
        wrongLabel.Merchant = "team.retailflow.test";
        Assert.True(validator.Validate(null, wrongLabel).Failed);
    }

    [Theory]
    [InlineData("unknown.retailflow.test")]
    [InlineData("company.retailflow.test")]
    public async Task PortalHostBoundary_RejectsUnknownOrWrongPortalHost(string host)
    {
        var nextCalled = false;
        var context = new DefaultHttpContext();
        context.Request.Host = new HostString(host);
        context.SetEndpoint(new Endpoint(
            _ => Task.CompletedTask,
            new EndpointMetadataCollection(new PortalKindMetadata(PortalKind.Merchant)),
            "MerchantEndpoint"));

        var middleware = new PortalHostBoundaryMiddleware(
            _ =>
            {
                nextCalled = true;
                return Task.CompletedTask;
            },
            Options.Create(CreateOrigins()),
            new TestHostEnvironment("Production"));

        await middleware.InvokeAsync(context);

        Assert.Equal(StatusCodes.Status421MisdirectedRequest, context.Response.StatusCode);
        Assert.False(nextCalled);
        Assert.Equal("no-store", context.Response.Headers.CacheControl);
    }

    [Fact]
    public async Task PortalKindAuthorizationHandler_RejectsClaimForDifferentPortal()
    {
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Host = new HostString("merchant.retailflow.test");
        httpContext.SetEndpoint(new Endpoint(
            _ => Task.CompletedTask,
            new EndpointMetadataCollection(new PortalKindMetadata(PortalKind.Merchant)),
            "MerchantEndpoint"));

        var principal = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(IdentityPortalClaim.ClaimType, "company")
        ], "test"));

        var requirement = new PortalKindRequirement();
        var authorizationContext = new AuthorizationHandlerContext([requirement], principal, httpContext);
        var handler = new PortalKindAuthorizationHandler(
            new HttpContextAccessor { HttpContext = httpContext },
            Options.Create(CreateOrigins()),
            new TestHostEnvironment("Production"));

        await ((IAuthorizationHandler)handler).HandleAsync(authorizationContext);

        Assert.False(authorizationContext.HasSucceeded);
    }

    [Fact]
    public async Task PortalKindAuthorizationHandler_RejectsCompanyClaimOnPlatformHost()
    {
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Host = new HostString("platform.retailflow.test");
        httpContext.SetEndpoint(new Endpoint(
            _ => Task.CompletedTask,
            new EndpointMetadataCollection(new PortalKindMetadata(PortalKind.Platform)),
            "PlatformEndpoint"));

        var principal = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(IdentityPortalClaim.ClaimType, "company")
        ], "test"));

        var requirement = new PortalKindRequirement();
        var authorizationContext = new AuthorizationHandlerContext([requirement], principal, httpContext);
        var handler = new PortalKindAuthorizationHandler(
            new HttpContextAccessor { HttpContext = httpContext },
            Options.Create(CreateOrigins()),
            new TestHostEnvironment("Production"));

        await ((IAuthorizationHandler)handler).HandleAsync(authorizationContext);

        Assert.False(authorizationContext.HasSucceeded);
    }

    [Fact]
    public async Task PortalKindAuthorizationHandler_AllowsOnlyMatchingClaimAndHost()
    {
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Host = new HostString("merchant.retailflow.test");
        httpContext.SetEndpoint(new Endpoint(
            _ => Task.CompletedTask,
            new EndpointMetadataCollection(new PortalKindMetadata(PortalKind.Merchant)),
            "MerchantEndpoint"));

        var principal = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(IdentityPortalClaim.ClaimType, "merchant")
        ], "test"));

        var requirement = new PortalKindRequirement();
        var authorizationContext = new AuthorizationHandlerContext([requirement], principal, httpContext);
        var handler = new PortalKindAuthorizationHandler(
            new HttpContextAccessor { HttpContext = httpContext },
            Options.Create(CreateOrigins()),
            new TestHostEnvironment("Production"));

        await ((IAuthorizationHandler)handler).HandleAsync(authorizationContext);

        Assert.True(authorizationContext.HasSucceeded);
    }

    private sealed class TestHostEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;
        public string ApplicationName { get; set; } = "RetailFlow.Api.IntegrationTests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
