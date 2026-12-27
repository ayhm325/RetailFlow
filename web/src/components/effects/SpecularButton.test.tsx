import { StrictMode, createRef } from 'react';
import { act, fireEvent, render, screen } from '@testing-library/react';
import { describe, expect, it, vi } from 'vitest';
import { Button } from '@/components/ui/button';
import SpecularButton from './SpecularButton';

function createMockWebGL2(overrides?: Partial<Record<string, unknown>>) {
  const shaders: object[] = [];
  const programs: object[] = [];
  const buffers: object[] = [];
  const vaos: object[] = [];
  const loseExt = { loseContext: vi.fn() };

  const gl = {
    VERTEX_SHADER: 0x8b31,
    FRAGMENT_SHADER: 0x8b30,
    COMPILE_STATUS: 0x8b81,
    LINK_STATUS: 0x8b82,
    ARRAY_BUFFER: 0x8892,
    STATIC_DRAW: 0x88e4,
    FLOAT: 0x1406,
    COLOR_BUFFER_BIT: 0x4000,
    TRIANGLES: 0x0004,
    createShader: vi.fn(() => {
      const s = {};
      shaders.push(s);
      return s;
    }),
    shaderSource: vi.fn(),
    compileShader: vi.fn(),
    getShaderParameter: vi.fn(() => true),
    deleteShader: vi.fn(),
    createProgram: vi.fn(() => {
      const p = {};
      programs.push(p);
      return p;
    }),
    attachShader: vi.fn(),
    bindAttribLocation: vi.fn(),
    linkProgram: vi.fn(),
    getProgramParameter: vi.fn(() => true),
    deleteProgram: vi.fn(),
    getUniformLocation: vi.fn(() => ({})),
    createBuffer: vi.fn(() => {
      const b = {};
      buffers.push(b);
      return b;
    }),
    deleteBuffer: vi.fn(),
    createVertexArray: vi.fn(() => {
      const v = {};
      vaos.push(v);
      return v;
    }),
    deleteVertexArray: vi.fn(),
    bindVertexArray: vi.fn(),
    bindBuffer: vi.fn(),
    bufferData: vi.fn(),
    enableVertexAttribArray: vi.fn(),
    vertexAttribPointer: vi.fn(),
    viewport: vi.fn(),
    clearColor: vi.fn(),
    clear: vi.fn(),
    useProgram: vi.fn(),
    uniform2f: vi.fn(),
    uniform1f: vi.fn(),
    uniform3fv: vi.fn(),
    drawArrays: vi.fn(),
    getExtension: vi.fn(() => loseExt),
    ...overrides
  };

  return { gl, loseExt };
}

