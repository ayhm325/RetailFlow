using System.Data;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;

using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using RetailFlow.Application.Identity;
using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Persistence;
using RetailFlow.Infrastructure.Telemetry;

namespace RetailFlow.Infrastructure.Identity;

internal sealed record ClaimedEmailOutboxMessage(
    Guid Id,
    Guid UserId,
    Guid? StoreId,
    EmailCooldownPurpose Purpose,
    byte[] SecurityStampHash,
    int AttemptCount,
    Guid ClaimToken);

public sealed class EmailOutboxProcessor
{
    internal const string ClaimAppLockResource = "RetailFlow:EmailOutbox:Claim";
    internal const int ClaimAppLockTimeoutMilliseconds = 1000;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly EmailOutboxOptions _options;
    private readonly EmailSettings _emailSettings;
    private readonly ILogger<EmailOutboxProcessor> _logger;

    public EmailOutboxProcessor(
        IServiceScopeFactory scopeFactory,
        IOptions<EmailOutboxOptions> options,
        IOptions<EmailSettings> emailSettings,
        ILogger<EmailOutboxProcessor> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _emailSettings = emailSettings.Value;
        _logger = logger;
    }

    public async Task<int> ProcessDueBatchAsync(CancellationToken stoppingToken)
    {
        var claimed = await ClaimBatchAsync(_options.MaxConcurrentDeliveries, stoppingToken);
        if (claimed.Count == 0)
        {
            return 0;
        }

        using var concurrencyGate = new SemaphoreSlim(_options.MaxConcurrentDeliveries);
        var tasks = claimed.Select(async msg =>
        {
            await concurrencyGate.WaitAsync(stoppingToken);
            try
            {
                await ProcessClaimedMessageAsync(msg, stoppingToken);
            }
            finally
            {
                concurrencyGate.Release();
            }
        });

        await Task.WhenAll(tasks);
        return claimed.Count;
    }

    internal async Task<IReadOnlyList<ClaimedEmailOutboxMessage>> ClaimBatchAsync(
        int maxToClaim,
        CancellationToken cancellationToken)
    {
        if (maxToClaim <= 0)
        {
            return [];
        }

        await using var scope = _scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();

        await using var tx = await db.Database.BeginTransactionAsync(
            IsolationLevel.ReadCommitted,
            cancellationToken);

        var dbTransaction = tx.GetDbTransaction();
        var connection = db.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open)
        {
            await db.Database.OpenConnectionAsync(cancellationToken);
        }

        var lockResult = await AcquireClaimAppLockAsync(connection, dbTransaction, cancellationToken);
        if (lockResult < 0)
        {
            await tx.RollbackAsync(cancellationToken);
            _logger.LogWarning(
                "Audit: EmailOutboxClaimLockFailed ReasonCode={ReasonCode}",
                $"AppLockResult_{lockResult}");
            return [];
        }

        var sqlNow = await ReadSqlServerUtcNowAsync(connection, dbTransaction, cancellationToken);
        var leaseExpiresAtUtc = sqlNow.AddSeconds(_options.LeaseSeconds);

        // Enforce retry ceiling on lease recovery: dead-letter expired/due rows that already reached MaxAttempts.
        await using (var dlqCmd = connection.CreateCommand())
        {
            dlqCmd.Transaction = dbTransaction;
            dlqCmd.CommandType = CommandType.Text;
            dlqCmd.CommandText = """
                UPDATE dbo.EmailOutboxMessages
                SET Status = @DeadLetteredStatus,
                    DeadLetteredAtUtc = @SqlNow,
                    TerminalAtUtc = @SqlNow,
                    ClaimToken = NULL,
                    LeaseExpiresAtUtc = NULL,
                    LastFailureCode = COALESCE(LastFailureCode, N'LeaseExpiredMaxAttemptsReached')
                WHERE ((Status = @ProcessingStatus AND LeaseExpiresAtUtc <= @SqlNow)
                    OR (Status = @PendingStatus AND NextAttemptAtUtc <= @SqlNow))
                  AND AttemptCount >= @MaxAttempts;
                """;
            dlqCmd.Parameters.Add(new SqlParameter("@DeadLetteredStatus", SqlDbType.TinyInt) { Value = (byte)EmailOutboxStatus.DeadLettered });
            dlqCmd.Parameters.Add(new SqlParameter("@ProcessingStatus", SqlDbType.TinyInt) { Value = (byte)EmailOutboxStatus.Processing });
            dlqCmd.Parameters.Add(new SqlParameter("@PendingStatus", SqlDbType.TinyInt) { Value = (byte)EmailOutboxStatus.Pending });
            dlqCmd.Parameters.Add(new SqlParameter("@SqlNow", SqlDbType.DateTimeOffset) { Value = sqlNow });
            dlqCmd.Parameters.Add(new SqlParameter("@MaxAttempts", SqlDbType.Int) { Value = _options.MaxAttempts });
            await dlqCmd.ExecuteNonQueryAsync(cancellationToken);
        }

