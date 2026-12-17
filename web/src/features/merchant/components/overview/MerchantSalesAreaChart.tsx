import { useId, useMemo, useState, type KeyboardEvent } from 'react';
import { Table as TableIcon } from 'lucide-react';
import type { DailySalesPointDto } from '@/api/contracts';
import { Button } from '@/components/ui/button';
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from '@/components/ui/table';
import { formatDateTime, formatMoneyAmount, formatNumber } from '@/lib/format';

export type SalesChartMetric = 'sales' | 'orders';

interface MerchantSalesAreaChartProps {
  data: DailySalesPointDto[];
  previousData?: DailySalesPointDto[] | null;
  currencyCode: string;
  locale: string;
  isAr: boolean;
  metric: SalesChartMetric;
  onMetricChange?: (metric: SalesChartMetric) => void;
  chartInterval?: string;
}

const SVG_W = 640;
const SVG_H = 240;
const PAD_L = 64;
const PAD_R = 20;
const PAD_T = 20;
const PAD_B = 36;

function buildSmoothPath(coords: Array<{ x: number; y: number }>, plotTop: number, plotBottom: number): string {
  if (coords.length === 0) return '';
  if (coords.length === 1) return `M ${coords[0].x.toFixed(1)} ${coords[0].y.toFixed(1)}`;
  let linePath = `M ${coords[0].x.toFixed(1)} ${coords[0].y.toFixed(1)}`;
  for (let i = 0; i < coords.length - 1; i++) {
    const p0 = coords[Math.max(0, i - 1)];
    const p1 = coords[i];
    const p2 = coords[i + 1];
    const p3 = coords[Math.min(coords.length - 1, i + 2)];
    const cp1x = p1.x + (p2.x - p0.x) / 6;
    const cp1y = Math.min(plotBottom, Math.max(plotTop, p1.y + (p2.y - p0.y) / 6));
    const cp2x = p2.x - (p3.x - p1.x) / 6;
    const cp2y = Math.min(plotBottom, Math.max(plotTop, p2.y - (p3.y - p1.y) / 6));
    linePath += ` C ${cp1x.toFixed(1)} ${cp1y.toFixed(1)}, ${cp2x.toFixed(1)} ${cp2y.toFixed(1)}, ${p2.x.toFixed(1)} ${p2.y.toFixed(1)}`;
  }
  return linePath;
}

