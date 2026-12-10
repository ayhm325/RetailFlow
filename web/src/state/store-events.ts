export const CART_UPDATED_EVENT = 'retailflow:cart-updated';

export function notifyCartUpdated(slug: string) {
  window.dispatchEvent(new CustomEvent(CART_UPDATED_EVENT, { detail: { slug } }));
}
