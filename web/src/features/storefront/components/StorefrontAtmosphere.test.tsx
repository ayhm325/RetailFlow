import { render, screen } from '@testing-library/react';
import { describe, expect, it, vi } from 'vitest';
import { StorefrontAtmosphere } from './StorefrontAtmosphere';

vi.mock('@/components/effects/WebThreads', () => ({
  default: (props: { threadCount?: number; mouseInteraction?: boolean; opacity?: number }) => (
    <div
      data-testid="web-threads-canvas"
      data-thread-count={props.threadCount}
      data-mouse-interaction={String(props.mouseInteraction)}
      data-opacity={props.opacity}
    />
  ),
}));

describe('StorefrontAtmosphere', () => {
  it('renders a single decorative background layer outside the interaction flow', () => {
    render(<StorefrontAtmosphere />);

    expect(screen.getByTestId('storefront-atmosphere')).toHaveAttribute('aria-hidden', 'true');
    expect(screen.getByTestId('web-threads-canvas')).toBeInTheDocument();
    expect(screen.getByTestId('web-threads-canvas')).toHaveAttribute('data-thread-count', '6');
    expect(screen.getByTestId('web-threads-canvas')).toHaveAttribute('data-mouse-interaction', 'true');
  });
});
