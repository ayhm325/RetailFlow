import type { ReactElement } from 'react';
import { fireEvent, render, screen } from '@testing-library/react';
import { Boxes, Package, Plus } from 'lucide-react';
import { describe, expect, it, vi } from 'vitest';
import { ApiError } from '@/api/client';
import {
  FulfillmentAttemptStatus,
  FulfillmentStatus,
  InventoryReservationStatus,
  OrderReservationSummary,
  OrderStatus,
  PaymentStatus,
  ProductStatus,
} from '@/api/contracts';
import { AppPreferencesContext, type AppPreferencesContextValue } from '@/lib/app-preferences';
import {
  ConcurrencyConflictBanner,
  OperationNoticeBanner,
} from '../MerchantFeedbackBanners';
import {
  getFulfillmentStatusPresentation,
  getInventoryAvailabilityPresentation,
  getItemReservationStatusPresentation,
  getOrderReservationSummaryPresentation,
  getOrderStatusPresentation,
  getPaymentStatusPresentation,
} from '../merchant-labels';
import { getProductStatusPresentation } from '../../view-models/merchant-status.view-model';
import { MerchantEmptyState } from './MerchantEmptyState';
import { MerchantActiveFilterChips } from './MerchantActiveFilterChips';
import { MerchantKpiCard } from './MerchantKpiCard';
import { MerchantPageHeader } from './MerchantPageHeader';
import { MerchantPagination } from './MerchantPagination';
import { MerchantStatusBadge } from './MerchantStatusBadge';

const enPrefs: AppPreferencesContextValue = {
  lang: 'en',
  toggleLang: () => {},
  density: 'editorial',
  toggleDensity: () => {},
  isAr: false,
  locale: 'en-US',
};

const arPrefs: AppPreferencesContextValue = {
  lang: 'ar',
  toggleLang: () => {},
  density: 'editorial',
  toggleDensity: () => {},
  isAr: true,
  locale: 'ar-JO',
};

function renderWithPrefs(ui: ReactElement, prefs: AppPreferencesContextValue = enPrefs) {
  return render(
    <AppPreferencesContext.Provider value={prefs}>
      <div dir={prefs.isAr ? 'rtl' : 'ltr'} lang={prefs.lang}>
        {ui}
      </div>
    </AppPreferencesContext.Provider>
  );
}