        var candidates = new List<(Guid Id, Guid UserId, Guid? StoreId, EmailCooldownPurpose Purpose, byte[] SecurityStampHash, int AttemptCount)>();
        await using (var selectCmd = connection.CreateCommand())
        {
            selectCmd.Transaction = dbTransaction;
            selectCmd.CommandType = CommandType.Text;
            selectCmd.CommandText = """
                SELECT TOP (@MaxCount)
                    Id, UserId, StoreId, Purpose, SecurityStampHash, AttemptCount
                FROM dbo.EmailOutboxMessages
                WHERE ((Status = @PendingStatus AND NextAttemptAtUtc <= @SqlNow)
                    OR (Status = @ProcessingStatus AND LeaseExpiresAtUtc <= @SqlNow))
                  AND AttemptCount < @MaxAttempts
                ORDER BY NextAttemptAtUtc ASC, CreatedAtUtc ASC;
                """;
            selectCmd.Parameters.Add(new SqlParameter("@MaxCount", SqlDbType.Int) { Value = maxToClaim });
            selectCmd.Parameters.Add(new SqlParameter("@PendingStatus", SqlDbType.TinyInt) { Value = (byte)EmailOutboxStatus.Pending });
            selectCmd.Parameters.Add(new SqlParameter("@ProcessingStatus", SqlDbType.TinyInt) { Value = (byte)EmailOutboxStatus.Processing });
            selectCmd.Parameters.Add(new SqlParameter("@SqlNow", SqlDbType.DateTimeOffset) { Value = sqlNow });
            selectCmd.Parameters.Add(new SqlParameter("@MaxAttempts", SqlDbType.Int) { Value = _options.MaxAttempts });

            await using var reader = await selectCmd.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                var id = reader.GetGuid(0);
                var userId = reader.GetGuid(1);
                Guid? storeId = reader.IsDBNull(2) ? null : reader.GetGuid(2);
                var purpose = (EmailCooldownPurpose)reader.GetByte(3);
                var stampHash = (byte[])reader.GetValue(4);
                var attemptCount = reader.GetInt32(5);
                candidates.Add((id, userId, storeId, purpose, stampHash, attemptCount));
            }
        }

        if (candidates.Count == 0)
        {
            await tx.CommitAsync(cancellationToken);
            return [];
        }

        var claimed = new List<ClaimedEmailOutboxMessage>(candidates.Count);
        foreach (var candidate in candidates)
        {
            var claimToken = Guid.NewGuid();
            var newAttemptCount = candidate.AttemptCount + 1;

            await using var updateCmd = connection.CreateCommand();
            updateCmd.Transaction = dbTransaction;
            updateCmd.CommandType = CommandType.Text;
            updateCmd.CommandText = """
                UPDATE dbo.EmailOutboxMessages
                SET Status = @ProcessingStatus,
                    ClaimToken = @ClaimToken,
                    LeaseExpiresAtUtc = @LeaseExpiresAtUtc,
                    AttemptCount = @AttemptCount,
                    TerminalAtUtc = NULL
                WHERE Id = @Id
                  AND ((Status = @PendingStatus AND NextAttemptAtUtc <= @SqlNow)
                    OR (Status = @ProcessingStatus AND LeaseExpiresAtUtc <= @SqlNow))
                  AND AttemptCount < @MaxAttempts;
                """;
            updateCmd.Parameters.Add(new SqlParameter("@ProcessingStatus", SqlDbType.TinyInt) { Value = (byte)EmailOutboxStatus.Processing });
            updateCmd.Parameters.Add(new SqlParameter("@PendingStatus", SqlDbType.TinyInt) { Value = (byte)EmailOutboxStatus.Pending });
            updateCmd.Parameters.Add(new SqlParameter("@ClaimToken", SqlDbType.UniqueIdentifier) { Value = claimToken });
            updateCmd.Parameters.Add(new SqlParameter("@LeaseExpiresAtUtc", SqlDbType.DateTimeOffset) { Value = leaseExpiresAtUtc });
            updateCmd.Parameters.Add(new SqlParameter("@AttemptCount", SqlDbType.Int) { Value = newAttemptCount });
            updateCmd.Parameters.Add(new SqlParameter("@Id", SqlDbType.UniqueIdentifier) { Value = candidate.Id });
            updateCmd.Parameters.Add(new SqlParameter("@SqlNow", SqlDbType.DateTimeOffset) { Value = sqlNow });
            updateCmd.Parameters.Add(new SqlParameter("@MaxAttempts", SqlDbType.Int) { Value = _options.MaxAttempts });

            var updated = await updateCmd.ExecuteNonQueryAsync(cancellationToken);
            if (updated == 1)
            {
                claimed.Add(new ClaimedEmailOutboxMessage(
                    candidate.Id,
                    candidate.UserId,
                    candidate.StoreId,
                    candidate.Purpose,
                    candidate.SecurityStampHash,
                    newAttemptCount,
                    claimToken));
            }
        }

        await tx.CommitAsync(cancellationToken);
        return claimed;
    }

    internal async Task ProcessClaimedMessageAsync(
        ClaimedEmailOutboxMessage message,
        CancellationToken stoppingToken)
    {
        var reachedEmailProvider = false;
        await using var scope = _scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();

        try
        {
            var scopeAccessor = scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>();

            string? storeSlug = null;
            string? storeName = null;
            if (message.StoreId.HasValue)
            {
                if (message.StoreId.Value == Guid.Empty)
                {
                    await TransitionToCancelledAsync(db, message, "InvalidStoreScope", stoppingToken);
                    return;
                }

                var store = await db.Stores
                    .AsNoTracking()
                    .Where(s => s.Id == message.StoreId.Value && s.Status == StoreStatus.Active)
                    .Select(s => new { s.Id, s.Slug, s.Name })
                    .SingleOrDefaultAsync(stoppingToken);

                if (store is null)
                {
                    await TransitionToCancelledAsync(db, message, "StoreInactiveOrMissing", stoppingToken);
                    return;
                }

                storeSlug = store.Slug;
                storeName = store.Name;
                scopeAccessor.SetCurrent(IdentityLookupScope.ForStore(store.Id));
            }
            else
            {
                scopeAccessor.SetCurrent(IdentityLookupScope.ForPlatform());
            }

            var emailSender = scope.ServiceProvider.GetRequiredService<IRetailFlowEmailSender>();
            var fallbackBaseUrl = string.IsNullOrWhiteSpace(_emailSettings.PublicBaseUrl)
                ? "https://localhost"
                : _emailSettings.PublicBaseUrl.TrimEnd('/');
            var platformBaseUrl = NormalizePortalBaseUrl(_emailSettings.PlatformPortalBaseUrl, fallbackBaseUrl);
            var companyBaseUrl = NormalizePortalBaseUrl(_emailSettings.CompanyPortalBaseUrl, fallbackBaseUrl);
            var merchantBaseUrl = NormalizePortalBaseUrl(_emailSettings.MerchantPortalBaseUrl, fallbackBaseUrl);
            var storefrontBaseUrl = NormalizePortalBaseUrl(_emailSettings.StorefrontPortalBaseUrl, fallbackBaseUrl);

            if (message.Purpose == EmailCooldownPurpose.MerchantInvitation)
            {
                var timeProvider = scope.ServiceProvider.GetService<TimeProvider>() ?? TimeProvider.System;
                var nowUtc = timeProvider.GetUtcNow();

                MerchantInvitation? invitation;
                string targetDisplayName;
                string inviteLinkPrefix;
                MerchantInvitationEmailKind invitationKind;

                if (message.StoreId.HasValue)
                {
                    if (string.IsNullOrWhiteSpace(storeSlug))
                    {
                        await TransitionToCancelledAsync(db, message, "InvalidInvitationStoreScope", stoppingToken);
                        return;
                    }

                    invitation = await db.MerchantInvitations
                        .SingleOrDefaultAsync(
                            i => i.Id == message.UserId && i.StoreId == message.StoreId.Value,
                            stoppingToken);
                    targetDisplayName = storeName ?? storeSlug;
                    inviteLinkPrefix = $"{merchantBaseUrl}/s/{UrlEncoder.Default.Encode(storeSlug)}/accept-invitation";
                    invitationKind = invitation?.StoreMembershipRole == StoreMembershipRole.StoreStaff
                        ? MerchantInvitationEmailKind.StoreStaff
                        : MerchantInvitationEmailKind.StoreManager;
                }
                else
                {
                    invitation = await db.MerchantInvitations
                        .SingleOrDefaultAsync(
                            i => i.Id == message.UserId
                                 && i.StoreId == null
                                 && i.InvitationScope == MerchantInvitationScope.Account
                                 && i.TargetMerchantAccountId.HasValue,
                            stoppingToken);

                    if (invitation?.TargetMerchantAccountId is not { } accountId)
                    {
                        await TransitionToCancelledAsync(db, message, "InvalidInvitationAccountScope", stoppingToken);
                        return;
                    }

                    var accountName = await db.MerchantAccounts
                        .AsNoTracking()
                        .Where(a => a.Id == accountId && a.Status == MerchantAccountStatus.Active)
                        .Select(a => a.Name)
                        .SingleOrDefaultAsync(stoppingToken);

                    if (accountName is null)
                    {
                        await TransitionToCancelledAsync(db, message, "AccountInactiveOrMissing", stoppingToken);
                        return;
                    }

                    targetDisplayName = accountName;
                    inviteLinkPrefix = $"{companyBaseUrl}/merchant-accounts/{accountId}/accept-invitation";
                    invitationKind = MerchantInvitationEmailKind.FoundingOwner;
                }

                if (invitation is null ||
                    invitation.Status != MerchantInvitationStatus.Pending ||
                    invitation.ExpiresAtUtc <= nowUtc ||
                    string.IsNullOrWhiteSpace(invitation.ProtectedDeliveryToken))
                {
                    await TransitionToCancelledAsync(db, message, "InvitationIneligible", stoppingToken);
                    return;
                }

                var expectedHash = SHA256.HashData(invitation.TokenHash);
                if (!CryptographicOperations.FixedTimeEquals(expectedHash, message.SecurityStampHash))
                {
                    await TransitionToCancelledAsync(db, message, "InvitationTokenRotated", stoppingToken);
                    return;
                }

                var dpProvider = scope.ServiceProvider.GetRequiredService<IDataProtectionProvider>();
                var outboxProtector = dpProvider.CreateProtector("RetailFlow.MerchantInvitation.Outbox.v1");
                string rawToken;
                try
                {
                    rawToken = outboxProtector.Unprotect(invitation.ProtectedDeliveryToken);
                }
                catch (CryptographicException)
                {
                    // Backward-compatible read fallback for any token protected with legacy DeliveryToken.v1 purpose.
                    var legacyProtector = dpProvider.CreateProtector("RetailFlow.MerchantInvitation.DeliveryToken.v1");
                    rawToken = legacyProtector.Unprotect(invitation.ProtectedDeliveryToken);
                }

                var inviteLink = $"{inviteLinkPrefix}#token={UrlEncoder.Default.Encode(rawToken)}";

                reachedEmailProvider = true;
                await emailSender.SendMerchantInvitationAsync(
                    invitation.IntendedEmail,
                    targetDisplayName,
                    inviteLink,
                    invitationKind,
                    message.Id,
                    stoppingToken);

                invitation.ClearDeliveryToken();
                await db.SaveChangesAsync(stoppingToken);
            }
            else
            {
                var userManager = scope.ServiceProvider.GetRequiredService<UserManager<RetailFlowIdentityUser>>();
                var user = await userManager.FindByIdAsync(message.UserId.ToString());
                if (user is null ||
                    !user.IsActive ||
                    user.StoreId != message.StoreId ||
                    string.IsNullOrWhiteSpace(user.Email))
                {
                    await TransitionToCancelledAsync(db, message, "UserIneligibleOrScopeMismatch", stoppingToken);
                    return;
                }

                var currentStampHash = SHA256.HashData(
                    Encoding.UTF8.GetBytes(user.SecurityStamp ?? string.Empty));
                if (!CryptographicOperations.FixedTimeEquals(currentStampHash, message.SecurityStampHash))
                {
                    await TransitionToCancelledAsync(db, message, "SecurityStampChanged", stoppingToken);
                    return;
                }

                if (message.Purpose == EmailCooldownPurpose.EmailConfirmation && user.EmailConfirmed)
                {
                    await TransitionToCancelledAsync(db, message, "AlreadyConfirmed", stoppingToken);
                    return;
                }

                // Company and merchant recovery are deliberately not inferred from a shared store/platform
                // route. CO-04 owns those workflows; until implemented, never email a link to the wrong portal.
                string? recoveryBaseUrl = null;
                if (message.Purpose is EmailCooldownPurpose.PasswordReset or EmailCooldownPurpose.EmailConfirmation)
                {
                    recoveryBaseUrl = user.IdentityCategory switch
                    {
                        IdentityCategory.PlatformAdmin => platformBaseUrl,
                        IdentityCategory.Customer => storefrontBaseUrl,
                        _ => null
                    };
                    if (recoveryBaseUrl is null ||
                        (user.IdentityCategory == IdentityCategory.Customer && string.IsNullOrWhiteSpace(storeSlug)) ||
                        (user.IdentityCategory == IdentityCategory.PlatformAdmin && !string.IsNullOrWhiteSpace(storeSlug)))
                    {
                        await TransitionToCancelledAsync(db, message, "PortalRecoveryWorkflowNotAvailable", stoppingToken);
                        return;
                    }
                }

                if (message.Purpose == EmailCooldownPurpose.PasswordReset)
                {
                    var token = await userManager.GeneratePasswordResetTokenAsync(user);
                    var encodedEmail = UrlEncoder.Default.Encode(user.Email);
                    var encodedToken = UrlEncoder.Default.Encode(token);
                    var resetPath = user.IdentityCategory == IdentityCategory.PlatformAdmin
                        ? "/platform/reset-password"
                        : $"/s/{UrlEncoder.Default.Encode(storeSlug!)}/reset-password";
                    var resetLink = $"{recoveryBaseUrl}{resetPath}?email={encodedEmail}&token={encodedToken}";

                    reachedEmailProvider = true;
                    await emailSender.SendPasswordResetAsync(user.Email, resetLink, message.Id, stoppingToken);
                }
                else if (message.Purpose == EmailCooldownPurpose.EmailConfirmation)
                {
                    var token = await userManager.GenerateEmailConfirmationTokenAsync(user);
                    var encodedUserId = UrlEncoder.Default.Encode(user.Id.ToString());
                    var encodedToken = UrlEncoder.Default.Encode(token);
                    var confirmPath = user.IdentityCategory == IdentityCategory.PlatformAdmin
                        ? "/platform/confirm-email"
                        : $"/s/{UrlEncoder.Default.Encode(storeSlug!)}/confirm-email";
                    var confirmationLink = $"{recoveryBaseUrl}{confirmPath}?userId={encodedUserId}&token={encodedToken}";

                    reachedEmailProvider = true;
                    await emailSender.SendEmailConfirmationAsync(user.Email, confirmationLink, message.Id, stoppingToken);
                }
                else
                {
                    await TransitionToCancelledAsync(db, message, "UnsupportedPurpose", stoppingToken);
                    return;
                }
            }

            var completedRows = await MarkCompletedAsync(db, message, stoppingToken);
            if (completedRows == 1)
            {
                _logger.LogInformation(
                    "Audit: EmailOutboxDelivered MessageId={MessageId} Attempt={Attempt}",
                    message.Id,
                    message.AttemptCount
                );
            }
            else
            {
                _logger.LogWarning(
                    "Audit: EmailOutboxTransitionRejected MessageId={MessageId} TargetStatus={TargetStatus} Attempt={Attempt} ReasonCode=StaleClaimOrStatusMismatch",
                    message.Id,
                    EmailOutboxStatus.Completed,
                    message.AttemptCount);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Leave Processing row intact so lease expiration recovers the job after shutdown/restart.
            throw;
        }
        catch (Exception ex)
        {
            var (failureCode, isPermanent) = ClassifyFailure(ex, reachedEmailProvider);
            RetailFlowInfrastructureTelemetry.EmailOutboxProcessingFailures.Add(
                1,
                new KeyValuePair<string, object?>("stage", reachedEmailProvider ? "provider" : "preflight"));
            try
            {
                if (isPermanent || message.AttemptCount >= _options.MaxAttempts)
                {
                    var dlqRows = await MarkDeadLetteredAsync(db, message, failureCode, stoppingToken);
                    if (dlqRows == 1)
                    {
                        RetailFlowInfrastructureTelemetry.EmailOutboxDeadLettered.Add(
                            1,
                            new KeyValuePair<string, object?>("reason_class", isPermanent ? "permanent" : "attempt_limit"));
                        _logger.LogWarning(
                            "Audit: EmailOutboxDeadLettered MessageId={MessageId} Attempt={Attempt} FailureCode={FailureCode}",
                            message.Id,
                            message.AttemptCount,
                            failureCode
                        );
                    }
                    else
                    {
                        _logger.LogWarning(
                            "Audit: EmailOutboxTransitionRejected MessageId={MessageId} TargetStatus={TargetStatus} Attempt={Attempt} ReasonCode=StaleClaimOrStatusMismatch",
                            message.Id,
                            EmailOutboxStatus.DeadLettered,
                            message.AttemptCount);
                    }
                }
                else
                {
                    var delayIndex = Math.Min(message.AttemptCount - 1, _options.RetryDelaySeconds.Length - 1);
                    var delaySeconds = _options.RetryDelaySeconds[delayIndex];
                    var retryRows = await MarkRetryScheduledAsync(db, message, failureCode, delaySeconds, stoppingToken);
                    if (retryRows == 1)
                    {
                        _logger.LogWarning(
                            "Audit: EmailOutboxRetryScheduled MessageId={MessageId} Attempt={Attempt} FailureCode={FailureCode} DelaySeconds={DelaySeconds}",
                            message.Id,
                            message.AttemptCount,
                            failureCode,
                            delaySeconds
                        );
                    }
                    else
                    {
                        _logger.LogWarning(
                            "Audit: EmailOutboxTransitionRejected MessageId={MessageId} TargetStatus={TargetStatus} Attempt={Attempt} ReasonCode=StaleClaimOrStatusMismatch",
                            message.Id,
                            EmailOutboxStatus.Pending,
                            message.AttemptCount);
                    }
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception transitionEx)
            {
                RetailFlowInfrastructureTelemetry.EmailOutboxTransitionFailures.Add(1);
                _logger.LogError(
                    "Audit: EmailOutboxTransitionFailed MessageId={MessageId} Attempt={Attempt} ExceptionType={ExceptionType}",
                    message.Id,
                    message.AttemptCount,
                    transitionEx.GetType().Name);
            }
        }
    }

    private static string NormalizePortalBaseUrl(string? configuredValue, string fallback)
    {
        return string.IsNullOrWhiteSpace(configuredValue)
            ? fallback
            : configuredValue.TrimEnd('/');
    }

    private async Task TransitionToCancelledAsync(
        RetailFlowDbContext db,
        ClaimedEmailOutboxMessage message,
        string reasonCode,
        CancellationToken stoppingToken)
    {
        var rows = await MarkCancelledAsync(db, message, reasonCode, stoppingToken);
        if (rows == 1)
        {
            _logger.LogInformation(
                "Audit: EmailOutboxCancelled MessageId={MessageId} ReasonCode={ReasonCode}",
                message.Id,
                reasonCode
            );
        }
        else
        {
            _logger.LogWarning(
                "Audit: EmailOutboxTransitionRejected MessageId={MessageId} TargetStatus={TargetStatus} Attempt={Attempt} ReasonCode=StaleClaimOrStatusMismatch",
                message.Id,
                EmailOutboxStatus.Cancelled,
                message.AttemptCount);
        }
    }

    internal static (string FailureCode, bool IsPermanent) ClassifyFailure(Exception ex, bool reachedEmailProvider)
    {
        if (!reachedEmailProvider)
        {
            if (ex is TimeoutException)
            {
                return ("PreflightTimeout", false);
            }

            for (Exception? current = ex; current is not null; current = current.InnerException)
            {
                if (current is SqlException sqlEx)
                {
                    return ($"PreflightSqlError_{sqlEx.Number}", false);
                }
            }

            var preflightCode = $"Preflight_{ex.GetType().Name}";
            return (preflightCode.Length <= 64 ? preflightCode : preflightCode[..64], false);
        }

        if (ex is TimeoutException)
        {
            return ("SmtpTimeout", false);
        }

        if (ex is FormatException or NotSupportedException)
        {
            return (ex.GetType().Name, true);
        }

        var httpEx = ex as HttpRequestException ?? ex.InnerException as HttpRequestException;
        if (httpEx?.StatusCode is { } httpStatusCode)
        {
            var statusCode = (int)httpStatusCode;
            var isPermanent = statusCode is >= 400 and < 500 &&
                              statusCode is not 408 and not 429;
            return ($"ProviderHttp_{statusCode}", isPermanent);
        }

        var smtpEx = ex as SmtpException ?? ex.InnerException as SmtpException;
        if (smtpEx is not null)
        {
            var permanent = smtpEx.StatusCode is
                SmtpStatusCode.MailboxUnavailable or
                SmtpStatusCode.MailboxNameNotAllowed or
                SmtpStatusCode.SyntaxError or
                SmtpStatusCode.CommandUnrecognized or
                SmtpStatusCode.CommandNotImplemented;
            return ($"SmtpStatus_{(int)smtpEx.StatusCode}", permanent);
        }

        return ("SmtpDeliveryFailed", false);
    }

    private static Task<int> MarkCompletedAsync(
        RetailFlowDbContext db,
        ClaimedEmailOutboxMessage message,
        CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlInterpolatedAsync($"""
            DECLARE @Now datetimeoffset(3) = CAST(TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00') AS datetimeoffset(3));
            UPDATE dbo.EmailOutboxMessages
            SET Status = {(byte)EmailOutboxStatus.Completed},
                CompletedAtUtc = @Now,
                TerminalAtUtc = @Now,
                ClaimToken = NULL,
                LeaseExpiresAtUtc = NULL,
                LastFailureCode = NULL
            WHERE Id = {message.Id}
              AND Status = {(byte)EmailOutboxStatus.Processing}
              AND ClaimToken = {message.ClaimToken};
            """, cancellationToken);

    private static Task<int> MarkCancelledAsync(
        RetailFlowDbContext db,
        ClaimedEmailOutboxMessage message,
        string reasonCode,
        CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlInterpolatedAsync($"""
            DECLARE @Now datetimeoffset(3) = CAST(TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00') AS datetimeoffset(3));
            UPDATE dbo.EmailOutboxMessages
            SET Status = {(byte)EmailOutboxStatus.Cancelled},
                TerminalAtUtc = @Now,
                ClaimToken = NULL,
                LeaseExpiresAtUtc = NULL,
                LastFailureCode = {reasonCode}
            WHERE Id = {message.Id}
              AND Status = {(byte)EmailOutboxStatus.Processing}
              AND ClaimToken = {message.ClaimToken};
            """, cancellationToken);

    private static Task<int> MarkDeadLetteredAsync(
        RetailFlowDbContext db,
        ClaimedEmailOutboxMessage message,
        string failureCode,
        CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlInterpolatedAsync($"""
            DECLARE @Now datetimeoffset(3) = CAST(TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00') AS datetimeoffset(3));
            UPDATE dbo.EmailOutboxMessages
            SET Status = {(byte)EmailOutboxStatus.DeadLettered},
                DeadLetteredAtUtc = @Now,
                TerminalAtUtc = @Now,
                ClaimToken = NULL,
                LeaseExpiresAtUtc = NULL,
                LastFailureCode = {failureCode}
            WHERE Id = {message.Id}
              AND Status = {(byte)EmailOutboxStatus.Processing}
              AND ClaimToken = {message.ClaimToken};
            """, cancellationToken);

    private static Task<int> MarkRetryScheduledAsync(
        RetailFlowDbContext db,
        ClaimedEmailOutboxMessage message,
        string failureCode,
        int delaySeconds,
        CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE dbo.EmailOutboxMessages
            SET Status = {(byte)EmailOutboxStatus.Pending},
                NextAttemptAtUtc = DATEADD(SECOND, {delaySeconds}, CAST(TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00') AS datetimeoffset(3))),
                TerminalAtUtc = NULL,
                ClaimToken = NULL,
                LeaseExpiresAtUtc = NULL,
                LastFailureCode = {failureCode}
            WHERE Id = {message.Id}
              AND Status = {(byte)EmailOutboxStatus.Processing}
              AND ClaimToken = {message.ClaimToken};
            """, cancellationToken);

    private static async Task<int> AcquireClaimAppLockAsync(
        System.Data.Common.DbConnection connection,
        System.Data.Common.DbTransaction transaction,
        CancellationToken cancellationToken)
    {
        await using var cmd = connection.CreateCommand();
        cmd.Transaction = transaction;
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.CommandText = "sys.sp_getapplock";

        cmd.Parameters.Add(new SqlParameter("@Resource", SqlDbType.NVarChar, 255) { Value = ClaimAppLockResource });
        cmd.Parameters.Add(new SqlParameter("@LockMode", SqlDbType.NVarChar, 32) { Value = "Exclusive" });
        cmd.Parameters.Add(new SqlParameter("@LockOwner", SqlDbType.NVarChar, 32) { Value = "Transaction" });
        cmd.Parameters.Add(new SqlParameter("@DbPrincipal", SqlDbType.NVarChar, 128) { Value = "public" });
        cmd.Parameters.Add(new SqlParameter("@LockTimeout", SqlDbType.Int) { Value = ClaimAppLockTimeoutMilliseconds });

        var returnParam = new SqlParameter("@ReturnCode", SqlDbType.Int)
        {
            Direction = ParameterDirection.ReturnValue
        };
        cmd.Parameters.Add(returnParam);

        await cmd.ExecuteNonQueryAsync(cancellationToken);
        return returnParam.Value is int code ? code : -999;
    }

    private static async Task<DateTimeOffset> ReadSqlServerUtcNowAsync(
        System.Data.Common.DbConnection connection,
        System.Data.Common.DbTransaction transaction,
        CancellationToken cancellationToken)
    {
        await using var cmd = connection.CreateCommand();
        cmd.Transaction = transaction;
        cmd.CommandType = CommandType.Text;
        cmd.CommandText = "SELECT CAST(TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00') AS datetimeoffset(3));";

        var scalar = await cmd.ExecuteScalarAsync(cancellationToken);
        if (scalar is DateTimeOffset utcNow)
        {
            return utcNow;
        }

        throw new InvalidOperationException("SQL Server did not return a valid datetimeoffset(3) UTC timestamp.");
    }
}
