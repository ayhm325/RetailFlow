import { useState } from 'react';
import { ImageOff, Package } from 'lucide-react';
import { cn } from 'cn';

interface ProductImageProps {
  src: string | null | undefined;
  alt: string;
  emptyLabel: string;
  unavailableLabel: string;
  className?: string;
}

export function ProductImage({
  src,
  alt,
  emptyLabel,
  unavailableLabel,
  className,
}: ProductImageProps) {
  const [failedSrc, setFailedSrc] = useState<string | null>(null);
  const [loadedSrc, setLoadedSrc] = useState<string | null>(null);

  const trimmed = src?.trim() || null;
  const hasError = Boolean(trimmed && failedSrc === trimmed);
  const isLoaded = Boolean(trimmed && loadedSrc === trimmed);

  if (!trimmed || hasError) {
    return (
      <div
        className={cn(
          'flex aspect-[4/3] w-full flex-col items-center justify-center gap-1.5 rounded-[var(--radius-control)] border border-border/70 bg-muted/40 p-3 text-center text-muted-foreground',
          className
        )}
      >
        {hasError ? (
          <ImageOff className="size-7 opacity-75" aria-hidden="true" />
        ) : (
          <Package className="size-7 opacity-75" aria-hidden="true" />
        )}
        <span className="text-xs font-medium">{hasError ? unavailableLabel : emptyLabel}</span>
      </div>
    );
  }

  return (
    <div
      className={cn(
        'relative aspect-[4/3] w-full overflow-hidden rounded-[var(--radius-control)] border border-border/70 bg-muted/30',
        className
      )}
    >
      {!isLoaded && (
        <div
          className="absolute inset-0 animate-pulse bg-muted/60"
          aria-hidden="true"
        />
      )}
      <img
        src={trimmed}
        alt={alt}
        loading="lazy"
        onLoad={() => setLoadedSrc(trimmed)}
        onError={() => setFailedSrc(trimmed)}
        className={cn(
          'h-full w-full object-cover transition-opacity duration-200',
          isLoaded ? 'opacity-100' : 'opacity-0'
        )}
      />
    </div>
  );
}
