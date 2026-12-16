namespace RetailFlow.Application.Identity;

/// <summary>
/// Durable recipient suppression store for hard bounces, spam complaints, and provider blocks (D-06).
/// </summary>
public interface IEmailSuppressionStore
{
    Task<bool> IsSuppressedAsync(string email, CancellationToken cancellationToken = default);

    Task RecordSuppressionAsync(
        string email,
        string eventType,
        string? messageId,
        string? reason,
        CancellationToken cancellationToken = default);
}
