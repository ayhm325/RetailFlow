namespace RetailFlow.Infrastructure.Persistence;

public enum EmailCooldownScope : byte
{
    Account = 1,
    Recipient = 2
}

public enum EmailCooldownPurpose : byte
{
    PasswordReset = 1,
    EmailConfirmation = 2,
    MerchantInvitation = 3
}

public sealed class EmailCooldownReservation
{
    private EmailCooldownReservation()
    {
        KeyHash = [];
    }

    public EmailCooldownScope Scope { get; private set; }
    public EmailCooldownPurpose Purpose { get; private set; }
    public byte[] KeyHash { get; private set; }
    public DateTimeOffset NextAllowedAtUtc { get; private set; }

    public static EmailCooldownReservation Create(
        EmailCooldownScope scope,
        EmailCooldownPurpose purpose,
        byte[] keyHash,
        DateTimeOffset nextAllowedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(keyHash);
        if (keyHash.Length != 32)
        {
            throw new ArgumentException("KeyHash must be exactly 32 bytes.", nameof(keyHash));
        }

        return new EmailCooldownReservation
        {
            Scope = scope,
            Purpose = purpose,
            KeyHash = [.. keyHash],
            NextAllowedAtUtc = nextAllowedAtUtc.ToUniversalTime()
        };
    }
}
