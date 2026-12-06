import { fireEvent, render, screen } from '@testing-library/react';
import { describe, expect, it, vi } from 'vitest';
import { Button } from '@/components/ui/button';
import SpecularButton from './SpecularButton';

describe('SpecularButton & Button effect integration', () => {
  it('keeps default and subtle Button variants free of WebGL canvases', () => {
    const { container } = render(
      <div>
        <Button>Standard</Button>
        <Button effect="subtle">Subtle</Button>
      </div>
    );

    const standard = screen.getByRole('button', { name: 'Standard' });
    const subtle = screen.getByRole('button', { name: 'Subtle' });

    expect(standard.getAttribute('data-effect')).toBe('default');
    expect(subtle.getAttribute('data-effect')).toBe('subtle');
    expect(subtle.className).toContain('rf-specular-subtle');
    expect(container.querySelectorAll('canvas')).toHaveLength(0);
  });

  it('renders opt-in specular Button with graceful WebGL2-unavailable fallback and preserves semantics', () => {
    const onClick = vi.fn();
    const { container, unmount } = render(
      <Button effect="specular" onClick={onClick} aria-label="Confirm Order">
        Confirm Order
      </Button>
    );

    const button = screen.getByRole('button', { name: 'Confirm Order' });
    expect(button.getAttribute('data-effect')).toBe('specular');
    expect(button.getAttribute('data-specular-fallback')).toBe('true');
    expect(button.className).toContain('rf-specular-fallback');
    expect(container.querySelector('canvas[aria-hidden="true"]')).toBeTruthy();

    fireEvent.click(button);
    expect(onClick).toHaveBeenCalledTimes(1);

    expect(() => unmount()).not.toThrow();
  });

  it('supports disabled state and form submission semantics', () => {
    const onSubmit = vi.fn((e: React.FormEvent) => e.preventDefault());
    const onDisabledClick = vi.fn();

    render(
      <form onSubmit={onSubmit}>
        <Button effect="specular" type="submit">
          Submit Form
        </Button>
        <SpecularButton disabled onClick={onDisabledClick}>
          Disabled Action
        </SpecularButton>
      </form>
    );

    const submitBtn = screen.getByRole('button', { name: 'Submit Form' });
    expect(submitBtn.getAttribute('type')).toBe('submit');
    fireEvent.click(submitBtn);
    expect(onSubmit).toHaveBeenCalledTimes(1);

    const disabledBtn = screen.getByRole('button', { name: 'Disabled Action' });
    expect((disabledBtn as HTMLButtonElement).disabled).toBe(true);
    fireEvent.click(disabledBtn);
    expect(onDisabledClick).not.toHaveBeenCalled();
  });
});
