import { useEffect, useState } from 'react'
import {
  Bell,
  Home,
  Package,
  Settings,
  ShoppingCart,
  Users,
} from 'lucide-react'
import { Dialog } from 'radix-ui'
import {
  MerchantSidebar,
  type MerchantNavItem,
} from '@/features/merchant/components/navigation/MerchantSidebar'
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
  const [reducedMotion, setReducedMotion] = useState(false)
  const [selectedChannel, setSelectedChannel] = useState('storefront')
  const [selectedRow, setSelectedRow] = useState('ORD-1042')
  const [dialogOpen, setDialogOpen] = useState(false)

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
    <div
      className="min-h-screen bg-background p-4 text-foreground sm:p-6"
      data-reduced-motion={reducedMotion ? 'true' : undefined}
    >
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
                id="btnReducedMotion"
                variant="outline"
                size="sm"
                aria-pressed={reducedMotion}
                onClick={() => setReducedMotion(r => !r)}
              >
                {reducedMotion
                  ? isAr
                    ? 'تقليل الحركة: مفعل'
                    : 'Reduced Motion: On'
                  : isAr
                    ? 'تقليل الحركة: إيقاف'
                    : 'Reduced Motion: Off'}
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

          <section id="specularEffectsSection" className="space-y-5">
            <Card interactive>
              <CardHeader>
                <div className="flex flex-wrap items-center justify-between gap-2">
                  <CardTitle>
                    {isAr
                      ? 'نظام التأثيرات الضوئية المشتركة (Specular Effects System)'
                      : 'Shared Specular Effects System'}
                  </CardTitle>
                  <Badge variant="success">
                    {isAr ? '3 مستويات شدة (0 WebGL للمتكرر)' : '3 Intensity Levels (0 WebGL for repeated)'}
                  </Badge>
                </div>
                <CardDescription>
                  {isAr
                    ? 'مقارنة المستوى 1 (خفيف CSS)، المستوى 2 (تفاعلي CSS)، والمستوى 3 (Specular WebGL2 اختياري لأزرار الإجراء الرئيسية).'
                    : 'Comparing Level 1 (Subtle CSS), Level 2 (Interactive CSS), and Level 3 (Opt-in WebGL2 Specular for hero CTAs).'}
                </CardDescription>
              </CardHeader>
              <CardContent className="space-y-6">
                <div className="grid grid-cols-1 gap-4 md:grid-cols-3">
                  <div className="rf-specular-subtle rounded-[var(--radius-control)] border border-border bg-card p-4">
                    <div className="mb-2 flex items-center justify-between gap-2">
                      <span className="text-xs font-semibold text-muted-foreground">
                        {isAr ? 'المستوى 1 — خفيف' : 'Level 1 — Subtle'}
                      </span>
                      <Badge variant="outline">CSS</Badge>
                    </div>
                    <p className="text-sm font-medium">
                      {isAr
                        ? 'للشارات والحقول وصفوف الجداول بدون حركة مستمرة.'
                        : 'For badges, inputs, selects, and table rows with zero motion loops.'}
                    </p>
                  </div>

                  <div className="rf-specular-interactive rounded-[var(--radius-control)] border border-border bg-card p-4">
                    <div className="mb-2 flex items-center justify-between gap-2">
                      <span className="text-xs font-semibold text-muted-foreground">
                        {isAr ? 'المستوى 2 — تفاعلي' : 'Level 2 — Interactive'}
                      </span>
                      <Badge variant="secondary">CSS</Badge>
                    </div>
                    <p className="text-sm font-medium">
                      {isAr
                        ? 'للبطاقات، القائمة الجانبية، الحوارات، والقوائم المنسدلة.'
                        : 'For cards, sidebar items, dialogs, popovers, and active panels.'}
                    </p>
                  </div>

                  <div
                    data-surface="expressive"
                    className="rf-specular-interactive rounded-[var(--radius-control)] border border-border bg-card p-4"
                  >
                    <div className="mb-2 flex items-center justify-between gap-2">
                      <span className="text-xs font-semibold text-muted-foreground">
                        {isAr ? 'المستوى 3 — فائق' : 'Level 3 — Premium Specular'}
                      </span>
                      <Badge>WebGL2</Badge>
                    </div>
                    <p className="text-sm font-medium">
                      {isAr
                        ? 'إضاءة حواف Shader اختيارية لأزرار التأكيد والإجراءات الرئيسية.'
                        : 'Opt-in shader rim light for primary CTAs and key confirmations.'}
                    </p>
                  </div>
                </div>

                <Separator />

                <div className="space-y-3">
                  <h3 className="text-sm font-semibold">
                    {isAr ? 'معالجات الأزرار (Button Effects)' : 'Button Effect Treatments'}
                  </h3>
                  <div className="flex flex-wrap items-center gap-3">
                    <Button
                      id="btnSpecularPrimary"
                      effect="specular"
                      specularProps={{ reducedMotion }}
                    >
                      {isAr ? 'تأكيد الطلب (Specular)' : 'Confirm Order (Specular)'}
                    </Button>
                    <Button
                      id="btnSpecularSecondary"
                      variant="secondary"
                      effect="specular"
                      specularProps={{ reducedMotion }}
                    >
                      {isAr ? 'حفظ المسودة (Specular)' : 'Save Draft (Specular)'}
                    </Button>
                    <Button id="btnSubtleEffect" variant="outline" effect="subtle">
                      {isAr ? 'معالجة خفيفة (Subtle)' : 'Subtle Effect'}
                    </Button>
                    <Button
                      id="btnSpecularDisabled"
                      effect="specular"
                      disabled
                      specularProps={{ reducedMotion }}
                    >
                      {isAr ? 'معطل (Disabled)' : 'Disabled'}
                    </Button>

                    <Dialog.Root open={dialogOpen} onOpenChange={setDialogOpen}>
                      <Dialog.Trigger asChild>
                        <Button id="btnOpenSpecularDialog" variant="outline" effect="subtle">
                          {isAr ? 'فتح حوار تفاعلي' : 'Open Interactive Dialog'}
                        </Button>
                      </Dialog.Trigger>
                      <Dialog.Portal>
                        <Dialog.Overlay className="fixed inset-0 z-50 bg-black/35 backdrop-blur-[2px]" />
                        <Dialog.Content className="rf-specular-interactive fixed top-1/2 left-1/2 z-50 w-[min(92vw,420px)] -translate-x-1/2 -translate-y-1/2 rounded-[var(--radius-card)] border border-border bg-popover p-5 text-popover-foreground shadow-[var(--shadow-ambient)]">
                          <Dialog.Title className="text-base font-bold">
                            {isAr ? 'حوار بسطح تفاعلي' : 'Interactive Specular Dialog'}
                          </Dialog.Title>
                          <Dialog.Description className="mt-1 text-sm text-muted-foreground">
                            {isAr
                              ? 'سطح من المستوى 2 مع حافة ضوئية وإعادة تركيز عبر Escape.'
                              : 'Level 2 surface edge light with Escape focus restoration.'}
                          </Dialog.Description>
                          <div className="mt-4 flex justify-end gap-2">
                            <Dialog.Close asChild>
                              <Button id="btnCloseSpecularDialog" size="sm" variant="outline">
                                {isAr ? 'إغلاق' : 'Close'}
                              </Button>
                            </Dialog.Close>
                          </div>
                        </Dialog.Content>
                      </Dialog.Portal>
                    </Dialog.Root>
                  </div>
                </div>

                <Separator />

                <div className="grid grid-cols-1 gap-4 md:grid-cols-2">
                  <div className="space-y-3">
                    <Label htmlFor="channelSelect">
                      {isAr ? 'قناة البيع (Select)' : 'Sales Channel (Select)'}
                    </Label>
                    <select
                      id="channelSelect"
                      value={selectedChannel}
                      onChange={e => setSelectedChannel(e.target.value)}
                      className="rf-specular-subtle min-h-10 w-full rounded-[var(--radius-control)] border border-input bg-card px-3 py-2 text-sm text-foreground outline-none focus-visible:border-primary"
                    >
                      <option value="storefront">
                        {isAr ? 'المتجر الإلكتروني (01)' : 'Online Storefront (01)'}
                      </option>
                      <option value="pos">
                        {isAr ? 'نقطة البيع (02)' : 'Point of Sale (02)'}
                      </option>
                    </select>

                    <Label htmlFor="orderNoteTextarea">
                      {isAr ? 'ملاحظات الشحن (Textarea)' : 'Shipping Notes (Textarea)'}
                    </Label>
                    <textarea
                      id="orderNoteTextarea"
                      rows={2}
                      defaultValue={isAr ? 'تغليف آمن — طلب رقم 1042' : 'Fragile packaging — Order 1042'}
                      className="rf-specular-subtle w-full rounded-[var(--radius-control)] border border-transparent bg-well px-3 py-2 text-sm text-foreground outline-none focus-visible:border-primary focus-visible:bg-card"
                    />
                  </div>

                  <div className="space-y-2">
                    <span className="block text-sm font-semibold">
                      {isAr ? 'صفوف الجدول التفاعلية (0 WebGL)' : 'Interactive Table Rows (0 WebGL)'}
                    </span>
                    <div className="overflow-hidden rounded-[var(--radius-control)] border border-border bg-card">
                      {[
                        { id: 'ORD-1042', total: 42.5, status: isAr ? 'مؤكد' : 'Confirmed' },
                        { id: 'ORD-1043', total: 18.0, status: isAr ? 'قيد التجهيز' : 'Preparing' },
                        { id: 'ORD-1044', total: 96.25, status: isAr ? 'مكتمل' : 'Completed' },
                      ].map(row => {
                        const isSelected = selectedRow === row.id
                        return (
                          <button
                            key={row.id}
                            type="button"
                            data-selected={isSelected ? 'true' : 'false'}
                            onClick={() => setSelectedRow(row.id)}
                            className="rf-specular-row flex w-full cursor-pointer items-center justify-between border-b border-border px-3 py-2.5 text-start text-sm last:border-b-0"
                          >
                            <span className="font-mono font-semibold">
                              <bdi dir="ltr">{row.id}</bdi>
                            </span>
                            <span>{formatCurrencyFixture(row.total, locale, 'JOD', 3)}</span>
                            <Badge variant={isSelected ? 'default' : 'outline'}>{row.status}</Badge>
                          </button>
                        )
                      })}
                    </div>
                  </div>
                </div>
              </CardContent>
            </Card>
          </section>
        </main>
      </div>
    </div>
  )
}

export default DesignSystemPreview
