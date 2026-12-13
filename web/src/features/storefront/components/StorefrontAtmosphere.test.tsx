import { render, screen } from '@testing-library/react';
import { describe, expect, it, vi } from 'vitest';
import { StorefrontAtmosphere } from './StorefrontAtmosphere';

vi.mock('@/components/ui/FloatingLines', () => ({
  default: (props: { lineCount?: number; interactive?: boolean; opacity?: number }) => (
    <div
      data-testid="floating-lines-canvas"
      data-line-count={props.lineCount}
      data-interactive={String(props.interactive)}
      data-opacity={props.opacity}
    />
  ),
}));

describe('StorefrontAtmosphere', () => {
  it('renders a single decorative background layer outside the interaction flow', () => {
    render(<StorefrontAtmosphere />);

    expect(screen.getByTestId('storefront-atmosphere')).toHaveAttribute('aria-hidden', 'true');
    expect(screen.getByTestId('floating-lines-canvas')).toBeInTheDocument();
    expect(screen.getByTestId('floating-lines-canvas')).toHaveAttribute('data-line-count', '10');
    expect(screen.getByTestId('floating-lines-canvas')).toHaveAttribute('data-interactive', 'true');
  });
});
