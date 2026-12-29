using System.Security.Cryptography;
using RetailFlow.Domain.Identity;

namespace RetailFlow.Domain.UnitTests;

public sealed class MerchantInvitationTests
{
    private static byte[] ValidHash() => SHA256.HashData("test-token"u8);

    [Fact]
    public void Create_Enforces_MerchantOwner_Role_And_Pending_Status()
    {
        var now = new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);
        var inv = MerchantInvitation.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "owner@store.test",
            Guid.NewGuid(),
            ValidHash(),
            "dp:protected",
            now,
            now.AddHours(72));

        Assert.Equal(AppRole.MerchantOwner, inv.Role);
        Assert.Equal(MerchantInvitationStatus.Pending, inv.Status);
        Assert.Equal("OWNER@STORE.TEST", inv.NormalizedEmail);
    }

    [Fact]
    public void Accept_Transitions_To_Accepted_Clears_DeliveryToken_And_Blocks_Reuse()
    {
        var now = new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);
        var inv = MerchantInvitation.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "owner@store.test",
            Guid.NewGuid(),
            ValidHash(),
            "dp:protected",
            now,
            now.AddHours(72));

        var userId = Guid.NewGuid();
        inv.Accept(userId, now.AddHours(1));

        Assert.Equal(MerchantInvitationStatus.Accepted, inv.Status);
        Assert.Equal(userId, inv.AcceptedUserId);
        Assert.Null(inv.ProtectedDeliveryToken);

        Assert.Throws<InvalidOperationException>(() => inv.Accept(Guid.NewGuid(), now.AddHours(2)));
        Assert.Throws<InvalidOperationException>(() => inv.Revoke(now.AddHours(2)));
    }

    [Fact]
    public void Accept_Rejects_Expired_And_Revoked_Invitations()
    {
        var now = new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);
        var expired = MerchantInvitation.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "a@store.test",
            Guid.NewGuid(),
            ValidHash(),
            "dp:protected",
            now,
            now.AddHours(1));

        Assert.Throws<InvalidOperationException>(() => expired.Accept(Guid.NewGuid(), now.AddHours(2)));

        var revoked = MerchantInvitation.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "b@store.test",
            Guid.NewGuid(),
            ValidHash(),
            "dp:protected",
            now,
            now.AddHours(24));
        revoked.Revoke(now.AddMinutes(5));

        Assert.Equal(MerchantInvitationStatus.Revoked, revoked.Status);
        Assert.Null(revoked.ProtectedDeliveryToken);
        Assert.Throws<InvalidOperationException>(() => revoked.Accept(Guid.NewGuid(), now.AddMinutes(10)));
    }

    [Fact]
    public void CreateAccountScoped_And_CreateStoreScoped_Set_DualRole_Fields_And_Block_Legacy_Owner_StoreManager()
    {
        var now = new DateTimeOffset(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);
        var accountId = Guid.NewGuid();
        var storeId = Guid.NewGuid();
        var inviterId = Guid.NewGuid();

        var accountInv = MerchantInvitation.CreateAccountScoped(
            Guid.NewGuid(),
            accountId,
            MerchantAccountMembershipRole.Admin,
            "admin@merchant.test",
            inviterId,
            ValidHash(),
            "dp:protected",
            now,
            now.AddHours(72));

        Assert.Equal(MerchantInvitationScope.Account, accountInv.InvitationScope);
        Assert.Equal(accountId, accountInv.TargetMerchantAccountId);
        Assert.Null(accountInv.StoreId);
        Assert.Equal(MerchantAccountMembershipRole.Admin, accountInv.MerchantAccountRole);
        Assert.Null(accountInv.StoreMembershipRole);
        Assert.Equal(AppRole.MerchantOwner, accountInv.Role);

        var storeInv = MerchantInvitation.CreateStoreScoped(
            Guid.NewGuid(),
            accountId,
            storeId,
            MerchantAccountMembershipRole.Member,
            StoreMembershipRole.StoreManager,
            "manager@merchant.test",
            inviterId,
            ValidHash(),
            "dp:protected",
            now,
            now.AddHours(72));

        Assert.Equal(MerchantInvitationScope.Store, storeInv.InvitationScope);
        Assert.Equal(accountId, storeInv.TargetMerchantAccountId);
        Assert.Equal(storeId, storeInv.StoreId);
        Assert.Equal(MerchantAccountMembershipRole.Member, storeInv.MerchantAccountRole);
        Assert.Equal(StoreMembershipRole.StoreManager, storeInv.StoreMembershipRole);
        Assert.Equal(AppRole.MerchantOwner, storeInv.Role);

        // H23: Runtime MUST NEVER create legacy (Owner, StoreManager) store-scoped invitations.
        Assert.Throws<ArgumentException>(() =>
            MerchantInvitation.CreateStoreScoped(
                Guid.NewGuid(),
                accountId,
                storeId,
                MerchantAccountMembershipRole.Owner,
                StoreMembershipRole.StoreManager,
                "forged@merchant.test",
                inviterId,
                ValidHash(),
                "dp:protected",
                now,
                now.AddHours(72)));
    }
}
