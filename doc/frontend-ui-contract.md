# RetailFlow Frontend UI Engineering Contract

On-demand engineering contract for **major features, new pages, storefront customization, and accessibility work** under `web/`.

For verified current tokens, style scopes, typography, spacing, standard UI state primitives, and responsive table/card patterns, use [`web/DESIGN.md`](../web/DESIGN.md) as the single source of truth. General Git workflow, repository governance, and completion reporting live in `AGENTS.md`, `.agents/rules/00-operating-contract.md`, `.agents/rules/06-security-testing-and-evidence.md`, and `.agents/skills/close-task`.

---

## 1. Normative Language & Instruction Precedence

- **MUST / MUST NOT** — mandatory engineering or design constraint.
- **SHOULD / SHOULD NOT** — default rule; deviations require a concrete reason in the change summary.
- **MAY** — optional technique when it fits the feature and existing architecture.
- **Current** — verified implementation baseline (see `web/DESIGN.md`).
- **Target** — desired quality or behavior for new and materially changed work; not a claim of full app conformance.
- **Proposed** — future direction requiring implementation planning and, where applicable, owner approval.

**Precedence when instructions conflict:**
1. Security, authorization, tenant isolation, data integrity, and backend/API contracts.
2. Explicit user-approved product decisions and accepted ADRs.
3. Repository-wide agent instructions (`AGENTS.md`) and applicable conditional rules.
4. This contract and `web/DESIGN.md` for frontend visual, interaction, and presentation rules.
5. Existing implementation details (may include legacy design debt).

---

## 2. Multi-Tenant Storefront Customization

### 2.1 Separate Four Distinct Concerns

| Concept | Responsibility | Examples |
| --- | --- | --- |
| **Store identity** | Identifies the merchant/store | Store name, logo, domain, contact details |
| **Theme** | Controls visual tokens and brand expression | Brand colors, typography options, borders, buttons, spacing |
| **Storefront template/layout** | Controls page composition and reusable sections | Home, product, collection layouts, header/footer arrangement |
| **Vertical capabilities** | Controls domain-specific attributes and workflows | Clothing sizes, electronics specs, grocery units, pet attributes |

A merchant's vertical is not its theme. A theme is not a tenant identity. A template is not a database schema.

### 2.2 Tenant-Safe Presentation Rules

- **MUST** resolve tenant/store context through established trusted routing and API/session mechanisms — never infer active tenant from display names or fuzzy matching.
- **MUST NOT** hardcode a merchant's brand into shared components or mutate global document `:root` with tenant-specific values that could leak across concurrently rendered surfaces or previews.
- **Target:** scope future tenant theme overrides to the storefront root/container via validated, typed CSS custom properties.
- **MUST NOT** accept arbitrary tenant-supplied CSS, script, or executable markup. Accept only supported, validated configuration values with a safe fallback theme when config is missing or invalid.
- **MUST** keep theme caching and preview state tenant-keyed so one tenant's branding never appears in another tenant's storefront.

### 2.3 Sections, Blocks & Vertical Capabilities

- **Proposed:** organize customizable storefronts with a page template + typed section registry mapping stable IDs to approved React components, repeatable blocks, and scoped settings. Do not ship `Record<string, unknown>` as a production section contract; every registered section MUST have a concrete schema and validation strategy.
- Keep common shopping flows (header, search, grid, card, PDP, variant selector, cart, checkout) shared.
- Centralize vertical capability resolution and compose dedicated subcomponents rather than scattering `if (vertical === ...)` branches across shared components.
- Never hide core product, price, availability, or purchase actions behind vertical-specific decoration.
- Cart totals, pricing, and tax summaries **MUST** use authoritative server values.

---

## 3. Full UI State & Interaction Contracts

Every data-driven flow **MUST** handle all states relevant to its workflow — not only the happy path.

| State | Expected Behavior |
| --- | --- |
| **Initial / idle** | Clear hierarchy and actionable next step |
| **Loading** | `<Skeleton />` or progress indicator shaped to the content being loaded; minimize layout shift |
| **Empty** | Explain what is empty and offer a relevant first action (when authorized) |
| **No results** | Distinguish filtered zero-matches from empty data; offer filter reset/adjustment |
| **Error** | Safe, actionable message with `<bdi dir="ltr">` trace ID where available; no stack traces or secrets |
| **Permission denied** | Explain access is unavailable without exposing protected data |
| **Conflict** | Explain what requires resolution; preserve user input where safe (including tenant/session mismatch) |
| **Disabled** | Programmatically disabled; explain why when the reason is not obvious |
| **Busy / submitting** | Prevent duplicate submissions; show progress on the triggering control and announce busy state |
| **Success** | Confirm completion and update visible state consistently |
| **Partial success** | For batch operations, report completed and failed items separately |

