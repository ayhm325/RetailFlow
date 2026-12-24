import type { ReactNode } from 'react';
import type { MerchantPagedProductsDto, MerchantProductDto } from '@/api/contracts';
import {
  Table,
  TableBody,
  TableCaption,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from '@/components/ui/table';
import { formatMoneyAmount, formatNumber } from '@/lib/format';
import { buildMerchantProductListItemViewModel } from '../../view-models/merchant-product-list.view-model';
import { MerchantStatusBadge } from '../shared/MerchantStatusBadge';

export function MerchantProductsList({
  productsPage,
  currentPageSize,
  categoryNameById,
  isAr,
  locale,
  isCompactViewport,
  selectedProductIds,
  allVisibleSelected,
  someVisibleSelected,
  onToggleProductSelection,
  onToggleAllVisibleProducts,
  renderProductActions,
}: {
  productsPage: MerchantPagedProductsDto;
  currentPageSize: number;
  categoryNameById: Map<string, string>;
  isAr: boolean;
  locale: string;
  isCompactViewport: boolean;
  selectedProductIds: Set<string>;
  allVisibleSelected: boolean;
  someVisibleSelected: boolean;
  onToggleProductSelection: (productId: string) => void;
  onToggleAllVisibleProducts: () => void;
  renderProductActions: (product: MerchantProductDto) => ReactNode;
}) {
  if (!isCompactViewport) {
    return (
      <div className="w-full min-w-0 overflow-x-auto">
        <Table>
          <TableCaption className="sr-only">
            {isAr ? 'جدول المنتجات والمخزون' : 'Products and inventory table'}
          </TableCaption>
          <TableHeader>
            <TableRow>
              <TableHead className="w-10">
                <input
                  type="checkbox"
                  aria-label={isAr ? 'تحديد جميع المنتجات في الصفحة' : 'Select all products on page'}
                  checked={allVisibleSelected}
                  ref={el => {
                    if (el) el.indeterminate = someVisibleSelected;
                  }}
                  onChange={onToggleAllVisibleProducts}
                />
              </TableHead>
              <TableHead className="w-12">#</TableHead>
              <TableHead>{isAr ? 'المنتج' : 'Product'}</TableHead>
              <TableHead>SKU</TableHead>
              <TableHead>{isAr ? 'التصنيف' : 'Category'}</TableHead>
              <TableHead>{isAr ? 'السعر' : 'Price'}</TableHead>
              <TableHead>{isAr ? 'الفعلي' : 'On Hand'}</TableHead>
              <TableHead>{isAr ? 'المحجوز' : 'Reserved'}</TableHead>
              <TableHead>{isAr ? 'المتاح' : 'Available'}</TableHead>
              <TableHead>{isAr ? 'الحالة' : 'Status'}</TableHead>
              <TableHead>{isAr ? 'الإجراءات' : 'Actions'}</TableHead>
            </TableRow>
          </TableHeader>
          <TableBody>
            {productsPage.items.map((product, index) => {
              const rowNumber = (productsPage.page - 1) * currentPageSize + index + 1;
              const { availableStock: available, categoryLabel: catLabel } =
                buildMerchantProductListItemViewModel(product, categoryNameById.get(product.categoryId), isAr);

              return (
                <TableRow key={product.id}>
                  <TableCell>
                    <input
                      type="checkbox"
                      aria-label={isAr ? `تحديد المنتج ${product.name}` : `Select product ${product.name}`}
                      checked={selectedProductIds.has(product.id)}
                      onChange={() => onToggleProductSelection(product.id)}
                    />
                  </TableCell>
                  <TableCell className="text-xs font-medium text-muted-foreground tabular-nums">
                    {formatNumber(rowNumber, locale)}
                  </TableCell>
                  <TableCell className="max-w-[220px] whitespace-normal">
                    <div dir="auto" className="font-semibold text-foreground">{product.name}</div>
                    {product.description && (
                      <div dir="auto" className="line-clamp-1 text-xs text-muted-foreground">
                        {product.description}
                      </div>
                    )}
                  </TableCell>
                  <TableCell className="font-mono text-xs">
                    {product.sku ? (
                      <bdi dir="ltr">{product.sku}</bdi>
                    ) : (
                      <span className="text-muted-foreground">—</span>
                    )}
                  </TableCell>
                  <TableCell>{catLabel}</TableCell>
                  <TableCell className="font-medium">
                    {formatMoneyAmount(product.price, locale, product.currencyCode)}{' '}
                    <bdi dir="ltr">{product.currencyCode}</bdi>
                  </TableCell>
                  <TableCell>{formatNumber(product.onHand, locale)}</TableCell>
                  <TableCell>{formatNumber(product.reserved, locale)}</TableCell>
                  <TableCell
                    data-testid={`product-available-${product.id}`}
                    className="font-semibold"
                  >
                    {formatNumber(available, locale)}
                  </TableCell>
                  <TableCell>
                    <MerchantStatusBadge domain="product" state={product.status} />
                  </TableCell>
                  <TableCell>{renderProductActions(product)}</TableCell>
                </TableRow>
              );
            })}
          </TableBody>
        </Table>
      </div>
    );
  }

  return (
    <div className="space-y-3 px-4 sm:px-6">
      {productsPage.items.map((product, index) => {
        const rowNumber = (productsPage.page - 1) * currentPageSize + index + 1;
        const { availableStock: available, categoryLabel: catLabel } =
          buildMerchantProductListItemViewModel(product, categoryNameById.get(product.categoryId), isAr);

        return (
          <div
            key={product.id}
            className="rounded-[var(--radius-card)] border border-border bg-well/40 p-4 space-y-3"
          >
            <div className="flex items-start justify-between gap-2">
              <div className="flex min-w-0 items-start gap-2">
                <input
                  type="checkbox"
                  className="mt-1"
                  aria-label={isAr ? `تحديد المنتج ${product.name}` : `Select product ${product.name}`}
                  checked={selectedProductIds.has(product.id)}
                  onChange={() => onToggleProductSelection(product.id)}
                />
                <div className="min-w-0">
                  <div className="font-semibold text-foreground">
                    <span className="me-1.5 text-xs font-medium text-muted-foreground tabular-nums">
                      #{formatNumber(rowNumber, locale)}
                    </span>
                    <bdi dir="auto">{product.name}</bdi>
                  </div>
                  <div className="flex flex-wrap items-center gap-2 text-xs text-muted-foreground">
                    <span>{catLabel}</span>
                    {product.sku && (
                      <span className="font-mono">
                        <bdi dir="ltr">{product.sku}</bdi>
                      </span>
                    )}
                  </div>
                </div>
              </div>
              <MerchantStatusBadge domain="product" state={product.status} />
            </div>

            <div className="grid grid-cols-2 gap-2 rounded-[var(--radius-control)] bg-card p-2.5 text-center text-xs sm:grid-cols-4">
              <div>
                <div className="text-muted-foreground">{isAr ? 'السعر' : 'Price'}</div>
                <div className="mt-0.5 font-semibold">
                  {formatMoneyAmount(product.price, locale, product.currencyCode)}{' '}
                  <bdi dir="ltr">{product.currencyCode}</bdi>
                </div>
              </div>
              <div>
                <div className="text-muted-foreground">{isAr ? 'الفعلي' : 'On Hand'}</div>
                <div className="mt-0.5 font-semibold">
                  {formatNumber(product.onHand, locale)}
                </div>
              </div>
              <div>
                <div className="text-muted-foreground">
                  {isAr ? 'المحجوز' : 'Reserved'}
                </div>
                <div className="mt-0.5 font-semibold">
                  {formatNumber(product.reserved, locale)}
                </div>
              </div>
              <div>
                <div className="text-muted-foreground">
                  {isAr ? 'المتاح' : 'Available'}
                </div>
                <div
                  data-testid={`product-available-${product.id}`}
                  className="mt-0.5 font-bold text-foreground"
                >
                  {formatNumber(available, locale)}
                </div>
              </div>
            </div>

            {renderProductActions(product)}
          </div>
        );
      })}
    </div>
  );
}