describe('WP-MER-03-02 Shared Merchant Components', () => {
  describe('MerchantPageHeader', () => {
    it('renders a single h1 with optional eyebrow, description, and actions in LTR', () => {
      renderWithPrefs(
        <MerchantPageHeader
          eyebrow="Catalog Management"
          title="Brands"
          description="Manage storefront brands."
          actions={<button type="button">Add Brand</button>}
        />,
        enPrefs
      );

      const headings = screen.getAllByRole('heading', { level: 1 });
      expect(headings).toHaveLength(1);
      expect(headings[0]).toHaveTextContent('Brands');
      expect(screen.getByText('Catalog Management')).toBeInTheDocument();
      expect(screen.getByText('Manage storefront brands.')).toBeInTheDocument();
      expect(screen.getByRole('button', { name: 'Add Brand' })).toBeInTheDocument();
    });

    it('renders cleanly in Arabic RTL without uppercase/letter-spacing distortion', () => {
      renderWithPrefs(
        <MerchantPageHeader eyebrow="إدارة الكتالوج" title="العلامات التجارية" />,
        arPrefs
      );

      const eyebrow = screen.getByText('إدارة الكتالوج');
      expect(eyebrow).not.toHaveClass('uppercase');
      expect(eyebrow).not.toHaveClass('tracking-wider');
      expect(screen.getByRole('heading', { level: 1 })).toHaveTextContent('العلامات التجارية');
    });
  });

  describe('MerchantStatusBadge & Canonical Status Mapping', () => {
    it('maps OrderStatus, FulfillmentStatus, and PaymentStatus to canonical tones', () => {
      expect(getOrderStatusPresentation(OrderStatus.Pending, false).variant).toBe('warning');
      expect(getOrderStatusPresentation(OrderStatus.Confirmed, false).variant).toBe('info');
      expect(getOrderStatusPresentation(OrderStatus.Completed, false).variant).toBe('success');
      expect(getOrderStatusPresentation(OrderStatus.Rejected, false).variant).toBe('destructive');
      expect(getOrderStatusPresentation(OrderStatus.Cancelled, false).variant).toBe('neutral');

      expect(getFulfillmentStatusPresentation(FulfillmentStatus.Unfulfilled, false).variant).toBe('neutral');
      expect(getFulfillmentStatusPresentation(FulfillmentStatus.Preparing, false).variant).toBe('info');
      expect(getFulfillmentStatusPresentation(FulfillmentStatus.OutForDelivery, false).variant).toBe('info');
      expect(getFulfillmentStatusPresentation(FulfillmentStatus.ReadyForPickup, false).variant).toBe('info');
      expect(getFulfillmentStatusPresentation(FulfillmentStatus.Delivered, false).variant).toBe('success');
      expect(getFulfillmentStatusPresentation(FulfillmentStatus.PickedUp, false).variant).toBe('success');
      expect(getFulfillmentStatusPresentation(FulfillmentStatus.Failed, false).variant).toBe('destructive');
      expect(getFulfillmentStatusPresentation(FulfillmentStatus.Cancelled, false).variant).toBe('neutral');

      expect(getPaymentStatusPresentation(PaymentStatus.Pending, false).variant).toBe('warning');
      expect(getPaymentStatusPresentation(PaymentStatus.Collected, false).variant).toBe('success');
      expect(getPaymentStatusPresentation(PaymentStatus.Voided, false).variant).toBe('neutral');
    });

    it('maps ProductStatus.Draft to neutral and OutOfStock to warning (not destructive)', () => {
      expect(getProductStatusPresentation(ProductStatus.Draft, false).variant).toBe('neutral');
      expect(getProductStatusPresentation(ProductStatus.Published, false).variant).toBe('success');
      expect(getProductStatusPresentation(ProductStatus.Archived, false).variant).toBe('neutral');

      expect(getInventoryAvailabilityPresentation(5, false).variant).toBe('success');
      expect(getInventoryAvailabilityPresentation(0, false).variant).toBe('warning');
      expect(getInventoryAvailabilityPresentation(0, true).label).toBe('نفد المخزون');
    });

    it('maps Reservation states and safely handles unknown states', () => {
      expect(getOrderReservationSummaryPresentation(OrderReservationSummary.Active, false).variant).toBe('info');
      expect(getOrderReservationSummaryPresentation(OrderReservationSummary.ReturnPending, false).variant).toBe('warning');
      expect(getOrderReservationSummaryPresentation(OrderReservationSummary.Settled, false).variant).toBe('success');

      expect(getItemReservationStatusPresentation(InventoryReservationStatus.Released, false).variant).toBe('neutral');
      expect(getItemReservationStatusPresentation(InventoryReservationStatus.WrittenOff, false).variant).toBe('destructive');

      const unknownOrder = getOrderStatusPresentation(999 as OrderStatus, true);
      expect(unknownOrder.variant).toBe('neutral');
      expect(unknownOrder.label).toBe('غير معروف');
    });

    it('renders localized text and decorative icon in RTL and LTR', () => {
      const { container } = renderWithPrefs(
        <MerchantStatusBadge domain="fulfillment" state={FulfillmentStatus.ReadyForPickup} />,
        arPrefs
      );
      expect(screen.getByText('جاهز للاستلام')).toBeInTheDocument();
      const badge = container.querySelector('[data-slot="badge"]');
      expect(badge).toHaveAttribute('data-variant', 'info');
      expect(badge?.querySelector('svg')).toHaveAttribute('aria-hidden', 'true');

      renderWithPrefs(
        <MerchantStatusBadge domain="attempt" state={FulfillmentAttemptStatus.Dispatched} showIcon={false} />,
        enPrefs
      );
      expect(screen.getByText('Dispatched')).toBeInTheDocument();
    });
  });

  describe('MerchantKpiCard', () => {
    it('renders label, tabular-nums value, and supporting text in EN and AR', () => {
      renderWithPrefs(
        <MerchantKpiCard
          label="Active Products"
          value="1,248"
          supportingText="Across published catalog"
          icon={Boxes}
          testId="kpi-products"
        />,
        enPrefs
      );

      expect(screen.getByText('Active Products')).toBeInTheDocument();
      const val = screen.getByText('1,248');
      expect(val).toHaveClass('tabular-nums');
      expect(screen.getByText('Across published catalog')).toBeInTheDocument();

      renderWithPrefs(
        <MerchantKpiCard label="المنتجات المنشورة" value="42" />,
        arPrefs
      );
      expect(screen.getByText('المنتجات المنشورة')).toBeInTheDocument();
    });

    it('renders non-focusable loading skeleton and static role="status" unavailable state with retry', () => {
      const { container } = renderWithPrefs(
        <MerchantKpiCard label="Total Orders" loading />,
        enPrefs
      );
      expect(container.querySelector('[aria-busy="true"]')).toBeInTheDocument();
      expect(container.querySelector('[data-slot="skeleton"]')).toHaveAttribute('aria-hidden', 'true');

      const onRetry = vi.fn();
      renderWithPrefs(
        <MerchantKpiCard
          label="Total Orders"
          unavailable
          unavailableMessage="Metric unavailable"
          onRetry={onRetry}
        />,
        enPrefs
      );
      expect(screen.getByRole('status')).toHaveTextContent('Metric unavailable');
      expect(screen.queryByRole('alert')).not.toBeInTheDocument();
      fireEvent.click(screen.getByRole('button', { name: 'Retry' }));
      expect(onRetry).toHaveBeenCalledTimes(1);
    });
  });

  describe('MerchantEmptyState', () => {
    it('distinguishes no-data, no-results, and unavailable variants with accessible actions', () => {
      const onAdd = vi.fn();
      const { container } = renderWithPrefs(
        <MerchantEmptyState
          variant="no-data"
          icon={Package}
          title="No products yet"
          description="Create your first product."
          primaryAction={{ label: 'Add Product', onClick: onAdd, icon: Plus }}
        />,
        enPrefs
      );

      const wrapper = container.querySelector('[data-slot="merchant-empty-state"]');
      expect(wrapper).toHaveAttribute('data-variant', 'no-data');
      expect(screen.getByRole('heading', { level: 2 })).toHaveTextContent('No products yet');
      fireEvent.click(screen.getByRole('button', { name: 'Add Product' }));
      expect(onAdd).toHaveBeenCalledTimes(1);

      const { container: c2 } = renderWithPrefs(
        <MerchantEmptyState
          variant="no-results"
          headingLevel="h3"
          title="لا توجد نتائج مطابقة"
        />,
        arPrefs
      );
      expect(c2.querySelector('[data-slot="merchant-empty-state"]')).toHaveAttribute(
        'data-variant',
        'no-results'
      );
      expect(screen.getByRole('heading', { level: 3 })).toHaveTextContent('لا توجد نتائج مطابقة');
    });
  });

  describe('MerchantFeedbackBanners (Existing Shared Verification)', () => {
    it('renders polite status notice and assertive concurrency conflict without auto-mutation', () => {
      const onDismissNotice = vi.fn();
      renderWithPrefs(
        <OperationNoticeBanner message="Order updated" onDismiss={onDismissNotice} />,
        enPrefs
      );
      expect(screen.getByRole('status')).toHaveTextContent('Order updated');
      fireEvent.click(screen.getByRole('button', { name: 'Dismiss notice' }));
      expect(onDismissNotice).toHaveBeenCalledTimes(1);

      const onDismissConflict = vi.fn();
      const onRetryRefresh = vi.fn();
      renderWithPrefs(
        <ConcurrencyConflictBanner
          error={new ApiError(409, { code: 'CONCURRENCY_CONFLICT', detail: 'Version mismatch' })}
          refreshFailed
          onDismiss={onDismissConflict}
          onRetryRefresh={onRetryRefresh}
        />,
        enPrefs
      );
      expect(screen.getByRole('alert')).toBeInTheDocument();
      expect(screen.queryByText('CONCURRENCY_CONFLICT')).not.toBeInTheDocument();
      expect(screen.queryByText('Version mismatch')).not.toBeInTheDocument();
      expect(onRetryRefresh).not.toHaveBeenCalled();
      fireEvent.click(screen.getByRole('button', { name: 'Refresh Now' }));
      expect(onRetryRefresh).toHaveBeenCalledTimes(1);
    });
  });

  describe('MerchantActiveFilterChips & MerchantPagination', () => {
    it('renders active filter chips with per-chip removal and clear-all', () => {
      const removeStatus = vi.fn();
      const removeQuery = vi.fn();
      const clearAll = vi.fn();

      renderWithPrefs(
        <MerchantActiveFilterChips
          chips={[
            { key: 'status', label: 'Status', value: 'Pending', onRemove: removeStatus },
            { key: 'q', label: 'Search', value: 'RF-101', onRemove: removeQuery },
          ]}
          onClearAll={clearAll}
        />,
        enPrefs
      );

      expect(screen.getByRole('region', { name: 'Active filters' })).toBeInTheDocument();
      const removeBtn = screen.getByRole('button', { name: 'Remove filter Status: Pending' });
      expect(removeBtn).toHaveClass('size-6');
      fireEvent.click(removeBtn);
      expect(removeStatus).toHaveBeenCalledTimes(1);
      expect(screen.getByRole('status')).toHaveTextContent('Removed filter Status: Pending');

      fireEvent.click(screen.getByRole('button', { name: 'Clear all' }));
      expect(clearAll).toHaveBeenCalledTimes(1);
      expect(screen.getByRole('status')).toHaveTextContent('All filters cleared');
    });

    it('renders pagination controls with boundary disabled states', () => {
      const onPageChange = vi.fn();
      renderWithPrefs(
        <MerchantPagination page={1} totalPages={3} totalCount={42} onPageChange={onPageChange} />,
        enPrefs
      );

      expect(screen.getByRole('navigation', { name: 'Pagination' })).toBeInTheDocument();
      expect(screen.getByRole('button', { name: 'Previous' })).toBeDisabled();
      const nextBtn = screen.getByRole('button', { name: 'Next' });
      expect(nextBtn).toBeEnabled();
      fireEvent.click(nextBtn);
      expect(onPageChange).toHaveBeenCalledWith(2);
    });
  });
});
