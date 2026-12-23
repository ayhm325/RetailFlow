/**
 * Concrete Merchant Graphite & Emerald palette constants synchronized with
 * src/styles/features/merchant-workspace.css for WebGL/canvas and effect props
 * (Dither, Silk, MagicBento, PillNav, Stepper, ActivityRibbon) that require
 * resolved hex color strings instead of CSS custom properties.
 */
export const MERCHANT_THEME_COLORS = {
  background: '#101512',
  surface: '#19211C',
  primary: '#35B985',
  primaryActive: '#2ea374',
  primarySoft: '#183D2E',
  primaryForeground: '#0B120E',
  textSecondary: '#A5B2A8',
} as const;
