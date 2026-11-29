using Microsoft.Extensions.Options;

namespace RetailFlow.Infrastructure.Identity;

public sealed class EmailCooldownOptions
{
    public const string SectionName = "EmailCooldown";

    /// <summary>
    /// RetailFlow configuration guardrail tied to the 30-minute Identity email token lifetime in DependencyInjection.cs.
    /// Review this ceiling if DataProtectionTokenProviderOptions.TokenLifespan changes.
    /// </summary>
    public const int MaximumCooldownSeconds = 1800;

    /// <summary>
    /// RetailFlow maintenance batch ceiling aligned with the Checkout cleanup worker budget (max 5,000 rows per sweep).
    /// </summary>
    public const int MaximumCleanupBatchSize = 500;

    /// <summary>
    /// RetailFlow maintenance sweep ceiling aligned with the Checkout cleanup worker budget.
    /// </summary>
    public const int MaximumCleanupBatchesPerSweep = 10;

    public string? FingerprintKeyBase64 { get; set; }

    public int CleanupBatchSize { get; set; } = MaximumCleanupBatchSize;

    public int MaxCleanupBatchesPerSweep { get; set; } = MaximumCleanupBatchesPerSweep;

    public EmailCooldownPolicyOptions PasswordReset { get; set; } = new();

    public EmailCooldownPolicyOptions EmailConfirmation { get; set; } = new();
}

public sealed class EmailCooldownPolicyOptions
{
    public int PerAccountSeconds { get; set; } = 60;

    public int PerRecipientSeconds { get; set; } = 60;
}

internal sealed class EmailCooldownOptionsValidator(bool isDevelopment)
    : IValidateOptions<EmailCooldownOptions>
{
    public ValidateOptionsResult Validate(string? name, EmailCooldownOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.FingerprintKeyBase64))
        {
            if (!isDevelopment)
            {
                return ValidateOptionsResult.Fail(
                    "EmailCooldown:FingerprintKeyBase64 is required in non-Development environments.");
            }
        }
        else
        {
            byte[] decoded;
            try
            {
                decoded = Convert.FromBase64String(options.FingerprintKeyBase64.Trim());
            }
            catch (FormatException)
            {
                return ValidateOptionsResult.Fail(
                    "EmailCooldown:FingerprintKeyBase64 must be a valid Base64 string.");
            }

            if (decoded.Length != 64)
            {
                return ValidateOptionsResult.Fail(
                    "EmailCooldown:FingerprintKeyBase64 must decode to exactly 64 bytes.");
            }
        }

        if (options.CleanupBatchSize is < 1 or > EmailCooldownOptions.MaximumCleanupBatchSize)
        {
            return ValidateOptionsResult.Fail(
                $"EmailCooldown:CleanupBatchSize must be between 1 and {EmailCooldownOptions.MaximumCleanupBatchSize}.");
        }

        if (options.MaxCleanupBatchesPerSweep is < 1 or > EmailCooldownOptions.MaximumCleanupBatchesPerSweep)
        {
            return ValidateOptionsResult.Fail(
                $"EmailCooldown:MaxCleanupBatchesPerSweep must be between 1 and {EmailCooldownOptions.MaximumCleanupBatchesPerSweep}.");
        }

        if (!ValidatePolicy(options.PasswordReset, "PasswordReset", out var prError))
        {
            return ValidateOptionsResult.Fail(prError!);
        }

        if (!ValidatePolicy(options.EmailConfirmation, "EmailConfirmation", out var ecError))
        {
            return ValidateOptionsResult.Fail(ecError!);
        }

        return ValidateOptionsResult.Success;
    }

    private static bool ValidatePolicy(
        EmailCooldownPolicyOptions? policy,
        string policyName,
        out string? error)
    {
        if (policy is null)
        {
            error = $"EmailCooldown:{policyName} configuration is required.";
            return false;
        }

        if (policy.PerAccountSeconds is < 1 or > EmailCooldownOptions.MaximumCooldownSeconds)
        {
            error = $"EmailCooldown:{policyName}:PerAccountSeconds must be between 1 and {EmailCooldownOptions.MaximumCooldownSeconds}.";
            return false;
        }

        if (policy.PerRecipientSeconds is < 1 or > EmailCooldownOptions.MaximumCooldownSeconds)
        {
            error = $"EmailCooldown:{policyName}:PerRecipientSeconds must be between 1 and {EmailCooldownOptions.MaximumCooldownSeconds}.";
            return false;
        }

        error = null;
        return true;
    }
}
