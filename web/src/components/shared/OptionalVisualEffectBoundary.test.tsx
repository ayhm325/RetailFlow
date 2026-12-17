import { cleanup, render, screen } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { OptionalVisualEffectBoundary } from './OptionalVisualEffectBoundary';

function BrokenVisualEffect(): never {
  throw new Error('WebGL chunk failed');
}

describe('OptionalVisualEffectBoundary', () => {
  afterEach(() => {
    cleanup();
    vi.restoreAllMocks();
  });

  it('keeps primary application content available when an optional visual effect fails', () => {
    vi.spyOn(console, 'error').mockImplementation(() => {});

    const { container } = render(
      <>
        <main>Primary application content</main>
        <OptionalVisualEffectBoundary>
          <BrokenVisualEffect />
        </OptionalVisualEffectBoundary>
      </>,
    );

    expect(screen.getByText('Primary application content')).toBeInTheDocument();
    expect(container.querySelector('canvas')).not.toBeInTheDocument();
    expect(container.querySelector('main')).toBeInTheDocument();
  });
});
