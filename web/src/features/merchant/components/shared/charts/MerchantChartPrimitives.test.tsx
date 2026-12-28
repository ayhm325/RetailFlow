import { fireEvent, render, screen } from '@testing-library/react';
import { describe, expect, it, vi } from 'vitest';
import {
  MerchantBarList,
  MerchantCategoryBar,
  MerchantChartCard,
  MerchantChartTooltip,
  computeSeriesAverage,
  formatDeltaPercent,
} from './index';

describe('Tremor-style merchant chart primitives', () => {
  it('renders MerchantChartCard with headline KPI, delta badge, metric switcher, and skeleton state', () => {
    const onMetricChange = vi.fn();
    const { rerender } = render(
      <MerchantChartCard
        title="Sales Performance"
        headlineValue="1,250 JOD"
        deltaPercent={12.5}
        metricOptions={[
          { id: 'sales', label: 'Sales' },
          { id: 'orders', label: 'Orders' },
        ]}
        activeMetric="sales"
        onMetricChange={onMetricChange}
        metricGroupLabel="Chart metric"
      >
        <div>Chart body</div>
      </MerchantChartCard>
    );

    expect(screen.getByText('Sales Performance')).toBeInTheDocument();
    expect(screen.getByText('1,250 JOD')).toBeInTheDocument();
    expect(screen.getByText('+12.5%')).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Orders' }));
    expect(onMetricChange).toHaveBeenCalledWith('orders');

    rerender(
      <MerchantChartCard title="Sales Performance" loading skeletonVariant="area">
        <div>Chart body</div>
      </MerchantChartCard>
    );
    expect(screen.queryByText('Chart body')).not.toBeInTheDocument();
  });

  it('renders MerchantChartTooltip in RTL with formatted delta', () => {
    render(
      <MerchantChartTooltip
        title="15 Dec 2026"
        isAr
        locale="ar-JO"
        entries={[
          {
            key: 'current',
            label: 'المبيعات',
            value: 150,
            formattedValue: '150.000 JOD',
            color: '#B86B35',
          },
          {
            key: 'previous',
            label: 'السابقة',
            value: 100,
            formattedValue: '100.000 JOD',
            color: '#9A8F80',
            dashed: true,
          },
        ]}
        delta={{ current: 150, previous: 100 }}
      />
    );

    expect(screen.getByText('15 Dec 2026')).toBeInTheDocument();
    expect(screen.getByText('150.000 JOD')).toBeInTheDocument();
    expect(screen.getByText('+50%')).toBeInTheDocument();
  });

  it('renders MerchantBarList items and supports click actions', () => {
    const onSelect = vi.fn();
    render(
      <MerchantBarList
        ariaLabel="Top categories"
        items={[
          {
            key: 'c1',
            label: 'Specialty Coffee',
            value: 400,
            formattedValue: '400.000 JOD',
            onClick: onSelect,
          },
          {
            key: 'c2',
            label: 'Brewing Gear',
            value: 200,
            formattedValue: '200.000 JOD',
          },
        ]}
      />
    );

    expect(screen.getByText('Specialty Coffee')).toBeInTheDocument();
    expect(screen.getByText('400.000 JOD')).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: /Specialty Coffee/i }));
    expect(onSelect).toHaveBeenCalledTimes(1);
  });

  it('renders MerchantCategoryBar with accessible summary and legend', () => {
    render(
      <MerchantCategoryBar
        locale="en-US"
        isAr={false}
        segments={[
          { key: 'settled', label: 'Settled', value: 75, color: '#2C7A56' },
          { key: 'pending', label: 'Pending', value: 25, color: '#B86B35' },
        ]}
      />
    );

    expect(screen.getByRole('img', { name: /Settled: 75 \(75%\), Pending: 25 \(25%\)/i })).toBeInTheDocument();
    expect(screen.getByText('Settled')).toBeInTheDocument();
    expect(screen.getByText('(75%)')).toBeInTheDocument();
  });

  it('computes series average and delta percent accurately', () => {
    expect(computeSeriesAverage([10, 20, 30])).toBe(20);
    expect(computeSeriesAverage([10])).toBeNull();
    expect(computeSeriesAverage([0, 0])).toBeNull();
    expect(formatDeltaPercent(120, 100, 'en-US')).toEqual({
      percent: 20,
      text: '+20%',
      tone: 'positive',
    });
    expect(formatDeltaPercent(80, 100, 'en-US')).toEqual({
      percent: -20,
      text: '-20%',
      tone: 'negative',
    });
    expect(formatDeltaPercent(50, 0, 'en-US')).toBeNull();
  });
});
