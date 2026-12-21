import { fireEvent, render, screen } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import type { CartDto } from '@/api/contracts';
import { AppPreferencesContext, type AppPreferencesContextValue } from '@/lib/app-preferences';
import { GuestCartCheckoutPage } from './GuestCartCheckoutPage';

const enPrefs: AppPreferencesContextValue = {
  lang: 'en',
  toggleLang: () => {},
  density: 'sculpted',
  toggleDensity: () => {},
  isAr: false,
  locale: 'en-US',
};

describe('WP-05C GuestCartCheckoutPage React keys', () => {
  afterEach(() => {
    vi.restoreAllMocks();
  });

  it('renders multiple variants of the same product without duplicate React key warnings', () => {
    const errorSpy = vi.spyOn(console, 'error').mockImplementation(() => {});
    const cart: CartDto = {
      storeId: 'store-1',
      customerId: 'guest',
      currencyCode: 'JOD',
      subtotal: 20,
      version: 'v1',
      items: [
        {
          productId: 'prod-1',
          variantId: 'var-small',
          productName: 'Cotton Shirt',
          variantSummary: 'Small',
          sku: 'SHIRT-S',
          unitPrice: 10,
          quantity: 1,
          lineTotal: 10,
          isAvailable: true,
        },
        {
          productId: 'prod-1',
          variantId: 'var-large',
          productName: 'Cotton Shirt',
          variantSummary: 'Large',
          sku: 'SHIRT-L',
          unitPrice: 10,
          quantity: 1,
          lineTotal: 10,
          isAvailable: true,
        },
      ],
    };

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <GuestCartCheckoutPage
          slug="cedar"
          cart={cart}
          step="cart"
          onNavigate={() => {}}
          onUpdateQuantity={() => {}}
          onRemoveItem={() => {}}
          onClearCart={() => {}}
          productImages={{}}
        />
      </AppPreferencesContext.Provider>
    );

    expect(screen.getByText('SHIRT-S')).toBeInTheDocument();
    expect(screen.getByText('SHIRT-L')).toBeInTheDocument();

    const duplicateKeyCall = errorSpy.mock.calls.find(args =>
      args.some(arg => typeof arg === 'string' && arg.includes('Encountered two children with the same key'))
    );
    expect(duplicateKeyCall).toBeUndefined();
  });

  it('passes exact variantId when updating quantity or removing a variant line in guest cart', () => {
    const onUpdateQuantity = vi.fn();
    const onRemoveItem = vi.fn();
    const cart: CartDto = {
      storeId: 'store-1',
      customerId: 'guest',
      currencyCode: 'JOD',
      subtotal: 20,
      version: 'v1',
      items: [
        {
          productId: 'prod-1',
          variantId: 'var-small',
          productName: 'Cotton Shirt',
          variantSummary: 'Color: Black / Size: S',
          sku: 'SHIRT-S',
          unitPrice: 10,
          quantity: 2,
          lineTotal: 20,
          isAvailable: true,
        },
      ],
    };

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <GuestCartCheckoutPage
          slug="cedar"
          cart={cart}
          step="cart"
          onNavigate={() => {}}
          onUpdateQuantity={onUpdateQuantity}
          onRemoveItem={onRemoveItem}
          onClearCart={() => {}}
          productImages={{}}
        />
      </AppPreferencesContext.Provider>
    );

    fireEvent.click(screen.getByRole('button', { name: 'Increase quantity of Cotton Shirt' }));
    expect(onUpdateQuantity).toHaveBeenCalledWith('prod-1', 3, 'var-small');

    fireEvent.click(screen.getByRole('button', { name: 'Decrease quantity of Cotton Shirt' }));
    expect(onUpdateQuantity).toHaveBeenCalledWith('prod-1', 1, 'var-small');

    fireEvent.click(screen.getByRole('button', { name: 'Remove Cotton Shirt' }));
    expect(onRemoveItem).toHaveBeenCalledWith('prod-1', 'var-small');
  });
});
