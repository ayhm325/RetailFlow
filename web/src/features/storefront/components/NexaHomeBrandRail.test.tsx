import { fireEvent, render, screen } from '@testing-library/react';
import { describe, expect, it, vi } from 'vitest';
import type { StoreBrandDto } from '@/api/contracts';
import { NexaHomeBrandRail } from '@/features/storefront/components/NexaHomeBrandRail';

function makeBrand(overrides: Partial<StoreBrandDto> = {}): StoreBrandDto {
  return {
    id: 'brand-intel',
    name: 'Intel',
    slug: 'intel',
    logoUrl: 'https://cdn.example.com/intel.png',
    productCount: 19,
    ...overrides,
  };
}

describe('NexaHomeBrandRail logo resilience', () => {
  it('renders brand logo when logoUrl is valid and hides zero-count brands', () => {
    const { container } = render(
      <NexaHomeBrandRail
        brands={[makeBrand(), makeBrand({ id: 'brand-empty', name: 'Empty', slug: 'empty', productCount: 0 })]}
        isAr
        onOpenBrand={vi.fn()}
        onViewAll={vi.fn()}
      />,
    );

    expect(container.querySelector('.rf-nexa-brand-tile__logo img')).toHaveAttribute(
      'src',
      'https://cdn.example.com/intel.png',
    );
    expect(screen.getByText('19 منتج')).toBeInTheDocument();
    expect(screen.queryByText('Empty')).not.toBeInTheDocument();
  });

  it('falls back to brand name when logoUrl fails to load', () => {
    const { container } = render(
      <NexaHomeBrandRail
        brands={[makeBrand({ logoUrl: 'https://cdn.example.com/broken.png' })]}
        isAr={false}
        onOpenBrand={vi.fn()}
        onViewAll={vi.fn()}
      />,
    );

    fireEvent.error(container.querySelector('.rf-nexa-brand-tile__logo img')!);

    expect(container.querySelector('.rf-nexa-brand-tile__logo img')).toBeNull();
    expect(screen.getByText('Intel')).toBeInTheDocument();
  });

  it('resets fallback state when brand logoUrl changes', () => {
    const { container, rerender } = render(
      <NexaHomeBrandRail
        brands={[makeBrand({ logoUrl: 'https://cdn.example.com/broken.png' })]}
        isAr={false}
        onOpenBrand={vi.fn()}
        onViewAll={vi.fn()}
      />,
    );

    fireEvent.error(container.querySelector('.rf-nexa-brand-tile__logo img')!);
    expect(container.querySelector('.rf-nexa-brand-tile__logo img')).toBeNull();

    rerender(
      <NexaHomeBrandRail
        brands={[makeBrand({ logoUrl: 'https://cdn.example.com/fixed.png' })]}
        isAr={false}
        onOpenBrand={vi.fn()}
        onViewAll={vi.fn()}
      />,
    );

    expect(container.querySelector('.rf-nexa-brand-tile__logo img')).toHaveAttribute(
      'src',
      'https://cdn.example.com/fixed.png',
    );
  });
});
