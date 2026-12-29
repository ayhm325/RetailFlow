import { StrictMode } from 'react';
import { fireEvent, render, screen } from '@testing-library/react';
import { describe, expect, it, vi } from 'vitest';
import type { CatalogCategoryDto } from '@/api/contracts';
import { StoreCategoryShowcase } from '@/features/storefront/components/StoreCategoryShowcase';

function makeCategory(overrides: Partial<CatalogCategoryDto> = {}): CatalogCategoryDto {
  return {
    id: 'cat-cpu',
    name: 'Processors',
    nameAr: 'المعالجات',
    slug: 'processors',
    sortOrder: 1,
    parentCategoryId: null,
    description: null,
    imageUrl: null,
    featuredProductImageUrl: null,
    productCount: 3,
    iconKey: 'cpu',
    ...overrides,
  };
}

function renderShowcase(category: CatalogCategoryDto, strict = false) {
  const ui = (
    <StoreCategoryShowcase
      categories={[category]}
      isAr={false}
      isStorefront
      onSelect={vi.fn()}
      onViewAll={vi.fn()}
    />
  );
  return render(strict ? <StrictMode>{ui}</StrictMode> : ui);
}

describe('StoreCategoryShowcase image resilience', () => {
  it('renders category imageUrl when present', () => {
    const { container } = renderShowcase(
      makeCategory({
        imageUrl: 'https://cdn.example.com/cpu-category.png',
        featuredProductImageUrl: 'https://cdn.example.com/cpu-product.png',
      }),
    );

    const img = container.querySelector('.rf-category-showcase__symbol img');
    expect(img).toHaveAttribute('src', 'https://cdn.example.com/cpu-category.png');
  });

  it('uses featuredProductImageUrl when imageUrl is missing', () => {
    const { container } = renderShowcase(
      makeCategory({
        imageUrl: null,
        featuredProductImageUrl: 'https://cdn.example.com/cpu-product.png',
      }),
    );

    const img = container.querySelector('.rf-category-showcase__symbol img');
    expect(img).toHaveAttribute('src', 'https://cdn.example.com/cpu-product.png');
  });

  it('falls back to featuredProductImageUrl when category imageUrl fails to load', () => {
    const { container } = renderShowcase(
      makeCategory({
        imageUrl: 'https://cdn.example.com/broken-category.webp',
        featuredProductImageUrl: 'https://cdn.example.com/cpu-product.png',
      }),
    );

    const img = container.querySelector('.rf-category-showcase__symbol img')!;
    expect(img).toHaveAttribute('src', 'https://cdn.example.com/broken-category.webp');

    fireEvent.error(img);

    expect(container.querySelector('.rf-category-showcase__symbol img')).toHaveAttribute(
      'src',
      'https://cdn.example.com/cpu-product.png',
    );
  });

  it('falls back to the category icon without leaving a broken img when both sources fail', () => {
    const { container } = renderShowcase(
      makeCategory({
        imageUrl: 'https://cdn.example.com/broken-category.webp',
        featuredProductImageUrl: 'https://cdn.example.com/broken-product.webp',
      }),
    );

    fireEvent.error(container.querySelector('.rf-category-showcase__symbol img')!);
    fireEvent.error(container.querySelector('.rf-category-showcase__symbol img')!);

    expect(container.querySelector('.rf-category-showcase__symbol img')).toBeNull();
    expect(container.querySelector('.rf-category-showcase__symbol svg')).not.toBeNull();
  });

  it('renders the category icon directly when both sources are missing', () => {
    const { container } = renderShowcase(makeCategory());

    expect(container.querySelector('.rf-category-showcase__symbol img')).toBeNull();
    expect(container.querySelector('.rf-category-showcase__symbol svg')).not.toBeNull();
  });

  it('does not retry an identical URL twice when imageUrl equals featuredProductImageUrl', () => {
    const duplicateUrl = 'https://cdn.example.com/same-broken.webp';
    const { container } = renderShowcase(
      makeCategory({
        imageUrl: duplicateUrl,
        featuredProductImageUrl: duplicateUrl,
      }),
    );

    fireEvent.error(container.querySelector('.rf-category-showcase__symbol img')!);

    expect(container.querySelector('.rf-category-showcase__symbol img')).toBeNull();
    expect(container.querySelector('.rf-category-showcase__symbol svg')).not.toBeNull();
  });

  it('resets fallback state when category image URLs change', () => {
    const { container, rerender } = renderShowcase(
      makeCategory({
        imageUrl: 'https://cdn.example.com/broken-1.webp',
        featuredProductImageUrl: null,
      }),
    );

    fireEvent.error(container.querySelector('.rf-category-showcase__symbol img')!);
    expect(container.querySelector('.rf-category-showcase__symbol img')).toBeNull();

    rerender(
      <StoreCategoryShowcase
        categories={[
          makeCategory({
            imageUrl: 'https://cdn.example.com/fixed.webp',
            featuredProductImageUrl: null,
          }),
        ]}
        isAr={false}
        isStorefront
        onSelect={vi.fn()}
        onViewAll={vi.fn()}
      />,
    );

    expect(container.querySelector('.rf-category-showcase__symbol img')).toHaveAttribute(
      'src',
      'https://cdn.example.com/fixed.webp',
    );
  });

  it('behaves cleanly under React StrictMode and preserves RTL labels', () => {
    const { container } = render(
      <StrictMode>
        <StoreCategoryShowcase
          categories={[
            makeCategory({
              imageUrl: 'https://cdn.example.com/broken.webp',
              featuredProductImageUrl: 'https://cdn.example.com/good.png',
            }),
          ]}
          isAr
          isStorefront
          onSelect={vi.fn()}
          onViewAll={vi.fn()}
        />
      </StrictMode>,
    );

    expect(screen.getByText('المعالجات')).toBeInTheDocument();
    fireEvent.error(container.querySelector('.rf-category-showcase__symbol img')!);
    expect(container.querySelector('.rf-category-showcase__symbol img')).toHaveAttribute(
      'src',
      'https://cdn.example.com/good.png',
    );
  });

  it('picks a product image from productImageUrls and rotates to the next on error', () => {
    const productUrls = [
      'https://cdn.example.com/cpu-1.png',
      'https://cdn.example.com/cpu-2.png',
      'https://cdn.example.com/cpu-3.png',
    ];
    const randomSpy = vi.spyOn(Math, 'random').mockReturnValue(0.5);
    try {
      const { container } = renderShowcase(
        makeCategory({
          imageUrl: 'https://cdn.example.com/category-override.png',
          featuredProductImageUrl: productUrls[0],
          productImageUrls: productUrls,
        }),
      );

      const firstImg = container.querySelector('.rf-category-showcase__symbol img')!;
      const firstSrc = firstImg.getAttribute('src')!;
      expect(productUrls).toContain(firstSrc);

      fireEvent.error(firstImg);
      const secondImg = container.querySelector('.rf-category-showcase__symbol img')!;
      const secondSrc = secondImg.getAttribute('src')!;
      expect(productUrls).toContain(secondSrc);
      expect(secondSrc).not.toBe(firstSrc);
    } finally {
      randomSpy.mockRestore();
    }
  });
});
