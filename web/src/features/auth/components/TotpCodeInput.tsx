import { useRef, type ClipboardEvent, type KeyboardEvent } from 'react';

export interface TotpCodeInputProps {
  idPrefix: string;
  value: string;
  onChange: (nextValue: string) => void;
  disabled?: boolean;
  isAr: boolean;
  autoFocus?: boolean;
}

const DIGIT_COUNT = 6;

/**
 * Accessible 6-digit TOTP input with automatic focus advance, paste support,
 * arrow-key navigation, and Latin-only digit enforcement.
 */
export function TotpCodeInput({
  idPrefix,
  value,
  onChange,
  disabled = false,
  isAr,
  autoFocus = true,
}: TotpCodeInputProps) {
  const inputRefs = useRef<Array<HTMLInputElement | null>>([]);
  const normalized = value.replace(/\D/g, '').slice(0, DIGIT_COUNT);
  const digits = Array.from({ length: DIGIT_COUNT }, (_, idx) => normalized[idx] ?? '');

  const focusIndex = (index: number) => {
    const clamped = Math.max(0, Math.min(DIGIT_COUNT - 1, index));
    inputRefs.current[clamped]?.focus();
    inputRefs.current[clamped]?.select();
  };

  const updateAt = (index: number, nextChar: string) => {
    const chars = Array.from({ length: DIGIT_COUNT }, (_, i) => normalized[i] ?? '');
    chars[index] = nextChar;
    onChange(chars.join(''));
  };

  const handleInputChange = (index: number, raw: string) => {
    const cleaned = raw.replace(/\D/g, '');
    if (!cleaned) {
      updateAt(index, '');
      return;
    }

    if (cleaned.length > 1) {
      const merged = cleaned.slice(0, DIGIT_COUNT);
      onChange(merged);
      focusIndex(Math.min(merged.length, DIGIT_COUNT - 1));
      return;
    }

    updateAt(index, cleaned);
    if (index < DIGIT_COUNT - 1) {
      focusIndex(index + 1);
    }
  };

  const handleKeyDown = (index: number, event: KeyboardEvent<HTMLInputElement>) => {
    if (event.key === 'Backspace') {
      if (digits[index]) {
        event.preventDefault();
        updateAt(index, '');
      } else if (index > 0) {
        event.preventDefault();
        updateAt(index - 1, '');
        focusIndex(index - 1);
      }
      return;
    }

    if (event.key === 'ArrowLeft' && index > 0) {
      event.preventDefault();
      focusIndex(index - 1);
      return;
    }

    if (event.key === 'ArrowRight' && index < DIGIT_COUNT - 1) {
      event.preventDefault();
      focusIndex(index + 1);
    }
  };

  const handlePaste = (event: ClipboardEvent<HTMLInputElement>) => {
    const pasted = event.clipboardData.getData('text').replace(/\D/g, '').slice(0, DIGIT_COUNT);
    if (!pasted) return;
    event.preventDefault();
    onChange(pasted);
    focusIndex(Math.min(pasted.length, DIGIT_COUNT - 1));
  };

  return (
    <div
      dir="ltr"
      className="flex items-center justify-center gap-2"
      role="group"
      aria-label={isAr ? 'رمز التحقق المكون من 6 أرقام' : '6-digit verification code'}
    >
      {digits.map((digit, index) => (
        <input
          key={index}
          ref={el => {
            inputRefs.current[index] = el;
          }}
          id={`${idPrefix}-${index}`}
          type="text"
          inputMode="numeric"
          pattern="[0-9]*"
          maxLength={6}
          autoComplete={index === 0 ? 'one-time-code' : 'off'}
          autoFocus={autoFocus && index === 0}
          disabled={disabled}
          value={digit}
          aria-label={
            isAr ? `الرقم ${index + 1} من ${DIGIT_COUNT}` : `Digit ${index + 1} of ${DIGIT_COUNT}`
          }
          onChange={e => handleInputChange(index, e.target.value)}
          onKeyDown={e => handleKeyDown(index, e)}
          onPaste={handlePaste}
          className="h-11 w-10 rounded-[var(--radius-control)] border border-input bg-background text-center font-mono text-lg font-semibold text-foreground shadow-xs transition-[color,box-shadow,border-color] focus-visible:border-ring focus-visible:outline-none focus-visible:ring-[3px] focus-visible:ring-ring/50 disabled:cursor-not-allowed disabled:opacity-50"
        />
      ))}
    </div>
  );
}
