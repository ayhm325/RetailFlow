import { act, render, screen, waitFor } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { StoreType } from '@/api/contracts';
import { platformApi } from '@/api/endpoints';
import { AppPreferencesContext, type AppPreferencesContextValue } from '@/lib/app-preferences';
import { PlatformAdminAuditLogCard } from '@/features/platform-admin/components/PlatformAdminAuditLogCard';
import { PlatformAdminStoreDirectoryCard } from '@/features/platform-admin/components/PlatformAdminStoreDirectoryCard';
import { TableScrollContainer } from './TableScrollContainer';

vi.mock('@/api/endpoints', () => ({
  platformApi: {
    listStores: vi.fn(),
    listAuditLogs: vi.fn(),
  },
}));

const mockedPlatformApi = vi.mocked(platformApi);

const arPrefs: AppPreferencesContextValue = {
  lang: 'ar',
  toggleLang: () => {},
  density: 'sculpted',
  toggleDensity: () => {},
  isAr: true,
  locale: 'ar-JO',
};

function stubMatchMedia(widthPx: number) {
  vi.stubGlobal(
    'matchMedia',
    vi.fn((query: string) => {
      const m = query.match(/\(max-width:\s*(\d+)px\)/);
      return {
        matches: m ? widthPx <= Number(m[1]) : false,
        media: query,
        onchange: null,
        addListener: () => {},
        removeListener: () => {},
        addEventListener: () => {},
        removeEventListener: () => {},
        dispatchEvent: () => false,
      };
    })
  );
}

