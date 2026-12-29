using RetailFlow.Domain.Stores;

namespace RetailFlow.Domain.UnitTests;

public sealed class PlatformAuditLogTests
{
    [Fact]
    public void Create_WithValidFields_NormalizesAndSetsUtcTimestamp()
    {
        var id = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var storeId = Guid.NewGuid();
        var localTime = new DateTimeOffset(2026, 12, 23, 22, 0, 0, TimeSpan.FromHours(3));

        var log = PlatformAuditLog.Create(
            id: id,
            action: "  StoreApproved  ",
            summary: "  Approved store  ",
            createdAtUtc: localTime,
            actorUserId: actorId,
            actorEmail: "  admin@retailflow.local  ",
            targetStoreId: storeId,
            targetStoreSlug: "  test-store  ",
            reason: "  Suspended for review  ",
            correlationId: "  trace-123  ",
            ipAddress: "  127.0.0.1  ",
            targetType: "  Store  ",
            targetId: $"  {storeId}  ",
            outcome: "  Succeeded  ");

        Assert.Equal(id, log.Id);
        Assert.Equal("StoreApproved", log.Action);
        Assert.Equal("Approved store", log.Summary);
        Assert.Equal(actorId, log.ActorUserId);
        Assert.Equal("admin@retailflow.local", log.ActorEmail);
        Assert.Equal(storeId, log.TargetStoreId);
        Assert.Equal("test-store", log.TargetStoreSlug);
        Assert.Equal("Suspended for review", log.Reason);
        Assert.Equal("trace-123", log.CorrelationId);
        Assert.Equal("127.0.0.1", log.IpAddress);
        Assert.Equal("Store", log.TargetType);
        Assert.Equal(storeId.ToString(), log.TargetId);
        Assert.Equal("Succeeded", log.Outcome);
        Assert.Equal(TimeSpan.Zero, log.CreatedAtUtc.Offset);
        Assert.Equal(localTime.ToUniversalTime(), log.CreatedAtUtc);
    }

    [Fact]
    public void Create_WithEmptyId_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() =>
            PlatformAuditLog.Create(
                Guid.Empty,
                "StoreCreated",
                "Created store",
                DateTimeOffset.UtcNow));
    }

    [Fact]
    public void Create_WithOverlongAction_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() =>
            PlatformAuditLog.Create(
                Guid.NewGuid(),
                new string('a', PlatformAuditLog.MaxActionLength + 1),
                "Summary",
                DateTimeOffset.UtcNow));
    }
}
