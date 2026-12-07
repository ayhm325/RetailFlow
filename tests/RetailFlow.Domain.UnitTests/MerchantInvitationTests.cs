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
}