describe('SpecularButton & Button effect integration', () => {
  it('uses the clean CSS buttonVariants subtle mode by default without allocating WebGL for ordinary actions', () => {
    const { container } = render(
      <div>
        <Button>Standard</Button>
        <Button effect="specular">Specular</Button>
      </div>
    );

    const standard = screen.getByRole('button', { name: 'Standard' });
    const specular = screen.getByRole('button', { name: 'Specular' });

    expect(standard.getAttribute('data-effect')).toBe('subtle');
    expect(standard.className).toContain('rf-specular-subtle');
    expect(standard.getAttribute('type')).toBe('submit');
    expect(specular.getAttribute('data-effect')).toBe('specular');
    expect(specular.getAttribute('data-specular-mode')).toBe('css');
    expect(specular.getAttribute('data-specular-fallback')).toBe('true');
    expect(specular.className).toContain('rf-specular-fallback');
    expect(container.querySelectorAll('canvas')).toHaveLength(0);
  });

  it('preserves asChild, ref forwarding, type, className, style, and data attributes with effect="specular"', () => {
    const linkRef = createRef<HTMLAnchorElement>();
    const btnRef = createRef<HTMLButtonElement>();

    render(
      <div>
        <Button
          ref={linkRef as React.Ref<HTMLButtonElement>}
          asChild
          effect="specular"
          data-testid="specular-link"
          className="custom-link"
          style={{ letterSpacing: '0.02em' }}
        >
          <a href="/orders">View Orders</a>
        </Button>
        <Button ref={btnRef} effect="specular" type="reset" variant="outline" size="sm">
          Reset Form
        </Button>
      </div>
    );

    const link = screen.getByRole('link', { name: 'View Orders' });
    expect(link.tagName).toBe('A');
    expect(link.getAttribute('href')).toBe('/orders');
    expect(link.getAttribute('data-effect')).toBe('specular');
    expect(link.className).toContain('custom-link');
    expect(link.getAttribute('data-specular-mode')).toBe('css');
    expect(link.querySelector('canvas[aria-hidden="true"]')).toBeNull();
    expect(linkRef.current).toBe(link);

    const resetBtn = screen.getByRole('button', { name: 'Reset Form' });
    expect(resetBtn.getAttribute('type')).toBe('reset');
    expect(resetBtn.getAttribute('data-variant')).toBe('outline');
    expect(resetBtn.getAttribute('data-size')).toBe('sm');
    expect(btnRef.current).toBe(resetBtn);
  });

  it('preserves a native child button type when using asChild', () => {
    render(
      <form>
        <Button asChild>
          <button type="button">Keep Button Type</button>
        </Button>
      </form>
    );

    expect(screen.getByRole('button', { name: 'Keep Button Type' }).getAttribute('type')).toBe('button');
  });

  it('preserves a native child type when SpecularButton is used directly with asChild', () => {
    render(
      <form>
        <SpecularButton asChild webgl={false}>
          <button type="reset">Keep Reset Type</button>
        </SpecularButton>
      </form>
    );

    expect(screen.getByRole('button', { name: 'Keep Reset Type' }).getAttribute('type')).toBe('reset');
  });

  it('maps the default effect mode to the shared CSS specular treatment', () => {
    render(<Button effect="default">Default Effect</Button>);
    const button = screen.getByRole('button', { name: 'Default Effect' });
    expect(button.getAttribute('data-effect')).toBe('subtle');
    expect(button.className).toContain('rf-specular-subtle');
  });

  it('keeps success as a semantic button variant in the shared system', () => {
    render(<Button variant="success">Saved Successfully</Button>);
    const button = screen.getByRole('button', { name: 'Saved Successfully' });
    expect(button.getAttribute('data-variant')).toBe('success');
    expect(button.getAttribute('data-effect')).toBe('subtle');
    expect(button.className).toContain('rf-specular-subtle');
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


  it('prevents a disabled asChild link from activating either click handler', () => {
    const childClick = vi.fn();
    const buttonClick = vi.fn();

    render(
      <Button asChild disabled onClick={buttonClick}>
        <a href="/disabled" onClick={childClick}>Disabled navigation</a>
      </Button>
    );

    const link = screen.getByRole('link', { name: 'Disabled navigation' });
    expect(link.getAttribute('aria-disabled')).toBe('true');
    expect(link.getAttribute('tabindex')).toBe('-1');
    fireEvent.click(link);
    expect(childClick).not.toHaveBeenCalled();
    expect(buttonClick).not.toHaveBeenCalled();
  });

  it('keeps CSS specular rendering free of a WebGL context', () => {
    const origGetContext = HTMLCanvasElement.prototype.getContext;
    const getContext = vi.fn();
    HTMLCanvasElement.prototype.getContext = getContext as unknown as typeof HTMLCanvasElement.prototype.getContext;

    try {
      render(<SpecularButton webgl={false}>CSS Only</SpecularButton>);
      const button = screen.getByRole('button', { name: 'CSS Only' });
      expect(button.getAttribute('data-specular-mode')).toBe('css');
      expect(button.getAttribute('data-specular-fallback')).toBe('true');
      expect(button.querySelector('canvas')).toBeNull();
      expect(getContext).not.toHaveBeenCalled();
    } finally {
      HTMLCanvasElement.prototype.getContext = origGetContext;
    }
  });

  it('cleans up partial resources on shader compile or VAO failure and activates fallback', () => {
    const origGetContext = HTMLCanvasElement.prototype.getContext;
    const { gl } = createMockWebGL2({
      createVertexArray: vi.fn(() => null)
    });

    HTMLCanvasElement.prototype.getContext = vi.fn((type: string) =>
      type === 'webgl2' ? (gl as unknown as WebGL2RenderingContext) : null
    ) as unknown as typeof HTMLCanvasElement.prototype.getContext;

    try {
      render(<SpecularButton>Partial Fail</SpecularButton>);
      const btn = screen.getByRole('button', { name: 'Partial Fail' });
      expect(btn.getAttribute('data-specular-fallback')).toBe('true');
      expect(gl.deleteBuffer).toHaveBeenCalledTimes(1);
      expect(gl.deleteProgram).toHaveBeenCalledTimes(1);
    } finally {
      HTMLCanvasElement.prototype.getContext = origGetContext;
    }
  });

  it('destroys GPU resources on webglcontextlost and reconstructs them on webglcontextrestored', () => {
    const origGetContext = HTMLCanvasElement.prototype.getContext;
    const { gl } = createMockWebGL2();

    HTMLCanvasElement.prototype.getContext = vi.fn((type: string) =>
      type === 'webgl2' ? (gl as unknown as WebGL2RenderingContext) : null
    ) as unknown as typeof HTMLCanvasElement.prototype.getContext;

    try {
      const { container, unmount } = render(
        <StrictMode>
          <SpecularButton>Strict Specular</SpecularButton>
        </StrictMode>
      );

      const btn = screen.getByRole('button', { name: 'Strict Specular' });
      const canvas = container.querySelector('canvas')!;
      expect(btn.getAttribute('data-specular-fallback')).toBe('false');

      const initialPrograms = gl.createProgram.mock.calls.length;
      const initialBuffers = gl.createBuffer.mock.calls.length;
      const initialVaos = gl.createVertexArray.mock.calls.length;

      act(() => {
        canvas.dispatchEvent(new Event('webglcontextlost', { cancelable: true }));
      });
      expect(btn.getAttribute('data-specular-fallback')).toBe('true');
      expect(gl.deleteProgram).toHaveBeenCalled();
      expect(gl.deleteBuffer).toHaveBeenCalled();
      expect(gl.deleteVertexArray).toHaveBeenCalled();

      act(() => {
        canvas.dispatchEvent(new Event('webglcontextrestored'));
      });
      expect(btn.getAttribute('data-specular-fallback')).toBe('false');
      expect(gl.createProgram.mock.calls.length).toBe(initialPrograms + 1);
      expect(gl.createBuffer.mock.calls.length).toBe(initialBuffers + 1);
      expect(gl.createVertexArray.mock.calls.length).toBe(initialVaos + 1);

      act(() => {
        canvas.dispatchEvent(new Event('webglcontextlost', { cancelable: true }));
      });
      expect(btn.getAttribute('data-specular-fallback')).toBe('true');

      act(() => {
        canvas.dispatchEvent(new Event('webglcontextrestored'));
      });
      expect(btn.getAttribute('data-specular-fallback')).toBe('false');
      expect(gl.createProgram.mock.calls.length).toBe(initialPrograms + 2);

      unmount();
    } finally {
      HTMLCanvasElement.prototype.getContext = origGetContext;
    }
  });

  it('cleans up compiled vertex shader when fragment compilation fails', () => {
    const origGetContext = HTMLCanvasElement.prototype.getContext;
    const { gl } = createMockWebGL2({
      getShaderParameter: vi
        .fn()
        .mockReturnValueOnce(true)
        .mockReturnValueOnce(false)
    });

    HTMLCanvasElement.prototype.getContext = vi.fn((type: string) =>
      type === 'webgl2' ? (gl as unknown as WebGL2RenderingContext) : null
    ) as unknown as typeof HTMLCanvasElement.prototype.getContext;

    try {
      render(<SpecularButton>Shader Fail</SpecularButton>);
      const btn = screen.getByRole('button', { name: 'Shader Fail' });
      expect(btn.getAttribute('data-specular-fallback')).toBe('true');
      expect(gl.deleteShader).toHaveBeenCalledTimes(2);
      expect(gl.createProgram).not.toHaveBeenCalled();
    } finally {
      HTMLCanvasElement.prototype.getContext = origGetContext;
    }
  });
});
