using RetailFlow.Domain.Identity;

namespace RetailFlow.Application.Identity;

public sealed record RegisterCustomerCommand(string Email, string DisplayName, string Password);

public sealed record CreateMerchantUserCommand(string Email, string DisplayName, string Password);

public sealed record LoginCommand(string Email, string Password, string? TwoFactorCode = null, string? RecoveryCode = null);

public sealed record ForgotPasswordCommand(string Email);

public sealed record ChangePasswordCommand(
    string CurrentPassword,
    string NewPassword);

public sealed record UserSessionDto(
    string SessionId,
    Guid? StoreId,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset LastSeenAtUtc,
    DateTimeOffset ExpiresAtUtc);

public sealed record RevokeSessionsResult(
    int RevokedCount);

public sealed record ResetPasswordCommand(string Email, string Token, string NewPassword);

public sealed record ConfirmEmailCommand(Guid UserId, string Token);

public sealed record ResendConfirmationCommand(string Email);

public sealed record BeginTwoFactorSetupCommand(string CurrentPassword);

public sealed record EnableTwoFactorCommand(string Code);

public sealed record BeginTwoFactorReplacementCommand(
    string CurrentPassword,
    string? CurrentTwoFactorCode = null,
    string? RecoveryCode = null);

public sealed record ConfirmTwoFactorReplacementCommand(string NewCode);

public sealed record DisableTwoFactorCommand(
    string CurrentPassword,
    string? TwoFactorCode = null,
    string? RecoveryCode = null);

public sealed record RegenerateRecoveryCodesCommand(string TwoFactorCode);

public sealed record TwoFactorSetupDto(string SharedKey, string AuthenticatorUri, DateTimeOffset ExpiresAtUtc);

public sealed record TwoFactorRecoveryCodesDto(IReadOnlyList<string> RecoveryCodes);

public sealed record AuthenticatedUserDto(
    Guid UserId,
    Guid? StoreId,
    string Email,
    string DisplayName,
    AppRole Role,
    bool MfaRequiredForPlatformAccess = false);

public enum AuthSignInOutcome
{
    Succeeded = 1,
    Failed = 2,
    LockedOut = 3,
    RequiresTwoFactor = 4,
    NotAllowed = 5,
    MfaEnrollmentRequired = 6
}

public sealed record MfaChallengeTicket(
    Guid ChallengeId,
    string RawToken,
    Guid UserId,
    Guid StoreId,
    string Purpose,
    DateTimeOffset ExpiresAtUtc);

public sealed record MfaChallengeStatusDto(
    bool Active,
    string? MfaChallengeType,
    DateTimeOffset? ExpiresAtUtc);

public sealed record VerifyMfaChallengeCommand(
    string? TwoFactorCode = null,
    string? RecoveryCode = null);

public sealed record MfaEnrollmentCompletionDto(
    AuthenticatedUserDto User,
    IReadOnlyList<string> RecoveryCodes);

public sealed record AuthSignInResult(
    AuthSignInOutcome Outcome,
    AuthenticatedUserDto? User = null,
    MfaChallengeTicket? MfaChallenge = null);

public interface IRetailFlowEmailSender
{
    Task SendPasswordResetAsync(
        string toEmail,
        string resetLink,
        CancellationToken cancellationToken);

    /// <summary>
    /// Sends an outbox-backed password reset using a stable provider idempotency identifier.
    /// Existing implementations remain compatible through the default method.
    /// </summary>
    Task SendPasswordResetAsync(
        string toEmail,
        string resetLink,
        Guid outboxMessageId,
        CancellationToken cancellationToken) =>
        SendPasswordResetAsync(toEmail, resetLink, cancellationToken);

    Task SendEmailConfirmationAsync(
        string toEmail,
        string confirmationLink,
        CancellationToken cancellationToken);

    /// <summary>
    /// Sends an outbox-backed confirmation message using a stable provider idempotency identifier.
    /// </summary>
    Task SendEmailConfirmationAsync(
        string toEmail,
        string confirmationLink,
        Guid outboxMessageId,
        CancellationToken cancellationToken) =>
        SendEmailConfirmationAsync(toEmail, confirmationLink, cancellationToken);

