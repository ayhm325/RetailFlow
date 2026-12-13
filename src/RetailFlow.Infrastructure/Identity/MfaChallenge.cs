namespace RetailFlow.Infrastructure.Identity;

/// <summary>
/// Server-side single-use pre-authentication MFA challenge record bound to a Store and MerchantOwner user.
/// Separate from SessionTickets so incomplete MFA logins never create an application session.
/// </summary>
public sealed class MfaChallenge
{
    public const string PurposeEnrollment = "mfa_enrollment";
    public const string PurposeVerification = "mfa_verification";

    public Guid Id { get; set; }
    public byte[] TokenHash { get; set; } = [];
    public Guid UserId { get; set; }
    public Guid StoreId { get; set; }
    public string Purpose { get; set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset ExpiresAtUtc { get; set; }
    public DateTimeOffset? ConsumedAtUtc { get; set; }
}
