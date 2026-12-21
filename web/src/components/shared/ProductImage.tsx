import { useState } from 'react';
import { ImageOff, Package } from 'lucide-react';
import { cn } from 'cn';
import { getSafeImageUrl } from '@/lib/url-safety';

interface ProductImageProps {
  src: string | null | undefined;
  alt: string;
  emptyLabel: string;
  unavailableLabel: string;
  eyebrow?: string;
  className?: string;
  aspectClassName?: string;
  imageClassName?: string;
  loading?: 'eager' | 'lazy';
  fetchPriority?: 'high' | 'low' | 'auto';
}

export function ProductImage({
  src,
  alt,
  emptyLabel,
  unavailableLabel,
  eyebrow,
  className,
  aspectClassName = 'aspect-[4/3]',
  imageClassName,
  loading = 'lazy',
  fetchPriority,
}: ProductImageProps) {
  const [failedSrc, setFailedSrc] = useState<string | null>(null);
  const [loadedSrc, setLoadedSrc] = useState<string | null>(null);

  const trimmed = getSafeImageUrl(src);
  const hasError = Boolean(trimmed && failedSrc === trimmed);
  const isLoaded = Boolean(trimmed && loadedSrc === trimmed);

  if (!trimmed || hasError) {
    return (
      <div
        className={cn(
          'relative flex w-full flex-col items-center justify-center overflow-hidden rounded-[var(--radius-control)] border border-border/80 bg-well/70 p-4 text-center text-muted-foreground',
          aspectClassName,
          className
        )}
      >
        <div
          className="pointer-events-none absolute inset-3 rounded-[calc(var(--radius-control)-4px)] border border-dashed border-border/80"
          aria-hidden="true"
        />

        <div className="relative z-10 flex max-w-[14rem] flex-col items-center gap-2.5 px-2">
          <div
            className={cn(
              'flex size-12 items-center justify-center rounded-full border shadow-xs',
              hasError
                ? 'border-warn-ink/25 bg-warn-bg/80 text-warn-ink'
                : 'border-border bg-card text-accent'
            )}
          >
            {hasError ? (
              <ImageOff className="size-5" aria-hidden="true" />
            ) : (
              <Package className="size-5" aria-hidden="true" />
            )}
          </div>

          <div className="space-y-1" aria-hidden="true">
            {eyebrow && (
              <p className="text-[10px] font-semibold tracking-wider text-[#8f5936] uppercase">
                {eyebrow}
              </p>
            )}
            <p className="text-xs font-semibold tracking-wide text-foreground/80">
              {hasError ? unavailableLabel : emptyLabel}
            </p>
          </div>
        </div>
      </div>
    );
  }

  return (
    <div
      className={cn(
        'relative w-full overflow-hidden rounded-[var(--radius-control)] border border-border/80 bg-well/50',
        aspectClassName,
        className
      )}
    >
      {!isLoaded && (
        <div
          className="absolute inset-0 animate-pulse bg-well"
          aria-hidden="true"
        />
      )}
      <img
        src={trimmed}
        alt={alt}
        loading={loading}
        decoding="async"
        fetchPriority={fetchPriority}
        onLoad={() => setLoadedSrc(trimmed)}
        onError={() => setFailedSrc(trimmed)}
        className={cn(
          'h-full w-full object-contain transition-opacity duration-300',
          isLoaded ? 'opacity-100' : 'opacity-0',
          imageClassName
        )}
      />
    </div>
  );
}
