using System.Data;
using System.Globalization;
using System.Linq.Expressions;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Encodings.Web;

using Microsoft.AspNetCore.Authentication;

using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using RetailFlow.Application.Identity;
using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Infrastructure.Identity;

public sealed class AuthService : IAuthService
{
    private const int MaxMfaFailedAttempts = 5;
    private static readonly TimeSpan MfaLockoutDuration = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan PendingMfaSetupLifetime = TimeSpan.FromMinutes(15);
    private const string InternalLoginProvider = "[AspNetUserStore]";
    private const string AuthenticatorKeyTokenName = "AuthenticatorKey";
    private static readonly RetailFlowIdentityUser DummyPasswordUser = new()
    {
        Id = Guid.Empty,
        UserName = "dummy",
        Email = "dummy@invalid.local",
        DisplayName = "Dummy"
    };
    private static string? _dummyPasswordHash;

    private readonly RetailFlowDbContext _dbContext;
    private readonly UserManager<RetailFlowIdentityUser> _userManager;
    private readonly RoleManager<RetailFlowIdentityRole> _roleManager;
    private readonly SignInManager<RetailFlowIdentityUser> _signInManager;
    private readonly IPasswordHasher<RetailFlowIdentityUser> _passwordHasher;
    private readonly IIdentityLookupScopeAccessor _scopeAccessor;
    private readonly IDataProtectionProvider _dataProtectionProvider;
    private readonly IRetailFlowEmailSender _emailSender;
    private readonly IEmailCooldownStore _emailCooldownStore;
    private readonly EmailSettings _emailSettings;
    private readonly EmailOutboxOptions _emailOutboxOptions;
    private readonly PlatformSecurityOptions _platformSecurityOptions;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<AuthService> _logger;

    public AuthService(
        RetailFlowDbContext dbContext,
        UserManager<RetailFlowIdentityUser> userManager,
        RoleManager<RetailFlowIdentityRole> roleManager,
        SignInManager<RetailFlowIdentityUser> signInManager,
        IPasswordHasher<RetailFlowIdentityUser> passwordHasher,
        IIdentityLookupScopeAccessor scopeAccessor,
        IDataProtectionProvider dataProtectionProvider,
        IRetailFlowEmailSender emailSender,
        IEmailCooldownStore emailCooldownStore,
        IOptions<EmailSettings> emailSettings,
        IOptions<EmailOutboxOptions> emailOutboxOptions,
        IOptions<PlatformSecurityOptions> platformSecurityOptions,
        IHttpContextAccessor httpContextAccessor,
        TimeProvider timeProvider,
        ILogger<AuthService> logger)
    {
        _dbContext = dbContext;
        _userManager = userManager;
        _roleManager = roleManager;
        _signInManager = signInManager;
        _passwordHasher = passwordHasher;
        _scopeAccessor = scopeAccessor;
        _dataProtectionProvider = dataProtectionProvider;
        _emailSender = emailSender;
        _emailCooldownStore = emailCooldownStore;
        _emailSettings = emailSettings.Value;
        _emailOutboxOptions = emailOutboxOptions.Value;
        _platformSecurityOptions = platformSecurityOptions.Value;
        _httpContextAccessor = httpContextAccessor;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<AuthenticatedUserDto?> RegisterCustomerAsync(
        Guid storeId,
        RegisterCustomerCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (string.IsNullOrWhiteSpace(command.Email))
        {
            throw new IdentityOperationException("Email is required.");
        }

        if (string.IsNullOrWhiteSpace(command.DisplayName))
        {
            throw new IdentityOperationException("DisplayName is required.");
        }

        if (string.IsNullOrWhiteSpace(command.Password) ||
            command.Password.Length > RetailFlowPasswordHasher.MaxPasswordLength)
        {
            throw new IdentityOperationException("Password length is invalid.");
        }

        EnsureScopeMatches(IdentityLookupScope.ForStore(storeId));
        await EnsureSystemRolesSeededAsync();

        var trimmedEmail = command.Email.Trim();
        var userId = Guid.NewGuid();
        var user = new RetailFlowIdentityUser
        {
            Id = userId,
            UserName = userId.ToString("N"),
            Email = trimmedEmail,
            DisplayName = command.DisplayName.Trim(),
            StoreId = storeId,
            IsActive = true,
            EmailConfirmed = false,
            CreatedAtUtc = _timeProvider.GetUtcNow(),
            MfaEnrollmentStatus = MfaEnrollmentStatus.NotEnrolled
        };

        foreach (var validator in _userManager.PasswordValidators)
        {
            var passwordValidation = await validator.ValidateAsync(_userManager, user, command.Password);
            if (!passwordValidation.Succeeded)
            {
                if (HasPasswordScreeningUnavailable(passwordValidation))
                {
                    throw new PasswordScreeningUnavailableException();
                }

                throw BuildIdentityOperationException(passwordValidation);
            }
        }

        var existing = await _userManager.FindByEmailAsync(trimmedEmail);
        if (existing is not null)
        {
            return null;
        }

        await using var tx = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        IdentityResult createResult;
        try
        {
            createResult = await _userManager.CreateAsync(user, command.Password);
        }
        catch (DbUpdateException)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return null;
        }

        if (!createResult.Succeeded)
        {
            if (createResult.Errors.Any(e =>
                    string.Equals(e.Code, "DuplicateEmail", StringComparison.Ordinal) ||
                    string.Equals(e.Code, "DuplicateUserName", StringComparison.Ordinal)))
            {
                await tx.RollbackAsync(CancellationToken.None);
                return null;
            }

            throw BuildIdentityOperationException(createResult);
        }

        var roleResult = await _userManager.AddToRoleAsync(user, IdentityRoleNames.Customer);
        if (!roleResult.Succeeded)
        {
            throw BuildIdentityOperationException(roleResult);
        }

        await tx.CommitAsync(cancellationToken);

        if (!string.IsNullOrWhiteSpace(user.NormalizedEmail))
        {
            var securityStampHash = SHA256.HashData(
                System.Text.Encoding.UTF8.GetBytes(user.SecurityStamp ?? string.Empty));
            await _emailCooldownStore.TryReserveAndEnqueueOutboxAsync(
                user.Id,
                user.NormalizedEmail,
                user.StoreId,
                EmailCooldownPurpose.EmailConfirmation,
                securityStampHash,
                cancellationToken);
        }

        return new AuthenticatedUserDto(user.Id, user.StoreId, user.Email!, user.DisplayName, AppRole.Customer);
    }

    public async Task<AuthenticatedUserDto> CreateMerchantOwnerAsync(
        Guid storeId,
        CreateMerchantUserCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (storeId == Guid.Empty)
        {
            throw new ArgumentException("StoreId is required.", nameof(storeId));
        }

        if (string.IsNullOrWhiteSpace(command.Password) ||
            command.Password.Length > RetailFlowPasswordHasher.MaxPasswordLength)
        {
            throw new IdentityOperationException("Password length is invalid.");
        }

        var previousScope = _scopeAccessor.Current;
        _scopeAccessor.SetCurrent(IdentityLookupScope.ForStore(storeId));

        try
        {
            await EnsureSystemRolesSeededAsync();

            var userId = Guid.NewGuid();
            var user = new RetailFlowIdentityUser
            {
                Id = userId,
                UserName = userId.ToString("N"),
                Email = command.Email?.Trim() ?? string.Empty,
                DisplayName = command.DisplayName?.Trim() ?? string.Empty,
                StoreId = storeId,
                IsActive = true,
                EmailConfirmed = false,
                CreatedAtUtc = _timeProvider.GetUtcNow(),
                MfaEnrollmentStatus = MfaEnrollmentStatus.NotEnrolled
            };

            await using var tx = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
            var createResult = await _userManager.CreateAsync(user, command.Password);
            if (!createResult.Succeeded)
            {
                if (HasPasswordScreeningUnavailable(createResult))
                {
                    await tx.RollbackAsync(CancellationToken.None);
                    throw new PasswordScreeningUnavailableException();
                }

                throw BuildIdentityOperationException(createResult);
            }

            var roleResult = await _userManager.AddToRoleAsync(user, IdentityRoleNames.MerchantOwner);
            if (!roleResult.Succeeded)
            {
                throw BuildIdentityOperationException(roleResult);
            }

            await tx.CommitAsync(cancellationToken);

            return new AuthenticatedUserDto(user.Id, user.StoreId, user.Email!, user.DisplayName, AppRole.MerchantOwner);
        }
        finally
        {
            if (previousScope is not null)
            {
                _scopeAccessor.SetCurrent(previousScope);
            }
            else
            {
                _scopeAccessor.Clear();
            }
        }
    }

    public async Task<AuthSignInResult> SignInStoreUserAsync(
        Guid storeId,
        LoginCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (string.IsNullOrWhiteSpace(command.Email) ||
            string.IsNullOrEmpty(command.Password) ||
            command.Password.Length > RetailFlowPasswordHasher.MaxPasswordLength)
        {
            return new AuthSignInResult(AuthSignInOutcome.Failed);
        }

        EnsureScopeMatches(IdentityLookupScope.ForStore(storeId));

        var user = await _userManager.FindByEmailAsync(command.Email.Trim());
        if (user is null || !user.IsActive || user.StoreId != storeId)
        {
            VerifyDummyPassword(command.Password);
            return new AuthSignInResult(AuthSignInOutcome.Failed);
        }

        var roles = await _userManager.GetRolesAsync(user);
        var role = ResolveSingleStoreRole(roles);
        if (role is null)
        {
            VerifyDummyPassword(command.Password);
            return new AuthSignInResult(AuthSignInOutcome.Failed);
        }

        return await VerifyPasswordAndSignInAsync(user, role.Value, command, cancellationToken);
    }