describe('Phase 03.4.2.1 — Shared TableScrollContainer & Platform Admin Affordance', () => {
  const resizeCallbacks: Array<() => void> = [];
  let mockClientWidth = 700;
  let mockScrollWidth = 700;

  beforeEach(() => {
    vi.clearAllMocks();
    resizeCallbacks.length = 0;
    mockClientWidth = 700;
    mockScrollWidth = 700;
    stubMatchMedia(1280);

    class MockResizeObserver {
      constructor(cb: () => void) {
        resizeCallbacks.push(cb);
      }
      observe() {}
      disconnect() {}
      unobserve() {}
    }
    vi.stubGlobal('ResizeObserver', MockResizeObserver);

    Object.defineProperty(HTMLElement.prototype, 'clientWidth', {
      configurable: true,
      get() {
        return mockClientWidth;
      },
    });
    Object.defineProperty(HTMLElement.prototype, 'scrollWidth', {
      configurable: true,
      get() {
        return mockScrollWidth;
      },
    });
  });

  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it('TableScrollContainer toggles overflow fades and tabIndex dynamically on ResizeObserver', () => {
    const { container } = render(
      <div dir="rtl">
        <TableScrollContainer>
          <table>
            <tbody>
              <tr>
                <td>Cell</td>
              </tr>
            </tbody>
          </table>
        </TableScrollContainer>
      </div>
    );

    const scroller = container.querySelector('[data-slot="table-scroll-container"]')!;
    expect(scroller).toHaveAttribute('data-scroll-overflow', 'false');
    expect(scroller).not.toHaveAttribute('tabindex');
    expect(container.querySelector('[data-slot="table-scroll-fade-start"]')).toBeNull();

    mockClientWidth = 500;
    mockScrollWidth = 1000;
    act(() => {
      resizeCallbacks.forEach(cb => cb());
    });

    expect(scroller).toHaveAttribute('data-scroll-overflow', 'true');
    expect(scroller).toHaveAttribute('tabindex', '0');
    const fadeStart = container.querySelector('[data-slot="table-scroll-fade-start"]');
    const fadeEnd = container.querySelector('[data-slot="table-scroll-fade-end"]');
    expect(fadeStart).toHaveAttribute('aria-hidden', 'true');
    expect(fadeEnd).toHaveAttribute('aria-hidden', 'true');
    expect(fadeStart).toHaveClass('pointer-events-none');
    expect(fadeEnd).toHaveClass('pointer-events-none');

    mockClientWidth = 1100;
    mockScrollWidth = 1000;
    act(() => {
      resizeCallbacks.forEach(cb => cb());
    });

    expect(scroller).toHaveAttribute('data-scroll-overflow', 'false');
    expect(scroller).not.toHaveAttribute('tabindex');
    expect(container.querySelector('[data-slot="table-scroll-fade-start"]')).toBeNull();
  });

  it('PlatformAdminStoreDirectoryCard uses TableScrollContainer on desktop and omits it on mobile', () => {
    const storesPage = {
      items: [
        {
          id: 'st-1',
          name: 'Cedar Store',
          slug: 'cedar',
          storeType: StoreType.OnlineOnly,
          currencyCode: 'JOD',
          status: 2,
          primaryMerchantEmail: 'owner@cedar.test',
          activeMerchantCount: 1,
          pendingInvitationCount: 0,
          categoryCount: 4,
          productCount: 12,
          createdAtUtc: '2026-12-01T00:00:00Z',
        },
      ],
      totalCount: 1,
      page: 1,
      pageSize: 10,
    };

    mockClientWidth = 600;
    mockScrollWidth = 1200;
    const { container, unmount } = render(
      <PlatformAdminStoreDirectoryCard
        isAr={true}
        locale="ar-JO"
        searchTerm=""
        statusFilter="all"
        typeFilter="all"
        sortBy="created_desc"
        page={1}
        totalPages={1}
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

    const scroller = container.querySelector('[data-slot="table-scroll-container"]');
    expect(scroller).toHaveAttribute('data-scroll-overflow', 'true');
    expect(scroller).toHaveAttribute('tabindex', '0');
    expect(container.querySelector('[data-slot="table-scroll-fade-start"]')).not.toBeNull();
    unmount();

    stubMatchMedia(390);
    const mobile = render(
      <PlatformAdminStoreDirectoryCard
        isAr={true}
        locale="ar-JO"
        searchTerm=""
        statusFilter="all"
        typeFilter="all"
        sortBy="created_desc"
        page={1}
        totalPages={1}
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

    expect(mobile.container.querySelector('[data-slot="table-scroll-container"]')).toBeNull();
    expect(mobile.container.querySelector('[data-slot="table-scroll-fade-start"]')).toBeNull();
  });

  it('PlatformAdminAuditLogCard uses TableScrollContainer on desktop and omits it on mobile', async () => {
    mockedPlatformApi.listStores.mockResolvedValue({
      items: [],
      totalCount: 0,
      page: 1,
      pageSize: 50,
    });
    mockedPlatformApi.listAuditLogs.mockResolvedValue({
      items: [
        {
          id: 'log-1',
          action: 'StoreApproved',
          outcome: 'Succeeded',
          actorUserId: 'admin-1',
          actorEmail: 'admin@retailflow.test',
          targetType: 'Store',
          targetId: 'st-1',
          targetStoreSlug: 'cedar',
          summary: 'Approved Cedar Store',
          reason: null,
          correlationId: 'trace-123',
          createdAtUtc: '2026-12-16T00:00:00Z',
        } as never,
      ],
      totalCount: 1,
      page: 1,
      pageSize: 15,
    });

    mockClientWidth = 600;
    mockScrollWidth = 1000;
    const { container, unmount } = render(
      <AppPreferencesContext.Provider value={arPrefs}>
        <PlatformAdminAuditLogCard isAr={true} locale="ar-JO" stores={[]} />
      </AppPreferencesContext.Provider>
    );

    await waitFor(() => expect(screen.getByText('Approved Cedar Store')).toBeInTheDocument());
    const scroller = container.querySelector('[data-slot="table-scroll-container"]');
    await waitFor(() => expect(scroller).toHaveAttribute('data-scroll-overflow', 'true'));
    expect(scroller).toHaveAttribute('tabindex', '0');
    expect(container.querySelector('[data-slot="table-scroll-fade-start"]')).not.toBeNull();
    unmount();

    stubMatchMedia(390);
    const mobile = render(
      <AppPreferencesContext.Provider value={arPrefs}>
        <PlatformAdminAuditLogCard isAr={true} locale="ar-JO" stores={[]} />
      </AppPreferencesContext.Provider>
    );

    await waitFor(() => expect(screen.getByText('Approved Cedar Store')).toBeInTheDocument());
    expect(mobile.container.querySelector('[data-slot="table-scroll-container"]')).toBeNull();
    expect(mobile.container.querySelector('[data-slot="table-scroll-fade-start"]')).toBeNull();
  });
});
