using RetailFlow.Domain.Stores;

namespace RetailFlow.Domain.UnitTests;

public sealed class StoreLifecycleTransitionTests
{
    private static Store CreateStoreWithStatus(StoreStatus status)
    {
        var store = Store.Create(
            Guid.NewGuid(),
            "Governance Test Store",
            "gov-test",
            StoreType.Physical,
            StoreStatus.PendingApproval,
            DateTimeOffset.UtcNow);

        switch (status)
        {
            case StoreStatus.PendingApproval:
                break;
            case StoreStatus.Active:
                store.Approve();
                break;
            case StoreStatus.Suspended:
                store.Approve();
                store.Suspend();
                break;
            case StoreStatus.Rejected:
                store.Reject();
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(status));
        }

        return store;
    }

    [Fact]
    public void Approve_FromPendingApproval_TransitionsToActive()
    {
        var store = CreateStoreWithStatus(StoreStatus.PendingApproval);
        store.Approve();
        Assert.Equal(StoreStatus.Active, store.Status);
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
    public void Reactivate_FromSuspended_TransitionsToActive()
    {
        var store = CreateStoreWithStatus(StoreStatus.Suspended);
        store.Reactivate();
        Assert.Equal(StoreStatus.Active, store.Status);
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
}