    Task SendSecurityNotificationAsync(
        string toEmail,
        string subject,
        string message,
        CancellationToken cancellationToken);

    Task SendMerchantInvitationAsync(
        string toEmail,
        string storeName,
        string invitationLink,
        CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>
    /// Sends an outbox-backed merchant invitation using a stable provider idempotency identifier.
    /// </summary>
    Task SendMerchantInvitationAsync(
        string toEmail,
        string storeName,
        string invitationLink,
        Guid outboxMessageId,
        CancellationToken cancellationToken) =>
        SendMerchantInvitationAsync(toEmail, storeName, invitationLink, cancellationToken);

    /// <summary>
    /// Sends an outbox-backed merchant invitation rendered for the approved invitation kind
    /// (<see cref="MerchantInvitationEmailKind.FoundingOwner"/> or <see cref="MerchantInvitationEmailKind.StoreManager"/>).
    /// </summary>
    Task SendMerchantInvitationAsync(
        string toEmail,
        string targetName,
        string invitationLink,
        MerchantInvitationEmailKind kind,
        Guid outboxMessageId,
        CancellationToken cancellationToken) =>
        SendMerchantInvitationAsync(toEmail, targetName, invitationLink, outboxMessageId, cancellationToken);
}

public sealed record AcceptMerchantInvitationCommand(
    string Token,
    string DisplayName,
    string Password);

public interface IAuthService
{
    Task<AuthenticatedUserDto?> RegisterCustomerAsync(
        Guid storeId,
        RegisterCustomerCommand command,
        CancellationToken cancellationToken);

    Task<AuthenticatedUserDto> CreateMerchantOwnerAsync(
        Guid storeId,
        CreateMerchantUserCommand command,
        CancellationToken cancellationToken);

    Task<AuthenticatedUserDto> CreateMerchantOwnerAsync(
        Guid storeId,
        CreateMerchantUserCommand command,
        RetailFlow.Application.Stores.PlatformAuditActor? actor,
        CancellationToken cancellationToken);

    Task<AuthenticatedUserDto> AcceptMerchantInvitationAsync(
        Guid storeId,
        AcceptMerchantInvitationCommand command,
        CancellationToken cancellationToken);

    Task<AuthSignInResult> SignInStoreUserAsync(
        Guid storeId,
        LoginCommand command,
        CancellationToken cancellationToken);

    Task<AuthSignInResult> SignInStoreTeamUserAsync(
        Guid storeId,
        LoginCommand command,
        CancellationToken cancellationToken);

    Task<AuthSignInResult> SignInCompanyFoundingOwnerAsync(
        Guid merchantAccountId,
        LoginCommand command,
        CancellationToken cancellationToken);

    Task<AuthSignInResult> SignInPlatformAdminAsync(
        LoginCommand command,
        CancellationToken cancellationToken);

    Task SignOutAsync(CancellationToken cancellationToken);

    Task<Guid?> EnsurePlatformAdminAsync(
        string email,
        string displayName,
        string password,
        CancellationToken cancellationToken);

    Task<AccountGovernanceStatus> DeactivateMerchantOwnerAsync(
        Guid storeId,
        Guid userId,
        Guid? actorUserId,
        string? actorEmail,
        CancellationToken cancellationToken,
        string? reason = null,
        string? correlationId = null,
        string? ipAddress = null);

    Task<AccountGovernanceStatus> ReactivateMerchantOwnerAsync(
        Guid storeId,
        Guid userId,
        Guid? actorUserId,
        string? actorEmail,
        CancellationToken cancellationToken,
        string? reason = null,
        string? correlationId = null,
        string? ipAddress = null);

    Task<FreshTotpVerificationStatus> VerifyFreshTotpForMerchantOperationAsync(
        Guid storeId,
        Guid actorUserId,
        string? twoFactorCode,
        CancellationToken cancellationToken);