### 3.1 Retry & Recovery Safety

- Reuse `ApiErrorBanner.tsx`, `SessionRecoveryBanner.tsx`, and `RouteErrorBoundary.tsx` patterns before building new banners.
- **MUST NOT** automatically retry non-idempotent writes unless the API/workflow contract guarantees safe idempotency.
- Never resolve a session/tenant mismatch by silently switching tenants or replaying data under another context.

### 3.2 Forms

- Every input **MUST** have a visible label or programmatic accessible name; never put critical instructions only in placeholders.
- Group related controls with appropriate headings or `<fieldset>`/`<legend>`.
- Indicate required/optional status clearly (never by color alone).
- Associate field errors and help text via `aria-describedby` where appropriate; focus an error summary or first invalid field after failed submission.
- Preserve entered values after validation errors unless there is a documented reason to clear them.
- Use progressive disclosure for conditional/advanced options and browser `autocomplete` attributes where helpful.

### 3.3 Dialogs & Drawers

- Prefer existing Radix-backed primitives (`src/components/ui/dialog.tsx`) over custom modal behavior.
- On open: move focus inside and keep keyboard focus trapped inside modal dialogs. Support `Escape` when cancellation is allowed, provide a visible close/cancel control, and restore focus to the invoking trigger on close.
- Provide an accessible name (`DialogTitle`) and, when helpful, `DialogDescription`.
- On mobile, dialogs and drawers **MUST** fit the viewport and keep primary actions reachable above the virtual keyboard.

---

## 4. Accessibility Target (`WCAG 2.2 Level AA`)

RetailFlow's **Target** for new and materially changed flows is **WCAG 2.2 Level AA**. This is an engineering acceptance standard, not a claim of completed conformance certification.

- **Semantic HTML first:** use native `button`, `a`, `input`, `select`, `table`, `th`, `nav`, `main`, `header`, and `form` elements before adding ARIA. Avoid clickable `div`/`span` elements and conflicting ARIA roles.
- **Keyboard & focus:** every interactive control MUST be keyboard-reachable with logical focus order and visible focus rings unclipped by sticky headers or overlays. Never remove outlines without an equivalent visible indicator; avoid positive `tabindex` values.
- **Contrast, targets & motion:** verify contrast per style scope (never assume an override remains compliant); aim for ~`44 × 44` CSS px for primary touch targets where layout permits (and meet WCAG 2.2 target-size rules); honor `prefers-reduced-motion: reduce`.
- **Announcements:** use existing live-region/toast patterns for important async state changes without announcing every minor render.
- **Radix responsibility:** primitives handle core mechanics, but the application MUST still supply accessible names, descriptions, and correct controlled/uncontrolled state.

---

## 5. Security & Tenant-Aware UI Boundaries

- **Presentation is not an authorization boundary.** The backend remains authoritative for tenant membership, permissions, and record access.
- Hide or disable unauthorized actions for usability, **never** as the sole security control.
- **MUST NOT** render sensitive data in hidden DOM nodes, tooltips, client caches, or debug output for unauthorized users.
- **MUST NOT** expose secrets, tokens, internal claims, or private tenant metadata in client-visible markup.
- **MUST** clear or invalidate tenant-scoped client state when the authenticated tenant context changes. Never use `localStorage` or global singletons as an unqualified cross-tenant cache.
- Sanitize and validate merchant-controlled text and URLs per project security policy. **MUST NOT** introduce `dangerouslySetInnerHTML` for merchant content without a security-reviewed, allowlisted sanitization path.

---

## 6. Definition of Done (Frontend)

A material frontend change is ready for review when all applicable items hold:

- [ ] Follows the owning style scope and semantic tokens in `web/DESIGN.md` (no unjustified hardcoded values).
- [ ] Reuses existing primitives in `src/components/ui/` and feature components where appropriate.
- [ ] Covers relevant UI states (loading, empty, no results, error, permission denied, conflict, disabled, busy, success, partial success).
- [ ] Uses semantic HTML, accessible names/labels, logical keyboard order, and visible focus.
- [ ] Correct in Arabic RTL and English LTR, with logical properties, mirrored directional icons, `<bdi dir="ltr">` isolation, and `FE-REQ-11` Latin digits (`numberingSystem: 'latn'`).
- [ ] Works cleanly from `320px` through desktop without unreachable controls; respects `prefers-reduced-motion: reduce`.
- [ ] No tenant branding, theme config, cache, or data leaks across tenant contexts.
- [ ] Existing props, exports, API contracts, and business logic are preserved unless explicitly changed.
- [ ] Applicable checks (`typecheck`, `lint`, unit tests, `build`, E2E/a11y where relevant) were actually run and reported honestly.
- [ ] `web/DESIGN.md` or this contract is updated if an intentional design rule, token, or scope changed.
