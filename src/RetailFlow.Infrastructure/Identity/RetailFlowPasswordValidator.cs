using System.Text;

using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;

namespace RetailFlow.Infrastructure.Identity;

/// <summary>
/// Enforces RetailFlow's central password policy aligned with NIST SP 800-63B-4:
/// - No arbitrary character-class composition rules (spaces and Unicode passphrases are permitted).
/// - Minimum length (15 via Identity PasswordOptions) and bounded maximum length (1024).
/// - Whole-password blocklist against common/breached passwords, product terms, account identifiers, and trivial patterns.
/// </summary>
public sealed class RetailFlowPasswordValidator : IPasswordValidator<RetailFlowIdentityUser>
{
    public const int MinPasswordLength = 15;
    public const int MaxPasswordCodePoints = 128;

    private static readonly HashSet<string> CommonAndProductBlocklist = new(StringComparer.OrdinalIgnoreCase)
    {
        "passwordpassword",
        "password1234567",
        "password12345678",
        "password123456789",
        "123456789012345",
        "1234567890123456",
        "12345678901234567",
        "1234567890abcde",
        "098765432109876",
        "qwertyuiopasdfg",
        "qwertyuiopasdfgh",
        "qwertyuiop12345",
        "qwerty123456789",
        "qwerty1234567890",
        "asdfghjklzxcvbn",
        "zxcvbnmasdfghjk",
        "adminadminadmin",
        "admin1234567890",
        "administrator123",
        "administrator1234",
        "rootrootroot123",
        "welcome12345678",
        "welcome123456789",
        "letmeinletmein1",
        "letmein12345678",
        "iloveyouiloveyou",
        "changeme1234567",
        "correcthorsebatterystaple",
        "retailflow12345",
        "retailflow123456",
        "retailflowadmin",
        "retailflowplatform",
        "retailflowstore",
        "retailflowowner",
        "retailflowmerchant",
        "retailflowcustomer",
        "retailflow1234567",
        "retailflow12345678",
        "retailflowplatformadmin",
        "retailflowmerchantowner",
        "password1234567890",
        "passw0rd12345678",
        "p@ssword12345678",
        "adminadminadmin1",
        "administrator12345",
        "superadmin123456",
        "123451234512345",
        "111112222233333",
        "qwertyuiop123456",
        "asdfghjkl123456",
        "zxcvbnm123456789",
        "letmein123456789",
        "welcomeToRetailFlow",
        "changeme12345678",
        "changemeplease1",
        "testpassword1234",
        "devpassword12345"
    };

    private readonly ILogger<RetailFlowPasswordValidator> _logger;
    private readonly ICompromisedPasswordChecker? _compromisedPasswordChecker;

    public RetailFlowPasswordValidator(
        ILogger<RetailFlowPasswordValidator> logger,
        ICompromisedPasswordChecker? compromisedPasswordChecker = null)
    {
        _logger = logger;
        _compromisedPasswordChecker = compromisedPasswordChecker;
    }

    public async Task<IdentityResult> ValidateAsync(
        UserManager<RetailFlowIdentityUser> manager,
        RetailFlowIdentityUser user,
        string? password)
    {
        ArgumentNullException.ThrowIfNull(user);

        if (string.IsNullOrWhiteSpace(password))
        {
            return Reject(user.Id, "PasswordEmpty", "Password cannot be empty or whitespace only.");
        }

        var normalized = password.IsNormalized(NormalizationForm.FormC)
            ? password
            : password.Normalize(NormalizationForm.FormC);

        var codePointCount = normalized.EnumerateRunes().Count();
        if (codePointCount < MinPasswordLength)
        {
            return Reject(
                user.Id,
                "PasswordTooShort",
                $"Password must be at least {MinPasswordLength} characters.");
        }

        if (codePointCount > MaxPasswordCodePoints)
        {
            return Reject(
                user.Id,
                "PasswordTooLong",
                $"Password must not exceed {MaxPasswordCodePoints} characters.");
        }

        if (CommonAndProductBlocklist.Contains(normalized))
        {
            return Reject(
                user.Id,
                "PasswordTooCommon",
                "Password is too common or known to be compromised. Choose a stronger passphrase.");
        }

        if (MatchesAccountIdentifier(normalized, user))
        {
            return Reject(
                user.Id,
                "PasswordMatchesAccountInfo",
                "Password must not match your email address, display name, or username.");
        }

        if (IsSingleRepeatedCharacter(normalized) || IsSimpleSequentialPattern(normalized))
        {
            return Reject(
                user.Id,
                "PasswordTooPredictable",
                "Password is too predictable. Avoid repeated or sequential characters.");
        }

        if (_compromisedPasswordChecker is not null)
        {
            var outcome = await _compromisedPasswordChecker.CheckAsync(normalized);
            if (outcome == CompromisedPasswordCheckOutcome.Compromised)
            {
                return Reject(
                    user.Id,
                    "PasswordTooCommon",
                    "Password is too common or known to be compromised. Choose a stronger passphrase.");
            }

            if (outcome == CompromisedPasswordCheckOutcome.ServiceUnavailable)
            {
                return Reject(
                    user.Id,
                    "PasswordScreeningUnavailable",
                    "Password compromise screening is temporarily unavailable. Please try again shortly.");
            }
        }

        return IdentityResult.Success;
    }

    private IdentityResult Reject(Guid userId, string code, string description)
    {
        _logger.LogWarning("Audit: PasswordRejectedByPolicy UserId={UserId} Code={Code}", userId, code);
        return IdentityResult.Failed(new IdentityError
        {
            Code = code,
            Description = description
        });
    }

    private static bool MatchesAccountIdentifier(string password, RetailFlowIdentityUser user)
    {
        if (!string.IsNullOrWhiteSpace(user.Email))
        {
            var email = user.Email.Trim();
            if (string.Equals(password, email, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            var atIdx = email.IndexOf('@');
            if (atIdx > 0)
            {
                var localPart = email[..atIdx];
                if (localPart.Length >= 4 && string.Equals(password, localPart, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(user.DisplayName) &&
            user.DisplayName.Trim().Length >= 4 &&
            string.Equals(password, user.DisplayName.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (!string.IsNullOrWhiteSpace(user.UserName) &&
            user.UserName.Trim().Length >= 4 &&
            string.Equals(password, user.UserName.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return false;
    }

    private static bool IsSingleRepeatedCharacter(string value)
    {
        if (value.Length == 0)
        {
            return false;
        }

        var first = value[0];
        for (var i = 1; i < value.Length; i++)
        {
            if (value[i] != first)
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsSimpleSequentialPattern(string value)
    {
        if (value.Length < 8)
        {
            return false;
        }

        var ascending = true;
        var descending = true;
        for (var i = 1; i < value.Length; i++)
        {
            var diff = value[i] - value[i - 1];
            if (diff != 1) ascending = false;
            if (diff != -1) descending = false;
            if (!ascending && !descending) return false;
        }

        return true;
    }
}