    Task<AccountGovernanceStatus> DeactivatePlatformAdminAsync(
        Guid userId,
        Guid? actorUserId,
        string? actorEmail,
        CancellationToken cancellationToken,
        string? reason = null,
        string? correlationId = null,
        string? ipAddress = null);

    Task RequestPasswordResetAsync(
        string email,
        string? storeSlug,
        CancellationToken cancellationToken);

    Task<bool> ResetPasswordAsync(
        ResetPasswordCommand command,
        CancellationToken cancellationToken);

    Task RequestEmailConfirmationAsync(
        string email,
        string? storeSlug,
        CancellationToken cancellationToken);

    Task<bool> ConfirmEmailAsync(
        ConfirmEmailCommand command,
        CancellationToken cancellationToken);

    Task<TwoFactorSetupDto?> BeginTwoFactorSetupAsync(
        Guid userId,
        string issuer,
        BeginTwoFactorSetupCommand command,
        CancellationToken cancellationToken);

    Task<TwoFactorRecoveryCodesDto?> EnableTwoFactorAsync(
        Guid userId,
        EnableTwoFactorCommand command,
        CancellationToken cancellationToken);

    Task<TwoFactorSetupDto?> BeginTwoFactorReplacementAsync(
        Guid userId,
        string issuer,
        BeginTwoFactorReplacementCommand command,
        CancellationToken cancellationToken);

    Task<TwoFactorRecoveryCodesDto?> ConfirmTwoFactorReplacementAsync(
        Guid userId,
        ConfirmTwoFactorReplacementCommand command,
        CancellationToken cancellationToken);

    Task<bool> DisableTwoFactorAsync(
        Guid userId,
        DisableTwoFactorCommand command,
        CancellationToken cancellationToken);

    Task<TwoFactorRecoveryCodesDto?> RegenerateRecoveryCodesAsync(
        Guid userId,
        RegenerateRecoveryCodesCommand command,
        CancellationToken cancellationToken);

    Task<bool> ChangePasswordAsync(
        Guid userId,
        ChangePasswordCommand command,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<UserSessionDto>> GetActiveSessionsAsync(
        Guid userId,
        CancellationToken cancellationToken);

    Task<RevokeSessionsResult> RevokeAllSessionsAsync(
        Guid userId,
        CancellationToken cancellationToken);

    Task<MfaChallengeStatusDto> ValidateMfaChallengeAsync(
        Guid challengeId,
        byte[] tokenHash,
        Guid storeId,
        CancellationToken cancellationToken);

    Task<TwoFactorSetupDto?> BeginMerchantMfaSetupFromChallengeAsync(
        Guid challengeId,
        byte[] tokenHash,
        Guid storeId,
        string issuer,
        CancellationToken cancellationToken);

    Task<(MfaEnrollmentCompletionDto? Result, string? ErrorCode)> CompleteMerchantMfaEnrollmentFromChallengeAsync(
        Guid challengeId,
        byte[] tokenHash,
        Guid storeId,
        string code,
        CancellationToken cancellationToken);

    Task<(AuthSignInResult Result, string? ErrorCode)> VerifyMerchantMfaChallengeAsync(
        Guid challengeId,
        byte[] tokenHash,
        Guid storeId,
        VerifyMfaChallengeCommand command,
        CancellationToken cancellationToken);

    Task CancelMfaChallengeAsync(
        Guid challengeId,
        byte[] tokenHash,
        Guid storeId,
        CancellationToken cancellationToken);
}

public enum AccountGovernanceStatus
{
    Succeeded = 0,
    NotFound = 1,
    Forbidden = 2,
    SelfDeactivationBlocked = 3,
    LastPlatformAdminBlocked = 4,
    WrongScopeOrRole = 5,
    LastActiveOwnerBlocked = 6,
    FoundingOwnerProtected = 7
}

public enum FreshTotpVerificationStatus
{
    Succeeded = 0,
    InvalidCode = 1,
    MfaNotEnrolled = 2,
    LockedOut = 3,
    Replayed = 4,
    Forbidden = 5
}
