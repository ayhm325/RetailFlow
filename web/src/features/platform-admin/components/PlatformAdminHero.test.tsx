import { fireEvent, render, screen } from '@testing-library/react';
import { describe, expect, it, vi } from 'vitest';
import { StoreType, type PagedPlatformStoresDto } from '@/api/contracts';
import { PlatformAdminHero } from './PlatformAdminHero';
import { PlatformAdminNavBar } from './PlatformAdminNavBar';
import { PlatformAdminStoreDirectoryCard } from './PlatformAdminStoreDirectoryCard';

describe('PlatformAdminHero', () => {
  it('renders localized Arabic title and email pill with LTR isolation', () => {
    render(<PlatformAdminHero isAr adminEmail="admin@retailflow.test" />);

    expect(screen.getByRole('heading', { level: 1, name: 'إدارة المنصة' })).toBeTruthy();
    const email = screen.getByText('admin@retailflow.test');
    expect(email.tagName).toBe('BDI');
    expect(email.getAttribute('dir')).toBe('ltr');
  });

  it('renders English title when isAr is false', () => {
    render(<PlatformAdminHero isAr={false} adminEmail="admin@retailflow.test" />);

    expect(screen.getByRole('heading', { level: 1, name: 'Platform Admin' })).toBeTruthy();
  });
});

describe('PlatformAdminNavBar', () => {
  it('routes logo click to Overview and triggers nav, refresh, lang, and logout callbacks', () => {
    const onSelectSection = vi.fn();
    const onToggleLang = vi.fn();
    const onRefresh = vi.fn();
    const onLogout = vi.fn();

    render(
      <PlatformAdminNavBar
        isAr
        activeSection="stores"
        refreshing={false}
        onSelectSection={onSelectSection}
        onToggleLang={onToggleLang}
        onRefresh={onRefresh}
        onLogout={onLogout}
      />
    );

    // Logo click -> returns to Overview ('all') without full navigation
    const overviewLinks = screen.getAllByRole('link', { name: 'نظرة عامة' });
    expect(overviewLinks.length).toBeGreaterThanOrEqual(2);
    fireEvent.click(overviewLinks[0]);
    expect(onSelectSection).toHaveBeenCalledWith('all');

    // Language toggle, refresh, and logout buttons
    fireEvent.click(document.getElementById('btnPlatformLang')!);
    expect(onToggleLang).toHaveBeenCalledTimes(1);

    fireEvent.click(screen.getByRole('button', { name: 'تحديث' }));
    expect(onRefresh).toHaveBeenCalledTimes(1);

    fireEvent.click(screen.getByRole('button', { name: 'تسجيل الخروج' }));
    expect(onLogout).toHaveBeenCalledTimes(1);
  });

  it('disables the refresh button while refreshing', () => {
    render(
      <PlatformAdminNavBar
        isAr={false}
        activeSection="all"
        refreshing
        onSelectSection={vi.fn()}
        onToggleLang={vi.fn()}
        onRefresh={vi.fn()}
        onLogout={vi.fn()}
      />
    );

    expect((screen.getByRole('button', { name: 'Refresh' }) as HTMLButtonElement).disabled).toBe(true);
  });
});

describe('PlatformAdminStoreDirectoryCard RTL & touch targets', () => {
  it('keeps email aligned to start in RTL and exposes 44px mobile pagination targets and TableCaption', () => {
    const storesPage: PagedPlatformStoresDto = {
      items: [
        {
          id: 'store-1',
          name: 'NexaCore',
          slug: 'nexacore',
          storeType: StoreType.Physical,
          currencyCode: 'JOD',
          status: 2,
          primaryMerchantEmail: 'owner@nexacore.test',
          activeMerchantCount: 1,
          pendingInvitationCount: 0,
          categoryCount: 4,
          productCount: 12,
          createdAtUtc: '2026-01-01T00:00:00Z',
        },
      ],
      page: 1,
      pageSize: 10,
      totalCount: 25,
    };

    render(
      <PlatformAdminStoreDirectoryCard
        isAr
        locale="ar-JO"
        searchTerm=""
        statusFilter="all"
        typeFilter="all"
        sortBy="created_desc"
        page={1}
        totalPages={3}
        storesPage={storesPage}
        storesLoading={false}
        selectedStoreId={null}
        onSearchTermChange={vi.fn()}
        onStatusFilterChange={vi.fn()}
        onTypeFilterChange={vi.fn()}
        onSortByChange={vi.fn()}
        onPageChange={vi.fn()}
        onSelectStore={vi.fn()}
      />
    );

    // Unified search input styling matches adjacent Select triggers
    const searchInput = screen.getByLabelText('بحث');
    expect(searchInput.className).toContain('border-input');
    expect(searchInput.className).toContain('bg-card');

    // Merchant owner email cell is aligned to start with LTR bdi isolation
    const email = screen.getByText('owner@nexacore.test');
    expect(email.tagName).toBe('BDI');
    expect(email.getAttribute('dir')).toBe('ltr');
    expect(email.parentElement?.className).toContain('items-start');
    expect(email.parentElement?.className).toContain('text-start');

    // TableCaption is present for screen readers
    expect(screen.getByRole('table', { name: 'دليل المتاجر' })).toBeTruthy();

    // Pagination buttons meet 44px mobile touch target sizing
    expect(screen.getByRole('button', { name: 'السابق' }).className).toContain('min-h-11');
    expect(screen.getByRole('button', { name: 'التالي' }).className).toContain('min-h-11');
  });
});
