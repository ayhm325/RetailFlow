import { Edit3, Search, SearchX, Trash2, X } from 'lucide-react';
import type { MerchantCategoryDto } from '@/api/contracts';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '@/components/ui/select';
import {
  Table,
  TableBody,
  TableCaption,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from '@/components/ui/table';
import { formatNumber } from '@/lib/format';
import { CATEGORIES_PAGE_SIZE, type CategoryTreeRow } from '../../hooks/useMerchantCategoriesData';
import { MerchantDataTable } from '../shared/MerchantDataTable';
import { MerchantEmptyState } from '../shared/MerchantEmptyState';

interface MerchantCategoriesListProps {
  slug: string;
  isAr: boolean;
  locale: string;
  isCompactViewport: boolean;
  totalCategoriesCount: number;
  categoryRows: CategoryTreeRow[];
  pagedCategoryRows: CategoryTreeRow[];
  searchQuery: string;
  statusFilter: 'all' | 'active' | 'inactive';
  safePage: number;
  totalPages: number;
  onSearchChange: (value: string) => void;
  onStatusFilterChange: (value: 'all' | 'active' | 'inactive') => void;
  onClearFilters: () => void;
  onPageChange: (page: number) => void;
  onNavigate: (to: string) => void;
  onEdit: (category: MerchantCategoryDto) => void;
  onDelete: (category: MerchantCategoryDto) => void;
}

export function MerchantCategoriesList({
  slug,
  isAr,
  locale,
  isCompactViewport,
  totalCategoriesCount,
  categoryRows,
  pagedCategoryRows,
  searchQuery,
  statusFilter,
  safePage,
  totalPages,
  onSearchChange,
  onStatusFilterChange,
  onClearFilters,
  onPageChange,
  onNavigate,
  onEdit,
  onDelete,
}: MerchantCategoriesListProps) {
  return (
    <>
      <div className="flex flex-wrap items-center justify-between gap-3 px-4 sm:px-6">
        <div className="flex flex-wrap items-center gap-2 flex-1">
          <div className="relative min-w-[200px] flex-1 sm:max-w-xs">
            <Search
              className="pointer-events-none absolute top-1/2 size-4 -translate-y-1/2 text-muted-foreground start-3"
              aria-hidden="true"
            />
            <Input
              type="search"
              value={searchQuery}
              onChange={e => onSearchChange(e.target.value)}
              placeholder={isAr ? 'ابحث باسم التصنيف...' : 'Search by category name...'}
              aria-label={isAr ? 'بحث في التصنيفات' : 'Search categories'}
              className="ps-9"
            />
          </div>
          <Select
            dir={isAr ? 'rtl' : 'ltr'}
            value={statusFilter}
            onValueChange={val => onStatusFilterChange(val as 'all' | 'active' | 'inactive')}
          >
            <SelectTrigger
              aria-label={isAr ? 'تصفية حسب الحالة' : 'Filter by status'}
              className="w-[140px]"
            >
              <SelectValue />
            </SelectTrigger>
            <SelectContent>
              <SelectItem value="all">{isAr ? 'كل الحالات' : 'All statuses'}</SelectItem>
              <SelectItem value="active">{isAr ? 'نشط' : 'Active'}</SelectItem>
              <SelectItem value="inactive">{isAr ? 'غير نشط' : 'Inactive'}</SelectItem>
            </SelectContent>
          </Select>
        </div>
        <div className="flex items-center gap-2 text-xs text-muted-foreground">
          <span>
            {isAr
              ? `${formatNumber(categoryRows.length, locale)} من ${formatNumber(totalCategoriesCount, locale)} تصنيف`
              : `${formatNumber(categoryRows.length, locale)} of ${formatNumber(totalCategoriesCount, locale)} categories`}
          </span>
          {(searchQuery.trim() || statusFilter !== 'all') && (
            <Button
              type="button"
              size="icon"
              variant="outline"
              aria-label={isAr ? 'مسح البحث' : 'Clear search'}
              onClick={onClearFilters}
            >
              <X className="size-4" aria-hidden="true" />
            </Button>
          )}
        </div>
      </div>

      {categoryRows.length === 0 ? (
        <MerchantEmptyState
          variant="no-results"
          headingLevel="h2"
          icon={SearchX}
          title={isAr ? 'لا توجد تصنيفات مطابقة لبحثك.' : 'No categories match your filters.'}
          description={isAr ? 'جرّب اسمًا آخر أو امسح عوامل التصفية.' : 'Try another name or clear the active filters.'}
          primaryAction={{
            label: isAr ? 'مسح الفلاتر' : 'Clear filters',
            onClick: onClearFilters,
          }}
        />
      ) : (
        <MerchantDataTable
          isCompactViewport={isCompactViewport}
          desktopTable={
            <Table>
              <TableCaption className="sr-only">
                {isAr ? 'جدول تصنيفات المتجر' : 'Store categories table'}
              </TableCaption>
              <TableHeader>
                <TableRow>
                  <TableHead className="w-14">#</TableHead>
                  <TableHead>{isAr ? 'الاسم والتسلسل' : 'Name & Hierarchy'}</TableHead>
                  <TableHead>{isAr ? 'المعرف النصي (Slug)' : 'Slug'}</TableHead>
                  <TableHead className="text-end">{isAr ? 'المنتجات' : 'Products'}</TableHead>
                  <TableHead className="text-end">{isAr ? 'ترتيب العرض' : 'Sort Order'}</TableHead>
                  <TableHead>{isAr ? 'الحالة' : 'Status'}</TableHead>
                  <TableHead>{isAr ? 'الإجراءات' : 'Actions'}</TableHead>
                </TableRow>
              </TableHeader>
              <TableBody>
                {pagedCategoryRows.map(({ category: cat, depth, parentName }, idx) => (
                  <TableRow key={cat.id}>
                    <TableCell className="text-xs text-[var(--merchant-text-muted)] tabular-nums">
                      {formatNumber((safePage - 1) * CATEGORIES_PAGE_SIZE + idx + 1, locale)}
                    </TableCell>
                    <TableCell className="font-semibold text-foreground">
                      <div
                        className="flex flex-wrap items-center gap-1.5"
                        style={depth > 0 ? { paddingInlineStart: `${depth * 18}px` } : undefined}
                      >
                        {depth > 0 && (
                          <span className="text-[var(--merchant-text-muted)] text-xs" aria-hidden="true">↳</span>
                        )}
                        <span>{isAr ? cat.nameAr || cat.name : cat.name}</span>
                        {parentName && (
                          <span className="text-xs font-normal text-[var(--merchant-text-muted)]">
                            ({parentName})
                          </span>
                        )}
                      </div>
                    </TableCell>
                    <TableCell className="text-xs">
                      <bdi dir="ltr">{cat.slug}</bdi>
                    </TableCell>
                    <TableCell className="text-end">
                      <Button
                        type="button"
                        size="sm"
                        variant="ghost"
                        className="h-7 px-2 text-xs tabular-nums"
                        onClick={() =>
                          onNavigate(
                            `/s/${encodeURIComponent(slug)}/merchant/products?categoryId=${encodeURIComponent(cat.id)}`
                          )
                        }
                      >
                        {formatNumber(cat.productCount ?? 0, locale)}
                      </Button>
                    </TableCell>
                    <TableCell className="text-end tabular-nums">{formatNumber(cat.sortOrder, locale)}</TableCell>
                    <TableCell>
                      <Badge variant={cat.isActive ? 'success' : 'neutral'}>
                        {cat.isActive
                          ? isAr
                            ? 'نشط'
                            : 'Active'
                          : isAr
                            ? 'غير نشط'
                            : 'Inactive'}
                      </Badge>
                    </TableCell>
                    <TableCell>
                      <div className="flex items-center gap-1">
                        <Button
                          size="sm"
                          variant="outline"
                          className="min-h-8 px-2.5 text-xs"
                          specularProps={{ webgl: false }}
                          onClick={() => onEdit(cat)}
                        >
                          <Edit3 className="size-3.5" aria-hidden="true" />
                          <span>{isAr ? 'تعديل' : 'Edit'}</span>
                        </Button>
                        <Button
                          size="sm"
                          variant="outline"
                          className="min-h-8 min-w-8 px-2 text-xs"
                          specularProps={{ webgl: false }}
                          aria-label={isAr ? `حذف ${cat.name}` : `Delete ${cat.name}`}
                          onClick={() => onDelete(cat)}
                        >
                          <Trash2 className="size-3.5 text-destructive" aria-hidden="true" />
                        </Button>
                      </div>
                    </TableCell>
                  </TableRow>
                ))}
              </TableBody>
            </Table>
          }
          mobileCards={
            <div className="space-y-2.5 px-4">
              {pagedCategoryRows.map(({ category: cat, depth, parentName }, idx) => (
                <div
                  key={cat.id}
                  className="space-y-3 rounded-[var(--radius-control)] border border-border bg-[var(--merchant-card-default)] p-3.5"
                >
                  <div className="flex items-start justify-between gap-2">
                    <div className="min-w-0">
                      <div className="flex flex-wrap items-center gap-1.5">
                        <span className="text-xs text-[var(--merchant-text-muted)] tabular-nums">
                          #{formatNumber((safePage - 1) * CATEGORIES_PAGE_SIZE + idx + 1, locale)}
                        </span>
                        {depth > 0 && (
                          <span className="text-xs text-[var(--merchant-text-muted)]" aria-hidden="true">↳</span>
                        )}
                        <span className="font-semibold text-foreground">{isAr ? cat.nameAr || cat.name : cat.name}</span>
                      </div>
                      {parentName && (
                        <div className="text-xs text-[var(--merchant-text-muted)]">
                          {isAr ? `التصنيف الأب: ${parentName}` : `Parent: ${parentName}`}
                        </div>
                      )}
                      <div className="text-xs text-[var(--merchant-text-muted)]">
                        <bdi dir="ltr">{cat.slug}</bdi>
                      </div>
                    </div>
                    <Badge variant={cat.isActive ? 'success' : 'neutral'}>
                      {cat.isActive
                        ? isAr
                          ? 'نشط'
                          : 'Active'
                        : isAr
                          ? 'غير نشط'
                          : 'Inactive'}
                    </Badge>
                  </div>

                  <div className="flex flex-wrap items-center justify-between gap-2 border-t border-border/60 pt-2.5 text-xs text-[var(--merchant-text-muted)]">
                    <div className="flex items-center gap-3 tabular-nums">
                      <span>
                        {isAr ? 'الترتيب:' : 'Order:'}{' '}
                        <strong className="text-foreground">
                          {formatNumber(cat.sortOrder, locale)}
                        </strong>
                      </span>
                      <button
                        type="button"
                        className="underline hover:text-foreground"
                        onClick={() =>
                          onNavigate(
                            `/s/${encodeURIComponent(slug)}/merchant/products?categoryId=${encodeURIComponent(cat.id)}`
                          )
                        }
                      >
                        {isAr
                          ? `${formatNumber(cat.productCount ?? 0, locale)} منتج`
                          : `${formatNumber(cat.productCount ?? 0, locale)} products`}
                      </button>
                    </div>
                    <div className="flex items-center gap-1.5">
                      <Button
                        size="sm"
                        variant="outline"
                        className="min-h-11 px-3 text-xs"
                        specularProps={{ webgl: false }}
                        onClick={() => onEdit(cat)}
                      >
                        <Edit3 className="size-3.5" aria-hidden="true" />
                        <span>{isAr ? 'تعديل' : 'Edit'}</span>
                      </Button>
                      <Button
                        size="sm"
                        variant="outline"
                        className="min-h-11 min-w-11 px-2 text-xs"
                        specularProps={{ webgl: false }}
                        aria-label={isAr ? `حذف ${cat.name}` : `Delete ${cat.name}`}
                        onClick={() => onDelete(cat)}
                      >
                        <Trash2 className="size-3.5 text-destructive" aria-hidden="true" />
                      </Button>
                    </div>
                  </div>
                </div>
              ))}
            </div>
          }
        />
      )}

      {totalPages > 1 && (
        <div className="flex flex-wrap items-center justify-between gap-3 border-t border-border px-4 pt-4 text-xs text-muted-foreground sm:px-6">
          <span>
            {isAr
              ? `صفحة ${formatNumber(safePage, locale)} من ${formatNumber(totalPages, locale)}`
              : `Page ${formatNumber(safePage, locale)} of ${formatNumber(totalPages, locale)}`}
          </span>
          <div className="flex items-center gap-2">
            <Button
              type="button"
              size="sm"
              variant="outline"
              disabled={safePage <= 1}
              onClick={() => onPageChange(Math.max(1, safePage - 1))}
            >
              {isAr ? 'السابق' : 'Previous'}
            </Button>
            <Button
              type="button"
              size="sm"
              variant="outline"
              disabled={safePage >= totalPages}
              onClick={() => onPageChange(Math.min(totalPages, safePage + 1))}
            >
              {isAr ? 'التالي' : 'Next'}
            </Button>
          </div>
        </div>
      )}
    </>
  );
}
