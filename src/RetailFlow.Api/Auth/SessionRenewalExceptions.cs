namespace RetailFlow.Api.Auth;

/// <summary>
/// Thrown when a session ticket renewal is rejected because the session was revoked,
/// expired, deleted, or failed metadata integrity validation.
/// </summary>
public sealed class SessionRenewalRejectedException : InvalidOperationException
{
    public SessionRenewalRejectedException(string message)
        : base(message)
    {
    }
}

/// <summary>
/// Thrown when a concurrent session renewal encounters a non-equivalent security-state
/// conflict or cannot safely preserve an explicit security command such as RevokeOtherSessions.
/// </summary>
public sealed class SessionRenewalConflictException : InvalidOperationException
{
    public SessionRenewalConflictException(string message)
        : base(message)
    {
    }
}
