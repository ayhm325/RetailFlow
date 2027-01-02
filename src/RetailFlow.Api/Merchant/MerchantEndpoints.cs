using RetailFlow.Api.Catalog;
using RetailFlow.Api.Hosting;
using RetailFlow.Api.Auth;

namespace RetailFlow.Api.Merchant;

public static partial class MerchantEndpoints
{
    public const int MaxRetryDeliveryNoteLength = 500;

    public static WebApplication MapMerchantEndpoints(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var group = app.MapGroup("/api/stores/{slug}/merchant")
            .WithTags("Merchant")
            .WithMetadata(new PortalKindMetadata(PortalKind.Merchant))
            .RequireAuthorization("MerchantPortal")
            .WithSensitiveNoStoreCacheControl()
            .AddEndpointFilter<ManageableStoreResolutionEndpointFilter>()
            .AddEndpointFilter<MerchantStoreAccessEndpointFilter>();

        MapSettingsEndpoints(group);
        MapCustomerEndpoints(group);
        MapDeliveryZoneEndpoints(group);
        MapCategoryAndBrandEndpoints(group);
        MapProductEndpoints(group);
        MapInventoryEndpoints(group);
        MapOrderEndpoints(group);
        MapOrderDeliveryEndpoints(group);
        MapSavedOrderViewEndpoints(group);
        MapNotificationAndReportEndpoints(group);
        MapFinanceEndpoints(group);
        MapReturnEndpoints(group);
        MapStockCountEndpoints(group);
        MapOwnerEndpoints(group);
        MapTeamEndpoints(group);

        return app;
    }

    private static IResult ValidationError(HttpContext httpContext, string field, string message) =>
        TypedResults.ValidationProblem(
            errors: new Dictionary<string, string[]> { [field] = [message] },
            detail: "One or more validation errors occurred.",
            instance: httpContext.Request.Path,
            title: "Validation Failed",
            type: "about:blank",
            extensions: new Dictionary<string, object?>
            {
                ["code"] = "validation_error",
                ["traceId"] = System.Diagnostics.Activity.Current?.Id ?? httpContext.TraceIdentifier
            });

    private static void SetETag(HttpResponse response, string version)
    {
        if (!string.IsNullOrWhiteSpace(version))
        {
            response.Headers.ETag = $"\"{version}\"";
        }
    }

    private static void SetOrderETag(HttpResponse response, string version) =>
        SetETag(response, version);

    private static IResult InvalidIfMatchHeader(HttpRequest request) => TypedResults.Problem(
        statusCode: StatusCodes.Status400BadRequest,
        title: "Invalid If-Match Header",
        detail: "The If-Match header must contain a valid entity tag or a standalone wildcard.",
        type: "about:blank",
        instance: request.Path,
        extensions: new Dictionary<string, object?>
        {
            ["code"] = "invalid_if_match_header",
            ["traceId"] = System.Diagnostics.Activity.Current?.Id ?? request.HttpContext.TraceIdentifier
        });
}
