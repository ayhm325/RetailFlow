import { useMemo, useState } from 'react';
import { ExternalLink, Plus, Search, Store, UserCog, UserPlus } from 'lucide-react';
import {
  ConsolePageHeader,
  ConsolePanel,
  ConsoleStatusBadge,
} from '@/components/console';
import { EmptyState } from '@/components/shared/EmptyState';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Skeleton } from '@/components/ui/skeleton';
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from '@/components/ui/table';
import type { CompanyOverviewStoreDto } from '../api/company-api';
import { getCompanyStoreStatusMeta, getCompanyStoreTypeLabel } from '../utils/company-status';

type StoreFilter = 'all' | 'active' | 'pending' | 'suspended' | 'rejected';

export interface CompanyStoresSectionProps {
  isAr: boolean;
  stores: CompanyOverviewStoreDto[];
  loading: boolean;
  onOpenNewStore: () => void;
  onOpenStoreDashboard: (slug: string) => void;
  onGoToManagers: () => void;
  onAddStaff?: (store: CompanyOverviewStoreDto) => void;
}

export function CompanyStoresSection({
  isAr,
  stores,
  loading,
  onOpenNewStore,
  onOpenStoreDashboard,
  onGoToManagers,
  onAddStaff,
}: CompanyStoresSectionProps) {
  const [query, setQuery] = useState('');
  const [statusFilter, setStatusFilter] = useState<StoreFilter>('all');

  const filtered = useMemo(() => {
    const q = query.trim().toLowerCase();
    return stores.filter((s) => {
      const meta = getCompanyStoreStatusMeta(s.status, isAr);
      if (statusFilter !== 'all' && meta.key !== statusFilter) return false;
      if (!q) return true;
      return (
        s.name.toLowerCase().includes(q) ||
        s.slug.toLowerCase().includes(q) ||
        (s.activeManager?.displayName ?? '').toLowerCase().includes(q) ||
        (s.activeManager?.email ?? '').toLowerCase().includes(q)
      );
    });
  }, [stores, query, statusFilter, isAr]);

  const filters: { id: StoreFilter; label: string }[] = [
    { id: 'all', label: isAr ? 'الكل' : 'All' },
    { id: 'active', label: isAr ? 'نشط' : 'Active' },
    { id: 'pending', label: isAr ? 'بانتظار الموافقة' : 'Pending' },
    { id: 'suspended', label: isAr ? 'معلّق' : 'Suspended' },
  ];

  return (
    <div className="space-y-6">
      <ConsolePageHeader
        eyebrow={isAr ? 'إدارة المتاجر' : 'Store Directory'}
        title={isAr ? 'متاجر الشركة' : 'Company Stores'}
        description={
          isAr
            ? 'استعرض جميع متاجر الشركة وحالاتها ومدراءها، أو أنشئ متجراً جديداً.'
            : 'Browse all stores under this company, check their status and assigned manager, or create a new store.'
        }
        actions={
          <Button type="button" size="sm" onClick={onOpenNewStore}>
            <Plus className="size-3.5" aria-hidden="true" />
            {isAr ? 'متجر جديد' : 'New Store'}
          </Button>
        }
      />

      <ConsolePanel
        title={isAr ? 'قائمة المتاجر' : 'All Stores'}
        description={
          isAr
            ? `${filtered.length} من أصل ${stores.length} متجر`
            : `${filtered.length} of ${stores.length} stores`
        }
        flush
        actions={
          <div className="flex w-full flex-wrap items-center gap-2 sm:w-auto">
            <div className="relative w-full sm:w-56">
              <Search
                className="pointer-events-none absolute top-1/2 start-2.5 size-3.5 -translate-y-1/2 text-muted-foreground"
                aria-hidden="true"
              />
              <Input
                type="search"
                value={query}
                onChange={(e) => setQuery(e.target.value)}
                placeholder={isAr ? 'بحث بالاسم أو الرابط أو المدير...' : 'Search name, slug, manager...'}
                aria-label={isAr ? 'بحث في المتاجر' : 'Search stores'}
                className="h-8 ps-8 text-xs"
              />
            </div>
            <div className="flex max-w-full items-center gap-1 overflow-x-auto rounded-lg border border-border bg-well p-0.5">
              {filters.map((f) => (
                <button
                  key={f.id}
                  type="button"
                  onClick={() => setStatusFilter(f.id)}
                  className={`shrink-0 cursor-pointer rounded-md px-2.5 py-1 text-xs font-medium whitespace-nowrap transition-colors ${
                    statusFilter === f.id
                      ? 'bg-card text-foreground shadow-xs'
                      : 'text-muted-foreground hover:text-foreground'
                  }`}
                >
                  {f.label}
                </button>
              ))}
            </div>
          </div>
        }
      >
        {loading && stores.length === 0 ? (
          <div className="space-y-3 p-5">
            <Skeleton className="h-10 w-full" />
            <Skeleton className="h-10 w-full" />
            <Skeleton className="h-10 w-full" />
          </div>
        ) : filtered.length === 0 ? (
          <div className="p-5">
            <EmptyState
              headingLevel="h3"
              icon={Store}
              variant={stores.length === 0 ? 'no-data' : 'no-results'}
              title={
                stores.length === 0
                  ? isAr ? 'لا توجد متاجر بعد' : 'No stores yet'
                  : isAr ? 'لا توجد نتائج مطابقة' : 'No matching stores'
              }
              description={
                stores.length === 0
                  ? isAr
                    ? 'أنشئ متجرك الأول لبدء إعداد الكتالوج وتعيين مدير المتجر.'
                    : 'Create your first store to set up its catalog and assign a StoreManager.'
                  : isAr
                    ? 'جرّب تغيير نص البحث أو الفلتر.'
                    : 'Try adjusting your search query or status filter.'
              }
              primaryAction={
                stores.length === 0
                  ? { label: isAr ? 'متجر جديد' : 'New Store', onClick: onOpenNewStore, icon: Plus }
                  : {
                      label: isAr ? 'مسح الفلاتر' : 'Reset filters',
                      onClick: () => {
                        setQuery('');
                        setStatusFilter('all');
                      },
                    }
              }
            />
          </div>
        ) : (
          <Table>
            <TableHeader>
              <TableRow>
                <TableHead>{isAr ? 'المتجر' : 'Store'}</TableHead>
                <TableHead>{isAr ? 'النوع' : 'Type'}</TableHead>
                <TableHead>{isAr ? 'الحالة' : 'Status'}</TableHead>
                <TableHead>{isAr ? 'مدير المتجر' : 'StoreManager'}</TableHead>
                <TableHead className="text-end">{isAr ? 'إجراءات' : 'Actions'}</TableHead>
              </TableRow>
            </TableHeader>
            <TableBody>
              {filtered.map((s) => {
                const statusMeta = getCompanyStoreStatusMeta(s.status, isAr);
                return (
                  <TableRow key={s.id}>
                    <TableCell>
                      <div className="min-w-0">
                        <p className="font-semibold text-foreground">{s.name}</p>
                        <p className="font-mono text-xs text-muted-foreground">
                          <bdi dir="ltr">/{s.slug}</bdi>
                        </p>
                      </div>
                    </TableCell>
                    <TableCell className="text-xs text-muted-foreground">
                      {getCompanyStoreTypeLabel(s.storeType, isAr)}
                    </TableCell>
                    <TableCell>
                      <ConsoleStatusBadge tone={statusMeta.tone} label={statusMeta.label} />
                    </TableCell>
                    <TableCell>
                      {s.activeManager ? (
                        <div className="min-w-0">
                          <p className="text-xs font-medium text-foreground">
                            {s.activeManager.displayName || s.activeManager.email}
                          </p>
                          <p className="text-[11px] text-muted-foreground">
                            {s.activeManager.email}
                          </p>
                        </div>
                      ) : (
                        <button
                          type="button"
                          onClick={onGoToManagers}
                          className="inline-flex cursor-pointer items-center gap-1 text-xs font-medium text-primary hover:underline"
                        >
                          <UserCog className="size-3.5" aria-hidden="true" />
                          {isAr ? 'تعيين مدير' : 'Assign manager'}
                        </button>
                      )}
                    </TableCell>
                    <TableCell className="text-end">
                      <div className="inline-flex flex-wrap items-center justify-end gap-1.5">
                        {onAddStaff ? (
                          <Button
                            type="button"
                            variant="ghost"
                            size="sm"
                            className="gap-1.5"
                            onClick={() => onAddStaff(s)}
                            aria-label={isAr ? `إضافة موظف إلى ${s.name}` : `Add staff to ${s.name}`}
                          >
                            <UserPlus className="size-3.5" aria-hidden="true" />
                            {isAr ? 'موظف' : 'Staff'}
                          </Button>
                        ) : null}
                        <Button
                          type="button"
                          variant="outline"
                          size="sm"
                          className="gap-1.5"
                          onClick={() => onOpenStoreDashboard(s.slug)}
                        >
                          <ExternalLink className="size-3.5" aria-hidden="true" />
                          {isAr ? 'إدارة المتجر' : 'Open Store'}
                        </Button>
                      </div>
                    </TableCell>
                  </TableRow>
                );
              })}
            </TableBody>
          </Table>
        )}
      </ConsolePanel>
    </div>
  );
}
