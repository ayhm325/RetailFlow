# WP-SEC-02 — MFA Session Assurance Remediation (`Finding B`)

**Work Package:** `WP-SEC-02`  
**Status:** Implemented & Locally Verified (Independent Review Pending; Uncommitted Working Tree)  
**Target Framework:** .NET 10 / ASP.NET Core 10  

---

## 1. Repository Baseline

- **Branch:** `feature/wp-sec-01-pre-auth-mfa-csrf`
- **Baseline HEAD SHA:** `4aec579980c4c81138695c00309dd7b74472e9a0`
- **Working Tree Before Task:** Clean.

---

## 2. Finding & Root Cause

In [RetailFlowCookieEvents.cs](file:///c:/Users/ayhm3/source/RetailFlow/src/RetailFlow.Api/Auth/RetailFlowCookieEvents.cs#L127-L129), `ValidatePrincipal` previously computed `originalPrincipalHadMfa` as:

```csharp
var originalPrincipalHadMfa =
    string.Equals(context.Principal!.FindFirstValue("amr"), "mfa", StringComparison.Ordinal) ||
    string.Equals(context.Principal!.FindFirstValue("mfa_enrolled"), "true", StringComparison.Ordinal);
```

Because `mfa_enrolled=true` reflects **account enrollment state** ([RetailFlowClaimsPrincipalFactory.cs](file:///c:/Users/ayhm3/source/RetailFlow/src/RetailFlow.Infrastructure/Identity/RetailFlowClaimsPrincipalFactory.cs#L45-L47)) rather than **current-session MFA completion** (`amr=mfa` issued in [AuthService.cs](file:///c:/Users/ayhm3/source/RetailFlow/src/RetailFlow.Infrastructure/Identity/AuthService.cs#L1341-L1343)), a `MerchantOwner` session carrying `mfa_enrolled=true` without `amr=mfa` bypassed the `isMerchantMfaRequired && !originalPrincipalHadMfa` rejection check at lines `155-164` when `RequireMerchantMfa=true`.

While `/merchant/*` endpoints were still protected by the `MerchantOwner` authorization policy ([ProductHostExtensions.cs](file:///c:/Users/ayhm3/source/RetailFlow/src/RetailFlow.Api/Hosting/ProductHostExtensions.cs#L138-L146)), general `RequireAuthorization()` endpoints (`/api/stores/{slug}/auth/me`, `/auth/sessions`, `/cart`, `/orders`) remained accessible on the unverified session instead of being rejected and signed out (`401`).

---

## 3. Official Sources Reviewed

1. **ASP.NET Core 10 Cookie Authentication (`ValidatePrincipal`, `RejectPrincipal`, `ShouldRenew`):**  
   https://learn.microsoft.com/en-us/aspnet/core/security/authentication/cookie?view=aspnetcore-10.0  
   *Establishes:* `ValidatePrincipal` runs on cookie validation and allows rejecting principals (`RejectPrincipal()`) and signing out invalid sessions.
2. **`CookieValidatePrincipalContext` (.NET 10 API):**  
   https://learn.microsoft.com/en-us/dotnet/api/microsoft.aspnetcore.authentication.cookies.cookievalidateprincipalcontext?view=aspnetcore-10.0  
   *Establishes:* `Principal` represents the authenticated ticket principal; `RejectPrincipal()` clears `Principal` and stops authentication for the request.
3. **Microsoft Identity Platform Claims Reference (`amr`):**  
   https://learn.microsoft.com/en-us/entra/identity-platform/access-token-claims-reference  
   *Establishes (supporting context only):* `amr` identifies the authentication method used in the current authentication event; it does not define RetailFlow's custom claim pipeline.
4. **IETF RFC 8176 — Authentication Method Reference Values (`mfa`):**  
   https://www.rfc-editor.org/rfc/rfc8176  
   *Establishes:* `amr` value `"mfa"` represents multiple-factor authentication completed during the authentication event.

---

## 4. Claims Lifecycle Summary

1. **`mfa_enrolled`:** Generated in [RetailFlowClaimsPrincipalFactory.cs](file:///c:/Users/ayhm3/source/RetailFlow/src/RetailFlow.Infrastructure/Identity/RetailFlowClaimsPrincipalFactory.cs#L45-L47) from persisted `user.TwoFactorEnabled && user.MfaEnrollmentStatus is Enabled or ReplacementPending`.
2. **`amr=mfa`:** Issued **only** by `AuthService.SignInSessionAsync(..., mfaVerifiedInSession: true)` ([AuthService.cs](file:///c:/Users/ayhm3/source/RetailFlow/src/RetailFlow.Infrastructure/Identity/AuthService.cs#L1329-L1344)) after TOTP or recovery-code verification (`EnableTwoFactorAsync`, `SignInCoreAsync` with `twoFactorPassed`, `CompleteMerchantMfaEnrollmentFromChallengeAsync`, `VerifyMerchantMfaChallengeAsync`, or `RegenerateRecoveryCodesAsync` when `currentHadMfa` is already true). Ordinary password login sets `mfaVerifiedInSession: false`.
3. **Principal Refresh:** `SecurityStampValidator.ValidatePrincipalAsync(context)` ([RetailFlowCookieEvents.cs](file:///c:/Users/ayhm3/source/RetailFlow/src/RetailFlow.Api/Auth/RetailFlowCookieEvents.cs#L131)) triggers `OnRefreshingPrincipal` ([ProductHostExtensions.cs](file:///c:/Users/ayhm3/source/RetailFlow/src/RetailFlow.Api/Hosting/ProductHostExtensions.cs#L109-L126)), which preserves `amr=mfa` **only** if `CurrentPrincipal` already had `amr=mfa` and `NewPrincipal` has `mfa_enrolled=true`. `originalPrincipalHadMfa` intentionally snapshots the ticket before refresh.
4. **Session Validation:** `SqlSessionTicketStore.ValidateMfaClaims` ([SqlSessionTicketStore.cs](file:///c:/Users/ayhm3/source/RetailFlow/src/RetailFlow.Api/Auth/SqlSessionTicketStore.cs#L343-L369)) ensures `mfa_enrolled` matches DB state and rejects `amr=mfa` if the user is not enrolled.
5. **Authorization:** `MerchantOwner` and `PlatformAdmin` policies ([ProductHostExtensions.cs](file:///c:/Users/ayhm3/source/RetailFlow/src/RetailFlow.Api/Hosting/ProductHostExtensions.cs#L138-L156)) require both `mfa_enrolled="true"` and `amr="mfa"`; `Customer` policy requires only the `Customer` role.

---

## 5. Chosen Implementation & Alternatives Considered

- **Chosen Implementation:** In [RetailFlowCookieEvents.cs](file:///c:/Users/ayhm3/source/RetailFlow/src/RetailFlow.Api/Auth/RetailFlowCookieEvents.cs#L127-L129), derive `originalPrincipalHadMfa` exclusively from `amr=mfa`:
  ```csharp
  var originalPrincipalHadMfa =
      string.Equals(context.Principal!.FindFirstValue("amr"), "mfa", StringComparison.Ordinal);
  ```
- **Alternatives Considered:**
  - *Enforcing `amr=mfa` inside `SqlSessionTicketStore.ValidateMfaClaims` for all `MerchantOwner` tickets:* Rejected as out of scope; `PlatformSecurityOptions.RequireMerchantMfa` is an `Api`-layer policy/cookie-event concern, and changing `SqlSessionTicketStore` would alter ticket storage/retrieval semantics when `RequireMerchantMfa=false` in Development.

---

## 6. RED / GREEN Evidence

**Test Location:** [MerchantMfaEndToEndTests.cs](file:///c:/Users/ayhm3/source/RetailFlow/tests/RetailFlow.Api.IntegrationTests/MerchantMfaEndToEndTests.cs) (`TestA`–`TestD`, using real `IUserClaimsPrincipalFactory`, `IAuthenticationService.SignInAsync`, `SqlSessionTicketStore`, and `RetailFlowCookieEvents` against `(localdb)\MSSQLLocalDB`).

**Command:**
```powershell
dotnet test tests\RetailFlow.Api.IntegrationTests\RetailFlow.Api.IntegrationTests.csproj -c Release --no-restore --filter "FullyQualifiedName~TestA_MerchantOwner_Enrolled_WithoutAmrMfa_IsRejected_WhenRequireMerchantMfaTrue|FullyQualifiedName~TestB_MerchantOwner_WithAmrMfa_IsAccepted_WhenRequireMerchantMfaTrue|FullyQualifiedName~TestC_Customer_WithoutAmrMfa_IsAccepted_WhenRequireMerchantMfaTrue|FullyQualifiedName~TestD_MerchantOwner_Enrolled_WithoutAmrMfa_IsAccepted_WhenRequireMerchantMfaFalse"
```

- **RED (Before Fix, `Exit Code 1`):** `Failed: 1, Passed: 3, Skipped: 0, Total: 4` (`6 s`). `TestA` failed with `Assert.Equal() Failure: Expected: Unauthorized, Actual: OK`.
- **GREEN (After Fix, `Exit Code 0`):** `Passed: 4, Failed: 0, Skipped: 0, Total: 4` (`9 s`). `TestA` returned `401 Unauthorized` and deleted the `SessionTickets` row; `TestB`, `TestC`, and `TestD` passed.

---

## 7. Regression Results

- **Focused Security Integration Suite (`MerchantMfaEndToEndTests | PlatformAdminMfaHardeningTests | CookieSecurityHardeningTests | SessionLifetimeHardeningTests | SqlSessionTicketStoreIdentityScopeTests | AtomicUserAndSessionRevocationTests | IdentityAdoptionIntegrationTests | Sec06SessionIntegrityAndConcurrencyTests | WP02IdentityClaimsAndRoleStoreTests | EndToEndCommerceAuthIntegrationTests | AuthorizationAndTenantIsolationTests`):** **`Passed: 114, Failed: 0, Skipped: 0, Total: 114`** (`3 m 4 s` on `(localdb)\MSSQLLocalDB`).
- **Domain Unit Tests (`RetailFlow.Domain.UnitTests`):** **`Passed: 60, Failed: 0, Skipped: 0, Total: 60`** (`88 ms`).
- **Release Build (`src/RetailFlow.Api/RetailFlow.Api.csproj`):** **`0 Warning(s), 0 Error(s)`**.
- **`git diff --check`:** `Exit Code 0`.
- **Not Run in This Pass:** Non-auth integration tests (`Catalog`, `Cart`, `Order`, `PublishedArtifactIntegrationTests`) were not re-run in this pass; live Browser E2E (`Playwright`) remains conditionally skipped in CI (`PLAYWRIGHT_E2E_ENABLED != 'true'`).

---

## 8. Known Limitations & Rollback

- **Known Limitations:** `RetailFlowCookieEvents` rejects `MerchantOwner` sessions lacking `amr=mfa` when `RequireMerchantMfa=true`. `PlatformAdmin` sessions lacking `amr=mfa` intentionally remain allowed to reach `PlatformAdminEnrollment` routes (`/api/platform/auth/2fa/setup` & `enable`) while blocked from `PlatformAdmin` routes (`/api/platform/stores/*`) by authorization policy.
- **Rollback:** Revert the single-line change in [RetailFlowCookieEvents.cs](file:///c:/Users/ayhm3/source/RetailFlow/src/RetailFlow.Api/Auth/RetailFlowCookieEvents.cs#L127-L129) (`git checkout -- src/RetailFlow.Api/Auth/RetailFlowCookieEvents.cs`). No database migrations or configuration changes exist.
