---
trigger: glob
globs: "web/**"
description: Apply when working on UI components, styles, layout, motion, RTL/LTR behavior, or responsive views under web/.
---
# Web UI
- Follow `web/DESIGN.md` as the single source of truth for tokens, style scopes, typography, spacing, UI states, and responsive behavior.
- For major features, new pages, storefront customization, or accessibility work, also read `doc/frontend-ui-contract.md` on demand (not needed for small CSS tweaks).
- Use the `frontend-design` and `shadcn` skills (and `ui-animation` when adding motion). Do not pass `--persist` in `ui-ux-pro-max` without explicit approval.
- Keep all existing props, exports, API contracts, and business logic intact unless explicitly asked to change them.
- Use logical RTL/LTR properties only (`ms-*`, `me-*`, `ps-*`, `pe-*`, `start-*`, `end-*`, `text-start`, `text-end`; and CSS `padding-inline`, `margin-inline`, `border-inline-start`, `inset-inline-*`), mirror directional icons (`rtl:rotate-180`), and wrap LTR values in `<bdi dir="ltr">`.
- Verify layout, spacing, and overflow on both desktop and mobile (and in RTL/LTR when affected) before finalizing UI changes.
