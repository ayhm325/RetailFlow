# UI Component Inventory — RetailFlow

**آخر تحديث:** 12 ديسمبر 2026
**النطاق:** جرد ساكن بعد Feature-Based Architecture ومرحلة تفكيك Hooks / View Models / Presentational Components.

## FloatingLines (storefront atmosphere)

- Source: `src/components/ui/FloatingLines.tsx`
- Store-level integration: `src/features/storefront/components/StorefrontAtmosphere.tsx`
- Mounted once by `AppShell` for public store routes; it is not mounted in merchant or platform administration.
- Decorative-only layer (`aria-hidden`, `pointer-events: none`) behind the store header, page content and footer.
- Uses WebGL2 with a CSS ambient fallback; does not add an npm dependency.
- Respects `prefers-reduced-motion`, stops the animation-frame loop in reduced-motion mode, and disables pointer-driven work on compact viewports.


## 1. Summary

| المجموعة | العدد | طريقة العد |
|---|---:|---|
| Feature Pages | 19 | `src/features/*/pages/*.tsx` |
| Feature component modules | 41 | ملفات TS/TSX داخل `features/*/components` دون الاختبارات |
| Shared component modules | 23 | ملفات `src/components` و`src/app/components` دون الاختبارات |
| UI primitive files | 17 | الملفات المباشرة تحت `src/components/ui` |
| Unit/component/integration tests | 43 | `*.test.ts(x)` تحت `src` |
| Playwright E2E specs | 4 | `e2e/*.spec.ts` |
| CSS files | 29 | كل `*.css` تحت `src` |
| Public assets | 10 | الملفات تحت `public` |
| TypeScript/TSX files | 159 | ملفات `.ts` و`.tsx` تحت `src` شاملة الاختبارات |
| Files under `src/features` | 93 | كل الملفات تحت Features |

## 2. Pages

- `src/features/auth/pages/AcceptInvitationPage.tsx`
- `src/features/auth/pages/EmailConfirmationPage.tsx`
- `src/features/auth/pages/PasswordResetPage.tsx`
- `src/features/auth/pages/StoreAuthPage.tsx`
- `src/features/cart/pages/CartCheckoutPage.test.tsx`
- `src/features/cart/pages/CartCheckoutPage.tsx`
- `src/features/cart/pages/GuestCartCheckoutPage.tsx`
- `src/features/customer-orders/pages/CustomerOrderDetailPage.tsx`
- `src/features/customer-orders/pages/CustomerOrdersPage.tsx`
- `src/features/merchant/pages/MerchantDashboardPage.test.tsx`
- `src/features/merchant/pages/MerchantDashboardPage.tsx`
- `src/features/platform-admin/pages/PlatformAdminPage.test.tsx`
- `src/features/platform-admin/pages/PlatformAdminPage.tsx`
- `src/features/portal/pages/PortalPage.tsx`
- `src/features/storefront/pages/ProductDetailsPage.tsx`
- `src/features/storefront/pages/SavedItemsPage.tsx`
- `src/features/storefront/pages/StoreCommercePages.tsx`
- `src/features/storefront/pages/StorefrontPage.test.tsx`
- `src/features/storefront/pages/StorefrontPage.tsx`

## 3. Feature components

- `src/features/auth/components/Login.tsx`
- `src/features/cart/components/CartEmptyState.tsx`
- `src/features/cart/components/CartItemRow.tsx`
- `src/features/cart/components/CheckoutPanel.tsx`
- `src/features/customer-orders/components/CancelOrderDialog.tsx`
- `src/features/customer-orders/components/CustomerOrderCard.tsx`
- `src/features/customer-orders/components/CustomerOrdersEmptyState.tsx`
- `src/features/customer-orders/components/OrderConfirmationHeader.tsx`
- `src/features/customer-orders/components/OrderStatusGrid.tsx`
- `src/features/merchant/components/MerchantBrandsSection.tsx`
- `src/features/merchant/components/MerchantCategoriesSection.tsx`
- `src/features/merchant/components/MerchantDeliveryZonesSection.tsx`
- `src/features/merchant/components/MerchantFeedbackBanners.tsx`
- `src/features/merchant/components/MerchantOrderRecoveryPanel.tsx`
- `src/features/merchant/components/MerchantOrdersSection.tsx`
- `src/features/merchant/components/MerchantOverviewSection.tsx`
- `src/features/merchant/components/MerchantProductsSection.tsx`
- `src/features/merchant/components/MerchantSettingsSection.tsx`
- `src/features/merchant/components/ProductMediaDialog.tsx`
- `src/features/merchant/components/merchant-labels.ts`
- `src/features/merchant/components/navigation/MerchantSidebar.tsx`
- `src/features/merchant/components/orders/MerchantOrderActions.tsx`
- `src/features/merchant/components/orders/merchant-order-rules.ts`
- `src/features/merchant/components/products/MerchantProductActions.tsx`
- `src/features/merchant/components/products/merchant-product-form.utils.ts`
- `src/features/merchant/components/use-compact-viewport.ts`
- `src/features/platform-admin/components/PlatformAdminAuthCard.tsx`
- `src/features/platform-admin/components/PlatformAdminMfaEnrollment.tsx`
- `src/features/platform-admin/components/PlatformAdminOverviewMetrics.tsx`
- `src/features/storefront/components/NexaCampaignBanner.tsx`
- `src/features/storefront/components/NexaHomeArrivals.tsx`
- `src/features/storefront/components/NexaHomeBrandRail.tsx`
- `src/features/storefront/components/NexaHomeDeals.tsx`
- `src/features/storefront/components/ProductCompareBar.tsx`
- `src/features/storefront/components/ProductDetailsDialog.tsx`
- `src/features/storefront/components/StoreCategoryShowcase.tsx`
- `src/features/storefront/components/StoreDiscoveryBar.tsx`
- `src/features/storefront/components/StoreIntroduction.tsx`
- `src/features/storefront/components/StoreProductCard.tsx`
- `src/features/storefront/components/StorefrontAtmosphere.tsx`
- `src/features/storefront/components/category-icon.ts`

