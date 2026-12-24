using RetailFlow.Domain.Stores;

namespace RetailFlow.Domain.UnitTests;

public sealed class StoreLifecycleTransitionTests
{
    private static readonly DateTimeOffset BaseTime = new(2026, 12, 24, 12, 0, 0, TimeSpan.Zero);

    private static Store CreateStoreWithStatus(StoreStatus status)
    {
        var store = Store.Create(
            Guid.NewGuid(),
            "Governance Test Store",
            "gov-test",
            StoreType.Physical,
            StoreStatus.PendingApproval,
            BaseTime);

        switch (status)
        {
            case StoreStatus.PendingApproval:
                break;
            case StoreStatus.Active:
                store.Approve(BaseTime.AddMinutes(1));
                break;
            case StoreStatus.Suspended:
                store.Approve(BaseTime.AddMinutes(1));
                store.Suspend("Temporary review hold", BaseTime.AddMinutes(2));
                break;
            case StoreStatus.Rejected:
                store.Reject("Incomplete business verification", BaseTime.AddMinutes(1));
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(status));
        }

        return store;
    }

    [Fact]
    public void Approve_FromPendingApproval_TransitionsToActive_AndSetsTimestamp()
    {
        var store = CreateStoreWithStatus(StoreStatus.PendingApproval);
        var now = BaseTime.AddMinutes(5);
        store.Approve(now);
        Assert.Equal(StoreStatus.Active, store.Status);
        Assert.Null(store.StatusReason);
        Assert.Equal(now, store.StatusChangedAtUtc);
    }

    [Theory]
    [InlineData(StoreStatus.Suspended)]
    [InlineData(StoreStatus.Rejected)]
    [InlineData(StoreStatus.Active)]
    public void Approve_FromNonPendingStatus_ThrowsInvalidOperationException(StoreStatus status)
    {
        var store = CreateStoreWithStatus(status);
        Assert.Throws<InvalidOperationException>(() => store.Approve());
    }

    [Fact]
    public void Reactivate_FromSuspended_ClearsReasonAndUpdatesTimestamp()
    {
        var store = CreateStoreWithStatus(StoreStatus.Suspended);
        Assert.Equal("Temporary review hold", store.StatusReason);

        var now = BaseTime.AddMinutes(10);
        store.Reactivate(now);
        Assert.Equal(StoreStatus.Active, store.Status);
        Assert.Null(store.StatusReason);
        Assert.Equal(now, store.StatusChangedAtUtc);
    }

    [Theory]
    [InlineData(StoreStatus.PendingApproval)]
    [InlineData(StoreStatus.Rejected)]
    [InlineData(StoreStatus.Active)]
    public void Reactivate_FromNonSuspendedStatus_ThrowsInvalidOperationException(StoreStatus status)
    {
        var store = CreateStoreWithStatus(status);
        Assert.Throws<InvalidOperationException>(() => store.Reactivate());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("abcd")]
    public void Suspend_WithMissingOrShortReason_ThrowsArgumentException(string? badReason)
    {
        var store = CreateStoreWithStatus(StoreStatus.Active);
        Assert.Throws<ArgumentException>(() => store.Suspend(badReason!, BaseTime.AddMinutes(5)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("nope")]
    public void Reject_WithMissingOrShortReason_ThrowsArgumentException(string? badReason)
    {
        var store = CreateStoreWithStatus(StoreStatus.PendingApproval);
        Assert.Throws<ArgumentException>(() => store.Reject(badReason!, BaseTime.AddMinutes(5)));
    }

    [Fact]
    public void Suspend_And_Reject_SetTrimmedReasonAndUtcTimestamp()
    {
        var now = new DateTimeOffset(2026, 12, 24, 15, 0, 0, TimeSpan.FromHours(3));
        var active = CreateStoreWithStatus(StoreStatus.Active);
        active.Suspend("  Policy violation investigation  ", now);
        Assert.Equal(StoreStatus.Suspended, active.Status);
        Assert.Equal("Policy violation investigation", active.StatusReason);
        Assert.Equal(now.ToUniversalTime(), active.StatusChangedAtUtc);

        var pending = CreateStoreWithStatus(StoreStatus.PendingApproval);
        pending.Reject("  Invalid store registration documents  ", now);
        Assert.Equal(StoreStatus.Rejected, pending.Status);
        Assert.Equal("Invalid store registration documents", pending.StatusReason);
        Assert.Equal(now.ToUniversalTime(), pending.StatusChangedAtUtc);
    }
}