export function MerchantSalesAreaChart({
  data,
  previousData,
  currencyCode,
  locale,
  isAr,
  metric,
  onMetricChange,
  chartInterval = 'daily',
}: MerchantSalesAreaChartProps) {
  const gradientId = useId();
  const [hoveredIdx, setHoveredIdx] = useState<number | null>(null);
  const [showTable, setShowTable] = useState(false);

  const hasPreviousSeries = Boolean(previousData && previousData.length > 0);

  const chart = useMemo(() => {
    const points = data.length > 0 ? data : [{ date: '', salesAmount: 0, ordersCount: 0 }];
    const prevPoints = hasPreviousSeries ? previousData! : [];
    const allVals = [
      ...points.map(p => (metric === 'orders' ? p.ordersCount : p.salesAmount)),
      ...prevPoints.map(p => (metric === 'orders' ? p.ordersCount : p.salesAmount)),
    ];
    const maxVal = Math.max(1, ...allVals);
    const niceMax = Math.ceil(maxVal * 1.15);
    const plotW = SVG_W - PAD_L - PAD_R;
    const plotH = SVG_H - PAD_T - PAD_B;
    const bottomY = PAD_T + plotH;

    const coords = points.map((p, i) => {
      const val = metric === 'orders' ? p.ordersCount : p.salesAmount;
      const x =
        points.length === 1
          ? PAD_L + plotW / 2
          : PAD_L + (i / (points.length - 1)) * plotW;
      const y = PAD_T + plotH - (val / niceMax) * plotH;
      return { x, y, point: p, prevPoint: prevPoints[i] ?? null };
    });

    const prevCoords = prevPoints.map((p, i) => {
      const val = metric === 'orders' ? p.ordersCount : p.salesAmount;
      const denom = Math.max(1, prevPoints.length - 1);
      const x =
        prevPoints.length === 1
          ? PAD_L + plotW / 2
          : PAD_L + (i / denom) * plotW;
      const y = PAD_T + plotH - (val / niceMax) * plotH;
      return { x, y, point: p };
    });

    const linePath = buildSmoothPath(coords, PAD_T, bottomY);
    const prevLinePath = prevCoords.length > 0 ? buildSmoothPath(prevCoords, PAD_T, bottomY) : '';
    const areaPath =
      coords.length > 1
        ? `${linePath} L ${coords[coords.length - 1].x.toFixed(1)} ${bottomY} L ${coords[0].x.toFixed(1)} ${bottomY} Z`
        : '';

    const yTicks = [0, 0.25, 0.5, 0.75, 1].map(ratio => ({
      y: PAD_T + plotH * (1 - ratio),
      value: Math.round(niceMax * ratio),
    }));

    const xStep = Math.max(1, Math.floor(coords.length / 5));
    const xTicks = coords.filter((_, idx) => idx === 0 || idx === coords.length - 1 || idx % xStep === 0);

    return { coords, prevCoords, linePath, prevLinePath, areaPath, yTicks, xTicks, bottomY };
  }, [data, previousData, hasPreviousSeries, metric]);

  const hasMeaningfulData =
    data.some(p => p.salesAmount > 0 || p.ordersCount > 0) ||
    Boolean(previousData?.some(p => p.salesAmount > 0 || p.ordersCount > 0));

  const activeIdx = hoveredIdx ?? (chart.coords.length > 0 ? chart.coords.length - 1 : null);
  const activeCoord = activeIdx !== null ? chart.coords[activeIdx] : null;

  const formatBucketDate = (isoDate: string) => {
    if (!isoDate) return '';
    const d = new Date(`${isoDate}T00:00:00Z`);
    if (Number.isNaN(d.getTime())) return isoDate;
    if (chartInterval === 'monthly') {
      return formatDateTime(d, locale, { year: 'numeric', month: 'short', timeZone: 'UTC' });
    }
    return formatDateTime(d, locale, { month: 'short', day: 'numeric', timeZone: 'UTC' });
  };

  const formatMetricValue = (p: DailySalesPointDto) =>
    metric === 'orders'
      ? `${formatNumber(p.ordersCount, locale)} ${isAr ? 'طلب' : 'orders'}`
      : `${formatMoneyAmount(p.salesAmount, locale, currencyCode)} ${currencyCode}`;

  const handlePointKeyDown = (idx: number, e: KeyboardEvent<SVGCircleElement>) => {
    if (e.key === 'ArrowRight') {
      e.preventDefault();
      setHoveredIdx(Math.min(chart.coords.length - 1, idx + 1));
    } else if (e.key === 'ArrowLeft') {
      e.preventDefault();
      setHoveredIdx(Math.max(0, idx - 1));
    }
  };

  const controlsBar = (
    <div className="mb-2 flex flex-wrap items-center justify-between gap-2">
      <div className="flex flex-wrap items-center gap-2">
        {onMetricChange && (
          <div
            role="group"
            aria-label={isAr ? 'مقياس المخطط' : 'Chart metric'}
            className="inline-flex rounded-[var(--radius-control)] border border-border bg-background p-0.5 text-xs"
          >
            <button
              type="button"
              onClick={() => onMetricChange('sales')}
              aria-pressed={metric === 'sales'}
              className={`rounded-md px-2.5 py-1 font-semibold transition-colors ${
                metric === 'sales' ? 'bg-primary text-primary-foreground' : 'text-muted-foreground hover:text-foreground'
              }`}
            >
              {isAr ? `المبيعات (${currencyCode})` : `Product Sales (${currencyCode})`}
            </button>
            <button
              type="button"
              onClick={() => onMetricChange('orders')}
              aria-pressed={metric === 'orders'}
              className={`rounded-md px-2.5 py-1 font-semibold transition-colors ${
                metric === 'orders' ? 'bg-primary text-primary-foreground' : 'text-muted-foreground hover:text-foreground'
              }`}
            >
              {isAr ? 'الطلبات المؤكدة' : 'Confirmed Orders'}
            </button>
          </div>
        )}

        <div className="flex items-center gap-3 text-[11px] text-muted-foreground">
          <span className="inline-flex items-center gap-1.5">
            <span className="inline-block h-0.5 w-3 bg-[var(--merchant-success)]" aria-hidden="true" />
            <span>{isAr ? 'الفترة الحالية' : 'Current period'}</span>
          </span>
          {hasPreviousSeries && (
            <span className="inline-flex items-center gap-1.5">
              <span className="inline-block h-0.5 w-3 border-t-2 border-dashed border-[var(--merchant-text-secondary)]" aria-hidden="true" />
              <span>{isAr ? 'الفترة السابقة' : 'Previous period'}</span>
            </span>
          )}
        </div>
      </div>

      {hasMeaningfulData && (
        <Button
          type="button"
          size="sm"
          variant="ghost"
          className="h-7 px-2 text-xs text-muted-foreground"
          onClick={() => setShowTable(v => !v)}
          aria-expanded={showTable}
        >
          <TableIcon className="size-3.5" aria-hidden="true" />
          <span>{showTable ? (isAr ? 'إخفاء الجدول' : 'Hide table') : (isAr ? 'عرض كجدول' : 'Data table')}</span>
        </Button>
      )}
    </div>
  );

  if (!hasMeaningfulData) {
    return (
      <div className="w-full">
        {controlsBar}
        <div className="flex h-56 items-center justify-center rounded-[var(--radius-control)] border border-border bg-background p-6 text-center text-sm text-muted-foreground">
          {isAr
            ? 'لا توجد بيانات مبيعات أو طلبات مؤكدة خلال هذه الفترة.'
            : 'No confirmed product sales or order activity recorded in this period.'}
        </div>
      </div>
    );
  }

  return (
    <div className="relative flex h-full w-full flex-col">
      {controlsBar}

      {activeCoord && activeCoord.point.date && (
        <div className="mb-2 flex flex-wrap items-center justify-between gap-2 text-[13px]" aria-live="polite">
          <div className="flex flex-wrap items-center gap-2 text-muted-foreground">
            <span>
              {formatBucketDate(activeCoord.point.date)} •{' '}
              {formatNumber(activeCoord.point.ordersCount, locale)}{' '}
              {isAr ? 'طلب' : 'orders'}
            </span>
            {activeCoord.prevPoint && (
              <span className="text-xs text-muted-foreground/80">
                ({isAr ? 'السابق:' : 'Prev:'} {formatMetricValue(activeCoord.prevPoint)})
              </span>
            )}
          </div>
          <span className="inline-flex items-center gap-1.5 rounded-full border border-[var(--merchant-border)] bg-[var(--merchant-success-soft)] px-3 py-1 text-sm font-bold text-[var(--merchant-success)]">
            <bdi dir="ltr">{formatMetricValue(activeCoord.point)}</bdi>
          </span>
        </div>
      )}

      <svg
        viewBox={`0 0 ${SVG_W} ${SVG_H}`}
        className="h-44 min-h-0 w-full flex-1 select-none"
        role="group"
        aria-label={
          metric === 'orders'
            ? (isAr ? 'مخطط الطلبات المؤكدة' : 'Confirmed orders trend chart')
            : (isAr ? 'مخطط مبيعات المنتجات المؤكدة' : 'Confirmed product sales trend chart')
        }
      >
        <defs>
          <linearGradient id={gradientId} x1="0" y1="0" x2="0" y2="1">
            <stop offset="0%" stopColor="var(--merchant-success)" stopOpacity="0.28" />
            <stop offset="80%" stopColor="var(--merchant-success)" stopOpacity="0.05" />
            <stop offset="100%" stopColor="var(--merchant-success)" stopOpacity="0" />
          </linearGradient>
        </defs>

        {chart.yTicks.map((tick, idx) => (
          <g key={idx}>
            <line
              x1={PAD_L}
              y1={tick.y}
              x2={SVG_W - PAD_R}
              y2={tick.y}
              stroke="var(--merchant-border)"
              strokeDasharray="4 4"
            />
            <text
              x={PAD_L - 10}
              y={tick.y + 4}
              textAnchor="end"
              fill="var(--merchant-text-secondary)"
              fontSize="12"
            >
              {formatNumber(tick.value, locale)}
            </text>
          </g>
        ))}

        {chart.areaPath && <path d={chart.areaPath} fill={`url(#${gradientId})`} />}

        {chart.prevLinePath && (
          <path
            d={chart.prevLinePath}
            fill="none"
            stroke="var(--merchant-text-secondary)"
            strokeOpacity="0.6"
            strokeWidth="1.75"
            strokeDasharray="5 4"
            strokeLinecap="round"
          />
        )}

        {chart.linePath && (
          <path
            d={chart.linePath}
            fill="none"
            stroke="var(--merchant-success)"
            strokeWidth="2.25"
            strokeLinecap="round"
          />
        )}

        {activeCoord && (
          <line
            x1={activeCoord.x}
            y1={PAD_T}
            x2={activeCoord.x}
            y2={chart.bottomY}
            stroke="var(--merchant-primary-hover)"
            strokeOpacity="0.35"
            strokeDasharray="3 3"
          />
        )}

        {chart.coords.map((c, idx) => {
          const isActive = idx === activeIdx;
          const label = `${formatBucketDate(c.point.date)}: ${formatMetricValue(c.point)}`;
          return (
            <g key={c.point.date || idx}>
              <circle
                cx={c.x}
                cy={c.y}
                r={isActive ? 4.5 : 2.25}
                fill="var(--merchant-success)"
                stroke={isActive ? 'var(--merchant-surface)' : 'none'}
                strokeWidth={isActive ? 2 : 0}
              />
              <circle
                cx={c.x}
                cy={c.y}
                r={14}
                fill="transparent"
                tabIndex={0}
                role="button"
                aria-label={label}
                className="cursor-pointer outline-none focus-visible:stroke-[var(--merchant-primary-hover)] focus-visible:stroke-2"
                onMouseEnter={() => setHoveredIdx(idx)}
                onMouseLeave={() => setHoveredIdx(null)}
                onFocus={() => setHoveredIdx(idx)}
                onKeyDown={e => handlePointKeyDown(idx, e)}
              />
            </g>
          );
        })}

        {chart.xTicks.map((tick, idx) => (
          <text
            key={tick.point.date || idx}
            x={tick.x}
            y={SVG_H - 8}
            textAnchor="middle"
            fill="var(--merchant-text-secondary)"
            fontSize="12"
          >
            {formatBucketDate(tick.point.date)}
          </text>
        ))}
      </svg>

      {showTable && (
        <div className="mt-4 max-h-60 overflow-y-auto rounded-[var(--radius-control)] border border-border">
          <Table>
            <TableHeader>
              <TableRow>
                <TableHead>{isAr ? 'التاريخ' : 'Period'}</TableHead>
                <TableHead>{isAr ? 'مبيعات المنتجات' : 'Product Sales'}</TableHead>
                <TableHead>{isAr ? 'الطلبات المؤكدة' : 'Confirmed Orders'}</TableHead>
                {hasPreviousSeries && (
                  <TableHead>{isAr ? 'الفترة السابقة' : 'Previous Period'}</TableHead>
                )}
              </TableRow>
            </TableHeader>
            <TableBody>
              {data.map((p, idx) => {
                const prev = previousData?.[idx];
                return (
                  <TableRow key={p.date || idx}>
                    <TableCell className="text-xs">{formatBucketDate(p.date)}</TableCell>
                    <TableCell className="font-mono text-xs">
                      <bdi dir="ltr">{formatMoneyAmount(p.salesAmount, locale, currencyCode)} {currencyCode}</bdi>
                    </TableCell>
                    <TableCell className="font-mono text-xs">{formatNumber(p.ordersCount, locale)}</TableCell>
                    {hasPreviousSeries && (
                      <TableCell className="font-mono text-xs text-muted-foreground">
                        {prev ? (
                          <bdi dir="ltr">
                            {metric === 'orders'
                              ? formatNumber(prev.ordersCount, locale)
                              : `${formatMoneyAmount(prev.salesAmount, locale, currencyCode)} ${currencyCode}`}
                          </bdi>
                        ) : '—'}
                      </TableCell>
                    )}
                  </TableRow>
                );
              })}
            </TableBody>
          </Table>
        </div>
      )}
    </div>
  );
}
