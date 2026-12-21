import { useState } from 'react';
import { act, fireEvent, render, screen } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { CodeSlots, type CodeSlotsStatus } from './code-slots';

function ControlledCodeSlots({
  initialValue = '',
  initialStatus = 'idle',
  onComplete,
  onValueChange,
}: {
  initialValue?: string;
  initialStatus?: CodeSlotsStatus;
  onComplete?: (code: string) => void;
  onValueChange?: (code: string) => void;
}) {
  const [value, setValue] = useState(initialValue);
  const [status, setStatus] = useState<CodeSlotsStatus>(initialStatus);

  return (
    <div>
      <CodeSlots
        id="test-otp-0"
        length={6}
        value={value}
        status={status}
        onChange={next => {
          setValue(next);
          if (status === 'error' && next.length > 0) {
            setStatus('idle');
          }
          onValueChange?.(next);
        }}
        onComplete={onComplete}
        ariaLabel="6-digit verification code"
      />
      <output data-testid="controlled-value">{value}</output>
      <button type="button" onClick={() => setStatus('error')}>
        Trigger Error
      </button>
    </div>
  );
}

describe('CodeSlots paste & error-drain behavior', () => {
  beforeEach(() => {
    vi.useFakeTimers();
  });

  afterEach(() => {
    vi.useRealTimers();
  });

  it('Scenario A: preserves active error-drain timer when pasting non-numeric text', () => {
    const onValueChange = vi.fn();
    render(<ControlledCodeSlots initialValue="123456" onValueChange={onValueChange} />);

    const input = screen.getByLabelText('6-digit verification code') as HTMLInputElement;
    fireEvent.click(screen.getByRole('button', { name: 'Trigger Error' }));

    onValueChange.mockClear();

    fireEvent.paste(input, {
      clipboardData: {
        getData: () => 'abc!@#',
      },
    });

    // Non-numeric paste must not commit invalid data or cancel the drain timer.
    expect(onValueChange).not.toHaveBeenCalled();

    // When the error-drain timer finishes, slots must drain to empty.
    act(() => {
      vi.advanceTimersByTime(600);
    });

    expect(onValueChange).toHaveBeenCalledWith('');
    expect(screen.getByTestId('controlled-value').textContent).toBe('');
  });

  it('Scenario B: cancels active error-drain timer and accepts all digits on valid numeric paste', () => {
    const onValueChange = vi.fn();
    const onComplete = vi.fn();
    render(
      <ControlledCodeSlots
        initialValue="000000"
        onValueChange={onValueChange}
        onComplete={onComplete}
      />
    );

    const input = screen.getByLabelText('6-digit verification code') as HTMLInputElement;
    fireEvent.click(screen.getByRole('button', { name: 'Trigger Error' }));

    onValueChange.mockClear();
    onComplete.mockClear();

    fireEvent.paste(input, {
      clipboardData: {
        getData: () => '654321',
      },
    });

    expect(onValueChange).toHaveBeenCalledWith('654321');
    expect(onComplete).toHaveBeenCalledWith('654321');
    expect(screen.getByTestId('controlled-value').textContent).toBe('654321');

    // Advancing past the original drain window must NOT clear the newly pasted code.
    act(() => {
      vi.advanceTimersByTime(600);
    });

    expect(screen.getByTestId('controlled-value').textContent).toBe('654321');
    expect(onValueChange).toHaveBeenCalledTimes(1);
  });

  it('Scenario C: normalizes mixed clipboard content during error drain and cancels drain cleanly', () => {
    const onValueChange = vi.fn();
    const onComplete = vi.fn();
    render(
      <ControlledCodeSlots
        initialValue="000000"
        onValueChange={onValueChange}
        onComplete={onComplete}
      />
    );

    const input = screen.getByLabelText('6-digit verification code') as HTMLInputElement;
    fireEvent.click(screen.getByRole('button', { name: 'Trigger Error' }));

    onValueChange.mockClear();
    onComplete.mockClear();

    fireEvent.paste(input, {
      clipboardData: {
        getData: () => '98-ab 76!54',
      },
    });

    expect(onValueChange).toHaveBeenCalledWith('987654');
    expect(onComplete).toHaveBeenCalledWith('987654');
    expect(screen.getByTestId('controlled-value').textContent).toBe('987654');

    act(() => {
      vi.advanceTimersByTime(600);
    });

    expect(screen.getByTestId('controlled-value').textContent).toBe('987654');
  });

  it('Scenario D: supports immediate keyboard re-entry during drain with correct digit replacement', () => {
    const onValueChange = vi.fn();
    render(<ControlledCodeSlots initialValue="000000" onValueChange={onValueChange} />);

    const input = screen.getByLabelText('6-digit verification code') as HTMLInputElement;
    fireEvent.click(screen.getByRole('button', { name: 'Trigger Error' }));

    onValueChange.mockClear();

    fireEvent.keyDown(input, { key: '4' });
    fireEvent.keyDown(input, { key: '2' });

    expect(onValueChange).toHaveBeenNthCalledWith(1, '4');
    expect(onValueChange).toHaveBeenNthCalledWith(2, '42');
    expect(screen.getByTestId('controlled-value').textContent).toBe('42');

    // Advancing past the original drain window must preserve keyboard-entered digits.
    act(() => {
      vi.advanceTimersByTime(600);
    });

    expect(screen.getByTestId('controlled-value').textContent).toBe('42');
  });

  it('Scenario E: pastes a full multi-digit code from slot 0 even when a later slot is active', () => {
    const onValueChange = vi.fn();
    const onComplete = vi.fn();
    render(
      <ControlledCodeSlots
        initialValue=""
        onValueChange={onValueChange}
        onComplete={onComplete}
      />
    );

    const input = screen.getByLabelText('6-digit verification code') as HTMLInputElement;
    // Move focus/active slot forward to index 2 by entering two digits.
    fireEvent.keyDown(input, { key: '1' });
    fireEvent.keyDown(input, { key: '2' });
    expect(screen.getByTestId('controlled-value').textContent).toBe('12');

    onValueChange.mockClear();
    onComplete.mockClear();

    fireEvent.paste(input, {
      clipboardData: {
        getData: () => '654321',
      },
    });

    expect(onValueChange).toHaveBeenCalledWith('654321');
    expect(onComplete).toHaveBeenCalledWith('654321');
    expect(screen.getByTestId('controlled-value').textContent).toBe('654321');
    expect(screen.getByText('6 of 6 digits entered')).toBeInTheDocument();
  });
});