    public async Task<AuthSignInResult> SignInPlatformAdminAsync(
        LoginCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (string.IsNullOrWhiteSpace(command.Email) ||
            string.IsNullOrEmpty(command.Password) ||
            command.Password.Length > RetailFlowPasswordHasher.MaxPasswordLength)
        {
            return new AuthSignInResult(AuthSignInOutcome.Failed);
        }

        EnsureScopeMatches(IdentityLookupScope.ForPlatform());

        var user = await _userManager.FindByEmailAsync(command.Email.Trim());
        if (user is null || !user.IsActive || user.StoreId is not null)
        {
            VerifyDummyPassword(command.Password);
            return new AuthSignInResult(AuthSignInOutcome.Failed);
        }

        if (!await _userManager.IsInRoleAsync(user, IdentityRoleNames.PlatformAdmin))
        {
            VerifyDummyPassword(command.Password);
            return new AuthSignInResult(AuthSignInOutcome.Failed);
        }

        return await VerifyPasswordAndSignInAsync(user, AppRole.PlatformAdmin, command, cancellationToken);
    }

    public Task SignOutAsync(CancellationToken cancellationToken) =>
        _signInManager.SignOutAsync();

    public async Task<Guid?> EnsurePlatformAdminAsync(
        string email,
        string displayName,
        string password,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(password) || password.Length > RetailFlowPasswordHasher.MaxPasswordLength)
        {
            throw new ArgumentException("PlatformAdmin bootstrap password length is invalid.", nameof(password));
        }

        var previousScope = _scopeAccessor.Current;
        _scopeAccessor.SetCurrent(IdentityLookupScope.ForSystemProvisioning());

