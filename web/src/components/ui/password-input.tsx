import { useState } from 'react';
import { Eye, EyeOff } from 'lucide-react';
import { cn } from 'cn';
import { Input } from '@/components/ui/input';
import { useAppPreferences } from '@/lib/app-preferences';

export type PasswordInputProps = Omit<React.ComponentProps<typeof Input>, 'type'>;

export function PasswordInput({
  className,
  dir,
  disabled,
  ...props
}: PasswordInputProps) {
  const { isAr } = useAppPreferences();
  const [visible, setVisible] = useState(false);

  const showLabel = isAr ? 'إظهار كلمة المرور' : 'Show password';
  const hideLabel = isAr ? 'إخفاء كلمة المرور' : 'Hide password';
  const toggleLabel = visible ? hideLabel : showLabel;

  return (
    <div className="relative" dir={dir}>
      <Input
        type={visible ? 'text' : 'password'}
        dir={dir}
        disabled={disabled}
        className={cn('pe-10', className)}
        {...props}
      />
      <button
        type="button"
        disabled={disabled}
        aria-label={toggleLabel}
        aria-pressed={visible}
        title={toggleLabel}
        onClick={() => setVisible(prev => !prev)}
        className="absolute top-1/2 end-1.5 inline-flex size-8 -translate-y-1/2 cursor-pointer items-center justify-center rounded-[calc(var(--radius-control)-2px)] text-muted-foreground transition-colors hover:bg-border/50 hover:text-foreground focus-visible:outline-[2px] focus-visible:outline-solid focus-visible:outline-ring disabled:pointer-events-none disabled:opacity-50"
      >
        {visible ? (
          <EyeOff className="size-4" aria-hidden="true" />
        ) : (
          <Eye className="size-4" aria-hidden="true" />
        )}
      </button>
    </div>
  );
}
