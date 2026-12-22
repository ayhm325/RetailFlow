import { useState } from 'react'
import MagicBento, { type MagicBentoItem } from '@/components/effects/MagicBento'

const INITIAL_ITEMS: MagicBentoItem[] = [
  {
    id: 'orders',
    label: 'العمليات اليومية',
    title: 'طابور تنفيذ الطلبات',
    description: '4 طلبات دفع عند الاستلام بانتظار التجهيز والشحن في عمّان.',
    visual: 'dashboard',
    colSpan: 2,
    rowSpan: 1,
  },
  {
    id: 'catalog',
    label: 'الكتالوج',
    title: 'إبريق فخار مأدبا',
    description: 'SKU-CLY-01 • 28.50 د.أ • متوفر 14 وحدة.',
    visual: 'analytics',
    colSpan: 1,
    rowSpan: 1,
  },
  {
    id: 'cod',
    label: 'التحصيل',
    title: 'الدفع عند الاستلام (COD)',
    description: 'حجز ذري للمخزون مع تتبع محاولات التسليم.',
    visual: 'automation',
    colSpan: 1,
    rowSpan: 1,
  },
  {
    id: 'security',
    label: 'العزل والأمان',
    title: 'عزل المتاجر والصلاحيات',
    description: 'حماية جلسات المتصفح وعزل بيانات كل متجر.',
    visual: 'security',
    colSpan: 2,
    rowSpan: 1,
  },
]

export function MagicBentoPreview() {
  const [items, setItems] = useState<MagicBentoItem[]>(INITIAL_ITEMS)
  const [mounted, setMounted] = useState(true)
  const [clicks, setClicks] = useState(0)
  const [lastClicked, setLastClicked] = useState<string>('')

  const addItem = () => {
    setItems(prev => [
      ...prev,
      {
        id: `extra-${prev.length + 1}`,
        label: 'مخزون',
        title: `صنف تجريبي ${prev.length + 1}`,
        description: 'عنصر ديناميكي للتحقق من تحديث الشبكة والمراجع.',
        visual: 'integration',
      },
    ])
  }

  const removeItem = () => {
    setItems(prev => (prev.length > 1 ? prev.slice(0, -1) : prev))
  }

  return (
    <main className="min-h-screen bg-stone-200 text-stone-900 p-6">
      <div className="max-w-5xl mx-auto space-y-5">
        <header className="flex flex-wrap items-center justify-between gap-3">
          <div>
            <p className="text-xs font-semibold uppercase tracking-wide text-stone-600">
              Isolated Runtime Preview
            </p>
            <h1 className="text-xl font-bold">
              MagicBento — معاينة معزولة
            </h1>
          </div>
          <div className="flex flex-wrap items-center gap-2">
            <button
              id="btnAddItem"
              type="button"
              onClick={addItem}
              className="px-3 py-1.5 rounded bg-stone-800 text-stone-50 text-sm font-medium cursor-pointer"
            >
              + إضافة بطاقة ({items.length})
            </button>
            <button
              id="btnRemoveItem"
              type="button"
              onClick={removeItem}
              className="px-3 py-1.5 rounded border border-stone-500 text-sm font-medium cursor-pointer"
            >
              - إزالة بطاقة
            </button>
            <button
              id="btnToggleMount"
              type="button"
              onClick={() => setMounted(m => !m)}
              className="px-3 py-1.5 rounded border border-stone-500 text-sm font-medium cursor-pointer"
            >
              {mounted ? 'إلغاء التحميل (Unmount)' : 'إعادة التحميل (Mount)'}
            </button>
          </div>
        </header>

        <p id="clickStatus" className="text-sm text-stone-700">
          عدد النقرات: {clicks} {lastClicked ? `• آخر بطاقة: ${lastClicked}` : ''}
        </p>

        {mounted && (
          <MagicBento
            items={items}
            columns={3}
            rowHeight={190}
            gap={14}
            radius={14}
            theme="light"
            glowColor="184, 74, 39"
            enableTilt
            enableMagnetism
            enableStars={false}
            clickEffect
            onItemClick={item => {
              setClicks(c => c + 1)
              setLastClicked(item.title ?? '')
            }}
          />
        )}
      </div>
    </main>
  )
}

export default MagicBentoPreview
