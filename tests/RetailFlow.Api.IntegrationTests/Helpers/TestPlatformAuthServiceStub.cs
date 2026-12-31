using System.Reflection;

using RetailFlow.Application.Identity;

namespace RetailFlow.Api.IntegrationTests.Helpers;

/// <summary>
/// Test-only DispatchProxy stub for <see cref="IAuthService.VerifyFreshTotpForPlatformOperationAsync"/>.
/// Returns <see cref="FreshTotpVerificationStatus.Succeeded"/> only when both the expected
/// PlatformAdmin <c>actorUserId</c> and <see cref="AcceptedCode"/> match.
/// Never use this stub in direct <c>AuthService</c> MFA tests.
/// </summary>
public class TestPlatformAuthServiceStub : DispatchProxy
{
    public const string AcceptedCode = "123456";

    private Guid _expectedActorUserId;

    public static IAuthService CreateForActor(Guid expectedActorUserId)
    {
        var proxy = Create<IAuthService, TestPlatformAuthServiceStub>();
        ((TestPlatformAuthServiceStub)(object)proxy)._expectedActorUserId = expectedActorUserId;
        return proxy;
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        if (targetMethod?.Name == nameof(IAuthService.VerifyFreshTotpForPlatformOperationAsync))
        {
            var actorUserId = args is { Length: > 0 } && args[0] is Guid id ? id : Guid.Empty;
            var code = args is { Length: > 1 } ? args[1] as string : null;
            var ok = actorUserId != Guid.Empty &&
                     actorUserId == _expectedActorUserId &&
                     string.Equals(code, AcceptedCode, StringComparison.Ordinal);
            return Task.FromResult(ok ? FreshTotpVerificationStatus.Succeeded : FreshTotpVerificationStatus.InvalidCode);
        }

        throw new NotSupportedException($"Unexpected IAuthService call in TestPlatformAuthServiceStub: {targetMethod?.Name}");
    }
}