## 4. Shared and shell components

- `src/components/MagicBento.tsx`
- `src/components/PillNav.tsx`
- `src/components/SpecularButton.tsx`
- `src/components/shared/ApiErrorBanner.tsx`
- `src/components/shared/ProductImage.tsx`
- `src/components/shared/SessionRecoveryBanner.tsx`
- `src/components/shared/StoreBreadcrumbs.tsx`
- `src/components/shared/StoreFooter.tsx`
- `src/components/ui/badge.tsx`
- `src/components/ui/button.tsx`
- `src/components/ui/card.tsx`
- `src/components/ui/dialog.tsx`
- `src/components/ui/FloatingLines.tsx`
- `src/components/ui/input.tsx`
- `src/components/ui/label.tsx`
- `src/components/ui/numeric-input.tsx`
- `src/components/ui/password-input.tsx`
- `src/components/ui/select.tsx`
- `src/components/ui/separator.tsx`
- `src/components/ui/skeleton.tsx`
- `src/components/ui/table.tsx`
- `src/components/ui/textarea.tsx`
- `src/components/ui/variants.ts`
- `src/app/components/AppHeader.tsx`

## 5. Hooks and view models

### Hooks

- `src/app/hooks/useHeaderCommerceSummary.ts`
- `src/features/merchant/hooks/useMerchantOverviewData.ts`

### View models

- `src/app/view-models/header-navigation.test.ts`
- `src/app/view-models/header-navigation.ts`
- `src/features/merchant/view-models/merchant-overview.view-model.test.ts`
- `src/features/merchant/view-models/merchant-overview.view-model.ts`
- `src/features/merchant/view-models/merchant-product-list.view-model.test.ts`
- `src/features/merchant/view-models/merchant-product-list.view-model.ts`
- `src/features/merchant/view-models/merchant-status.view-model.ts`
- `src/features/platform-admin/view-models/platform-admin.view-model.test.ts`
- `src/features/platform-admin/view-models/platform-admin.view-model.ts`

## 6. State and shared libraries

- `src/lib/browser-storage.ts` — resilient JSON storage helper.
- `src/lib/store-scoped-updates.ts` — same-tab/cross-tab subscription helper.
- `src/lib/navigation.ts` — SPA anchor interception/path-safety helper.
- `src/features/cart/index.ts` — public cart contracts and operations.
- `src/features/catalog/index.ts` — public catalog validation and image cache.
- `src/features/storefront/index.ts` — saved/compare projections and shared storefront atmosphere.
- `src/state/store-session.tsx` — app-wide store session.
- `src/state/store-events.ts` — cross-surface events.

## 7. Stylesheets

