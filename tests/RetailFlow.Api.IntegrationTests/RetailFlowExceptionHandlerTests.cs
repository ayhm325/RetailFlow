using System.Text.Json;

using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using RetailFlow.Api.Hosting;

namespace RetailFlow.Api.IntegrationTests;

public sealed class RetailFlowExceptionHandlerTests
{
    [Fact]
    public async Task GenericArgumentException_ReturnsSanitizedProblemDetails_AndKeepsTraceCorrelation()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddProblemDetails();

        using var provider = services.BuildServiceProvider();
        var context = new DefaultHttpContext
        {
            RequestServices = provider
        };
        context.Request.Path = "/api/test";
        context.TraceIdentifier = "retailflow-test-trace";
        await using var body = new MemoryStream();
        context.Response.Body = body;

        var handler = new RetailFlowExceptionHandler(
            provider.GetRequiredService<ILogger<RetailFlowExceptionHandler>>());

        const string secretDetail = "unexpected internal path C:\\private\\tenant\\secret.txt";
        var handled = await handler.TryHandleAsync(
            context,
            new ArgumentException(secretDetail),
            CancellationToken.None);

        Assert.True(handled);
        Assert.Equal(StatusCodes.Status400BadRequest, context.Response.StatusCode);

        body.Position = 0;
        using var json = await JsonDocument.ParseAsync(body);
        var root = json.RootElement;

        Assert.Equal("validation_error", root.GetProperty("code").GetString());
        Assert.Equal("retailflow-test-trace", root.GetProperty("traceId").GetString());
        Assert.Equal("One or more request parameters are invalid.", root.GetProperty("detail").GetString());
        Assert.DoesNotContain(secretDetail, root.GetRawText(), StringComparison.Ordinal);
    }
}
