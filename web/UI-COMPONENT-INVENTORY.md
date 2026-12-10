# UI Component Inventory — RetailFlow

**تاريخ الجرد:** 10 ديسمبر 2026  
**النطاق:** Static inventory من مجلد `web/src` و`web/e2e` في الحزمة المستلمة والمعدلة.

## 1. Summary

| المجموعة | العدد | ملاحظة |
|---|---:|---|
| Pages | 15 | ملفات الصفحات الفعلية، دون ملفات الاختبار |
| Modules under `src/components` | 56 | تشمل TSX components وTS helper/hooks |
| UI primitive modules | 16 | تشمل `variants.ts` |
| Unit test files | 31 | `*.test.ts(x)` تحت `src` |
| Playwright test files | 4 | تحت `e2e` |
| CSS files | 8 | تحت `src` |
| Public assets | 10 | SVG/WEBP وغيرها |
| TypeScript/TSX files | 122 | تشمل test source |

## 2. Pages

- `src/pages/AcceptInvitationPage.tsx`
- `src/pages/CartCheckoutPage.tsx`
- `src/pages/CustomerOrderDetailPage.tsx`
- `src/pages/CustomerOrdersPage.tsx`
- `src/pages/EmailConfirmationPage.tsx`
- `src/pages/GuestCartCheckoutPage.tsx`
- `src/pages/MerchantDashboardPage.tsx`
- `src/pages/PasswordResetPage.tsx`
- `src/pages/PlatformAdminPage.tsx`
- `src/pages/PortalPage.tsx`
- `src/pages/ProductDetailsPage.tsx`
- `src/pages/SavedItemsPage.tsx`
- `src/pages/StoreAuthPage.tsx`
- `src/pages/StoreCommercePages.tsx`
- `src/pages/StorefrontPage.tsx`

## 3. Component and helper inventory

### Root / authentication / cart / order / navigation / shared / storefront / merchant

- `src/components/MagicBento.tsx`
- `src/components/PillNav.tsx`
- `src/components/SpecularButton.tsx`
- `src/components/auth/Login.tsx`
- `src/components/cart/CartEmptyState.tsx`
- `src/components/cart/CartItemRow.tsx`
- `src/components/cart/CheckoutPanel.tsx`
- `src/components/merchant/MerchantBrandsSection.tsx`
- `src/components/merchant/MerchantCategoriesSection.tsx`
- `src/components/merchant/MerchantDeliveryZonesSection.tsx`
- `src/components/merchant/MerchantFeedbackBanners.tsx`
- `src/components/merchant/MerchantOrderRecoveryPanel.tsx`
- `src/components/merchant/MerchantOrdersSection.tsx`
- `src/components/merchant/MerchantOverviewSection.tsx`
- `src/components/merchant/MerchantProductsSection.tsx`
- `src/components/merchant/MerchantSettingsSection.tsx`
- `src/components/merchant/ProductMediaDialog.tsx`
- `src/components/merchant/merchant-labels.ts`
- `src/components/merchant/use-compact-viewport.ts`
- `src/components/navigation/MerchantSidebar.tsx`
- `src/components/orders/CancelOrderDialog.tsx`
- `src/components/orders/CustomerOrderCard.tsx`
- `src/components/orders/CustomerOrdersEmptyState.tsx`
- `src/components/orders/OrderConfirmationHeader.tsx`
- `src/components/orders/OrderStatusGrid.tsx`
- `src/components/shared/ApiErrorBanner.tsx`
- `src/components/shared/AppHeader.tsx`
- `src/components/shared/ProductImage.tsx`
- `src/components/shared/SessionRecoveryBanner.tsx`
- `src/components/shared/StoreBreadcrumbs.tsx`
- `src/components/shared/StoreFooter.tsx`
- `src/components/storefront/NexaCampaignBanner.tsx`
- `src/components/storefront/NexaHomeArrivals.tsx`
- `src/components/storefront/NexaHomeBrandRail.tsx`
- `src/components/storefront/NexaHomeDeals.tsx`
- `src/components/storefront/ProductCompareBar.tsx`
- `src/components/storefront/ProductDetailsDialog.tsx`
- `src/components/storefront/StoreCategoryShowcase.tsx`
- `src/components/storefront/StoreDiscoveryBar.tsx`
- `src/components/storefront/StoreIntroduction.tsx`
- `src/components/storefront/StoreProductCard.tsx`
- `src/components/storefront/category-icon.ts`

### UI primitives

- `src/components/ui/badge.tsx`
- `src/components/ui/button.tsx`
- `src/components/ui/card.tsx`
- `src/components/ui/design-system.test.tsx`
- `src/components/ui/dialog.tsx`
- `src/components/ui/input.tsx`
- `src/components/ui/label.tsx`
- `src/components/ui/numeric-input.tsx`
- `src/components/ui/password-input.test.tsx`
- `src/components/ui/password-input.tsx`
- `src/components/ui/select.tsx`
- `src/components/ui/separator.tsx`
- `src/components/ui/skeleton.tsx`
- `src/components/ui/table.tsx`
- `src/components/ui/textarea.tsx`
- `src/components/ui/variants.ts`

