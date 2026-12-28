using RetailFlow.Domain.Stores;

namespace RetailFlow.Domain.UnitTests;

public sealed class MerchantAccountDomainTests
{
    [Fact]
    public void Create_WithValidInputs_NormalizesNameAndUtcTimestamp()
    {
        var id = Guid.NewGuid();
        var localTime = new DateTimeOffset(2026, 12, 28, 15, 0, 0, TimeSpan.FromHours(3));

        var account = MerchantAccount.Create(id, "  Al-Noor Retail  ", localTime);

        Assert.Equal(id, account.Id);
        Assert.Equal("Al-Noor Retail", account.Name);
        Assert.Equal(MerchantAccountStatus.Active, account.Status);
        Assert.Equal(TimeSpan.Zero, account.CreatedAtUtc.Offset);
        Assert.Equal(localTime.ToUniversalTime(), account.CreatedAtUtc);
    }

    [Fact]
    public void Create_WithEmptyId_ThrowsArgumentException()
    {
        var ex = Assert.Throws<ArgumentException>(() =>
            MerchantAccount.Create(Guid.Empty, "Valid Name", DateTimeOffset.UtcNow));

        Assert.Equal("id", ex.ParamName);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WithBlankName_ThrowsArgumentException(string name)
    {
        var ex = Assert.Throws<ArgumentException>(() =>
            MerchantAccount.Create(Guid.NewGuid(), name, DateTimeOffset.UtcNow));

        Assert.Equal("name", ex.ParamName);
    }

    [Fact]
    public void Create_WithNameExceedingMaxLength_ThrowsArgumentException()
    {
        var tooLong = new string('A', MerchantAccount.MaxNameLength + 1);

        var ex = Assert.Throws<ArgumentException>(() =>
            MerchantAccount.Create(Guid.NewGuid(), tooLong, DateTimeOffset.UtcNow));

        Assert.Equal("name", ex.ParamName);
    }

    [Fact]
    public void Create_WithInvalidStatus_ThrowsArgumentException()
    {
        var ex = Assert.Throws<ArgumentException>(() =>
            MerchantAccount.Create(Guid.NewGuid(), "Valid Name", DateTimeOffset.UtcNow, (MerchantAccountStatus)99));

        Assert.Equal("status", ex.ParamName);
    }

    [Fact]
    public void StoreCreate_WithExplicitMerchantAccountId_AssignsOwnership()
    {
        var accountId = Guid.NewGuid();
        var storeId = Guid.NewGuid();

        var store = Store.Create(
            storeId,
            accountId,
            "Flagship",
            "flagship",
            StoreType.OnlineOnly,
            StoreStatus.PendingApproval,
            DateTimeOffset.UtcNow);

        Assert.Equal(storeId, store.Id);
        Assert.Equal(accountId, store.MerchantAccountId);
        Assert.Null(store.MerchantAccount);
    }

    [Fact]
    public void StoreCreate_WithEmptyMerchantAccountId_ThrowsArgumentException()
    {
        var ex = Assert.Throws<ArgumentException>(() =>
            Store.Create(
                Guid.NewGuid(),
                Guid.Empty,
                "Flagship",
                "flagship",
                StoreType.OnlineOnly,
                StoreStatus.PendingApproval,
                DateTimeOffset.UtcNow));

        Assert.Equal("merchantAccountId", ex.ParamName);
    }

    [Fact]
    public void StoreCreate_LegacyOverload_CreatesDistinctMerchantAccountAndPreservesLifecycle()
    {
        var storeId = Guid.NewGuid();
        var createdAt = new DateTimeOffset(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);

        var store = Store.Create(
            storeId,
            "Legacy Store",
            "legacy-store",
            StoreType.Physical,
            StoreStatus.PendingApproval,
            createdAt);

        Assert.NotEqual(Guid.Empty, store.MerchantAccountId);
        Assert.NotEqual(store.Id, store.MerchantAccountId);
        Assert.NotNull(store.MerchantAccount);
        Assert.Equal(store.MerchantAccountId, store.MerchantAccount!.Id);

        store.Approve(createdAt.AddMinutes(5));
        Assert.Equal(StoreStatus.Active, store.Status);

        store.Suspend("Temporary review", StoreSuspensionKind.Temporary, createdAt.AddMinutes(10));
        Assert.Equal(StoreStatus.Suspended, store.Status);

        store.Reactivate(createdAt.AddMinutes(15));
        Assert.Equal(StoreStatus.Active, store.Status);
    }
}
