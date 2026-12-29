using RetailFlow.Infrastructure.Identity;

namespace RetailFlow.Api.IntegrationTests;

public sealed class AppLockResourceFactoryTests
{
    [Fact]
    public void AllLevels_UseInvariantLowercaseGuidNFormat_AndStayWithin255Chars()
    {
        var a = Guid.Parse("A1B2C3D4-E5F6-4789-ABCD-EF0123456789");
        var b = Guid.Parse("0F1E2D3C-4B5A-4987-8765-43210FEDCBA9");

        var l1 = AppLockResourceFactory.MerchantAccountLifecycle(a);
        var l2 = AppLockResourceFactory.MerchantAccountOwnerSet(a);
        var l2b = AppLockResourceFactory.MerchantAccountUser(a, b);
        var l3 = AppLockResourceFactory.MerchantAccountMembership(a);
        var l4 = AppLockResourceFactory.StoreLifecycle(a);
        var l5 = AppLockResourceFactory.StoreMembership(a);
        var l6 = AppLockResourceFactory.UserSession(a);

        Assert.Equal($"RetailFlow:MerchantAccountLifecycle:{a:N}", l1);
        Assert.Equal($"RetailFlow:MerchantAccountOwnerSet:{a:N}", l2);
        Assert.Equal($"RetailFlow:MerchantAccountUser:{a:N}:{b:N}", l2b);
        Assert.Equal($"RetailFlow:MerchantAccountMembership:{a:N}", l3);
        Assert.Equal($"RetailFlow:StoreLifecycle:{a:N}", l4);
        Assert.Equal($"RetailFlow:StoreMembership:{a:N}", l5);
        Assert.Equal($"RetailFlow:UserSession:{a:N}", l6);

        Assert.All([l1, l2, l2b, l3, l4, l5, l6], r =>
        {
            Assert.Equal(r.ToLowerInvariant().Replace("retailflow", "RetailFlow")
                .Replace("merchantaccountlifecycle", "MerchantAccountLifecycle")
                .Replace("merchantaccountownerset", "MerchantAccountOwnerSet")
                .Replace("merchantaccountuser", "MerchantAccountUser")
                .Replace("merchantaccountmembership", "MerchantAccountMembership")
                .Replace("storelifecycle", "StoreLifecycle")
                .Replace("storemembership", "StoreMembership")
                .Replace("usersession", "UserSession"), r);
            Assert.True(r.Length <= AppLockResourceFactory.MaxResourceLength);
        });

        Assert.Equal(96, l2b.Length);
    }

    [Fact]
    public void EmptyGuids_AreRejected()
    {
        var valid = Guid.NewGuid();

        Assert.Throws<ArgumentException>(() => AppLockResourceFactory.MerchantAccountLifecycle(Guid.Empty));
        Assert.Throws<ArgumentException>(() => AppLockResourceFactory.MerchantAccountOwnerSet(Guid.Empty));
        Assert.Throws<ArgumentException>(() => AppLockResourceFactory.MerchantAccountUser(Guid.Empty, valid));
        Assert.Throws<ArgumentException>(() => AppLockResourceFactory.MerchantAccountUser(valid, Guid.Empty));
        Assert.Throws<ArgumentException>(() => AppLockResourceFactory.MerchantAccountMembership(Guid.Empty));
        Assert.Throws<ArgumentException>(() => AppLockResourceFactory.StoreLifecycle(Guid.Empty));
        Assert.Throws<ArgumentException>(() => AppLockResourceFactory.StoreMembership(Guid.Empty));
        Assert.Throws<ArgumentException>(() => AppLockResourceFactory.UserSession(Guid.Empty));
    }
}