        try
        {
            await using var tx = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
            try
            {
                if (_dbContext.Database.IsSqlServer())
                {
                    await _dbContext.Database.ExecuteSqlRawAsync(
                        "EXEC sp_getapplock @Resource = N'RetailFlow:PlatformBootstrap', @LockMode = N'Exclusive', @LockOwner = N'Transaction', @LockTimeout = 5000;",
                        cancellationToken);
                }

                await EnsureSystemRolesSeededAsync();

                var hasPlatformAdmin = await (
                    from userRole in _dbContext.UserRoles.AsNoTracking()
                    join role in _dbContext.Roles.AsNoTracking() on userRole.RoleId equals role.Id
                    where role.NormalizedName == IdentityRoleNames.PlatformAdmin.ToUpperInvariant()
                    select userRole.UserId)
                    .AnyAsync(cancellationToken);

                if (hasPlatformAdmin)
                {
                    await tx.CommitAsync(cancellationToken);
                    return null;
                }

                var adminId = Guid.NewGuid();
                var admin = new RetailFlowIdentityUser
                {
                    Id = adminId,
                    UserName = adminId.ToString("N"),
                    Email = email.Trim(),
                    DisplayName = displayName.Trim(),
                    StoreId = null,
                    IsActive = true,
                    EmailConfirmed = false,
                    CreatedAtUtc = _timeProvider.GetUtcNow(),
                    MfaEnrollmentStatus = MfaEnrollmentStatus.NotEnrolled
                };

                var createResult = await _userManager.CreateAsync(admin, password);
                if (!createResult.Succeeded)
                {
                    if (HasPasswordScreeningUnavailable(createResult))
                    {
                        await tx.RollbackAsync(CancellationToken.None);
                        throw new PasswordScreeningUnavailableException();
                    }

                    throw new InvalidOperationException(BuildSafeIdentityError(createResult));
                }

                var roleResult = await _userManager.AddToRoleAsync(admin, IdentityRoleNames.PlatformAdmin);
                if (!roleResult.Succeeded)
                {
                    throw new InvalidOperationException(BuildSafeIdentityError(roleResult));
                }

                await tx.CommitAsync(cancellationToken);
                return admin.Id;
            }
            catch (DbUpdateException ex) when (ex.InnerException is SqlException sqlEx && (sqlEx.Number == 2601 || sqlEx.Number == 2627))
            {
                _logger.LogInformation("PlatformAdmin already provisioned concurrently; skipping bootstrap.");
                await tx.RollbackAsync(cancellationToken);
                return null;
            }
        }
        finally
        {
            if (previousScope is not null)
            {
                _scopeAccessor.SetCurrent(previousScope);
            }
            else
            {
                _scopeAccessor.Clear();
            }
        }
    }

    public async Task<bool> DeactivateUserAsync(Guid userId, CancellationToken cancellationToken)
    {
        await using var tx = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        await UserSessionLockHelper.AcquireTransactionLockAsync(_dbContext, tx, userId, cancellationToken);

        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return false;
        }

        user.IsActive = false;
        var updateResult = await _userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
        {
            return false;
        }

        var stampResult = await _userManager.UpdateSecurityStampAsync(user);
        if (!stampResult.Succeeded)
        {
            return false;
        }

        await _dbContext.SessionTickets
            .Where(t => t.UserId == user.Id)
            .ExecuteDeleteAsync(cancellationToken);

        await tx.CommitAsync(cancellationToken);
        return true;
    }

    public Task RequestPasswordResetAsync(
        string email,
        string? storeSlug,
        CancellationToken cancellationToken) =>
        RequestOutboxEmailAsync(email, EmailCooldownPurpose.PasswordReset, cancellationToken);

    public async Task<bool> ResetPasswordAsync(ResetPasswordCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (string.IsNullOrWhiteSpace(command.Email) ||
            string.IsNullOrWhiteSpace(command.Token) ||
            string.IsNullOrWhiteSpace(command.NewPassword) ||
            command.NewPassword.Length > RetailFlowPasswordHasher.MaxPasswordLength)
        {
            return false;
        }

        var user = await _userManager.FindByEmailAsync(command.Email.Trim());
        if (user is null || !user.IsActive)
        {
            return false;
        }

        await using var tx = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        await UserSessionLockHelper.AcquireTransactionLockAsync(_dbContext, tx, user.Id, cancellationToken);

        await _dbContext.Entry(user).ReloadAsync(cancellationToken);
        if (!user.IsActive)
        {
            return false;
        }

        var result = await _userManager.ResetPasswordAsync(user, command.Token, command.NewPassword);
        if (!result.Succeeded)
        {
            if (HasPasswordScreeningUnavailable(result))
            {
                await tx.RollbackAsync(CancellationToken.None);
                throw new PasswordScreeningUnavailableException();
            }

            return false;
        }

        await _dbContext.SessionTickets
            .Where(t => t.UserId == user.Id)
            .ExecuteDeleteAsync(cancellationToken);

        await tx.CommitAsync(cancellationToken);

        try
        {
            await _emailSender.SendSecurityNotificationAsync(
                user.Email!,
                "RetailFlow Password Changed",
                "Your RetailFlow account password was recently reset. All active sessions have been revoked.",
                cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Audit: PasswordResetNotificationDeliveryFailed UserId={UserId}", user.Id);
        }

        _logger.LogInformation("Audit: PasswordResetCompleted UserId={UserId}", user.Id);
        return true;
    }

    public Task RequestEmailConfirmationAsync(
        string email,
        string? storeSlug,
        CancellationToken cancellationToken) =>
        RequestOutboxEmailAsync(email, EmailCooldownPurpose.EmailConfirmation, cancellationToken);

    private async Task RequestOutboxEmailAsync(
        string email,
        EmailCooldownPurpose purpose,
        CancellationToken cancellationToken)
    {
        var startedAt = _timeProvider.GetTimestamp();
        try
        {
            if (string.IsNullOrWhiteSpace(email))
            {
                return;
            }

            var user = await _userManager.FindByEmailAsync(email.Trim());
            if (user is null ||
                !user.IsActive ||
                string.IsNullOrWhiteSpace(user.NormalizedEmail) ||
                (purpose == EmailCooldownPurpose.EmailConfirmation && user.EmailConfirmed))
            {
                return;
            }

            var securityStampHash = SHA256.HashData(
                System.Text.Encoding.UTF8.GetBytes(user.SecurityStamp ?? string.Empty));

            var outcome = await _emailCooldownStore.TryReserveAndEnqueueOutboxAsync(
                user.Id,
                user.NormalizedEmail,
                user.StoreId,
                purpose,
                securityStampHash,
                cancellationToken);

            if (outcome == EmailCooldownReservationOutcome.Reserved)
            {
                _logger.LogInformation(
                    "Audit: EmailOutboxEnqueued Purpose={Purpose} UserId={UserId} StoreId={StoreId}",
                    purpose,
                    user.Id,
                    user.StoreId);
            }
        }
        finally
        {
            await EnforceMinimumResponseDelayAsync(startedAt, cancellationToken);
        }
    }

    private async Task EnforceMinimumResponseDelayAsync(
        long startedAt,
        CancellationToken cancellationToken)
    {
        var floorMs = _emailOutboxOptions.MinimumResponseMilliseconds;
        if (floorMs <= 0 || cancellationToken.IsCancellationRequested)
        {
            return;
        }

        var floor = TimeSpan.FromMilliseconds(floorMs);
        var elapsed = _timeProvider.GetElapsedTime(startedAt);
        if (elapsed < floor)
        {
            await Task.Delay(floor - elapsed, _timeProvider, cancellationToken);
        }
    }

    public async Task<bool> ConfirmEmailAsync(ConfirmEmailCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (command.UserId == Guid.Empty || string.IsNullOrWhiteSpace(command.Token))
        {
            return false;
        }

        var user = await _userManager.FindByIdAsync(command.UserId.ToString());
        if (user is null || !user.IsActive || user.EmailConfirmed)
        {
            return false;
        }

        var result = await _userManager.ConfirmEmailAsync(user, command.Token);
        if (result.Succeeded)
        {
            _logger.LogInformation("Audit: EmailConfirmed UserId={UserId}", user.Id);
        }

        return result.Succeeded;
    }

    public async Task<TwoFactorSetupDto?> BeginTwoFactorSetupAsync(
        Guid userId,
        string issuer,
        BeginTwoFactorSetupCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user is null || !user.IsActive)
        {
            return null;
        }

        // Enrolled accounts must never receive their existing secret or re-enter initial setup.
        if (user.TwoFactorEnabled ||
            user.MfaEnrollmentStatus is MfaEnrollmentStatus.Enabled or MfaEnrollmentStatus.ReplacementPending)
        {
            return null;
        }

        if (string.IsNullOrEmpty(command.CurrentPassword) ||
            !await _userManager.CheckPasswordAsync(user, command.CurrentPassword))
        {
            return null;
        }

        var now = _timeProvider.GetUtcNow();
        var rawSecret = TotpCryptoHelper.GenerateBase32Secret();
        var expiresAt = now.Add(PendingMfaSetupLifetime);

        user.ProtectedPendingAuthenticatorKey = TotpCryptoHelper.ProtectSecret(_dataProtectionProvider, rawSecret);
        user.MfaEnrollmentStatus = MfaEnrollmentStatus.EnrollmentPending;
        user.MfaPendingExpiresAtUtc = expiresAt;

        var updateResult = await _userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
        {
            return null;
        }

        _logger.LogInformation("Audit: MfaSetupInitiated UserId={UserId}", user.Id);
        return BuildSetupDto(rawSecret, issuer, user.Email ?? user.Id.ToString(), expiresAt);
    }

    public async Task<TwoFactorRecoveryCodesDto?> EnableTwoFactorAsync(
        Guid userId,
        EnableTwoFactorCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user is null ||
            !user.IsActive ||
            user.TwoFactorEnabled ||
            user.MfaEnrollmentStatus != MfaEnrollmentStatus.EnrollmentPending ||
            string.IsNullOrWhiteSpace(user.ProtectedPendingAuthenticatorKey))
        {
            return null;
        }

        var now = _timeProvider.GetUtcNow();
        if (!user.MfaPendingExpiresAtUtc.HasValue || user.MfaPendingExpiresAtUtc.Value <= now)
        {
            user.MfaEnrollmentStatus = MfaEnrollmentStatus.NotEnrolled;
            user.ProtectedPendingAuthenticatorKey = null;
            user.MfaPendingExpiresAtUtc = null;
            await _userManager.UpdateAsync(user);
            return null;
        }

        if (user.MfaLockoutEndUtc.HasValue && user.MfaLockoutEndUtc.Value > now)
        {
            return null;
        }

        var rawSecret = TotpCryptoHelper.UnprotectSecret(_dataProtectionProvider, user.ProtectedPendingAuthenticatorKey);
        if (!await VerifyTotpAgainstSecretWithReplayAndLockoutAsync(user, rawSecret, command.Code, now, cancellationToken))
        {
            return null;
        }

        await using var tx = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        await UserSessionLockHelper.AcquireTransactionLockAsync(_dbContext, tx, user.Id, cancellationToken);

        var tokenResult = await _userManager.SetAuthenticationTokenAsync(user, InternalLoginProvider, AuthenticatorKeyTokenName, rawSecret);
        if (!tokenResult.Succeeded)
        {
            return null;
        }

        var enableResult = await _userManager.SetTwoFactorEnabledAsync(user, true);
        if (!enableResult.Succeeded)
        {
            return null;
        }

        user.MfaEnrollmentStatus = MfaEnrollmentStatus.Enabled;
        user.ProtectedPendingAuthenticatorKey = null;
        user.MfaPendingExpiresAtUtc = null;

        var updateResult = await _userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
        {
            return null;
        }

        var stampResult = await _userManager.UpdateSecurityStampAsync(user);
        if (!stampResult.Succeeded)
        {
            return null;
        }

        var recoveryCodes = await _userManager.GenerateNewTwoFactorRecoveryCodesAsync(user, 10);
        if (recoveryCodes is null)
        {
            return null;
        }

        await tx.CommitAsync(cancellationToken);

        if (_httpContextAccessor.HttpContext is not null)
        {
            await SignInSessionAsync(user, isPersistent: true, mfaVerifiedInSession: true, revokeOtherSessions: true);
        }

        _logger.LogInformation("Audit: MfaEnabled UserId={UserId}", user.Id);
        return new TwoFactorRecoveryCodesDto([.. recoveryCodes]);
    }

    public async Task<TwoFactorSetupDto?> BeginTwoFactorReplacementAsync(
        Guid userId,
        string issuer,
        BeginTwoFactorReplacementCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user is null || !user.IsActive || !user.TwoFactorEnabled)
        {
            return null;
        }

        if (!await VerifyStepUpCredentialsAsync(user, command.CurrentPassword, command.CurrentTwoFactorCode, command.RecoveryCode, cancellationToken))
        {
            return null;
        }

        var now = _timeProvider.GetUtcNow();
        var rawSecret = TotpCryptoHelper.GenerateBase32Secret();
        var expiresAt = now.Add(PendingMfaSetupLifetime);

        user.ProtectedPendingAuthenticatorKey = TotpCryptoHelper.ProtectSecret(_dataProtectionProvider, rawSecret);
        user.MfaEnrollmentStatus = MfaEnrollmentStatus.ReplacementPending;
        user.MfaPendingExpiresAtUtc = expiresAt;

        var updateResult = await _userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
        {
            return null;
        }

        _logger.LogInformation("Audit: MfaReplacementInitiated UserId={UserId}", user.Id);
        return BuildSetupDto(rawSecret, issuer, user.Email ?? user.Id.ToString(), expiresAt);
    }

    public async Task<TwoFactorRecoveryCodesDto?> ConfirmTwoFactorReplacementAsync(
        Guid userId,
        ConfirmTwoFactorReplacementCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user is null ||
            !user.IsActive ||
            !user.TwoFactorEnabled ||
            user.MfaEnrollmentStatus != MfaEnrollmentStatus.ReplacementPending ||
            string.IsNullOrWhiteSpace(user.ProtectedPendingAuthenticatorKey))
        {
            return null;
        }

        var now = _timeProvider.GetUtcNow();
        if (!user.MfaPendingExpiresAtUtc.HasValue || user.MfaPendingExpiresAtUtc.Value <= now)
        {
            user.MfaEnrollmentStatus = MfaEnrollmentStatus.Enabled;
            user.ProtectedPendingAuthenticatorKey = null;
            user.MfaPendingExpiresAtUtc = null;
            await _userManager.UpdateAsync(user);
            return null;
        }

        if (user.MfaLockoutEndUtc.HasValue && user.MfaLockoutEndUtc.Value > now)
        {
            return null;
        }

        var rawSecret = TotpCryptoHelper.UnprotectSecret(_dataProtectionProvider, user.ProtectedPendingAuthenticatorKey);
        if (!TotpCryptoHelper.VerifyCodeWithTimeStep(rawSecret, command.NewCode, now, out var newStep))
        {
            await RecordMfaFailureAsync(user, now, cancellationToken);
            return null;
        }

        await using var tx = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        await UserSessionLockHelper.AcquireTransactionLockAsync(_dbContext, tx, user.Id, cancellationToken);

        var tokenResult = await _userManager.SetAuthenticationTokenAsync(user, InternalLoginProvider, AuthenticatorKeyTokenName, rawSecret);
        if (!tokenResult.Succeeded)
        {
            return null;
        }

        user.MfaEnrollmentStatus = MfaEnrollmentStatus.Enabled;
        user.ProtectedPendingAuthenticatorKey = null;
        user.MfaPendingExpiresAtUtc = null;
        user.LastUsedTotpTimeStep = newStep;
        user.MfaFailedAttempts = 0;
        user.MfaLockoutEndUtc = null;

        var updateResult = await _userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
        {
            return null;
        }

        var stampResult = await _userManager.UpdateSecurityStampAsync(user);
        if (!stampResult.Succeeded)
        {
            return null;
        }

        var recoveryCodes = await _userManager.GenerateNewTwoFactorRecoveryCodesAsync(user, 10);
        if (recoveryCodes is null)
        {
            return null;
        }

        await _dbContext.SessionTickets
            .Where(t => t.UserId == user.Id)
            .ExecuteDeleteAsync(cancellationToken);

        await tx.CommitAsync(cancellationToken);

        if (_httpContextAccessor.HttpContext is not null)
        {
            await _signInManager.SignOutAsync();
        }

        _logger.LogInformation("Audit: MfaReplaced UserId={UserId}", user.Id);
        return new TwoFactorRecoveryCodesDto([.. recoveryCodes]);
    }

    public async Task<bool> DisableTwoFactorAsync(
        Guid userId,
        DisableTwoFactorCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user is null || !user.IsActive || !user.TwoFactorEnabled)
        {
            return false;
        }

        if (!await VerifyStepUpCredentialsAsync(user, command.CurrentPassword, command.TwoFactorCode, command.RecoveryCode, cancellationToken))
        {
            return false;
        }

        await using var tx = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        await UserSessionLockHelper.AcquireTransactionLockAsync(_dbContext, tx, user.Id, cancellationToken);

        var disableResult = await _userManager.SetTwoFactorEnabledAsync(user, false);
        if (!disableResult.Succeeded)
        {
            return false;
        }

        await _userManager.RemoveAuthenticationTokenAsync(user, InternalLoginProvider, AuthenticatorKeyTokenName);

        user.MfaEnrollmentStatus = MfaEnrollmentStatus.NotEnrolled;
        user.ProtectedPendingAuthenticatorKey = null;
        user.MfaPendingExpiresAtUtc = null;
        user.LastUsedTotpTimeStep = null;
        user.MfaFailedAttempts = 0;
        user.MfaLockoutEndUtc = null;

        var updateResult = await _userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
        {
            return false;
        }

        await _userManager.UpdateSecurityStampAsync(user);
        await _dbContext.SessionTickets
            .Where(t => t.UserId == user.Id)
            .ExecuteDeleteAsync(cancellationToken);

        await tx.CommitAsync(cancellationToken);

        if (_httpContextAccessor.HttpContext is not null)
        {
            await _signInManager.SignOutAsync();
        }

        _logger.LogInformation("Audit: MfaDisabled UserId={UserId}", user.Id);
        return true;
    }

    public async Task<TwoFactorRecoveryCodesDto?> RegenerateRecoveryCodesAsync(
        Guid userId,
        RegenerateRecoveryCodesCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user is null || !user.IsActive || !user.TwoFactorEnabled)
        {
            return null;
        }

        var activeSecret = await _userManager.GetAuthenticatorKeyAsync(user);
        if (string.IsNullOrWhiteSpace(activeSecret))
        {
            return null;
        }

        var now = _timeProvider.GetUtcNow();
        if (!await VerifyTotpAgainstSecretWithReplayAndLockoutAsync(user, activeSecret, command.TwoFactorCode, now, cancellationToken))
        {
            return null;
        }

        var currentHadMfa = _httpContextAccessor.HttpContext?.User?.HasClaim("amr", "mfa") == true;
        await _userManager.UpdateSecurityStampAsync(user);
        var codes = await _userManager.GenerateNewTwoFactorRecoveryCodesAsync(user, 10);
        if (codes is null)
        {
            return null;
        }

        if (_httpContextAccessor.HttpContext is not null)
        {
            await SignInSessionAsync(user, isPersistent: true, mfaVerifiedInSession: currentHadMfa, revokeOtherSessions: true);
        }

        _logger.LogInformation("Audit: MfaRecoveryCodesRegenerated UserId={UserId}", user.Id);
        return new TwoFactorRecoveryCodesDto([.. codes]);
    }

    public async Task<bool> ChangePasswordAsync(
        Guid userId,
        ChangePasswordCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (string.IsNullOrEmpty(command.CurrentPassword) || string.IsNullOrEmpty(command.NewPassword))
        {
            return false;
        }

        await using var tx = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        await UserSessionLockHelper.AcquireTransactionLockAsync(_dbContext, tx, userId, cancellationToken);

        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user is null || !user.IsActive)
        {
            return false;
        }

        var result = await _userManager.ChangePasswordAsync(user, command.CurrentPassword, command.NewPassword);
        if (!result.Succeeded)
        {
            if (HasPasswordScreeningUnavailable(result))
            {
                await tx.RollbackAsync(CancellationToken.None);
                throw new PasswordScreeningUnavailableException();
            }

            return false;
        }

        await _userManager.UpdateSecurityStampAsync(user);
        await _dbContext.SessionTickets
            .Where(t => t.UserId == user.Id)
            .ExecuteDeleteAsync(cancellationToken);

        await tx.CommitAsync(cancellationToken);

        if (_httpContextAccessor.HttpContext is not null)
        {
            await _signInManager.SignOutAsync();
        }

        _logger.LogInformation("Audit: PasswordChanged UserId={UserId}", user.Id);
        return true;
    }

    public async Task<IReadOnlyList<UserSessionDto>> GetActiveSessionsAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        var now = _timeProvider.GetUtcNow();
        var tickets = await _dbContext.SessionTickets
            .AsNoTracking()
            .Where(t => t.UserId == userId && t.ExpiresAtUtc > now)
            .OrderByDescending(t => t.LastSeenAtUtc)
            .Select(t => new { t.Key, t.StoreId, t.CreatedAtUtc, t.LastSeenAtUtc, t.ExpiresAtUtc })
            .ToListAsync(cancellationToken);

        return tickets
            .Select(t => new UserSessionDto(
                Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(t.Key)))[..16],
                t.StoreId,
                t.CreatedAtUtc,
                t.LastSeenAtUtc,
                t.ExpiresAtUtc))
            .ToList();
    }

    public async Task<RevokeSessionsResult> RevokeAllSessionsAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        await using var tx = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        await UserSessionLockHelper.AcquireTransactionLockAsync(_dbContext, tx, userId, cancellationToken);

        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return new RevokeSessionsResult(0);
        }

        await _userManager.UpdateSecurityStampAsync(user);
        var deleted = await _dbContext.SessionTickets
            .Where(t => t.UserId == user.Id)
            .ExecuteDeleteAsync(cancellationToken);

        await tx.CommitAsync(cancellationToken);

        if (_httpContextAccessor.HttpContext is not null)
        {
            await _signInManager.SignOutAsync();
        }

        _logger.LogInformation("Audit: AllSessionsRevoked UserId={UserId} Count={Count}", user.Id, deleted);
        return new RevokeSessionsResult(deleted);
    }

    private async Task<AuthSignInResult> VerifyPasswordAndSignInAsync(
        RetailFlowIdentityUser user,
        AppRole role,
        LoginCommand command,
        CancellationToken cancellationToken)
    {
        var wasAlreadyLockedOut = await _userManager.IsLockedOutAsync(user);
        var wasTrackedBeforeCheck = _dbContext.Entry(user).State != EntityState.Detached;
        var storedHash = user.PasswordHash ?? string.Empty;
        var checkResult = await _signInManager.CheckPasswordSignInAsync(user, command.Password, lockoutOnFailure: true);

        if (!checkResult.Succeeded && !checkResult.IsLockedOut && !checkResult.IsNotAllowed)
        {
            var latestHash = await _dbContext.Users
                .AsNoTracking()
                .Where(u => u.Id == user.Id)
                .Select(u => u.PasswordHash)
                .SingleOrDefaultAsync(cancellationToken);

            if (!string.Equals(latestHash, storedHash, StringComparison.Ordinal))
            {
                var freshUser = await _userManager.FindByIdAsync(user.Id.ToString());
                if (freshUser is not null)
                {
                    user = freshUser;
                    wasTrackedBeforeCheck = _dbContext.Entry(user).State != EntityState.Detached;
                    storedHash = user.PasswordHash ?? string.Empty;
                    checkResult = await _signInManager.CheckPasswordSignInAsync(user, command.Password, lockoutOnFailure: true);
                }
            }
        }

        if (checkResult.IsLockedOut)
        {
            if (wasAlreadyLockedOut)
            {
                VerifyDummyPassword(command.Password);
            }

            return new AuthSignInResult(AuthSignInOutcome.LockedOut);
        }

        if (checkResult.IsNotAllowed)
        {
            VerifyDummyPassword(command.Password);
            return new AuthSignInResult(AuthSignInOutcome.NotAllowed);
        }

        if (!checkResult.Succeeded)
        {
            return new AuthSignInResult(AuthSignInOutcome.Failed);
        }

        // ScopedUserStore.UpdateAsync detaches the user when an internal Identity save (such as
        // transparent rehash inside CheckPasswordSignInAsync) fails concurrency validation.
        // Perform a single bounded reload + revalidation against the current persisted state.
        if (wasTrackedBeforeCheck && _dbContext.Entry(user).State == EntityState.Detached)
        {
            _logger.LogWarning(
                "Audit: DetachedUserAfterPasswordCheckAttemptingBoundedRevalidation UserId={UserId}",
                user.Id);

            var reloadedUser = await _userManager.FindByIdAsync(user.Id.ToString());
            if (reloadedUser is null || !reloadedUser.IsActive || reloadedUser.StoreId != user.StoreId)
            {
                return new AuthSignInResult(AuthSignInOutcome.Failed);
            }

            if (role == AppRole.PlatformAdmin)
            {
                if (reloadedUser.StoreId is not null ||
                    !await _userManager.IsInRoleAsync(reloadedUser, IdentityRoleNames.PlatformAdmin))
                {
                    return new AuthSignInResult(AuthSignInOutcome.Failed);
                }
            }
            else if (ResolveSingleStoreRole(await _userManager.GetRolesAsync(reloadedUser)) != role)
            {
                return new AuthSignInResult(AuthSignInOutcome.Failed);
            }

            user = reloadedUser;
            wasAlreadyLockedOut = await _userManager.IsLockedOutAsync(user);
            checkResult = await _signInManager.CheckPasswordSignInAsync(user, command.Password, lockoutOnFailure: true);

            if (checkResult.IsLockedOut)
            {
                if (wasAlreadyLockedOut)
                {
                    VerifyDummyPassword(command.Password);
                }

                return new AuthSignInResult(AuthSignInOutcome.LockedOut);
            }

            if (checkResult.IsNotAllowed)
            {
                VerifyDummyPassword(command.Password);
                return new AuthSignInResult(AuthSignInOutcome.NotAllowed);
            }

            if (!checkResult.Succeeded || _dbContext.Entry(user).State == EntityState.Detached)
            {
                return new AuthSignInResult(AuthSignInOutcome.Failed);
            }
        }

        var currentHash = user.PasswordHash ?? string.Empty;
        if (!await PersistTransparentRehashIfNeededAsync(user, currentHash, command.Password, cancellationToken))
        {
            return new AuthSignInResult(AuthSignInOutcome.Failed);
        }

        var mfaRequired =
            (role == AppRole.PlatformAdmin && _platformSecurityOptions.RequireAdminMfa) ||
            (role == AppRole.MerchantOwner && _platformSecurityOptions.RequireMerchantMfa);
        var mfaVerifiedInSession = false;

        if (user.TwoFactorEnabled)
        {
            var now = _timeProvider.GetUtcNow();
            if (user.MfaLockoutEndUtc.HasValue && user.MfaLockoutEndUtc.Value > now)
            {
                return new AuthSignInResult(AuthSignInOutcome.LockedOut);
            }

            if (string.IsNullOrWhiteSpace(command.TwoFactorCode) && string.IsNullOrWhiteSpace(command.RecoveryCode))
            {
                if (role == AppRole.MerchantOwner && _platformSecurityOptions.RequireMerchantMfa && user.StoreId.HasValue)
                {
                    var challenge = await CreateMfaChallengeAsync(
                        user.Id,
                        user.StoreId.Value,
                        MfaChallenge.PurposeVerification,
                        now,
                        cancellationToken);
                    _logger.LogInformation(
                        "Audit: MerchantMfaChallengeIssued Purpose={Purpose} StoreId={StoreId} UserId={UserId}",
                        MfaChallenge.PurposeVerification,
                        user.StoreId.Value,
                        user.Id);
                    return new AuthSignInResult(AuthSignInOutcome.RequiresTwoFactor, MfaChallenge: challenge);
                }

                return new AuthSignInResult(AuthSignInOutcome.RequiresTwoFactor);
            }

            var twoFactorPassed = false;
            if (!string.IsNullOrWhiteSpace(command.TwoFactorCode))
            {
                var activeSecret = await _userManager.GetAuthenticatorKeyAsync(user);
                if (!string.IsNullOrWhiteSpace(activeSecret))
                {
                    twoFactorPassed = await VerifyTotpAgainstSecretWithReplayAndLockoutAsync(
                        user,
                        activeSecret,
                        command.TwoFactorCode,
                        now,
                        cancellationToken);
                }

                if (twoFactorPassed)
                {
                    _logger.LogInformation("Audit: MfaVerificationSucceeded UserId={UserId} Method=Totp", user.Id);
                }
                else
                {
                    _logger.LogWarning("Audit: MfaVerificationFailed UserId={UserId} Method=Totp", user.Id);
                }
            }
            else if (!string.IsNullOrWhiteSpace(command.RecoveryCode))
            {
                var redeemResult = await _userManager.RedeemTwoFactorRecoveryCodeAsync(
                    user,
                    command.RecoveryCode.Replace(" ", string.Empty, StringComparison.Ordinal));
                twoFactorPassed = redeemResult.Succeeded;

                if (twoFactorPassed)
                {
                    _logger.LogInformation("Audit: MfaRecoveryCodeUsed UserId={UserId}", user.Id);
                }
                else
                {
                    await RecordMfaFailureAsync(user, now, cancellationToken);
                    _logger.LogWarning("Audit: MfaVerificationFailed UserId={UserId} Method=RecoveryCode", user.Id);
                }
            }

            if (!twoFactorPassed)
            {
                var lockedAfterFailure = user.MfaLockoutEndUtc.HasValue && user.MfaLockoutEndUtc.Value > now;
                return new AuthSignInResult(lockedAfterFailure ? AuthSignInOutcome.LockedOut : AuthSignInOutcome.RequiresTwoFactor);
            }

            mfaVerifiedInSession = true;
        }
        else if (mfaRequired)
        {
            if (role == AppRole.MerchantOwner && user.StoreId.HasValue)
            {
                var challenge = await CreateMfaChallengeAsync(
                    user.Id,
                    user.StoreId.Value,
                    MfaChallenge.PurposeEnrollment,
                    _timeProvider.GetUtcNow(),
                    cancellationToken);
                _logger.LogInformation(
                    "Audit: MerchantMfaChallengeIssued Purpose={Purpose} StoreId={StoreId} UserId={UserId}",
                    MfaChallenge.PurposeEnrollment,
                    user.StoreId.Value,
                    user.Id);
                return new AuthSignInResult(
                    AuthSignInOutcome.MfaEnrollmentRequired,
                    MfaChallenge: challenge);
            }

            // PlatformAdmin without MFA receives a restricted enrollment-only session.
            if (_httpContextAccessor.HttpContext is not null)
            {
                await SignInSessionAsync(user, isPersistent: false, mfaVerifiedInSession: false);
            }

            return new AuthSignInResult(
                AuthSignInOutcome.MfaEnrollmentRequired,
                new AuthenticatedUserDto(user.Id, user.StoreId, user.Email!, user.DisplayName, role, MfaRequiredForPlatformAccess: true));
        }

        if (_httpContextAccessor.HttpContext is not null)
        {
            await SignInSessionAsync(user, isPersistent: true, mfaVerifiedInSession);
        }

        return new AuthSignInResult(
            AuthSignInOutcome.Succeeded,
            new AuthenticatedUserDto(user.Id, user.StoreId, user.Email!, user.DisplayName, role));
    }

    private Task SignInSessionAsync(
        RetailFlowIdentityUser user,
        bool isPersistent,
        bool mfaVerifiedInSession,
        bool revokeOtherSessions = false)
    {
        var props = new AuthenticationProperties { IsPersistent = isPersistent };
        if (revokeOtherSessions)
        {
            props.Items["rf_revoke_other_sessions"] = "true";
        }

        return mfaVerifiedInSession
            ? _signInManager.SignInWithClaimsAsync(user, props, [new Claim("amr", "mfa")])
            : _signInManager.SignInAsync(user, props);
    }

    private async Task<bool> VerifyStepUpCredentialsAsync(
        RetailFlowIdentityUser user,
        string? currentPassword,
        string? twoFactorCode,
        string? recoveryCode,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(currentPassword) ||
            !await _userManager.CheckPasswordAsync(user, currentPassword))
        {
            return false;
        }

        if (!user.TwoFactorEnabled)
        {
            return true;
        }

        var now = _timeProvider.GetUtcNow();
        if (user.MfaLockoutEndUtc.HasValue && user.MfaLockoutEndUtc.Value > now)
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(twoFactorCode))
        {
            var activeSecret = await _userManager.GetAuthenticatorKeyAsync(user);
            if (!string.IsNullOrWhiteSpace(activeSecret) &&
                await VerifyTotpAgainstSecretWithReplayAndLockoutAsync(user, activeSecret, twoFactorCode, now, cancellationToken))
            {
                return true;
            }

            return false;
        }

        if (!string.IsNullOrWhiteSpace(recoveryCode))
        {
            var redeem = await _userManager.RedeemTwoFactorRecoveryCodeAsync(
                user,
                recoveryCode.Replace(" ", string.Empty, StringComparison.Ordinal));
            if (redeem.Succeeded)
            {
                return true;
            }

            await RecordMfaFailureAsync(user, now, cancellationToken);
        }

        return false;
    }

    private async Task<bool> VerifyTotpAgainstSecretWithReplayAndLockoutAsync(
        RetailFlowIdentityUser user,
        string base32Secret,
        string? providedCode,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (user.MfaLockoutEndUtc.HasValue && user.MfaLockoutEndUtc.Value > now)
        {
            return false;
        }

        if (!TotpCryptoHelper.VerifyCodeWithTimeStep(base32Secret, providedCode, now, out var matchedTimeStep))
        {
            await RecordMfaFailureAsync(user, now, cancellationToken);
            return false;
        }

        if (user.LastUsedTotpTimeStep.HasValue && matchedTimeStep <= user.LastUsedTotpTimeStep.Value)
        {
            _logger.LogWarning("Audit: TotpReplayRejected UserId={UserId}", user.Id);
            return false;
        }

        // Atomically claim the time-step, reset MFA failure state, and rotate ConcurrencyStamp
        // to prevent concurrent TOTP replay and stale UserManager overwrites.
        var expectedStamp = user.ConcurrencyStamp;
        var newStamp = Guid.NewGuid().ToString();
        var affected = await _dbContext.Users
            .Where(u => u.Id == user.Id &&
                        u.ConcurrencyStamp == expectedStamp &&
                        (u.LastUsedTotpTimeStep == null || u.LastUsedTotpTimeStep < matchedTimeStep))
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(u => u.LastUsedTotpTimeStep, matchedTimeStep)
                    .SetProperty(u => u.MfaFailedAttempts, 0)
                    .SetProperty(u => u.MfaLockoutEndUtc, (DateTimeOffset?)null)
                    .SetProperty(u => u.ConcurrencyStamp, newStamp),
                cancellationToken);

        if (affected != 1)
        {
            _logger.LogWarning("Audit: ConcurrentTotpReplayOrConcurrencyRejected UserId={UserId}", user.Id);
            return false;
        }

        SyncTrackedProperty(user, u => u.LastUsedTotpTimeStep, (long?)matchedTimeStep);
        SyncTrackedProperty(user, u => u.MfaFailedAttempts, 0);
        SyncTrackedProperty(user, u => u.MfaLockoutEndUtc, (DateTimeOffset?)null);
        SyncTrackedProperty(user, u => u.ConcurrencyStamp, (string?)newStamp);
        return true;
    }

    private async Task RecordMfaFailureAsync(
        RetailFlowIdentityUser user,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        const int maxConcurrencyRetries = 5;
        var lockoutUntil = now.Add(MfaLockoutDuration);
        var expectedStamp = user.ConcurrencyStamp;

        for (var attempt = 1; attempt <= maxConcurrencyRetries; attempt++)
        {
            var newStamp = Guid.NewGuid().ToString();
            var affected = await _dbContext.Users
                .Where(u => u.Id == user.Id && u.ConcurrencyStamp == expectedStamp)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(u => u.MfaFailedAttempts, u => u.MfaFailedAttempts + 1)
                        .SetProperty(
                            u => u.MfaLockoutEndUtc,
                            u => u.MfaFailedAttempts + 1 >= MaxMfaFailedAttempts ? lockoutUntil : u.MfaLockoutEndUtc)
                        .SetProperty(u => u.ConcurrencyStamp, newStamp),
                    cancellationToken);

            if (affected == 1)
            {
                var updated = await _dbContext.Users
                    .AsNoTracking()
                    .Where(u => u.Id == user.Id)
                    .Select(u => new { u.MfaFailedAttempts, u.MfaLockoutEndUtc })
                    .SingleOrDefaultAsync(cancellationToken);

                if (updated is not null)
                {
                    SyncTrackedProperty(user, u => u.MfaFailedAttempts, updated.MfaFailedAttempts);
                    SyncTrackedProperty(user, u => u.MfaLockoutEndUtc, updated.MfaLockoutEndUtc);
                }

                SyncTrackedProperty(user, u => u.ConcurrencyStamp, (string?)newStamp);

                _logger.LogWarning(
                    "Audit: MfaVerificationFailed UserId={UserId} FailedAttempts={FailedAttempts}",
                    user.Id,
                    user.MfaFailedAttempts);
                return;
            }

            if (attempt < maxConcurrencyRetries)
            {
                expectedStamp = await _dbContext.Users
                    .AsNoTracking()
                    .Where(u => u.Id == user.Id)
                    .Select(u => u.ConcurrencyStamp)
                    .SingleOrDefaultAsync(cancellationToken);
            }
        }

        throw new DbUpdateConcurrencyException(
            $"Failed to record MFA failure due to concurrent ConcurrencyStamp updates for UserId={user.Id}.");
    }

    private async Task<bool> PersistTransparentRehashIfNeededAsync(
        RetailFlowIdentityUser user,
        string previousHash,
        string password,
        CancellationToken cancellationToken)
    {
        var verifyResult = _passwordHasher.VerifyHashedPassword(user, previousHash, password);
        if (verifyResult != PasswordVerificationResult.SuccessRehashNeeded)
        {
            return true;
        }

        try
        {
            var upgradedHash = _passwordHasher.HashPassword(user, password);
            var expectedStamp = user.ConcurrencyStamp;
            var newStamp = Guid.NewGuid().ToString();

            var rowsAffected = await _dbContext.Users
                .Where(u => u.Id == user.Id &&
                            u.PasswordHash == previousHash &&
                            u.ConcurrencyStamp == expectedStamp)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(u => u.PasswordHash, upgradedHash)
                        .SetProperty(u => u.ConcurrencyStamp, newStamp),
                    cancellationToken);

            if (rowsAffected == 1)
            {
                SyncTrackedProperty(user, u => u.PasswordHash, upgradedHash);
                SyncTrackedProperty(user, u => u.ConcurrencyStamp, (string?)newStamp);
                return true;
            }

            _logger.LogWarning(
                "Audit: ConcurrentPasswordRehashRejected UserId={UserId} RowsAffected={RowsAffected}",
                user.Id,
                rowsAffected);
            return false;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to persist transparent password rehash for UserId={UserId}.", user.Id);
            return true;
        }
    }

    /// <summary>
    /// Synchronizes an in-memory property and its EF Core Change Tracker snapshot after an
    /// ExecuteUpdateAsync call so subsequent SaveChangesAsync/UserManager calls do not treat
    /// the already-persisted value as a dirty modification against a stale OriginalValue.
    /// </summary>
    private void SyncTrackedProperty<TProperty>(
        RetailFlowIdentityUser user,
        Expression<Func<RetailFlowIdentityUser, TProperty>> propertyExpression,
        TProperty newValue)
    {
        var entry = _dbContext.Entry(user);
        var property = entry.Property(propertyExpression);
        property.CurrentValue = newValue;
        if (entry.State != EntityState.Detached)
        {
            property.OriginalValue = newValue;
            property.IsModified = false;
        }
    }

    private async Task EnsureSystemRolesSeededAsync()
    {
        foreach (var role in new[] { AppRole.Customer, AppRole.MerchantOwner, AppRole.PlatformAdmin })
        {
            var roleName = IdentityRoleNames.FromAppRole(role);
            if (!await _roleManager.RoleExistsAsync(roleName))
            {
                var identityRole = new RetailFlowIdentityRole
                {
                    Id = RetailFlowIdentityRole.GetSystemRoleId(role),
                    Name = roleName,
                    NormalizedName = roleName.ToUpperInvariant()
                };

                var result = await _roleManager.CreateAsync(identityRole);
                if (!result.Succeeded && !await _roleManager.RoleExistsAsync(roleName))
                {
                    throw new InvalidOperationException(BuildSafeIdentityError(result));
                }
            }
        }
    }

    private void EnsureScopeMatches(IdentityLookupScope expected)
    {
        var current = _scopeAccessor.Current;
        if (current is null || current != expected)
        {
            _scopeAccessor.SetCurrent(expected);
        }
    }

    private static AppRole? ResolveSingleStoreRole(IList<string> roles)
    {
        if (roles.Contains(IdentityRoleNames.PlatformAdmin, StringComparer.OrdinalIgnoreCase))
        {
            return null;
        }

        if (roles.Contains(IdentityRoleNames.MerchantOwner, StringComparer.OrdinalIgnoreCase))
        {
            return AppRole.MerchantOwner;
        }

        if (roles.Contains(IdentityRoleNames.Customer, StringComparer.OrdinalIgnoreCase))
        {
            return AppRole.Customer;
        }

        return null;
    }

    private static TwoFactorSetupDto BuildSetupDto(
        string unformattedKey,
        string issuer,
        string accountEmail,
        DateTimeOffset expiresAt)
    {
        var formattedKey = TotpCryptoHelper.FormatSharedKey(unformattedKey);
        var encodedIssuer = UrlEncoder.Default.Encode(issuer);
        var encodedEmail = UrlEncoder.Default.Encode(accountEmail);
        var authenticatorUri = string.Format(
            CultureInfo.InvariantCulture,
            "otpauth://totp/{0}:{1}?secret={2}&issuer={0}&digits=6",
            encodedIssuer,
            encodedEmail,
            unformattedKey);

        return new TwoFactorSetupDto(formattedKey, authenticatorUri, expiresAt);
    }

    public async Task<AuthenticatedUserDto> AcceptMerchantInvitationAsync(
        Guid storeId,
        AcceptMerchantInvitationCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (storeId == Guid.Empty)
        {
            throw new ArgumentException("StoreId is required.", nameof(storeId));
        }

        var rawToken = command.Token?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(rawToken) || rawToken.Length > 512)
        {
            throw new IdentityOperationException("Invalid or expired invitation token.");
        }

        var displayName = command.DisplayName?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(displayName) || displayName.Length > 150)
        {
            throw new IdentityOperationException("DisplayName is required and cannot exceed 150 characters.");
        }

        if (string.IsNullOrWhiteSpace(command.Password) ||
            command.Password.Length > RetailFlowPasswordHasher.MaxPasswordLength)
        {
            throw new IdentityOperationException("Password length is invalid.");
        }

        var store = await _dbContext.Stores
            .AsNoTracking()
            .Where(s => s.Id == storeId)
            .Select(s => new { s.Id, s.Status })
            .SingleOrDefaultAsync(cancellationToken);

        if (store is null)
        {
            throw new IdentityOperationException("Invalid or expired invitation token.");
        }

        if (store.Status != StoreStatus.Active)
        {
            throw new IdentityOperationException(
                "Invitations cannot be accepted while the store is not Active.",
                isConflict: true);
        }

        var tokenHash = SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(rawToken));
        var invitation = await _dbContext.MerchantInvitations
            .SingleOrDefaultAsync(
                i => i.StoreId == storeId && i.TokenHash == tokenHash,
                cancellationToken);

        if (invitation is null || !CryptographicOperations.FixedTimeEquals(invitation.TokenHash, tokenHash))
        {
            throw new IdentityOperationException("Invalid or expired invitation token.");
        }

        if (invitation.Status != MerchantInvitationStatus.Pending)
        {
            throw new IdentityOperationException(
                "This invitation has already been used or revoked.",
                isConflict: true);
        }

        var nowUtc = _timeProvider.GetUtcNow();
        if (invitation.ExpiresAtUtc <= nowUtc)
        {
            invitation.MarkExpired();
            await _dbContext.SaveChangesAsync(cancellationToken);
            throw new IdentityOperationException("This invitation has expired.");
        }

        var previousScope = _scopeAccessor.Current;
        _scopeAccessor.SetCurrent(IdentityLookupScope.ForStore(storeId));

        try
        {
            await EnsureSystemRolesSeededAsync();

            var existingInStore = await _dbContext.Users
                .AsNoTracking()
                .AnyAsync(
                    u => u.StoreId == storeId && u.NormalizedEmail == invitation.NormalizedEmail,
                    cancellationToken);

            if (existingInStore)
            {
                throw new IdentityOperationException(
                    "An account with this email already exists in this store.",
                    isConflict: true);
            }

            var userId = Guid.NewGuid();
            var user = new RetailFlowIdentityUser
            {
                Id = userId,
                UserName = userId.ToString("N"),
                Email = invitation.IntendedEmail,
                DisplayName = displayName,
                StoreId = storeId,
                IsActive = true,
                EmailConfirmed = true,
                CreatedAtUtc = nowUtc,
                MfaEnrollmentStatus = MfaEnrollmentStatus.NotEnrolled
            };

            await using var tx = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
            var createResult = await _userManager.CreateAsync(user, command.Password);
            if (!createResult.Succeeded)
            {
                await tx.RollbackAsync(CancellationToken.None);
                if (HasPasswordScreeningUnavailable(createResult))
                {
                    throw new PasswordScreeningUnavailableException();
                }

                throw BuildIdentityOperationException(createResult);
            }

            var roleResult = await _userManager.AddToRoleAsync(user, IdentityRoleNames.MerchantOwner);
            if (!roleResult.Succeeded)
            {
                await tx.RollbackAsync(CancellationToken.None);
                throw BuildIdentityOperationException(roleResult);
            }

            invitation.Accept(user.Id, nowUtc);
            try
            {
                await _dbContext.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                await tx.RollbackAsync(CancellationToken.None);
                throw new IdentityOperationException(
                    "This invitation has already been accepted or modified concurrently.",
                    isConflict: true);
            }

            await tx.CommitAsync(cancellationToken);

            return new AuthenticatedUserDto(
                user.Id,
                user.StoreId,
                user.Email!,
                user.DisplayName,
                AppRole.MerchantOwner);
        }
        finally
        {
            if (previousScope is not null)
            {
                _scopeAccessor.SetCurrent(previousScope);
            }
        }
    }

    private static readonly TimeSpan MfaChallengeLifetime = TimeSpan.FromMinutes(10);

    private async Task<MfaChallengeTicket> CreateMfaChallengeAsync(
        Guid userId,
        Guid storeId,
        string purpose,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        // Invalidate any prior unconsumed challenges for this user + store.
        await _dbContext.MfaChallenges
            .Where(c => c.UserId == userId && c.StoreId == storeId && c.ConsumedAtUtc == null)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.ConsumedAtUtc, now), cancellationToken);

        var rawBytes = RandomNumberGenerator.GetBytes(32);
        var rawToken = Convert.ToBase64String(rawBytes);
        var tokenHash = SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(rawToken));
        var expiresAt = now.Add(MfaChallengeLifetime);
        var challengeId = Guid.NewGuid();

        _dbContext.MfaChallenges.Add(new MfaChallenge
        {
            Id = challengeId,
            TokenHash = tokenHash,
            UserId = userId,
            StoreId = storeId,
            Purpose = purpose,
            CreatedAtUtc = now,
            ExpiresAtUtc = expiresAt,
        });
        await _dbContext.SaveChangesAsync(cancellationToken);

        return new MfaChallengeTicket(challengeId, rawToken, userId, storeId, purpose, expiresAt);
    }

    private async Task<(MfaChallenge? Challenge, RetailFlowIdentityUser? User)> ResolveValidMerchantChallengeAsync(
        Guid challengeId,
        byte[] tokenHash,
        Guid storeId,
        string? expectedPurpose,
        CancellationToken cancellationToken)
    {
        if (challengeId == Guid.Empty || tokenHash.Length != 32 || storeId == Guid.Empty)
        {
            return (null, null);
        }

        var now = _timeProvider.GetUtcNow();
        var challenge = await _dbContext.MfaChallenges
            .SingleOrDefaultAsync(
                c => c.Id == challengeId &&
                     c.StoreId == storeId &&
                     c.ConsumedAtUtc == null &&
                     c.ExpiresAtUtc > now,
                cancellationToken);

        if (challenge is null || !CryptographicOperations.FixedTimeEquals(challenge.TokenHash, tokenHash))
        {
            return (null, null);
        }

        if (expectedPurpose is not null && !string.Equals(challenge.Purpose, expectedPurpose, StringComparison.Ordinal))
        {
            return (null, null);
        }

        var previousScope = _scopeAccessor.Current;
        _scopeAccessor.SetCurrent(IdentityLookupScope.ForStore(storeId));
        try
        {
            var user = await _userManager.FindByIdAsync(challenge.UserId.ToString());
            if (user is null || !user.IsActive || user.StoreId != storeId)
            {
                return (null, null);
            }

            if (!await _userManager.IsInRoleAsync(user, IdentityRoleNames.MerchantOwner))
            {
                return (null, null);
            }

            return (challenge, user);
        }
        finally
        {
            if (previousScope is not null)
            {
                _scopeAccessor.SetCurrent(previousScope);
            }
        }
    }

    public async Task<MfaChallengeStatusDto> ValidateMfaChallengeAsync(
        Guid challengeId,
        byte[] tokenHash,
        Guid storeId,
        CancellationToken cancellationToken)
    {
        var (challenge, user) = await ResolveValidMerchantChallengeAsync(
            challengeId,
            tokenHash,
            storeId,
            expectedPurpose: null,
            cancellationToken);

        if (challenge is null || user is null)
        {
            return new MfaChallengeStatusDto(false, null, null);
        }

        var challengeType = string.Equals(challenge.Purpose, MfaChallenge.PurposeEnrollment, StringComparison.Ordinal)
            ? "enrollment"
            : "verification";

        return new MfaChallengeStatusDto(true, challengeType, challenge.ExpiresAtUtc);
    }

    public async Task<TwoFactorSetupDto?> BeginMerchantMfaSetupFromChallengeAsync(
        Guid challengeId,
        byte[] tokenHash,
        Guid storeId,
        string issuer,
        CancellationToken cancellationToken)
    {
        var (challenge, user) = await ResolveValidMerchantChallengeAsync(
            challengeId,
            tokenHash,
            storeId,
            MfaChallenge.PurposeEnrollment,
            cancellationToken);

        if (challenge is null || user is null)
        {
            return null;
        }

        if (user.TwoFactorEnabled ||
            user.MfaEnrollmentStatus is MfaEnrollmentStatus.Enabled or MfaEnrollmentStatus.ReplacementPending)
        {
            return null;
        }

        var now = _timeProvider.GetUtcNow();
        var rawSecret = TotpCryptoHelper.GenerateBase32Secret();
        var expiresAt = now.Add(PendingMfaSetupLifetime);

        user.ProtectedPendingAuthenticatorKey = TotpCryptoHelper.ProtectSecret(_dataProtectionProvider, rawSecret);
        user.MfaEnrollmentStatus = MfaEnrollmentStatus.EnrollmentPending;
        user.MfaPendingExpiresAtUtc = expiresAt;

        var updateResult = await _userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
        {
            return null;
        }

        _logger.LogInformation("Audit: MerchantMfaSetupInitiated StoreId={StoreId} UserId={UserId}", storeId, user.Id);
        return BuildSetupDto(rawSecret, issuer, user.Email ?? user.Id.ToString(), expiresAt);
    }

    public async Task<(MfaEnrollmentCompletionDto? Result, string? ErrorCode)> CompleteMerchantMfaEnrollmentFromChallengeAsync(
        Guid challengeId,
        byte[] tokenHash,
        Guid storeId,
        string code,
        CancellationToken cancellationToken)
    {
        var (challenge, user) = await ResolveValidMerchantChallengeAsync(
            challengeId,
            tokenHash,
            storeId,
            MfaChallenge.PurposeEnrollment,
            cancellationToken);

        if (challenge is null || user is null)
        {
            return (null, "MFA_CHALLENGE_INVALID");
        }

        if (user.TwoFactorEnabled ||
            user.MfaEnrollmentStatus != MfaEnrollmentStatus.EnrollmentPending ||
            string.IsNullOrWhiteSpace(user.ProtectedPendingAuthenticatorKey))
        {
            return (null, "MFA_SETUP_REQUIRED");
        }

        var now = _timeProvider.GetUtcNow();
        if (!user.MfaPendingExpiresAtUtc.HasValue || user.MfaPendingExpiresAtUtc.Value <= now)
        {
            user.MfaEnrollmentStatus = MfaEnrollmentStatus.NotEnrolled;
            user.ProtectedPendingAuthenticatorKey = null;
            user.MfaPendingExpiresAtUtc = null;
            await _userManager.UpdateAsync(user);
            return (null, "MFA_SETUP_EXPIRED");
        }

        if (user.MfaLockoutEndUtc.HasValue && user.MfaLockoutEndUtc.Value > now)
        {
            return (null, "MFA_LOCKED_OUT");
        }

        var rawSecret = TotpCryptoHelper.UnprotectSecret(_dataProtectionProvider, user.ProtectedPendingAuthenticatorKey);
        if (!await VerifyTotpAgainstSecretWithReplayAndLockoutAsync(user, rawSecret, code, now, cancellationToken))
        {
            var locked = user.MfaLockoutEndUtc.HasValue && user.MfaLockoutEndUtc.Value > now;
            return (null, locked ? "MFA_LOCKED_OUT" : "MFA_INVALID_CODE");
        }

        await using var tx = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        await UserSessionLockHelper.AcquireTransactionLockAsync(_dbContext, tx, user.Id, cancellationToken);

        var consumedRows = await _dbContext.MfaChallenges
            .Where(c => c.Id == challenge.Id && c.ConsumedAtUtc == null && c.ExpiresAtUtc > now)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.ConsumedAtUtc, now), cancellationToken);
        if (consumedRows != 1)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return (null, "MFA_CHALLENGE_INVALID");
        }

        var tokenResult = await _userManager.SetAuthenticationTokenAsync(user, InternalLoginProvider, AuthenticatorKeyTokenName, rawSecret);
        if (!tokenResult.Succeeded)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return (null, "MFA_ENROLLMENT_FAILED");
        }

        var enableResult = await _userManager.SetTwoFactorEnabledAsync(user, true);
        if (!enableResult.Succeeded)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return (null, "MFA_ENROLLMENT_FAILED");
        }

        user.MfaEnrollmentStatus = MfaEnrollmentStatus.Enabled;
        user.ProtectedPendingAuthenticatorKey = null;
        user.MfaPendingExpiresAtUtc = null;

        var updateResult = await _userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return (null, "MFA_ENROLLMENT_FAILED");
        }

        var stampResult = await _userManager.UpdateSecurityStampAsync(user);
        if (!stampResult.Succeeded)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return (null, "MFA_ENROLLMENT_FAILED");
        }

        var recoveryCodes = await _userManager.GenerateNewTwoFactorRecoveryCodesAsync(user, 10);
        if (recoveryCodes is null)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return (null, "MFA_ENROLLMENT_FAILED");
        }

        await tx.CommitAsync(cancellationToken);

        if (_httpContextAccessor.HttpContext is not null)
        {
            await SignInSessionAsync(user, isPersistent: true, mfaVerifiedInSession: true, revokeOtherSessions: true);
        }

        _logger.LogInformation("Audit: MerchantMfaEnabled StoreId={StoreId} UserId={UserId}", storeId, user.Id);
        var dto = new AuthenticatedUserDto(user.Id, user.StoreId, user.Email!, user.DisplayName, AppRole.MerchantOwner);
        return (new MfaEnrollmentCompletionDto(dto, [.. recoveryCodes]), null);
    }

    public async Task<(AuthSignInResult Result, string? ErrorCode)> VerifyMerchantMfaChallengeAsync(
        Guid challengeId,
        byte[] tokenHash,
        Guid storeId,
        VerifyMfaChallengeCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var (challenge, user) = await ResolveValidMerchantChallengeAsync(
            challengeId,
            tokenHash,
            storeId,
            MfaChallenge.PurposeVerification,
            cancellationToken);

        if (challenge is null || user is null)
        {
            return (new AuthSignInResult(AuthSignInOutcome.Failed), "MFA_CHALLENGE_INVALID");
        }

        if (!user.TwoFactorEnabled)
        {
            return (new AuthSignInResult(AuthSignInOutcome.MfaEnrollmentRequired), "MFA_SETUP_REQUIRED");
        }

        var now = _timeProvider.GetUtcNow();
        if (user.MfaLockoutEndUtc.HasValue && user.MfaLockoutEndUtc.Value > now)
        {
            return (new AuthSignInResult(AuthSignInOutcome.LockedOut), "MFA_LOCKED_OUT");
        }

        var passed = false;
        if (!string.IsNullOrWhiteSpace(command.TwoFactorCode))
        {
            var activeSecret = await _userManager.GetAuthenticatorKeyAsync(user);
            if (!string.IsNullOrWhiteSpace(activeSecret))
            {
                passed = await VerifyTotpAgainstSecretWithReplayAndLockoutAsync(
                    user,
                    activeSecret,
                    command.TwoFactorCode,
                    now,
                    cancellationToken);
            }
        }
        else if (!string.IsNullOrWhiteSpace(command.RecoveryCode))
        {
            var redeemResult = await _userManager.RedeemTwoFactorRecoveryCodeAsync(
                user,
                command.RecoveryCode.Replace(" ", string.Empty, StringComparison.Ordinal));
            passed = redeemResult.Succeeded;

            if (passed)
            {
                _logger.LogInformation("Audit: MerchantMfaRecoveryCodeUsed StoreId={StoreId} UserId={UserId}", storeId, user.Id);
            }
            else
            {
                await RecordMfaFailureAsync(user, now, cancellationToken);
            }
        }

        if (!passed)
        {
            _logger.LogWarning("Audit: MerchantMfaVerificationFailed StoreId={StoreId} UserId={UserId}", storeId, user.Id);
            var locked = user.MfaLockoutEndUtc.HasValue && user.MfaLockoutEndUtc.Value > now;
            return (new AuthSignInResult(locked ? AuthSignInOutcome.LockedOut : AuthSignInOutcome.RequiresTwoFactor),
                locked ? "MFA_LOCKED_OUT" : "MFA_INVALID_CODE");
        }

        var consumedRows = await _dbContext.MfaChallenges
            .Where(c => c.Id == challenge.Id && c.ConsumedAtUtc == null && c.ExpiresAtUtc > now)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.ConsumedAtUtc, now), cancellationToken);

        if (consumedRows != 1)
        {
            return (new AuthSignInResult(AuthSignInOutcome.Failed), "MFA_CHALLENGE_INVALID");
        }

        if (_httpContextAccessor.HttpContext is not null)
        {
            await SignInSessionAsync(user, isPersistent: true, mfaVerifiedInSession: true);
        }

        _logger.LogInformation("Audit: MerchantMfaVerificationSucceeded StoreId={StoreId} UserId={UserId}", storeId, user.Id);
        return (new AuthSignInResult(
            AuthSignInOutcome.Succeeded,
            new AuthenticatedUserDto(user.Id, user.StoreId, user.Email!, user.DisplayName, AppRole.MerchantOwner)), null);
    }

    public async Task CancelMfaChallengeAsync(
        Guid challengeId,
        byte[] tokenHash,
        Guid storeId,
        CancellationToken cancellationToken)
    {
        var (challenge, _) = await ResolveValidMerchantChallengeAsync(
            challengeId,
            tokenHash,
            storeId,
            expectedPurpose: null,
            cancellationToken);

        if (challenge is not null)
        {
            var now = _timeProvider.GetUtcNow();
            await _dbContext.MfaChallenges
                .Where(c => c.Id == challenge.Id && c.ConsumedAtUtc == null)
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.ConsumedAtUtc, now), cancellationToken);
        }
    }

    private void VerifyDummyPassword(string providedPassword)
    {
        var hash = Volatile.Read(ref _dummyPasswordHash);
        if (hash is null)
        {
            var generated = _passwordHasher.HashPassword(
                DummyPasswordUser,
                Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
            hash = Interlocked.CompareExchange(ref _dummyPasswordHash, generated, null) ?? generated;
        }

        _ = _passwordHasher.VerifyHashedPassword(DummyPasswordUser, hash, providedPassword);
    }

    private static bool HasPasswordScreeningUnavailable(IdentityResult result) =>
        result.Errors.Any(e => string.Equals(e.Code, "PasswordScreeningUnavailable", StringComparison.Ordinal));

    private static string BuildSafeIdentityError(IdentityResult result) =>
        string.Join("; ", result.Errors.Select(e => e.Description));

    private static IdentityOperationException BuildIdentityOperationException(IdentityResult result)
    {
        var isConflict = result.Errors.Any(e =>
            string.Equals(e.Code, "DuplicateEmail", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(e.Code, "DuplicateUserName", StringComparison.OrdinalIgnoreCase));
        return new IdentityOperationException(BuildSafeIdentityError(result), isConflict);
    }
}
