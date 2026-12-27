import type { FormEvent } from 'react';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';

export function MerchantSettingsPolicyCards({
  isAr,
  newProductBadgeDays,
  minDiscountBadgePercent,
  badgePolicyValid,
  badgePolicyDirty,
  savingBadgePolicy,
  onNewProductBadgeDaysChange,
  onMinDiscountBadgePercentChange,
  onSaveBadgePolicy,
  lowStockThreshold,
  inventoryPolicyValid,
  inventoryPolicyDirty,
  savingInventoryPolicy,
  onLowStockThresholdChange,
  onSaveInventoryPolicy,
}: {
  isAr: boolean;
  newProductBadgeDays: string;
  minDiscountBadgePercent: string;
  badgePolicyValid: boolean;
  badgePolicyDirty: boolean;
  savingBadgePolicy: boolean;
  onNewProductBadgeDaysChange: (value: string) => void;
  onMinDiscountBadgePercentChange: (value: string) => void;
  onSaveBadgePolicy: (e: FormEvent) => void;
  lowStockThreshold: string;
  inventoryPolicyValid: boolean;
  inventoryPolicyDirty: boolean;
  savingInventoryPolicy: boolean;
  onLowStockThresholdChange: (value: string) => void;
  onSaveInventoryPolicy: (e: FormEvent) => void;
}) {
  return (
    <div className="grid grid-cols-1 gap-6 md:grid-cols-2">
      <Card id="settingsBadgePolicyCard" className="flex h-full flex-col overflow-hidden py-0">
        <CardHeader className="border-b border-border px-6 pt-5 pb-4">
          <div className="flex items-center justify-between gap-2">
            <CardTitle className="flex items-center gap-2 text-base">
              <span>{isAr ? 'سياسة شارات المنتجات' : 'Product Badge Policy'}</span>
            </CardTitle>
            {badgePolicyDirty && (
              <Badge variant="warning">{isAr ? 'تغييرات غير محفوظة' : 'Unsaved changes'}</Badge>
            )}
          </div>
          <CardDescription>
            {isAr
              ? 'حدد مدة ظهور شارة "جديد" من تاريخ النشر (0 لتعطيلها) والحد الأدنى لنسبة الخصم لإظهار شارة التخفيض.'
              : 'Control how many days products show as "New" (0 disables) and the minimum discount percentage to display a sale badge.'}
          </CardDescription>
        </CardHeader>
        <form onSubmit={onSaveBadgePolicy} className="flex flex-1 flex-col">
          <CardContent className="flex-1 px-6 py-5">
            <div className="grid grid-cols-1 gap-4">
              <div>
                <Label htmlFor="newProductBadgeDaysInput" className="mb-1.5 block">
                  {isAr ? 'مدة شارة جديد (بالأيام، 0–90)' : 'New badge window (days, 0–90)'}
                </Label>
                <Input
                  id="newProductBadgeDaysInput"
                  type="number"
                  min={0}
                  max={90}
                  value={newProductBadgeDays}
                  onChange={e => onNewProductBadgeDaysChange(e.target.value)}
                />
              </div>
              <div>
                <Label htmlFor="minDiscountBadgePercentInput" className="mb-1.5 block">
                  {isAr ? 'الحد الأدنى لشارة الخصم (%، 0–90)' : 'Minimum discount badge (%, 0–90)'}
                </Label>
                <Input
                  id="minDiscountBadgePercentInput"
                  type="number"
                  min={0}
                  max={90}
                  value={minDiscountBadgePercent}
                  onChange={e => onMinDiscountBadgePercentChange(e.target.value)}
                />
              </div>
            </div>
          </CardContent>
          <div className="flex items-center justify-end gap-2 border-t border-border bg-muted/30 px-6 py-3">
            <Button type="submit" size="sm" disabled={savingBadgePolicy || !badgePolicyValid}>
              {savingBadgePolicy
                ? isAr ? 'جارٍ الحفظ...' : 'Saving...'
                : isAr ? 'حفظ سياسة الشارات' : 'Save Badge Policy'}
            </Button>
          </div>
        </form>
      </Card>

      <Card id="settingsInventoryPolicyCard" className="flex h-full flex-col overflow-hidden py-0">
        <CardHeader className="border-b border-border px-6 pt-5 pb-4">
          <div className="flex items-center justify-between gap-2">
            <CardTitle className="flex items-center gap-2 text-base">
              <span>{isAr ? 'سياسة تنبيهات المخزون' : 'Inventory Alert Policy'}</span>
            </CardTitle>
            {inventoryPolicyDirty && (
              <Badge variant="warning">{isAr ? 'تغييرات غير محفوظة' : 'Unsaved changes'}</Badge>
            )}
          </div>
          <CardDescription>
            {isAr
              ? 'حدد حد المخزون المنخفض المعتمد في لوحة التاجر وفلاتر المنتجات (0–1000 وحدة).'
              : 'Configure the low-stock threshold used in Overview alerts and product filters (0–1000 units).'}
          </CardDescription>
        </CardHeader>
        <form onSubmit={onSaveInventoryPolicy} className="flex flex-1 flex-col">
          <CardContent className="flex-1 px-6 py-5">
            <div>
              <Label htmlFor="lowStockThresholdInput" className="mb-1.5 block">
                {isAr ? 'حد المخزون المنخفض (بالوحدات، 0–1000)' : 'Low-stock threshold (units, 0–1000)'}
              </Label>
              <Input
                id="lowStockThresholdInput"
                type="number"
                min={0}
                max={1000}
                value={lowStockThreshold}
                onChange={e => onLowStockThresholdChange(e.target.value)}
              />
            </div>
          </CardContent>
          <div className="flex items-center justify-end gap-2 border-t border-border bg-muted/30 px-6 py-3">
            <Button type="submit" size="sm" disabled={savingInventoryPolicy || !inventoryPolicyValid}>
              {savingInventoryPolicy
                ? isAr ? 'جارٍ الحفظ...' : 'Saving...'
                : isAr ? 'حفظ حد المخزون' : 'Save Inventory Policy'}
            </Button>
          </div>
        </form>
      </Card>
    </div>
  );
}
