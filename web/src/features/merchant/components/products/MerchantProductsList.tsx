import {
  Archive,
  Boxes,
  FilePenLine,
  ImagePlus,
  Layers,
  MoreHorizontal,
  Package,
  Pencil,
  Send,
} from 'lucide-react';
import {
  ProductStatus,
  type MerchantPagedProductsDto,
  type MerchantProductDto,
} from '@/api/contracts';
import { Button } from '@/components/ui/button';
import { Checkbox } from '@/components/ui/checkbox';
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuSeparator,
  DropdownMenuTrigger,
} from '@/components/ui/dropdown-menu';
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
import { MerchantDataTable } from '../shared/MerchantDataTable';
import { MerchantStatusBadge } from '../shared/MerchantStatusBadge';

function ProductRowActionsMenu({
  product,
  isAr,
  isBusy,
  onEdit,
  onUpdateInventory,
  onManageVariants,
  onManageMedia,
  onTransitionStatus,
  onArchive,
}: {
  product: MerchantProductDto;
  isAr: boolean;
  isBusy: boolean;
  onEdit: (product: MerchantProductDto) => void;
  onUpdateInventory: (product: MerchantProductDto) => void;
  onManageVariants?: (product: MerchantProductDto) => void;
  onManageMedia: (product: MerchantProductDto) => void;
  onTransitionStatus: (product: MerchantProductDto, action: 'publish' | 'draft') => void;
  onArchive: (product: MerchantProductDto) => void;
}) {
  return (
    <div className="flex items-center justify-end gap-1">
      <Button
        type="button"
        size="icon"
        variant="ghost"
        className="size-11 min-h-11 min-w-11 text-muted-foreground hover:text-foreground sm:size-8 sm:min-h-8 sm:min-w-8"
        disabled={isBusy}
        aria-label={isAr ? `تعديل ${product.name}` : `Edit ${product.name}`}
        onClick={() => onEdit(product)}
      >
        <Pencil className="size-3.5" aria-hidden="true" />
      </Button>

      <DropdownMenu dir={isAr ? 'rtl' : 'ltr'}>
        <DropdownMenuTrigger asChild>
          <Button
            type="button"
            size="icon"
            variant="ghost"
            className="size-11 min-h-11 min-w-11 text-muted-foreground hover:text-foreground sm:size-8 sm:min-h-8 sm:min-w-8"
            disabled={isBusy}
            aria-label={isAr ? `إجراءات ${product.name}` : `Actions for ${product.name}`}
          >
            <MoreHorizontal className="size-4" aria-hidden="true" />
          </Button>
        </DropdownMenuTrigger>
        <DropdownMenuContent align="end" className="w-44">
          <DropdownMenuItem onSelect={() => onEdit(product)}>
            <Pencil aria-hidden="true" />
            <span>{isAr ? 'تعديل' : 'Edit'}</span>
          </DropdownMenuItem>
          {!product.hasVariants && (
            <DropdownMenuItem onSelect={() => onUpdateInventory(product)}>
              <Boxes aria-hidden="true" />
              <span>{isAr ? 'المخزون' : 'Stock'}</span>
            </DropdownMenuItem>
          )}
          {onManageVariants && (
            <DropdownMenuItem onSelect={() => onManageVariants(product)}>
              <Layers aria-hidden="true" />
              <span>{isAr ? 'المتغيرات' : 'Variants'}</span>
            </DropdownMenuItem>
          )}
          <DropdownMenuItem onSelect={() => onManageMedia(product)}>
            <ImagePlus aria-hidden="true" />
            <span>{isAr ? 'الصور' : 'Media'}</span>
          </DropdownMenuItem>
          {product.status === ProductStatus.Draft && (
            <DropdownMenuItem onSelect={() => onTransitionStatus(product, 'publish')}>
              <Send aria-hidden="true" />
              <span>{isAr ? 'نشر' : 'Publish'}</span>
            </DropdownMenuItem>
          )}
          {(product.status === ProductStatus.Published || product.status === ProductStatus.Archived) && (
            <DropdownMenuItem onSelect={() => onTransitionStatus(product, 'draft')}>
              <FilePenLine aria-hidden="true" />
              <span>{isAr ? 'مسودة' : 'Draft'}</span>
            </DropdownMenuItem>
          )}
          {product.status !== ProductStatus.Archived && (
            <>
              <DropdownMenuSeparator />
              <DropdownMenuItem variant="destructive" onSelect={() => onArchive(product)}>
                <Archive aria-hidden="true" />
                <span>{isAr ? 'أرشفة' : 'Archive'}</span>
              </DropdownMenuItem>
            </>
          )}
        </DropdownMenuContent>
      </DropdownMenu>
    </div>
  );
}

function getAvailabilityToneClass(available: number): string {
  if (available <= 0) return 'text-[var(--merchant-danger)] font-semibold';
  if (available <= 5) return 'text-[var(--merchant-warning)] font-semibold';
  return 'text-foreground font-medium';
}