- `src/features/auth/components/Login.css`
- `src/features/merchant/components/navigation/MerchantSidebar.css`
- `src/styles/base/application-foundations.css`
- `src/styles/base/portal-and-motion.css`
- `src/styles/base/tokens.css`
- `src/styles/components/floating-lines.css`
- `src/styles/components/specular.css`
- `src/styles/features/customer-commerce.css`
- `src/styles/features/merchant-workspace.css`
- `src/styles/features/storefront/catalog-foundations.css`
- `src/styles/features/storefront/category-discovery.css`
- `src/styles/features/storefront/commerce-chrome.css`
- `src/styles/features/storefront/floating-and-responsive-controls.css`
- `src/styles/index.css`
- `src/styles/retailflow.css`
- `src/styles/themes/nexacore/accessibility-and-discovery-polish.css`
- `src/styles/themes/nexacore/catalog-and-order-details.css`
- `src/styles/themes/nexacore/commerce-polish.css`
- `src/styles/themes/nexacore/homepage-footer-components.css`
- `src/styles/themes/nexacore/homepage-foundation.css`
- `src/styles/themes/nexacore/homepage-merchandising.css`
- `src/styles/themes/nexacore/mega-menu.css`
- `src/styles/themes/nexacore/product-detail-and-commerce.css`
- `src/styles/themes/nexacore/refresh.css`
- `src/styles/themes/nexacore/store-identity-and-layout.css`
- `src/styles/themes/nexacore/white-shell-polish.css`
- `src/styles/themes/nexacore/whiteangel-alignment.css`
- `src/styles/themes/nexacore/whiteangel-layout.css`
- `src/styles/themes/nexacore/whiteangel-storefront-adaptation.css`

## 8. Tests

### Unit / component / integration

- `src/api/client.test.ts`
- `src/api/merchant-endpoints.test.ts`
- `src/app/App.test.tsx`
- `src/app/DesignSystemPreview.test.tsx`
- `src/app/components/AppHeader.test.tsx`
- `src/app/view-models/header-navigation.test.ts`
- `src/components/SpecularButton.test.tsx`
- `src/components/ui/design-system.test.tsx`
- `src/components/ui/password-input.test.tsx`
- `src/features/storefront/components/StorefrontAtmosphere.test.tsx`
- `src/features/auth/components/Login.test.tsx`
- `src/features/cart/pages/CartCheckoutPage.test.tsx`
- `src/features/cart/state/guest-cart.test.tsx`
- `src/features/catalog/state/product-image-cache.test.ts`
- `src/features/catalog/validation.test.ts`
- `src/features/merchant/components/MerchantOrderRecoveryPanel.test.tsx`
- `src/features/merchant/components/MerchantOverviewSection.test.tsx`
- `src/features/merchant/components/MerchantSettingsAndMedia.test.tsx`
- `src/features/merchant/components/navigation/MerchantSidebar.test.tsx`
- `src/features/merchant/components/orders/merchant-order-rules.test.ts`
- `src/features/merchant/components/products/merchant-product-form.utils.test.ts`
- `src/features/merchant/pages/MerchantDashboardPage.test.tsx`
- `src/features/merchant/view-models/merchant-overview.view-model.test.ts`
- `src/features/merchant/view-models/merchant-product-list.view-model.test.ts`
- `src/features/platform-admin/pages/PlatformAdminPage.test.tsx`
- `src/features/platform-admin/view-models/platform-admin.view-model.test.ts`
- `src/features/storefront/components/category-icon.test.ts`
- `src/features/storefront/pages/StorefrontPage.test.tsx`
- `src/features/storefront/state/compare-products.test.tsx`
- `src/features/storefront/state/saved-products.test.ts`
- `src/lib/browser-storage.test.ts`
- `src/lib/format.test.ts`
- `src/lib/i18n.test.tsx`
- `src/lib/motion.test.ts`
- `src/lib/store-brand.test.ts`
- `src/lib/store-scoped-updates.test.ts`
- `src/state/store-session.test.tsx`
- `src/test/integration/CustomerFlow.test.tsx`
- `src/test/integration/CustomerOrdersAndDetails.test.tsx`
- `src/test/integration/contracts-integration.test.tsx`
- `src/test/integration/design-completion.test.tsx`
- `src/test/integration/password-reset-password-input.test.tsx`
- `src/test/integration/recovery.test.tsx`

### Playwright E2E

- `e2e/customer-and-a11y.spec.ts`
- `e2e/layout-css-regression.spec.ts`
- `e2e/layout-regression.spec.ts`
- `e2e/merchant-operations.spec.ts`

## 9. Decomposition notes

- Merchant overview async loading is owned by `useMerchantOverviewData`; deterministic action/count derivation is in `merchant-overview.view-model.ts`.
- Merchant product rows use a dedicated list view model; form parsing and validation are pure utilities; action controls are presentational.
- Merchant order transition eligibility is isolated in `merchant-order-rules.ts`; action controls are presentational.
- Platform Admin login, MFA enrollment and overview KPIs are separate components; store lifecycle labels/capabilities are pure view models.
- `AppHeader` composes commerce state through `useHeaderCommerceSummary` and category fallback data through `header-navigation.ts`.
- The owning page continues to orchestrate mutations, conflict handling, dialogs and API workflows.
