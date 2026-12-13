import { fireEvent, render, screen } from '@testing-library/react';
import { describe, expect, it, vi } from 'vitest';
import { RouteErrorBoundary } from './RouteErrorBoundary';

function ThrowingChild({ shouldThrow }: { shouldThrow: boolean }) {
  if (shouldThrow) {
    throw new Error('Chunk load failure');
  }
  return <p>Healthy route content</p>;
}

describe('RouteErrorBoundary', () => {
  it('renders localized fallback on render error and recovers on retry or route change', () => {
    const consoleErrorSpy = vi.spyOn(console, 'error').mockImplementation(() => {});

    const { rerender } = render(
      <RouteErrorBoundary resetKey="/s/cedar" isAr={false}>
        <ThrowingChild shouldThrow />
      </RouteErrorBoundary>,
    );

    expect(screen.getByRole('alert')).toBeInTheDocument();
    expect(screen.getByText('Unable to load this page')).toBeInTheDocument();

    rerender(
      <RouteErrorBoundary resetKey="/s/cedar" isAr={false}>
        <ThrowingChild shouldThrow={false} />
      </RouteErrorBoundary>,
    );

    fireEvent.click(screen.getByRole('button', { name: 'Try Again' }));
    expect(screen.getByText('Healthy route content')).toBeInTheDocument();

    rerender(
      <RouteErrorBoundary resetKey="/s/cedar" isAr={true}>
        <ThrowingChild shouldThrow />
      </RouteErrorBoundary>,
    );
    expect(screen.getByText('تعذر تحميل هذه الصفحة')).toBeInTheDocument();

    rerender(
      <RouteErrorBoundary resetKey="/s/cedar/shop" isAr={true}>
        <ThrowingChild shouldThrow={false} />
      </RouteErrorBoundary>,
    );
    expect(screen.getByText('Healthy route content')).toBeInTheDocument();

    consoleErrorSpy.mockRestore();
  });
});
