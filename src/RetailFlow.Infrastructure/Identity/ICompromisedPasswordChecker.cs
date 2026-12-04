namespace RetailFlow.Infrastructure.Identity;

public enum CompromisedPasswordCheckOutcome
{
    NotCompromised = 0,
    Compromised = 1,
    ServiceUnavailable = 2
}

public interface ICompromisedPasswordChecker
{
    Task<CompromisedPasswordCheckOutcome> CheckAsync(
        string normalizedPassword,
        CancellationToken cancellationToken = default);
}
