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
import { MerchantActiveFilterChips } from '@/features/merchant/components/shared/MerchantActiveFilterChips'
import { MerchantDataTable } from '@/features/merchant/components/shared/MerchantDataTable'
import { MerchantPagination } from '@/features/merchant/components/shared/MerchantPagination'
import { MobileFilterSheet } from '@/features/merchant/components/shared/MobileFilterSheet'
import { AppPreferencesContext } from '@/lib/app-preferences'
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
import {
  Dialog as UiDialog,
  DialogContent as UiDialogContent,
  DialogDescription as UiDialogDescription,
  DialogFooter as UiDialogFooter,
  DialogHeader as UiDialogHeader,
  DialogTitle as UiDialogTitle,
  DialogTrigger as UiDialogTrigger,
} from '@/components/ui/dialog'
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuSeparator,
  DropdownMenuTrigger,
} from '@/components/ui/dropdown-menu'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'
import { NumericInput } from '@/components/ui/numeric-input'
import {
  Select as UiSelect,
  SelectContent as UiSelectContent,
  SelectItem as UiSelectItem,
  SelectTrigger as UiSelectTrigger,
  SelectValue as UiSelectValue,
} from '@/components/ui/select'
import { Separator } from '@/components/ui/separator'
import { Checkbox } from '@/components/ui/checkbox'
import {
  Popover,
  PopoverClose,
  PopoverContent,
  PopoverDescription,
  PopoverTitle,
  PopoverTrigger,
} from '@/components/ui/popover'
import { RadioGroup, RadioGroupItem } from '@/components/ui/radio-group'
import {
  Sheet,
  SheetClose,
  SheetContent,
  SheetDescription,
  SheetFooter,
  SheetHeader,
  SheetTitle,
  SheetTrigger,
  type SheetSide,
} from '@/components/ui/sheet'
import { Switch } from '@/components/ui/switch'
import { Tabs, TabsContent, TabsList, TabsTrigger } from '@/components/ui/tabs'
import {
  Tooltip,
  TooltipContent,
  TooltipProvider,
  TooltipTrigger,
} from '@/components/ui/tooltip'
import {
  Toast,
  ToastClose,
  ToastDescription,
  ToastProvider,
  ToastTitle,
  ToastViewport,
} from '@/components/ui/toast'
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
  const [uiDialogOpen, setUiDialogOpen] = useState(false)
  const [uiSelectValue, setUiSelectValue] = useState('standard')
  const [toasts, setToasts] = useState<Array<{ id: number; title: string; duration?: number; open: boolean }>>([])
  const [nextToastId, setNextToastId] = useState(1)
  const [cbIndeterminate, setCbIndeterminate] = useState<boolean | 'indeterminate'>('indeterminate')
  const [radioMode, setRadioMode] = useState('delivery')
  const [switchActive, setSwitchActive] = useState(true)
  const [sheetSide, setSheetSide] = useState<SheetSide>('end')
  const [sheetOpen, setSheetOpen] = useState(false)
  const [previewFilterSheetOpen, setPreviewFilterSheetOpen] = useState(false)
  const [previewAppliedStatus, setPreviewAppliedStatus] = useState('confirmed')
  const [previewAppliedPayment, setPreviewAppliedPayment] = useState('cod')
  const [previewDraftStatus, setPreviewDraftStatus] = useState('confirmed')
  const [previewDraftPayment, setPreviewDraftPayment] = useState('cod')
  const [previewApplyCount, setPreviewApplyCount] = useState(0)
  const [previewPaginationBp, setPreviewPaginationBp] = useState<'md' | 'lg'>('md')

  const pushToast = (title: string, duration = 4000) => {
    const id = nextToastId
    setNextToastId(prev => prev + 1)
    setToasts(prev => [...prev, { id, title, duration, open: true }])
  }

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

          <section aria-labelledby="overlays-harness-heading" className="space-y-3">
            <Card>
              <CardHeader>
                <CardTitle id="overlays-harness-heading">
                  {isAr ? 'اختبار مكونات الطبقات المشتركة (DEV Only)' : 'Shared Overlays Verification Harness (DEV Only)'}
                </CardTitle>
                <CardDescription>
                  {isAr
                    ? 'معاينة معزولة لمكونات Dialog وSelect وDropdownMenu وToast لاختبار Playwright وإمكانية الوصول.'
                    : 'Isolated harness rendering production Dialog, Select, DropdownMenu, and Toast primitives.'}
                </CardDescription>
              </CardHeader>
              <CardContent className="flex flex-wrap items-center gap-3">
                <UiDialog open={uiDialogOpen} onOpenChange={setUiDialogOpen}>
                  <UiDialogTrigger asChild>
                    <Button id="btnUiDialog" variant="outline">
                      {isAr ? 'فتح Dialog الموحد' : 'Open Shared Dialog'}
                    </Button>
                  </UiDialogTrigger>
                  <UiDialogContent>
                    <UiDialogHeader>
                      <UiDialogTitle>{isAr ? 'حوار مشترك' : 'Shared Dialog'}</UiDialogTitle>
                      <UiDialogDescription>
                        {isAr ? 'يتحقق من التركيز وطبقة العرض والحركة.' : 'Verifies focus, layering, and motion.'}
                      </UiDialogDescription>
                    </UiDialogHeader>
                    <UiDialogFooter showCloseButton />
                  </UiDialogContent>
                </UiDialog>

                <UiSelect value={uiSelectValue} onValueChange={setUiSelectValue}>
                  <UiSelectTrigger id="btnUiSelect" aria-label={isAr ? 'اختيار خطة التوصيل' : 'Select delivery option'} className="w-52">
                    <UiSelectValue />
                  </UiSelectTrigger>
                  <UiSelectContent>
                    <UiSelectItem value="standard">{isAr ? 'توصيل قياسي' : 'Standard Delivery'}</UiSelectItem>
                    <UiSelectItem value="express">{isAr ? 'توصيل سريع' : 'Express Delivery'}</UiSelectItem>
                    <UiSelectItem value="pickup">{isAr ? 'استلام من المتجر' : 'Store Pickup'}</UiSelectItem>
                  </UiSelectContent>
                </UiSelect>

                <DropdownMenu>
                  <DropdownMenuTrigger asChild>
                    <Button id="btnUiDropdown" variant="outline">
                      {isAr ? 'فتح قائمة الإجراءات' : 'Open Action Menu'}
                    </Button>
                  </DropdownMenuTrigger>
                  <DropdownMenuContent>
                    <DropdownMenuItem>{isAr ? 'عرض التفاصيل' : 'View details'}</DropdownMenuItem>
                    <DropdownMenuItem>{isAr ? 'نسخ الرابط' : 'Copy link'}</DropdownMenuItem>
                    <DropdownMenuSeparator />
                    <DropdownMenuItem variant="destructive">{isAr ? 'حذف العنصر' : 'Delete item'}</DropdownMenuItem>
                  </DropdownMenuContent>
                </DropdownMenu>

                <Button
                  id="btnPushToast"
                  variant="secondary"
                  onClick={() => pushToast(isAr ? `إشعار تجريبي #${nextToastId}` : `Test notification #${nextToastId}`, 1200)}
                >
                  {isAr ? 'إظهار إشعار (Auto)' : 'Show Auto-Dismiss Toast'}
                </Button>

                <Button
                  id="btnPushStickyToast"
                  variant="outline"
                  onClick={() => pushToast(isAr ? `إشعار يدوي #${nextToastId}` : `Manual notification #${nextToastId}`, 60000)}
                >
                  {isAr ? 'إظهار إشعار (Manual)' : 'Show Manual Toast'}
                </Button>
              </CardContent>
            </Card>
          </section>

          <section aria-labelledby="tooltip-tabs-harness-heading" className="space-y-3">
            <Card>
              <CardHeader>
                <CardTitle id="tooltip-tabs-harness-heading">
                  {isAr ? 'مكونات Tooltip وTabs المشتركة (DEV Only)' : 'Shared Tooltip & Tabs Showcase (DEV Only)'}
                </CardTitle>
                <CardDescription>
                  {isAr
                    ? 'معاينة الحالات المحددة والمعطلة والتنقل بلوحة المفاتيح واتجاه RTL.'
                    : 'Showcases selected, disabled, keyboard navigation, and RTL states.'}
                </CardDescription>
              </CardHeader>
              <CardContent className="space-y-5">
                <TooltipProvider delayDuration={0}>
                  <div className="flex flex-wrap items-center gap-3">
                    <Tooltip>
                      <TooltipTrigger asChild>
                        <Button id="btnUiTooltip" variant="outline">
                          {isAr ? 'مرر أو ركز للتلميح' : 'Hover or focus for tooltip'}
                        </Button>
                      </TooltipTrigger>
                      <TooltipContent side={isAr ? 'left' : 'right'}>
                        {isAr ? 'تلميح مشترك باستخدام رمز z-overlay.' : 'Shared tooltip using z-overlay token.'}
                      </TooltipContent>
                    </Tooltip>
                  </div>
                </TooltipProvider>

                <Tabs defaultValue="overview" className="w-full">
                  <TabsList aria-label={isAr ? 'أقسام العرض التجريبي' : 'Preview sections'}>
                    <TabsTrigger value="overview">{isAr ? 'نظرة عامة' : 'Overview'}</TabsTrigger>
                    <TabsTrigger value="activity">{isAr ? 'النشاط' : 'Activity'}</TabsTrigger>
                    <TabsTrigger value="disabled" disabled>
                      {isAr ? 'معطل' : 'Disabled'}
                    </TabsTrigger>
                  </TabsList>
                  <TabsContent value="overview" className="rounded-[var(--radius-control)] border border-border bg-card p-3 text-sm">
                    {isAr ? 'محتوى تبويب النظرة العامة.' : 'Overview tab panel content.'}
                  </TabsContent>
                  <TabsContent value="activity" className="rounded-[var(--radius-control)] border border-border bg-card p-3 text-sm">
                    {isAr ? 'محتوى تبويب النشاط.' : 'Activity tab panel content.'}
                  </TabsContent>
                </Tabs>
              </CardContent>
            </Card>
          </section>

          <section aria-labelledby="form-controls-harness-heading" className="space-y-3">
            <Card>
              <CardHeader>
                <CardTitle id="form-controls-harness-heading">
                  {isAr ? 'مكونات Checkbox وRadioGroup وSwitch (DEV Only)' : 'Shared Checkbox, RadioGroup & Switch (DEV Only)'}
                </CardTitle>
                <CardDescription>
                  {isAr
                    ? 'معاينة الحالات العادية والمحددة جزئياً والمعطلة والتنقل بلوحة المفاتيح واتجاه RTL.'
                    : 'Showcases checked, indeterminate, disabled, keyboard navigation, and RTL states.'}
                </CardDescription>
              </CardHeader>
              <CardContent className="grid gap-6 md:grid-cols-3">
                <div className="space-y-2.5">
                  <div className="flex items-center gap-2">
                    <Checkbox id="devCbUnchecked" defaultChecked={false} />
                    <Label htmlFor="devCbUnchecked">{isAr ? 'غير محدد' : 'Unchecked'}</Label>
                  </div>
                  <div className="flex items-center gap-2">
                    <Checkbox id="devCbChecked" defaultChecked />
                    <Label htmlFor="devCbChecked">{isAr ? 'محدد' : 'Checked'}</Label>
                  </div>
                  <div className="flex items-center gap-2">
                    <Checkbox id="devCbIndeterminate" checked={cbIndeterminate} onCheckedChange={setCbIndeterminate} />
                    <Label htmlFor="devCbIndeterminate">{isAr ? 'محدد جزئياً' : 'Indeterminate'}</Label>
                  </div>
                  <div className="flex items-center gap-2">
                    <Checkbox id="devCbDisabled" disabled defaultChecked />
                    <Label htmlFor="devCbDisabled">{isAr ? 'معطل' : 'Disabled'}</Label>
                  </div>
                </div>

                <div className="space-y-3">
                  <RadioGroup value={radioMode} onValueChange={setRadioMode} orientation="horizontal" aria-label={isAr ? 'طريقة التنفيذ' : 'Fulfillment mode'}>
                    <div className="flex items-center gap-2">
                      <RadioGroupItem id="devRdDelivery" value="delivery" />
                      <Label htmlFor="devRdDelivery">{isAr ? 'توصيل' : 'Delivery'}</Label>
                    </div>
                    <div className="flex items-center gap-2">
                      <RadioGroupItem id="devRdPickup" value="pickup" />
                      <Label htmlFor="devRdPickup">{isAr ? 'استلام' : 'Pickup'}</Label>
                    </div>
                    <div className="flex items-center gap-2">
                      <RadioGroupItem id="devRdDisabled" value="none" disabled />
                      <Label htmlFor="devRdDisabled">{isAr ? 'معطل' : 'Disabled'}</Label>
                    </div>
                  </RadioGroup>
                </div>

                <div className="space-y-2.5">
                  <div className="flex items-center gap-2">
                    <Switch id="devSwOn" checked={switchActive} onCheckedChange={setSwitchActive} />
                    <Label htmlFor="devSwOn">{isAr ? 'مفعل' : 'Enabled'}</Label>
                  </div>
                  <div className="flex items-center gap-2">
                    <Switch id="devSwOff" defaultChecked={false} />
                    <Label htmlFor="devSwOff">{isAr ? 'متوقف' : 'Off'}</Label>
                  </div>
                  <div className="flex items-center gap-2">
                    <Switch id="devSwDisabled" disabled defaultChecked />
                    <Label htmlFor="devSwDisabled">{isAr ? 'معطل' : 'Disabled'}</Label>
                  </div>
                </div>
              </CardContent>
            </Card>
          </section>

          <section aria-labelledby="popover-sheet-harness-heading" className="space-y-3">
            <Card>
              <CardHeader>
                <CardTitle id="popover-sheet-harness-heading">
                  {isAr ? 'مكونات Popover وSheet المشتركة (DEV Only)' : 'Shared Popover & Sheet Showcase (DEV Only)'}
                </CardTitle>
                <CardDescription>
                  {isAr
                    ? 'معاينة التموضع المنطقي في RTL والـ Popover المتداخل داخل Sheet والتمرير الداخلي.'
                    : 'Showcases logical RTL placement, scrollable Sheet, and nested Popover overlay.'}
                </CardDescription>
              </CardHeader>
              <CardContent className="flex flex-wrap items-center gap-3">
                <Popover>
                  <PopoverTrigger asChild>
                    <Button id="btnUiPopover" variant="outline">
                      {isAr ? 'فتح Popover' : 'Open Popover'}
                    </Button>
                  </PopoverTrigger>
                  <PopoverContent>
                    <PopoverTitle>{isAr ? 'إعداد سريع' : 'Quick setting'}</PopoverTitle>
                    <PopoverDescription className="mt-1">
                      {isAr ? 'محتوى تفاعلي مثبت على الزر.' : 'Contextual content anchored to trigger.'}
                    </PopoverDescription>
                    <div className="mt-3 flex justify-end">
                      <PopoverClose asChild>
                        <Button id="btnClosePopover" size="sm" variant="outline">
                          {isAr ? 'تم' : 'Done'}
                        </Button>
                      </PopoverClose>
                    </div>
                  </PopoverContent>
                </Popover>

                <Sheet open={sheetOpen} onOpenChange={setSheetOpen}>
                  <div className="flex flex-wrap items-center gap-2">
                    {(['start', 'end', 'top', 'bottom'] as const).map(side => (
                      <SheetTrigger asChild key={side}>
                        <Button
                          id={`btnSheet-${side}`}
                          variant={sheetSide === side ? 'default' : 'outline'}
                          size="sm"
                          onClick={() => setSheetSide(side)}
                        >
                          {isAr ? `فتح Sheet (${side})` : `Open Sheet (${side})`}
                        </Button>
                      </SheetTrigger>
                    ))}
                  </div>
                  <SheetContent side={sheetSide}>
                    <SheetHeader>
                      <SheetTitle>{isAr ? 'لوحة جانبية مشتركة' : 'Shared Sheet Drawer'}</SheetTitle>
                      <SheetDescription>
                        {isAr ? `تموضع منطقي: ${sheetSide}` : `Logical placement: ${sheetSide}`}
                      </SheetDescription>
                    </SheetHeader>
                    <div className="min-h-0 flex-1 space-y-3 overflow-y-auto py-2">
                      <Popover>
                        <PopoverTrigger asChild>
                          <Button id="btnNestedPopover" variant="outline" size="sm">
                            {isAr ? 'فتح Popover متداخل' : 'Open Nested Popover'}
                          </Button>
                        </PopoverTrigger>
                        <PopoverContent>
                          <PopoverTitle>{isAr ? 'عنصر متداخل' : 'Nested Popover'}</PopoverTitle>
                          <PopoverDescription className="mt-1">
                            {isAr ? 'اضغط Escape لإغلاق هذه الطبقة أولاً.' : 'Press Escape to close this layer first.'}
                          </PopoverDescription>
                        </PopoverContent>
                      </Popover>
                      {Array.from({ length: 12 }).map((_, idx) => (
                        <div key={idx} className="rounded-[var(--radius-control)] border border-border bg-well/50 p-3 text-xs">
                          {isAr ? `عنصر تمرير رقم ${idx + 1}` : `Scrollable item ${idx + 1}`}
                        </div>
                      ))}
                    </div>
                    <SheetFooter className="border-t border-border pt-3">
                      <SheetClose asChild>
                        <Button id="btnCloseSheet" variant="outline">
                          {isAr ? 'إغلاق' : 'Close'}
                        </Button>
                      </SheetClose>
                    </SheetFooter>
                  </SheetContent>
                </Sheet>
              </CardContent>
            </Card>
          </section>

          <section id="filterChipsAndSheetHarness" className="space-y-4">
            <Card>
              <CardHeader>
                <CardTitle id="filter-harness-heading">
                  {isAr ? 'اختبار فلاتر الموبايل والشارات النشطة' : 'Mobile Filter Sheet & Active Chips Harness'}
                </CardTitle>
              </CardHeader>
              <CardContent className="space-y-3">
                <AppPreferencesContext.Provider
                  value={{
                    lang,
                    toggleLang: () => setLang(prev => (prev === 'ar' ? 'en' : 'ar')),
                    density,
                    toggleDensity: () => setDensity(prev => (prev === 'sculpted' ? 'editorial' : 'sculpted')),
                    isAr,
                    locale,
                  }}
                >
                  <div className="flex flex-wrap items-center gap-2">
                    <Button
                      id="btnOpenMobileFilterHarness"
                      type="button"
                      variant="outline"
                      onClick={() => {
                        setPreviewDraftStatus(previewAppliedStatus)
                        setPreviewDraftPayment(previewAppliedPayment)
                        setPreviewFilterSheetOpen(true)
                      }}
                    >
                      {isAr ? 'الفلاتر' : 'Filter Harness'}
                    </Button>
                    <Button
                      id="btnRestoreHarnessChips"
                      type="button"
                      variant="ghost"
                      size="sm"
                      onClick={() => {
                        setPreviewAppliedStatus('confirmed')
                        setPreviewAppliedPayment('cod')
                      }}
                    >
                      {isAr ? 'استعادة الشارات' : 'Restore chips'}
                    </Button>
                    <span id="harnessApplyCount" className="text-xs tabular-nums">
                      {previewApplyCount}
                    </span>
                  </div>

                  <MerchantActiveFilterChips
                    chips={[
                      ...(previewAppliedStatus !== 'all'
                        ? [
                            {
                              key: 'status',
                              label: isAr ? 'الحالة' : 'Status',
                              value: isAr ? 'مؤكد' : 'Confirmed',
                              onRemove: () => setPreviewAppliedStatus('all'),
                            },
                          ]
                        : []),
                      ...(previewAppliedPayment !== 'all'
                        ? [
                            {
                              key: 'payment',
                              label: isAr ? 'الدفع' : 'Payment',
                              value: isAr ? 'COD' : 'COD',
                              onRemove: () => setPreviewAppliedPayment('all'),
                            },
                          ]
                        : []),
                    ]}
                    onClearAll={() => {
                      setPreviewAppliedStatus('all')
                      setPreviewAppliedPayment('all')
                    }}
                  />

                  <MobileFilterSheet
                    open={previewFilterSheetOpen}
                    onOpenChange={nextOpen => {
                      if (nextOpen) {
                        setPreviewDraftStatus(previewAppliedStatus)
                        setPreviewDraftPayment(previewAppliedPayment)
                      }
                      setPreviewFilterSheetOpen(nextOpen)
                    }}
                    title={isAr ? 'تصفية الطلبات' : 'Filter Orders'}
                    applyLabel={isAr ? 'تطبيق' : 'Apply'}
                    resetLabel={isAr ? 'إعادة ضبط' : 'Reset'}
                    closeOnReset={false}
                    onReset={() => {
                      setPreviewDraftStatus('all')
                      setPreviewDraftPayment('all')
                    }}
                    onApply={() => {
                      setPreviewAppliedStatus(previewDraftStatus)
                      setPreviewAppliedPayment(previewDraftPayment)
                      setPreviewApplyCount(c => c + 1)
                    }}
                  >
                    <div className="space-y-3">
                      <select
                        id="harnessMobileStatus"
                        aria-label={isAr ? 'حالة الطلب' : 'Order status'}
                        value={previewDraftStatus}
                        onChange={e => setPreviewDraftStatus(e.target.value)}
                        className="h-11 w-full rounded-[var(--radius-control)] border border-input bg-background px-3 text-xs"
                      >
                        <option value="all">{isAr ? 'الكل' : 'All'}</option>
                        <option value="confirmed">{isAr ? 'مؤكد' : 'Confirmed'}</option>
                        <option value="cancelled">{isAr ? 'ملغي' : 'Cancelled'}</option>
                      </select>
                      <select
                        id="harnessMobilePayment"
                        aria-label={isAr ? 'حالة الدفع' : 'Payment status'}
                        value={previewDraftPayment}
                        onChange={e => setPreviewDraftPayment(e.target.value)}
                        className="h-11 w-full rounded-[var(--radius-control)] border border-input bg-background px-3 text-xs"
                      >
                        <option value="all">{isAr ? 'الكل' : 'All'}</option>
                        <option value="cod">COD</option>
                      </select>
                    </div>
                  </MobileFilterSheet>

                  <div className="space-y-4 border-t border-border pt-4" id="paginationAndScrollHarness">
                    <div className="flex items-center gap-2">
                      <Button
                        id="btnTogglePaginationBp"
                        type="button"
                        size="sm"
                        variant="outline"
                        onClick={() => setPreviewPaginationBp(prev => (prev === 'md' ? 'lg' : 'md'))}
                      >
                        {`bp:${previewPaginationBp}`}
                      </Button>
                    </div>
                    <div id="harnessPaginationActive">
                      <MerchantPagination
                        page={2}
                        totalPages={5}
                        totalCount={100}
                        compactBreakpoint={previewPaginationBp}
                        onPageChange={() => {}}
                      />
                    </div>
                    <div id="harnessWideTable">
                      <MerchantDataTable
                        desktopTable={
                          <table className="w-[1100px] text-xs">
                            <caption className="sr-only">{isAr ? 'جدول عريض' : 'Wide overflow table'}</caption>
                            <thead>
                              <tr>
                                <th className="p-2 text-start">Col 1</th>
                                <th className="p-2 text-start">Col 2</th>
                                <th className="p-2 text-start">Col 3</th>
                                <th className="p-2 text-start">Col 4</th>
                                <th className="p-2 text-start">Col 5</th>
                              </tr>
                            </thead>
                            <tbody>
                              <tr>
                                <td className="p-2">A1</td>
                                <td className="p-2">B1</td>
                                <td className="p-2">C1</td>
                                <td className="p-2">D1</td>
                                <td className="p-2">E1</td>
                              </tr>
                            </tbody>
                          </table>
                        }
                      />
                    </div>
                    <div id="harnessFitTable">
                      <MerchantDataTable
                        desktopTable={
                          <table className="w-full text-xs">
                            <caption className="sr-only">{isAr ? 'جدول مناسب' : 'Fitting table'}</caption>
                            <tbody>
                              <tr>
                                <td className="p-2">Fit A</td>
                                <td className="p-2">Fit B</td>
                              </tr>
                            </tbody>
                          </table>
                        }
                      />
                    </div>
                  </div>
                </AppPreferencesContext.Provider>
              </CardContent>
            </Card>
          </section>
        </main>
      </div>
      <ToastProvider swipeDirection="right">
        {toasts.map(item => (
          <Toast
            key={item.id}
            open={item.open}
            duration={item.duration}
            onOpenChange={open => {
              if (!open) {
                setToasts(prev =>
                  prev.map(t => (t.id === item.id ? { ...t, open: false } : t))
                )
              }
            }}
          >
            <div className="grid gap-1">
              <ToastTitle>{item.title}</ToastTitle>
              <ToastDescription>
                {isAr ? 'تم التحقق من دورة حياة الإشعار.' : 'Toast lifecycle verification item.'}
              </ToastDescription>
            </div>
            <ToastClose />
          </Toast>
        ))}
        <ToastViewport />
      </ToastProvider>
    </div>
  )
}

export default DesignSystemPreview
