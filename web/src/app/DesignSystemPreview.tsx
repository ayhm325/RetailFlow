import { useEffect, useState } from 'react'
import {
  Bell,
  Home,
  Package,
  Settings,
  ShoppingCart,
  Users,
} from 'lucide-react'
import {
  MerchantSidebar,
  type MerchantNavItem,
} from '@/components/navigation/MerchantSidebar'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import {
  Card,
  CardContent,
  CardDescription,
  CardFooter,
  CardHeader,
  CardTitle,
} from '@/components/ui/card'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'
import { NumericInput } from '@/components/ui/numeric-input'
import { Separator } from '@/components/ui/separator'
import {
  formatCurrencyFixture,
  formatDateTime,
  formatNumber,
  formatPercent,
} from '@/lib/format'

export function DesignSystemPreview() {
  const [lang, setLang] = useState<'ar' | 'en'>('ar')
  const [density, setDensity] = useState<'sculpted' | 'editorial'>('sculpted')
  const [activePath, setActivePath] = useState('/merchant/orders')
  const [qty, setQty] = useState('12')
  const [sku, setSku] = useState('SKU-CLY-01')

  const isAr = lang === 'ar'
  const locale = isAr ? 'ar-JO' : 'en-US'
  const sampleDate = new Date('2026-12-06T10:30:00Z')

  const navItems: MerchantNavItem[] = [
    {
      id: 'home',
      label: isAr ? 'الرئيسية' : 'Overview',
      icon: Home,
      href: '/merchant',
    },
    {
      id: 'catalog',
      label: isAr ? 'الكتالوج والمخزون' : 'Catalog & Stock',
      icon: Package,
      children: [
        {
          id: 'products',
          label: isAr ? 'المنتجات' : 'Products',
          href: '/merchant/catalog/products',
        },
        {
          id: 'inventory',
          label: isAr ? 'تنبيهات المخزون' : 'Inventory Alerts',
          href: '/merchant/catalog/inventory',
        },
      ],
    },
    {
      id: 'orders',
      label: isAr ? 'الطلبات' : 'Orders',
      icon: ShoppingCart,
      href: '/merchant/orders',
    },
    {
      id: 'customers',
      label: isAr ? 'العملاء' : 'Customers',
      icon: Users,
      href: '/merchant/customers',
    },
    {
      id: 'notifications',
      label: isAr ? 'الإشعارات' : 'Notifications',
      icon: Bell,
      href: '/merchant/notifications',
    },
    {
      id: 'settings',
      label: isAr ? 'إعدادات المتجر' : 'Store Settings',
      icon: Settings,
      href: '/merchant/settings',
      anchorBottom: true,
    },
  ]

  useEffect(() => {
    document.documentElement.lang = lang
    document.documentElement.dir = isAr ? 'rtl' : 'ltr'
    if (density === 'editorial') {
      document.documentElement.setAttribute('data-density', 'editorial')
    } else {
      document.documentElement.removeAttribute('data-density')
    }
    return () => {
      document.documentElement.lang = 'ar'
      document.documentElement.dir = 'rtl'
      document.documentElement.removeAttribute('data-density')
    }
  }, [lang, isAr, density])

  const parsedQty = Number(qty || '0')
  const skuInvalid = !sku.startsWith('SKU-')

  return (
    <div className="min-h-screen bg-background p-4 text-foreground sm:p-6">
      <div className="mx-auto flex max-w-7xl flex-col gap-6 md:flex-row md:items-start">
        <MerchantSidebar
          brandName={isAr ? 'دار الحرف' : 'Dar Al-Hiraf'}
          items={navItems}
          activePath={activePath}
          onNavigate={setActivePath}
          labels={{
            navAriaLabel: isAr ? 'تنقل لوحة التاجر' : 'Merchant Navigation',
            expandSidebar: isAr ? 'توسيع القائمة الجانبية' : 'Expand sidebar',
            collapseSidebar: isAr ? 'طي القائمة الجانبية' : 'Collapse sidebar',
            openMobileMenu: isAr ? 'فتح قائمة التاجر' : 'Open merchant menu',
            closeMobileMenu: isAr ? 'إغلاق قائمة التاجر' : 'Close merchant menu',
          }}
        />

        <main className="min-w-0 flex-1 space-y-6">
          <header className="flex flex-wrap items-center justify-between gap-3">
            <div className="space-y-1">
              <div className="flex flex-wrap items-center gap-2">
                <Badge variant="outline">
                  {isAr ? 'معاينة تطويرية فقط (WP-FE-02)' : 'Dev-Only Preview (WP-FE-02)'}
                </Badge>
                <Badge variant="secondary">
                  <bdi dir="ltr">{activePath}</bdi>
                </Badge>
              </div>
              <h1 className="text-2xl font-bold">
                {isAr ? 'أساس نظام تصميم RetailFlow' : 'RetailFlow Design System Foundation'}
              </h1>
            </div>

            <div className="flex flex-wrap items-center gap-2">
              <Button
                id="btnDensity"
                variant="outline"
                size="sm"
                onClick={() =>
                  setDensity(d => (d === 'sculpted' ? 'editorial' : 'sculpted'))
                }
              >
                {density === 'sculpted'
                  ? isAr
                    ? 'الكثافة: المعاصر المنحوت'
                    : 'Density: Sculpted Modern'
                  : isAr
                    ? 'الكثافة: الدقة التحريرية'
                    : 'Density: Editorial Precision'}
              </Button>
              <Button
                id="btnLang"
                size="sm"
                onClick={() => setLang(l => (l === 'ar' ? 'en' : 'ar'))}
              >
                {isAr ? 'English (LTR)' : 'العربية (RTL)'}
              </Button>
            </div>
          </header>

          <div className="grid grid-cols-1 gap-5 lg:grid-cols-2">
            <Card>
              <CardHeader>
                <CardTitle>{isAr ? 'الأزرار والشارات' : 'Buttons & Status Badges'}</CardTitle>
                <CardDescription>
                  {isAr
                    ? 'أزرار shadcn المكيفة بالهوية الدافئة'
                    : 'shadcn/ui primitives adapted to warm RetailFlow tokens'}
                </CardDescription>
              </CardHeader>
              <CardContent className="space-y-4">
                <div className="flex flex-wrap gap-2">
                  <Button>{isAr ? 'تأكيد الطلب' : 'Confirm Order'}</Button>
                  <Button variant="secondary">{isAr ? 'حفظ المسودة' : 'Save Draft'}</Button>
                  <Button variant="outline">{isAr ? 'معاينة' : 'Preview'}</Button>
                  <Button variant="destructive">{isAr ? 'إلغاء' : 'Cancel'}</Button>
                  <Button disabled>{isAr ? 'غير متاح' : 'Disabled'}</Button>
                </div>
                <Separator />
                <div className="flex flex-wrap gap-2">
                  <Badge variant="success">✓ {isAr ? 'مؤكد' : 'Confirmed'}</Badge>
                  <Badge variant="warning">◐ {isAr ? 'دفع عند الاستلام' : 'COD Pending'}</Badge>
                  <Badge variant="destructive">! {isAr ? 'تعذر التسليم' : 'Failed'}</Badge>
                  <Badge variant="outline">
                    <bdi dir="ltr">RF-2026-1048</bdi>
                  </Badge>
                </div>
              </CardContent>
            </Card>

            <Card>
              <CardHeader>
                <CardTitle>
                  {isAr ? 'سياسة الأرقام اللاتينية (FE-REQ-11)' : 'Latin Digits Policy (FE-REQ-11)'}
                </CardTitle>
                <CardDescription>
                  {isAr
                    ? 'أمثلة مهيأة عبر Intl بنظام latn وإدخال رقمي معياري'
                    : 'Intl latn formatters & boundary-normalized numeric input'}
                </CardDescription>
              </CardHeader>
              <CardContent className="space-y-4">
                <div className="grid grid-cols-2 gap-3 text-sm">
                  <div>
                    <span className="block text-muted-foreground">{isAr ? 'العدد' : 'Count'}</span>
                    <strong id="fmtNumber">{formatNumber(1250, locale)}</strong>
                  </div>
                  <div>
                    <span className="block text-muted-foreground">{isAr ? 'النسبة' : 'Rate'}</span>
                    <strong id="fmtPercent">
                      {formatPercent(0.155, locale, { minimumFractionDigits: 1 })}
                    </strong>
                  </div>
                  <div>
                    <span className="block text-muted-foreground">
                      {isAr ? 'سعر افتراضي (Fixture)' : 'Currency Fixture'}
                    </span>
                    <strong id="fmtCurrency">
                      {formatCurrencyFixture(28.5 * parsedQty, locale, 'JOD', 3)}
                    </strong>
                  </div>
                  <div>
                    <span className="block text-muted-foreground">{isAr ? 'التاريخ' : 'Date'}</span>
                    <strong id="fmtDate">
                      {formatDateTime(sampleDate, locale, {
                        year: 'numeric',
                        month: '2-digit',
                        day: '2-digit',
                      })}
                    </strong>
                  </div>
                </div>
                <Separator />
                <div className="space-y-2">
                  <Label htmlFor="previewQty">
                    {isAr ? 'الكمية (إدخال رقمي بأرقام لاتينية 0-9)' : 'Quantity (Latin digits 0-9)'}
                  </Label>
                  <NumericInput
                    id="previewQty"
                    allowDecimal={false}
                    value={qty}
                    onValueChange={setQty}
                  />
                </div>
                <div className="space-y-2">
                  <Label htmlFor="previewSku">{isAr ? 'رمز SKU' : 'Product SKU'}</Label>
                  <Input
                    id="previewSku"
                    dir="ltr"
                    value={sku}
                    aria-invalid={skuInvalid}
                    onChange={e => setSku(e.target.value)}
                  />
                  {skuInvalid && (
                    <p className="text-xs font-semibold text-destructive">
                      {isAr ? 'يجب أن يبدأ الرمز بـ SKU-' : 'SKU must start with SKU-'}
                    </p>
                  )}
                </div>
              </CardContent>
              <CardFooter className="text-xs text-muted-foreground">
                {isAr
                  ? 'ملاحظة: أرقام العملة أعلاه أمثلة توضيحية بانتظار قرار MinorUnit.'
                  : 'Note: Currency precision above is an illustrative fixture pending MinorUnit DTO decision.'}
              </CardFooter>
            </Card>
          </div>
        </main>
      </div>
    </div>
  )
}

export default DesignSystemPreview
