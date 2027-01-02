using RetailFlow.Api.Catalog;
using RetailFlow.Api.Hosting;
using RetailFlow.Api.Merchant;
using RetailFlow.Infrastructure.Identity;

namespace RetailFlow.Api.Auth;

public sealed class PreAuthMfaCsrfMetadata;

public static partial class AuthEndpoints
{
    public static WebApplication MapAuthEndpoints(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var storeAuth = app.MapGroup("/api/stores/{slug}/auth")
            .WithTags("StoreAuth")
            .WithMetadata(new IdentityScopeMetadata(IdentityScopeType.Store))
            .WithMetadata(new PortalKindMetadata(PortalKind.Storefront))
            .WithSensitiveNoStoreCacheControl()
            .AddEndpointFilter<StoreResolutionEndpointFilter>();

        storeAuth.MapPost("/register", RegisterCustomerAsync)
            .WithName("RegisterStoreCustomer");

        storeAuth.MapPost("/login", LoginStoreUserAsync)
            .WithName("LoginStoreUser");

        var storeTeamAuth = app.MapGroup("/api/stores/{slug}/merchant/auth")
            .WithTags("StoreTeamAuth")
            .WithMetadata(new IdentityScopeMetadata(IdentityScopeType.Store))
            .WithMetadata(new PortalKindMetadata(PortalKind.Merchant))
            .WithSensitiveNoStoreCacheControl()
            .AddEndpointFilter<StoreResolutionEndpointFilter>();

        storeTeamAuth.MapPost("/login", LoginStoreTeamUserAsync)
            .WithName("LoginStoreTeamUser");

        storeTeamAuth.MapPost("/accept-invitation", AcceptMerchantInvitationAsync)
            .WithName("AcceptMerchantInvitation");

        storeTeamAuth.MapPost("/logout", (Delegate)LogoutAsync)
            .RequireAuthorization()
            .AddEndpointFilter<TenantClaimMatchEndpointFilter>()
            .WithName("LogoutStoreTeamUser");

        storeTeamAuth.MapGet("/me", GetCurrentUserAsync)
            .RequireAuthorization()
            .AddEndpointFilter<TenantClaimMatchEndpointFilter>()
            .WithName("GetCurrentStoreTeamUser");

        storeTeamAuth.MapPost("/change-password", ChangePasswordAsync)
            .RequireAuthorization()
            .AddEndpointFilter<TenantClaimMatchEndpointFilter>()
            .WithName("ChangeStoreTeamPassword");

        storeTeamAuth.MapGet("/sessions", GetActiveSessionsAsync)
            .RequireAuthorization()
            .AddEndpointFilter<TenantClaimMatchEndpointFilter>()
            .WithName("GetStoreTeamUserSessions");

        storeTeamAuth.MapPost("/sessions/revoke-all", RevokeAllSessionsAsync)
            .RequireAuthorization()
            .AddEndpointFilter<TenantClaimMatchEndpointFilter>()
            .WithName("RevokeAllStoreTeamUserSessions");

        storeTeamAuth.MapPost("/2fa/setup", BeginStoreTwoFactorSetupAsync)
            .RequireAuthorization()
            .AddEndpointFilter<TenantClaimMatchEndpointFilter>()
            .WithName("SetupStoreTeamTwoFactor");

        storeTeamAuth.MapPost("/2fa/enable", EnableTwoFactorAsync)
            .RequireAuthorization()
            .AddEndpointFilter<TenantClaimMatchEndpointFilter>()
            .WithName("EnableStoreTeamTwoFactor");

        storeTeamAuth.MapPost("/2fa/replace/setup", BeginStoreTwoFactorReplacementAsync)
            .RequireAuthorization()
            .AddEndpointFilter<TenantClaimMatchEndpointFilter>()
            .WithName("BeginReplaceStoreTeamTwoFactor");

        storeTeamAuth.MapPost("/2fa/replace/confirm", ConfirmTwoFactorReplacementAsync)
            .RequireAuthorization()
            .AddEndpointFilter<TenantClaimMatchEndpointFilter>()
            .WithName("ConfirmReplaceStoreTeamTwoFactor");

        storeTeamAuth.MapPost("/2fa/disable", DisableTwoFactorAsync)
            .RequireAuthorization()
            .AddEndpointFilter<TenantClaimMatchEndpointFilter>()
            .WithName("DisableStoreTeamTwoFactor");

        storeTeamAuth.MapPost("/2fa/recovery-codes", RegenerateRecoveryCodesAsync)
            .RequireAuthorization()
            .AddEndpointFilter<TenantClaimMatchEndpointFilter>()
            .WithName("RegenerateStoreTeamRecoveryCodes");

        storeTeamAuth.MapGet("/mfa/challenge", GetMerchantMfaChallengeAsync)
            .WithName("GetStoreTeamMfaChallenge");

        storeTeamAuth.MapPost("/mfa/enroll/setup", BeginMerchantMfaSetupFromChallengeAsync)
            .WithMetadata(new PreAuthMfaCsrfMetadata())
            .WithName("BeginStoreTeamMfaEnrollment");

        storeTeamAuth.MapPost("/mfa/enroll/verify", CompleteMerchantMfaEnrollmentFromChallengeAsync)
            .WithMetadata(new PreAuthMfaCsrfMetadata())
            .WithName("CompleteStoreTeamMfaEnrollment");

        storeTeamAuth.MapPost("/mfa/verify", VerifyMerchantMfaChallengeAsync)
            .WithMetadata(new PreAuthMfaCsrfMetadata())
            .WithName("VerifyStoreTeamMfaChallenge");

        storeTeamAuth.MapPost("/mfa/cancel", CancelMerchantMfaChallengeAsync)
            .WithMetadata(new PreAuthMfaCsrfMetadata())
            .WithName("CancelStoreTeamMfaChallenge");

        var companyAuth = app.MapGroup("/api/companies/{companySlug}/auth")
            .WithTags("CompanyAuth")
            .WithMetadata(new IdentityScopeMetadata(IdentityScopeType.Company))
            .WithMetadata(new PortalKindMetadata(PortalKind.Company))
            .WithSensitiveNoStoreCacheControl();

        companyAuth.MapPost("/login", LoginCompanyFoundingOwnerAsync)
            .WithName("LoginCompanyFoundingOwner");

        companyAuth.MapPost("/logout", (Delegate)LogoutAsync)
            .RequireAuthorization("MerchantOwner")
            .WithName("LogoutCompanyOwner");

        companyAuth.MapGet("/me", GetCurrentCompanyOwnerAsync)
            .RequireAuthorization("MerchantOwner")
            .WithName("GetCurrentCompanyOwner");

        companyAuth.MapPost("/change-password", ChangePasswordAsync)
            .RequireAuthorization("MerchantOwner")
            .WithName("ChangeCompanyOwnerPassword");

        companyAuth.MapGet("/sessions", GetActiveSessionsAsync)
            .RequireAuthorization("MerchantOwner")
            .WithName("GetCompanyOwnerSessions");

        companyAuth.MapPost("/sessions/revoke-all", RevokeAllSessionsAsync)
            .RequireAuthorization("MerchantOwner")
            .WithName("RevokeAllCompanyOwnerSessions");

        companyAuth.MapPost("/2fa/setup", BeginStoreTwoFactorSetupAsync)
            .RequireAuthorization("MerchantOwner")
            .WithName("SetupCompanyOwnerTwoFactor");

        companyAuth.MapPost("/2fa/enable", EnableTwoFactorAsync)
            .RequireAuthorization("MerchantOwner")
            .WithName("EnableCompanyOwnerTwoFactor");

        companyAuth.MapPost("/2fa/replace/setup", BeginStoreTwoFactorReplacementAsync)
            .RequireAuthorization("MerchantOwner")
            .WithName("BeginReplaceCompanyOwnerTwoFactor");

        companyAuth.MapPost("/2fa/replace/confirm", ConfirmTwoFactorReplacementAsync)
            .RequireAuthorization("MerchantOwner")
            .WithName("ConfirmReplaceCompanyOwnerTwoFactor");

        companyAuth.MapPost("/2fa/disable", DisableTwoFactorAsync)
            .RequireAuthorization("MerchantOwner")
            .WithName("DisableCompanyOwnerTwoFactor");

        companyAuth.MapPost("/2fa/recovery-codes", RegenerateRecoveryCodesAsync)
            .RequireAuthorization("MerchantOwner")
            .WithName("RegenerateCompanyOwnerRecoveryCodes");

        storeAuth.MapPost("/logout", (Delegate)LogoutAsync)
            .RequireAuthorization()
            .AddEndpointFilter<TenantClaimMatchEndpointFilter>()
            .WithName("LogoutStoreUser");

        storeAuth.MapGet("/me", GetCurrentUserAsync)
            .RequireAuthorization()
            .AddEndpointFilter<TenantClaimMatchEndpointFilter>()
            .WithName("GetCurrentStoreUser");

        storeAuth.MapPost("/change-password", ChangePasswordAsync)
            .RequireAuthorization()
            .AddEndpointFilter<TenantClaimMatchEndpointFilter>()
            .WithName("ChangeStorePassword");

        storeAuth.MapGet("/sessions", GetActiveSessionsAsync)
            .RequireAuthorization()
            .AddEndpointFilter<TenantClaimMatchEndpointFilter>()
            .WithName("GetStoreUserSessions");

        storeAuth.MapPost("/sessions/revoke-all", RevokeAllSessionsAsync)
            .RequireAuthorization()
            .AddEndpointFilter<TenantClaimMatchEndpointFilter>()
            .WithName("RevokeStoreUserSessions");

        storeAuth.MapPost("/forgot-password", RequestStorePasswordResetAsync)
            .WithName("ForgotStorePassword");

        storeAuth.MapPost("/reset-password", ResetPasswordAsync)
            .WithName("ResetStorePassword");

        storeAuth.MapPost("/confirm-email", ConfirmEmailAsync)
            .WithName("ConfirmStoreEmail");

        storeAuth.MapPost("/resend-confirmation", ResendStoreConfirmationAsync)
            .WithName("ResendStoreConfirmation");

        storeAuth.MapPost("/2fa/setup", BeginStoreTwoFactorSetupAsync)
            .RequireAuthorization()
            .AddEndpointFilter<TenantClaimMatchEndpointFilter>()
            .WithName("SetupStoreTwoFactor");

        storeAuth.MapPost("/2fa/enable", EnableTwoFactorAsync)
            .RequireAuthorization()
            .AddEndpointFilter<TenantClaimMatchEndpointFilter>()
            .WithName("EnableStoreTwoFactor");

        storeAuth.MapPost("/2fa/replace/setup", BeginStoreTwoFactorReplacementAsync)
            .RequireAuthorization()
            .AddEndpointFilter<TenantClaimMatchEndpointFilter>()
            .WithName("BeginReplaceStoreTwoFactor");

        storeAuth.MapPost("/2fa/replace/confirm", ConfirmTwoFactorReplacementAsync)
            .RequireAuthorization()
            .AddEndpointFilter<TenantClaimMatchEndpointFilter>()
            .WithName("ConfirmReplaceStoreTwoFactor");

        storeAuth.MapPost("/2fa/disable", DisableTwoFactorAsync)
            .RequireAuthorization()
            .AddEndpointFilter<TenantClaimMatchEndpointFilter>()
            .WithName("DisableStoreTwoFactor");

        storeAuth.MapPost("/2fa/recovery-codes", RegenerateRecoveryCodesAsync)
            .RequireAuthorization()
            .AddEndpointFilter<TenantClaimMatchEndpointFilter>()
            .WithName("RegenerateStoreRecoveryCodes");

        storeAuth.MapGet("/mfa/challenge", GetMerchantMfaChallengeAsync)
            .WithName("GetMerchantMfaChallenge");

        storeAuth.MapPost("/mfa/enroll/setup", BeginMerchantMfaSetupFromChallengeAsync)
            .WithMetadata(new PreAuthMfaCsrfMetadata())
            .WithName("BeginMerchantMfaSetupFromChallenge");

        storeAuth.MapPost("/mfa/enroll/verify", CompleteMerchantMfaEnrollmentFromChallengeAsync)
            .WithMetadata(new PreAuthMfaCsrfMetadata())
            .WithName("CompleteMerchantMfaEnrollmentFromChallenge");

        storeAuth.MapPost("/mfa/verify", VerifyMerchantMfaChallengeAsync)
            .WithMetadata(new PreAuthMfaCsrfMetadata())
            .WithName("VerifyMerchantMfaChallenge");

        storeAuth.MapPost("/mfa/cancel", CancelMerchantMfaChallengeAsync)
            .WithMetadata(new PreAuthMfaCsrfMetadata())
            .WithName("CancelMerchantMfaChallenge");

        var platformAuth = app.MapGroup("/api/platform/auth")
            .WithTags("PlatformAuth")
            .WithMetadata(new IdentityScopeMetadata(IdentityScopeType.Platform))
            .WithMetadata(new PortalKindMetadata(PortalKind.Platform))
            .WithSensitiveNoStoreCacheControl();

        platformAuth.MapPost("/login", LoginPlatformAdminAsync)
            .WithName("LoginPlatformAdmin");

        platformAuth.MapPost("/logout", (Delegate)LogoutAsync)
            .RequireAuthorization("PlatformAdminEnrollment")
            .WithName("LogoutPlatformAdmin");

        platformAuth.MapGet("/me", GetCurrentPlatformAdminAsync)
            .RequireAuthorization("PlatformAdminEnrollment")
            .WithName("GetCurrentPlatformAdmin");

        platformAuth.MapPost("/change-password", ChangePasswordAsync)
            .RequireAuthorization("PlatformAdminEnrollment")
            .WithName("ChangePlatformAdminPassword");

        platformAuth.MapGet("/sessions", GetActiveSessionsAsync)
            .RequireAuthorization("PlatformAdminEnrollment")
            .WithName("GetPlatformAdminSessions");

        platformAuth.MapPost("/sessions/revoke-all", RevokeAllSessionsAsync)
            .RequireAuthorization("PlatformAdminEnrollment")
            .WithName("RevokePlatformAdminSessions");

        platformAuth.MapPost("/forgot-password", RequestPlatformPasswordResetAsync)
            .WithName("ForgotPlatformPassword");

        platformAuth.MapPost("/reset-password", ResetPasswordAsync)
            .WithName("ResetPlatformPassword");

        platformAuth.MapPost("/confirm-email", ConfirmEmailAsync)
            .WithName("ConfirmPlatformEmail");

        platformAuth.MapPost("/resend-confirmation", ResendPlatformConfirmationAsync)
            .WithName("ResendPlatformConfirmation");

        platformAuth.MapPost("/2fa/setup", BeginPlatformTwoFactorSetupAsync)
            .RequireAuthorization("PlatformAdminEnrollment")
            .WithName("SetupPlatformTwoFactor");

        platformAuth.MapPost("/2fa/enable", EnableTwoFactorAsync)
            .RequireAuthorization("PlatformAdminEnrollment")
            .WithName("EnablePlatformTwoFactor");

        platformAuth.MapPost("/2fa/replace/setup", BeginPlatformTwoFactorReplacementAsync)
            .RequireAuthorization("PlatformAdmin")
            .WithName("BeginReplacePlatformTwoFactor");

        platformAuth.MapPost("/2fa/replace/confirm", ConfirmTwoFactorReplacementAsync)
            .RequireAuthorization("PlatformAdmin")
            .WithName("ConfirmReplacePlatformTwoFactor");

        platformAuth.MapPost("/2fa/disable", DisableTwoFactorAsync)
            .RequireAuthorization("PlatformAdmin")
            .WithName("DisablePlatformTwoFactor");

        platformAuth.MapPost("/2fa/recovery-codes", RegenerateRecoveryCodesAsync)
            .RequireAuthorization("PlatformAdmin")
            .WithName("RegeneratePlatformRecoveryCodes");

        return app;
    }
}
