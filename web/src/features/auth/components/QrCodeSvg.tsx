import { useMemo } from 'react';
import QRCode from 'qrcode';

export interface QrCodeSvgProps {
  value: string;
  size?: number;
  label: string;
}

/**
 * Renders a CSP-safe inline SVG QR code without data: image URIs or external requests.
 */
export function QrCodeSvg({ value, size = 192, label }: QrCodeSvgProps) {
  const { moduleCount, pathData } = useMemo(() => {
    const qr = QRCode.create(value, { errorCorrectionLevel: 'M' });
    const count = qr.modules.size;
    const data = qr.modules.data;
    const parts: string[] = [];

    for (let row = 0; row < count; row++) {
      for (let col = 0; col < count; col++) {
        if (data[row * count + col]) {
          parts.push(`M${col},${row}h1v1h-1z`);
        }
      }
    }

    return { moduleCount: count, pathData: parts.join('') };
  }, [value]);

  const quietZone = 2;
  const viewBoxSize = moduleCount + quietZone * 2;

  return (
    <div
      className="inline-flex items-center justify-center rounded-[var(--radius-card)] border border-border bg-white p-3 shadow-xs"
      role="img"
      aria-label={label}
    >
      <svg
        width={size}
        height={size}
        viewBox={`0 0 ${viewBoxSize} ${viewBoxSize}`}
        shapeRendering="crispEdges"
        aria-hidden="true"
      >
        <rect width={viewBoxSize} height={viewBoxSize} fill="#ffffff" />
        <g transform={`translate(${quietZone}, ${quietZone})`}>
          <path d={pathData} fill="#111111" />
        </g>
      </svg>
    </div>
  );
}
