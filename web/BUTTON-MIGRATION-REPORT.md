# Button Migration Report — RetailFlow Specular System

**تاريخ التنفيذ:** 10 ديسمبر 2026  
**المصدر المركزي:** `src/components/ui/button.tsx`  
**Rendering engine:** `src/components/SpecularButton.tsx`

تمت محاولة استخدام shadcn CLI للأمر المطلوب، لكن العملية انتهت بمهلة انتظار بسبب تعذر الوصول إلى npm registry في هذه البيئة. المكون كان موجودًا مسبقًا داخل `src/components`، لذا تم تحديثه يدويًا دون تعديل Dependencies أو Lockfile.

## 1. Source inventory

Static scan of non-test source files found:

| Pattern | Count |
|---|---:|
| Shared `<Button>` opening tokens | 246 |
| Native `<button>` opening tokens | 86 |

من عناصر native button يظهر زر التنفيذ الأساسي داخل `SpecularButton`، والباقي custom markup داخل ميزات مثل Header وTabs وFilters وPassword visibility وFooter controls. هذه أعداد source token وليست عدد الأزرار الفعلية في كل صفحة عند runtime.

## 2. Canonical architecture

- Shared application usage: `Button` من `@/components/ui/button`.
- Effect engine: `SpecularButton`.
- Variant source: `buttonVariants` في `src/components/ui/variants.ts`.
- Specular CSS: `src/styles/specular.css`.

الـ default لـ `Button` هو `effect="specular"`. ويدعم variants:

- `default` / Primary.
- `secondary`.
- `outline`.
- `ghost`.
- `destructive`.
- `success`.
- `link` كـ text action مع subtle highlight بدل surface fill.

الأحجام: `default`, `sm`, `lg`, `icon`.

## 3. Specular modes and GPU policy

| الفئة | الوضع | WebGL2 context |
|---|---|---:|
| Primary Large shared button | Full Specular WebGL by default | واحد لكل زر ظاهر/مركب |
| Primary default/medium | CSS Specular fallback | صفر |
| Secondary / Outline / Ghost / Destructive / Success | CSS Specular fallback | صفر افتراضيًا |
| Icon buttons / dense table actions | CSS Specular fallback | صفر افتراضيًا |
| Link/text action | CSS subtle | صفر |
| Raw native `<button>` controls | CSS global edge/hover/focus | صفر |
| Standalone `SpecularButton` | WebGL2 by default; use `webgl={false}` for CSS-only | واحد لكل instance |

الهدف هو عدم تخصيص WebGL context لكل زر في Product Grid أو Merchant tables. يمكن تفعيل WebGL لزر معين من خلال:

```tsx
<Button
  size="lg"
  specularProps={ webgl: true, followMouse: true }
>
  Continue
</Button>
```

أما تخصيص `webgl={false}` فيجعل `SpecularButton` يستخدم CSS fallback دون إنشاء canvas/context.

## 4. Interaction contracts preserved

- `onClick` وdisabled state.
- HTML `type` (`button` / `submit` / `reset`).
- الافتراضي داخل form يبقى submit عندما لا يوجد `type` ممرّر.
- إذا كان `asChild` يستخدم child native button يحمل `type` صريحًا، يتم الحفاظ على قيمته.
- `name`, `value`, `form`, `autoFocus`، والـ remaining HTML props.
- `aria-*`, `title`, `data-*`, `className`, `style`.
- `ref` forwarding.
- `asChild` عبر Radix Slot.
- anchor children تبقى links ولا تحصل على `type` غير صالح.
- disabled anchor child يحصل على `aria-disabled` و`tabIndex=-1` ويتم منع event callback.

## 5. WebGL implementation review

`SpecularButton` يحافظ على shader-driven rim effect، مع مراجعة الموارد ودورة الحياة:

- WebGL2 context creation/fallback.
- Shader compile/link failure cleanup.
- Buffer/VAO/Program lifecycle.
- ResizeObserver وIntersectionObserver عند توفرهما.
- Pointer listeners وmedia query change listeners.
- `requestAnimationFrame` يبدأ عند الحاجة ويتوقف عند الاستقرار/الخروج من viewport.
- `webglcontextlost` يوقف الرسم ويفعّل CSS fallback.
- `webglcontextrestored` يعيد إنشاء الموارد عندما ينجح.
- cleanup يفصل observers/listeners ويحذف GPU objects، ويؤجل context loss إلى ما بعد DOM commit حتى لا يكسر StrictMode effect replay.
- Reduced Motion يوقف الحركة ويترك التأثير ثابتًا.
- Canvas غير تفاعلي ولا يحجب pointer events.

## 6. Fallback and accessibility

في حال WebGL2 غير مدعوم أو فشل shader/resource creation، يظل عنصر HTML فعالًا ويعرض CSS fallback. دعم keyboard وfocus visible وnative disabled semantics محفوظ. `aria-hidden="true"` على Canvas يمنع تقديمه كمحتوى لقارئ الشاشة.

## 7. Regression tests added/updated

تم تحديث `src/components/SpecularButton.test.tsx` لتغطي:

- Default shared Button CSS mode دون تخصيص WebGL للعمليات الاعتيادية.
- الحفاظ على `asChild`, refs, type, className, style, data attributes.
- Disabled native button وعدم تنفيذ click.
- Disabled anchor child ومنع handler على الابن والأب.
- `webgl={false}` دون إنشاء canvas أو استدعاء `getContext`.
- cleanup عند فشل shader/VAO.
- context lost/restored.
- StrictMode lifecycle.
- حفظ child button type في كل من `Button asChild` و`SpecularButton asChild`، بما في ذلك `button` و`reset` و`submit`.
- الحفاظ على semantic `success` variant داخل shared Button API.
- تحويل `effect="default"` إلى CSS specular subtle mode.

**لم يتم تشغيل Vitest بعد هذه التعديلات** لأن dependencies لم يتم تثبيتها في بيئة التنفيذ. راجع `FRONTEND-TEST-RESULTS.md`.

## 8. Remaining validation

- تشغيل Vitest على Node المدعوم.
- تشغيل Playwright على صفحات حقيقية مع Backend test data.
- فحص WebGL2 على Browser يدعمه وآخر يعطله.
- اختبار كثافة الأزرار في Product Grids وMerchant/Platform tables مع Browser Performance/Graphics profiling.
- التأكد من التباين وvisual hierarchy في كل Theme وRTL/LTR.

## 9. Post-delivery lint finding

كشف أول تشغيل محلي للمستخدم مخالفة `react-hooks/set-state-in-effect` في الفرع الذي يعالج `webgl=false`. عولجت بإزالة تحديث الحالة المتزامن غير الضروري واشتقاق fallback من prop `webgl` مع الاحتفاظ بحالة فشل تهيئة WebGL الفعلية. لم تتم إعادة ESLint بعد هذا التعديل في بيئة إنشاء الحزمة؛ يلزم تأكيد النتيجة بتشغيل `npm run lint` محليًا.
