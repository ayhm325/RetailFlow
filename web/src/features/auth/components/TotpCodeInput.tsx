import { CodeSlots, type CodeSlotsStatus } from '@/components/ui/code-slots';

export interface TotpCodeInputProps {
  idPrefix: string;
  value: string;
  onChange: (nextValue: string) => void;
  status?: CodeSlotsStatus;
  disabled?: boolean;
  isAr: boolean;
  autoFocus?: boolean;
}

/**
 * Accessible 6-digit TOTP input powered by CodeSlots with animated spring
 * feedback, paste support, arrow-key navigation, and RTL-safe LTR layout.
 */
export function TotpCodeInput({
  idPrefix,
  value,
  onChange,
  status = 'idle',
  disabled = false,
  isAr,
  autoFocus = true,
}: TotpCodeInputProps) {
  return (
    <div className="flex justify-center" dir="ltr">
      <CodeSlots
        id={`${idPrefix}-0`}
        length={6}
        value={value}
        onChange={onChange}
        status={status}
        disabled={disabled}
        autoFocus={autoFocus}
        ariaLabel={isAr ? 'رمز التحقق المكون من 6 أرقام' : '6-digit verification code'}
      />
    </div>
  );
}