export function MerchantProductsList({
  productsPage,
  categoryNameById,
  isAr,
  locale,
  isCompactViewport,
  selectedProductIds,
  busyProductIds,
  allVisibleSelected,
  someVisibleSelected,
  onToggleProductSelection,
  onToggleAllVisibleProducts,
  onEdit,
  onUpdateInventory,
  onManageVariants,
  onManageMedia,
  onTransitionStatus,
  onArchive,
}: {
  productsPage: MerchantPagedProductsDto;
  categoryNameById: Map<string, string>;
  isAr: boolean;
  locale: string;
  isCompactViewport: boolean;
  selectedProductIds: Set<string>;
  busyProductIds: Record<string, boolean>;
  allVisibleSelected: boolean;
  someVisibleSelected: boolean;
  onToggleProductSelection: (productId: string) => void;
  onToggleAllVisibleProducts: () => void;
  onEdit: (product: MerchantProductDto) => void;
  onUpdateInventory: (product: MerchantProductDto) => void;
  onManageVariants?: (product: MerchantProductDto) => void;
  onManageMedia: (product: MerchantProductDto) => void;
  onTransitionStatus: (product: MerchantProductDto, action: 'publish' | 'draft') => void;
  onArchive: (product: MerchantProductDto) => void;
}) {
  const renderActions = (product: MerchantProductDto) => (
    <ProductRowActionsMenu
      product={product}
      isAr={isAr}
      isBusy={Boolean(busyProductIds[product.id])}
      onEdit={onEdit}
      onUpdateInventory={onUpdateInventory}
      onManageVariants={onManageVariants}
      onManageMedia={onManageMedia}
      onTransitionStatus={onTransitionStatus}
      onArchive={onArchive}
    />
  );

  return (
    <MerchantDataTable
      isCompactViewport={isCompactViewport}
      desktopTable={
        <Table>
          <TableCaption className="sr-only">
            {isAr ? 'جدول المنتجات والمخزون' : 'Products and inventory table'}
          </TableCaption>
          <TableHeader>
            <TableRow>
              <TableHead className="w-10 ps-5">
                <Checkbox
                  aria-label={isAr ? 'تحديد جميع المنتجات في الصفحة' : 'Select all products on page'}
                  checked={someVisibleSelected ? 'indeterminate' : allVisibleSelected}
                  onCheckedChange={() => onToggleAllVisibleProducts()}
                />
              </TableHead>
              <TableHead>{isAr ? 'المنتج' : 'Product'}</TableHead>
              <TableHead className="w-32">{isAr ? 'الحالة' : 'Status'}</TableHead>
              <TableHead className="w-44">{isAr ? 'المخزون' : 'Inventory'}</TableHead>
              <TableHead className="w-36 text-end">{isAr ? 'السعر' : 'Price'}</TableHead>
              <TableHead className="w-24 pe-5 text-end">{isAr ? 'الإجراءات' : 'Actions'}</TableHead>
            </TableRow>
          </TableHeader>
          <TableBody>
            {productsPage.items.map(product => {
              const { availableStock: available, categoryLabel: catLabel } =
                buildMerchantProductListItemViewModel(product, categoryNameById.get(product.categoryId), isAr);

              return (
                <TableRow key={product.id} className="transition-colors hover:bg-muted/40">
                  <TableCell className="w-10 py-3.5 ps-5">
                    <Checkbox
                      aria-label={isAr ? `تحديد المنتج ${product.name}` : `Select product ${product.name}`}
                      checked={selectedProductIds.has(product.id)}
                      onCheckedChange={() => onToggleProductSelection(product.id)}
                    />
                  </TableCell>
                  <TableCell className="max-w-[360px] py-3.5">
                    <div className="flex items-center gap-3">
                      {product.primaryImageUrl ? (
                        <span className="inline-flex size-14 shrink-0 items-center justify-center overflow-hidden rounded-xl border border-[var(--merchant-border)] bg-white p-1">
                          <img
                            src={product.primaryImageUrl}
                            alt=""
                            width={48}
                            height={48}
                            loading="lazy"
                            decoding="async"
                            className="max-h-full max-w-full object-contain"
                          />
                        </span>
                      ) : (
                        <span
                          aria-hidden="true"
                          className="inline-flex size-14 shrink-0 items-center justify-center rounded-xl border border-[var(--merchant-border)] bg-muted text-muted-foreground"
                        >
                          <Package className="size-5" />
                        </span>
                      )}
                      <div className="min-w-0">
                        <button
                          type="button"
                          dir="auto"
                          onClick={() => onEdit(product)}
                          className="block max-w-full truncate text-start text-sm font-semibold text-foreground underline-offset-2 hover:text-primary hover:underline focus-visible:outline-2 focus-visible:outline-ring"
                        >
                          {product.name}
                        </button>
                        <div className="mt-0.5 flex flex-wrap items-center gap-1.5 text-xs text-muted-foreground">
                          {product.sku && (
                            <span>
                              <bdi dir="ltr">{product.sku}</bdi>
                            </span>
                          )}
                          {product.sku && <span aria-hidden="true">·</span>}
                          <span className="truncate">{catLabel}</span>
                        </div>
                      </div>
                    </div>
                  </TableCell>
                  <TableCell className="py-3.5">
                    <MerchantStatusBadge domain="product" state={product.status} />
                  </TableCell>
                  <TableCell className="py-3.5 tabular-nums">
                    <div className={`text-sm ${getAvailabilityToneClass(available)}`}>
                      <span data-testid={`product-available-${product.id}`}>
                        {formatNumber(available, locale)}
                      </span>{' '}
                      <span className="text-xs font-normal">{isAr ? 'متاح' : 'available'}</span>
                    </div>
                    <div className="mt-0.5 text-xs text-muted-foreground">
                      {isAr ? 'فعلي:' : 'On hand:'} {formatNumber(product.onHand, locale)}
                      {' · '}
                      {isAr ? 'محجوز:' : 'Reserved:'} {formatNumber(product.reserved, locale)}
                    </div>
                  </TableCell>
                  <TableCell className="py-3.5 text-end font-medium tabular-nums text-foreground">
                    <bdi dir="ltr">
                      {formatMoneyAmount(product.price, locale, product.currencyCode)} {product.currencyCode}
                    </bdi>
                  </TableCell>
                  <TableCell className="py-3.5 pe-5 text-end">
                    {renderActions(product)}
                  </TableCell>
                </TableRow>
              );
            })}
          </TableBody>
        </Table>
      }
      mobileCards={
        <div className="space-y-2.5 px-4 sm:px-6">
          {productsPage.items.map(product => {
            const { availableStock: available, categoryLabel: catLabel } =
              buildMerchantProductListItemViewModel(product, categoryNameById.get(product.categoryId), isAr);

            return (
              <div
                key={product.id}
                className="space-y-2.5 rounded-[var(--radius-card)] border border-border bg-[var(--merchant-card-default)] p-3.5"
              >
                <div className="flex items-start justify-between gap-2">
                  <div className="flex min-w-0 items-start gap-2.5">
                    <Checkbox
                      className="mt-1"
                      aria-label={isAr ? `تحديد المنتج ${product.name}` : `Select product ${product.name}`}
                      checked={selectedProductIds.has(product.id)}
                      onCheckedChange={() => onToggleProductSelection(product.id)}
                    />
                    {product.primaryImageUrl ? (
                      <span className="inline-flex size-14 aspect-square shrink-0 items-center justify-center overflow-hidden rounded-xl border border-[var(--merchant-border)] bg-white p-1">
                        <img
                          src={product.primaryImageUrl}
                          alt=""
                          width={48}
                          height={48}
                          loading="lazy"
                          decoding="async"
                          className="max-h-full max-w-full object-contain"
                        />
                      </span>
                    ) : (
                      <span
                        aria-hidden="true"
                        className="inline-flex size-14 aspect-square shrink-0 items-center justify-center rounded-xl border border-[var(--merchant-border)] bg-muted text-muted-foreground"
                      >
                        <Package className="size-5" />
                      </span>
                    )}
                    <div className="min-w-0">
                      <button
                        type="button"
                        dir="auto"
                        onClick={() => onEdit(product)}
                        className="block max-w-full truncate text-start font-semibold text-foreground hover:text-primary"
                      >
                        {product.name}
                      </button>
                      <div className="mt-0.5 flex flex-wrap items-center gap-1.5 text-xs text-muted-foreground">
                        {product.sku && (
                          <span>
                            <bdi dir="ltr">{product.sku}</bdi>
                          </span>
                        )}
                        {product.sku && <span aria-hidden="true">·</span>}
                        <span>{catLabel}</span>
                      </div>
                    </div>
                  </div>
                  {renderActions(product)}
                </div>

                <div className="flex flex-wrap items-center justify-between gap-2 border-t border-border pt-2.5 text-xs tabular-nums">
                  <MerchantStatusBadge domain="product" state={product.status} />
                  <div className="text-muted-foreground">
                    <span className={getAvailabilityToneClass(available)}>
                      <span data-testid={`product-available-${product.id}`}>
                        {formatNumber(available, locale)}
                      </span>{' '}
                      {isAr ? 'متاح' : 'available'}
                    </span>
                    {' · '}
                    <span>
                      {isAr ? 'فعلي:' : 'On hand:'} {formatNumber(product.onHand, locale)}
                    </span>
                  </div>
                  <div className="font-semibold text-foreground">
                    <bdi dir="ltr">
                      {formatMoneyAmount(product.price, locale, product.currencyCode)} {product.currencyCode}
                    </bdi>
                  </div>
                </div>
              </div>
            );
          })}
        </div>
      }
    />
  );
}
