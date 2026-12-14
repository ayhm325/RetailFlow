#!/usr/bin/env bash
set -euo pipefail

SHARD1_FILTER=$(printf '%s|' \
  'FullyQualifiedName~RetailFlow.Api.IntegrationTests.FailedDeliveryPersistenceAndMigrationTests.' \
  'FullyQualifiedName~RetailFlow.Api.IntegrationTests.F06EmailOutboxTests.' \
  'FullyQualifiedName~RetailFlow.Api.IntegrationTests.WP04MigrationAndLifecycleTests.' \
  'FullyQualifiedName~RetailFlow.Api.IntegrationTests.CartLockOrderAndDeadlockTests.' \
  'FullyQualifiedName~RetailFlow.Api.IntegrationTests.ProductHostIntegrationTests.' \
  'FullyQualifiedName~RetailFlow.Api.IntegrationTests.SqlConnectionTlsPolicyTests.' \
  'FullyQualifiedName~RetailFlow.Api.IntegrationTests.IdentitySecurityHardeningTests.' \
  'FullyQualifiedName~RetailFlow.Api.IntegrationTests.AuthorizationAndTenantIsolationTests.' \
  'FullyQualifiedName~RetailFlow.Api.IntegrationTests.WP02IdentityClaimsAndRoleStoreTests.' \
  'FullyQualifiedName~RetailFlow.Api.IntegrationTests.PublicStoreCatalogIntegrationTests.' \
  'FullyQualifiedName~RetailFlow.Api.IntegrationTests.CheckoutErrorClassificationTests.' \
  'FullyQualifiedName~RetailFlow.Api.IntegrationTests.SessionLifetimeHardeningTests.' \
  'FullyQualifiedName~RetailFlow.Api.IntegrationTests.SecurityHardeningVerificationTests.' \
  'FullyQualifiedName~RetailFlow.Api.IntegrationTests.OwaspApiSecurityIntegrationTests.' \
  'FullyQualifiedName~RetailFlow.Api.IntegrationTests.PublicOrderTrackingIntegrationTests.' \
  'FullyQualifiedName~RetailFlow.Api.IntegrationTests.MerchantMfaEndToEndTests.' \
  'FullyQualifiedName~RetailFlow.Api.IntegrationTests.WP04CartProductIntegrityTests.')
export SHARD1_FILTER="${SHARD1_FILTER%|}"

SHARD2_FILTER=$(printf '%s|' \
  'FullyQualifiedName~RetailFlow.Api.IntegrationTests.WP05MMigrationAndLifecycleTests.' \
  'FullyQualifiedName~RetailFlow.Api.IntegrationTests.EmailCooldownProtectionTests.' \
  'FullyQualifiedName~RetailFlow.Api.IntegrationTests.CheckoutLeaseAndCookieScopeTests.' \
  'FullyQualifiedName~RetailFlow.Api.IntegrationTests.CartEtagCheckoutTests.' \
  'FullyQualifiedName~RetailFlow.Api.IntegrationTests.SqlSessionTicketStoreIdentityScopeTests.' \
  'FullyQualifiedName~RetailFlow.Api.IntegrationTests.F06EmailOutboxRetentionTests.' \
  'FullyQualifiedName~RetailFlow.Api.IntegrationTests.InventoryAdjustmentTests.' \
  'FullyQualifiedName~RetailFlow.Api.IntegrationTests.DataProtectionHardeningTests.' \
  'FullyQualifiedName~RetailFlow.Api.IntegrationTests.DisposableSqlTestDatabaseTests.' \
  'FullyQualifiedName~RetailFlow.Api.IntegrationTests.OrderLifecycleConflictTests.' \
  'FullyQualifiedName~RetailFlow.Api.IntegrationTests.EndToEndCommerceAuthIntegrationTests.' \
  'FullyQualifiedName~RetailFlow.Api.IntegrationTests.SqlSessionTicketPayloadProtectionTests.' \
  'FullyQualifiedName~RetailFlow.Api.IntegrationTests.CheckoutIdempotencyExpirationTests.' \
  'FullyQualifiedName~RetailFlow.Api.IntegrationTests.SecurityBaselineRemediationTests.' \
  'FullyQualifiedName~RetailFlow.Api.IntegrationTests.MaintenanceBatchConcurrencyTests.' \
  'FullyQualifiedName~RetailFlow.Api.IntegrationTests.MerchantCatalogConcurrencyTests.')
export SHARD2_FILTER="${SHARD2_FILTER%|}"

SHARD3_FILTER=$(printf '%s|' \
  'FullyQualifiedName~RetailFlow.Api.IntegrationTests.WP03MigrationAndLifecycleTests.' \
  'FullyQualifiedName~RetailFlow.Api.IntegrationTests.Sec06SessionIntegrityAndConcurrencyTests.' \
  'FullyQualifiedName~RetailFlow.Api.IntegrationTests.FailedDeliveryApiAndServiceTests.' \
  'FullyQualifiedName~RetailFlow.Api.IntegrationTests.AuthServiceChangeTrackerSyncTests.' \
  'FullyQualifiedName~RetailFlow.Api.IntegrationTests.PlatformAdminMfaHardeningTests.' \
  'FullyQualifiedName~RetailFlow.Api.IntegrationTests.PasswordPolicyHardeningTests.' \
  'FullyQualifiedName~RetailFlow.Api.IntegrationTests.CartAndOrderValidationTests.' \
  'FullyQualifiedName~RetailFlow.Api.IntegrationTests.AuthAccountEnumerationHardeningTests.' \
  'FullyQualifiedName~RetailFlow.Api.IntegrationTests.CartConcurrencyTests.' \
  'FullyQualifiedName~RetailFlow.Api.IntegrationTests.IdentityAdoptionIntegrationTests.' \
  'FullyQualifiedName~RetailFlow.Api.IntegrationTests.EmailHardeningTests.' \
  'FullyQualifiedName~RetailFlow.Api.IntegrationTests.PasswordHasherTests.' \
  'FullyQualifiedName~RetailFlow.Api.IntegrationTests.AuditPhasesIntegrationTests.' \
  'FullyQualifiedName~RetailFlow.Api.IntegrationTests.ResponseCachingSecurityTests.' \
  'FullyQualifiedName~RetailFlow.Api.IntegrationTests.CookieSecurityHardeningTests.' \
  'FullyQualifiedName~RetailFlow.Api.IntegrationTests.RequestLimitsAndValidationTests.' \
  'FullyQualifiedName~RetailFlow.Api.IntegrationTests.Gap015TelemetryRedactionTests.' \
  'FullyQualifiedName~RetailFlow.Api.IntegrationTests.SecCode03RateLimitingTests.' \
  'FullyQualifiedName~RetailFlow.Api.IntegrationTests.SecCode05RBreachedPasswordTests.' \
  'FullyQualifiedName~RetailFlow.Api.IntegrationTests.AtomicUserAndSessionRevocationTests.' \
  'FullyQualifiedName~RetailFlow.Api.IntegrationTests.BackendGapCompletionTests.' \
  'FullyQualifiedName~RetailFlow.Api.IntegrationTests.D03D04EmailConfirmationAndEnumerationTests.' \
  'FullyQualifiedName~RetailFlow.Api.IntegrationTests.D02HibpEndToEndTests.' \
  'FullyQualifiedName~RetailFlow.Api.IntegrationTests.MerchantAuditLoggingTests.' \
  'FullyQualifiedName~RetailFlow.Api.IntegrationTests.PlatformAdminAndInvitationTests.')
export SHARD3_FILTER="${SHARD3_FILTER%|}"
