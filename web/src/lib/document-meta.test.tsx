import { render } from '@testing-library/react';
import { describe, expect, it } from 'vitest';
import { useDocumentMeta } from '@/lib/document-meta';

function MetaProbe({ title, description }: { title?: string; description?: string }) {
  useDocumentMeta({ title, description });
  return null;
}

describe('useDocumentMeta', () => {
  it('updates title and meta description and restores previous values on unmount', () => {
    document.title = 'Initial Title';
    const existingMeta = document.createElement('meta');
    existingMeta.setAttribute('name', 'description');
    existingMeta.setAttribute('content', 'Initial Description');
    document.head.appendChild(existingMeta);

    const { unmount } = render(
      <MetaProbe title="Storefront — Online Store" description="Shop PC hardware online." />,
    );

    expect(document.title).toBe('Storefront — Online Store');
    expect(existingMeta.getAttribute('content')).toBe('Shop PC hardware online.');

    unmount();

    expect(document.title).toBe('Initial Title');
    expect(existingMeta.getAttribute('content')).toBe('Initial Description');
    existingMeta.remove();
  });

  it('creates meta description when absent and removes it on unmount', () => {
    document.head.querySelector('meta[name="description"]')?.remove();

    const { unmount } = render(<MetaProbe description="Product meta description." />);
    expect(document.head.querySelector('meta[name="description"]')?.getAttribute('content')).toBe(
      'Product meta description.',
    );

    unmount();
    expect(document.head.querySelector('meta[name="description"]')).toBeNull();
  });
});
