/**
 * Generic storefront presentation policy.
 * Every store renders the same reusable, vertical-neutral storefront shell,
 * with branding derived dynamically from the resolved store DTO (`storeName`,
 * `logoUrl`, `primaryColor`, contact details, and catalog data).
 */
export function isGenericStorefront(): boolean {
  return true;
}
