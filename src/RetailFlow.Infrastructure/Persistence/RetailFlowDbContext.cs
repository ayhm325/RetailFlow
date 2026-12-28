using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

using RetailFlow.Domain.Catalog;
using RetailFlow.Domain.Currencies;
using RetailFlow.Domain.Finance;
using RetailFlow.Domain.Fulfillment;
using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Inventory;
using RetailFlow.Domain.Notifications;
using RetailFlow.Domain.Orders;
using RetailFlow.Domain.Returns;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Identity;

namespace RetailFlow.Infrastructure.Persistence;

public sealed class RetailFlowDbContext
    : IdentityDbContext<RetailFlowIdentityUser, RetailFlowIdentityRole, Guid>,
      IDataProtectionKeyContext
{
    public RetailFlowDbContext(DbContextOptions<RetailFlowDbContext> options)
        : base(options)
    {
    }

    public DbSet<Currency> Currencies => Set<Currency>();

    public DbSet<MerchantAccount> MerchantAccounts => Set<MerchantAccount>();

    public DbSet<Store> Stores => Set<Store>();

    public DbSet<StoreSettings> StoreSettings => Set<StoreSettings>();

    public DbSet<Category> Categories => Set<Category>();

    public DbSet<Product> Products => Set<Product>();

    public DbSet<ProductOption> ProductOptions => Set<ProductOption>();

    public DbSet<ProductVariant> ProductVariants => Set<ProductVariant>();

    public DbSet<ProductVariantOptionValue> ProductVariantOptionValues => Set<ProductVariantOptionValue>();

    internal DbSet<ProductSkuRegistryEntry> ProductSkuRegistryEntries => Set<ProductSkuRegistryEntry>();

    internal DbSet<CartAddOperation> CartAddOperations => Set<CartAddOperation>();

    public DbSet<Brand> Brands => Set<Brand>();

    public DbSet<ProductSpecification> ProductSpecifications => Set<ProductSpecification>();

    public DbSet<ProductImage> ProductImages => Set<ProductImage>();

    public DbSet<CustomerSavedProduct> CustomerSavedProducts => Set<CustomerSavedProduct>();

    public DbSet<InventoryItem> InventoryItems => Set<InventoryItem>();

    public DbSet<DeliveryZone> DeliveryZones => Set<DeliveryZone>();

    public DbSet<Cart> Carts => Set<Cart>();

    public DbSet<CartItem> CartItems => Set<CartItem>();

    public DbSet<Order> Orders => Set<Order>();

    public DbSet<MerchantSavedOrderView> MerchantSavedOrderViews => Set<MerchantSavedOrderView>();

    public DbSet<MerchantNotificationOutboxMessage> MerchantNotificationOutboxMessages => Set<MerchantNotificationOutboxMessage>();

    public DbSet<MerchantNotification> MerchantNotifications => Set<MerchantNotification>();

    public DbSet<CodCollectionLedgerEntry> CodCollectionLedgerEntries => Set<CodCollectionLedgerEntry>();

    public DbSet<CashReconciliationSession> CashReconciliationSessions => Set<CashReconciliationSession>();

    public DbSet<CustomerReturn> CustomerReturns => Set<CustomerReturn>();

    public DbSet<CustomerReturnItem> CustomerReturnItems => Set<CustomerReturnItem>();

    public DbSet<StockCountSession> StockCountSessions => Set<StockCountSession>();

    public DbSet<StockCountLine> StockCountLines => Set<StockCountLine>();

    public DbSet<OrderItem> OrderItems => Set<OrderItem>();

    public DbSet<OrderStatusHistory> OrderStatusHistories => Set<OrderStatusHistory>();

    public DbSet<FulfillmentAttempt> FulfillmentAttempts => Set<FulfillmentAttempt>();

    public DbSet<FulfillmentAttemptItem> FulfillmentAttemptItems => Set<FulfillmentAttemptItem>();

    public DbSet<InventoryAdjustment> InventoryAdjustments => Set<InventoryAdjustment>();

    public DbSet<CheckoutRequest> CheckoutRequests => Set<CheckoutRequest>();

    public DbSet<SessionTicket> SessionTickets => Set<SessionTicket>();

    public DbSet<MfaChallenge> MfaChallenges => Set<MfaChallenge>();

    public DbSet<EmailCooldownReservation> EmailCooldownReservations => Set<EmailCooldownReservation>();

    public DbSet<EmailOutboxMessage> EmailOutboxMessages => Set<EmailOutboxMessage>();

    public DbSet<EmailSuppression> EmailSuppressions => Set<EmailSuppression>();

    public DbSet<MerchantInvitation> MerchantInvitations => Set<MerchantInvitation>();

    public DbSet<LegacyOwnerInvitationProvenance> LegacyOwnerInvitationProvenance => Set<LegacyOwnerInvitationProvenance>();

    public DbSet<MerchantAccountMembership> MerchantAccountMemberships => Set<MerchantAccountMembership>();

    public DbSet<StoreMembership> StoreMemberships => Set<StoreMembership>();

    public DbSet<StoreCustomerProfile> StoreCustomerProfiles => Set<StoreCustomerProfile>();

    public DbSet<MembershipAuditLog> MembershipAuditLogs => Set<MembershipAuditLog>();

    public DbSet<PlatformAuditLog> PlatformAuditLogs => Set<PlatformAuditLog>();

    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.ApplyConfigurationsFromAssembly(
            typeof(RetailFlowDbContext).Assembly);

        modelBuilder.HasDbFunction(
                typeof(SqlServerCatalogFunctions).GetMethod(nameof(SqlServerCatalogFunctions.SeededRandomSortKey),
                    [typeof(Guid), typeof(int)])!)
            .HasName("CHECKSUM")
            .IsBuiltIn();
    }
}