## 4. Custom Hooks

المواضع التي تم رصدها بالبحث الساكن عن custom hook definitions:

- `useSpaRouter` — `src/app/router.tsx`
- `useAppPreferences` — `src/lib/app-preferences.ts`
- `useCompactViewport` — `src/components/merchant/use-compact-viewport.ts`
- `useCompareProducts` — `src/state/compare-products.tsx`
- `useSavedProducts` و`useRecentProducts` — `src/state/saved-products.tsx`
- `useGuestCart` — `src/state/guest-cart.tsx`
- `useStoreSession` — `src/state/store-session.tsx`

`useIsomorphicLayoutEffect` موجود كـ internal alias داخل `MagicBento.tsx` وليس public hook مشترك.

## 5. Styling files

- `src/components/auth/Login.css`
- `src/components/navigation/MerchantSidebar.css`
- `src/styles/index.css`
- `src/styles/nexacore-refresh.css`
- `src/styles/nexacore-whiteangel-layout.css`
- `src/styles/retailflow.css`
- `src/styles/specular.css`
- `src/styles/tokens.css`

## 6. Tests

### Unit / component / integration tests

- `src/api/client.test.ts`
- `src/api/merchant-endpoints.test.ts`
- `src/app/App.test.tsx`
- `src/app/DesignSystemPreview.test.tsx`
- `src/components/SpecularButton.test.tsx`
- `src/components/auth/Login.test.tsx`
- `src/components/merchant/MerchantOrderRecoveryPanel.test.tsx`
- `src/components/merchant/MerchantOverviewSection.test.tsx`
- `src/components/merchant/MerchantSettingsAndMedia.test.tsx`
- `src/components/navigation/MerchantSidebar.test.tsx`
- `src/components/shared/AppHeader.test.tsx`
- `src/components/storefront/category-icon.test.ts`
- `src/components/ui/design-system.test.tsx`
- `src/components/ui/password-input.test.tsx`
- `src/lib/format.test.ts`
- `src/lib/i18n.test.tsx`
- `src/lib/store-brand.test.ts`
- `src/pages/CartCheckoutPage.test.tsx`
- `src/pages/CustomerFlow.test.tsx`
- `src/pages/CustomerOrdersAndDetails.test.tsx`
- `src/pages/MerchantDashboardPage.test.tsx`
- `src/pages/PlatformAdminPage.test.tsx`
- `src/pages/StorefrontPage.test.tsx`
- `src/pages/contracts-integration.test.tsx`
- `src/pages/design-completion.test.tsx`
- `src/pages/recovery.test.tsx`
- `src/state/compare-products.test.tsx`
- `src/state/guest-cart.test.tsx`
- `src/state/saved-products.test.ts`
- `src/state/store-scoped-storage.test.ts`
- `src/state/store-session.test.tsx`

### Playwright E2E

- `customer-and-a11y.spec.ts`
- `layout-css-regression.spec.ts`
- `layout-regression.spec.ts`
- `merchant-operations.spec.ts`

## 7. Interactive element scan

Static source scan over non-test `.ts`/`.tsx` files returned:

| Pattern | Count |
|---|---:|
| `<Button ...>` opening tokens | 246 |
| Native `<button ...>` opening tokens | 86 |
| `onClick=` props | 344 |
| `useEffect(...)` calls | 70 |
| `useLayoutEffect(...)` calls | 5 |

هذه أرقام بحث نصي تقريبي وليست AST inventory أو DOM runtime census. تم استخدام هذا الجرد لمعرفة مدى انتشار نمط `Button` وnative controls، وليس لإثبات اختبار كل Event Handler داخل Browser.

## 8. Standardization decisions

- `src/components/ui/button.tsx` هو public shared Button API.
- `src/components/SpecularButton.tsx` هو rendering engine للتأثير، وليس Button API مستقلًا بديلًا عن shared `Button`.
- `src/components/ui/variants.ts` هو مصدر Variants المستخدم من shared controls.
- Native custom buttons تظل native للحفاظ على وظيفة tabs/menus/slider/filter actions، وتستفيد من CSS specular treatment العام بدل تحويلها بشكل آلي.
- Links وnavigation elements تبقى `<a>` أو عناصر التنقل المناسبة؛ لا يتم تحويل semantic element بسبب الشكل المرئي.
- الاختلافات الوظيفية بين Cart, Merchant, Admin, Storefront controls تبقى داخل feature components ولا تُدمج في مكون عملاق.

## 9. Review boundary

هذا المستند يمثل inventory من مسارات المشروع ونتائج بحث static. لم يتم إجراء visual browser pass على جميع الصفحات في هذه الجولة، لذلك لا يدعي أن كل component خضع لاختبار بصري حي أو أن كل State/interaction تم تشغيله فعليًا.
