# RetailFlow — Frontend Professional Maintenance Report

**تاريخ التحديث:** 10 ديسمبر 2026  
**النطاق:** مجلد `web/` فقط  
**المصدر:** `web-footer-language-fixed(1).zip`  
**مبدأ التنفيذ:** الحفاظ على المنتج والوظائف والهوية الحالية، ومعالجة العيوب المثبتة دون إعادة بناء غير مبررة.

## 1. الملخص التنفيذي

استلمت نسخة Frontend مكتملة نسبيًا، وليست مشروعًا يحتاج إلى إنشاء جديد. الحزمة كانت تحتوي مسبقًا على React SPA، وRouting، وAPI client، وStorefront وMerchant وPlatform pages، ومكونات مشتركة، واختبارات Unit وPlaywright، إضافة إلى معالجة سابقة لـ App Shell وFooter وCheckout/LTR/RTL.

نفّذت في هذه الجولة صيانة مركّزة على نظام الأزرار والتأثيرات مع الحفاظ على بقية المشروع:

- جعل `src/components/ui/button.tsx` نقطة الدخول الموحدة لجميع استخدامات `Button`.
- توجيه الـ default button إلى `SpecularButton`، مع الحفاظ على variants والـ sizing والـ props الأصلية.
- إضافة `success` كـ semantic variant دون تحويل أزرار Destructive أو Outline أو Ghost إلى Primary.
- اعتماد CSS Specular fallback للأزرار الكثيفة، والأيقونية، وأزرار الجداول والعمليات السريعة، بدل إنشاء WebGL context لكل زر.
- قصر WebGL2 التلقائي داخل shared `Button` على Primary بحجم Large، مع إمكانية تفعيله لزر آخر عبر `specularProps.webgl`. المكون المستقل `SpecularButton` يحتفظ بـ WebGL2 افتراضيًا ويمكن تعطيله عبر `webgl={false}`.
- تحسين سلوك `asChild` للزر المعطّل، وحفظ نوع الزر الابن `type="button"`، وحفظ الدلالات الأصلية للروابط.
- إضافة Regression tests للحالات الجديدة.
- لم يتم تغيير Backend API contracts أو Authentication أو CSRF أو Tenant behavior.

**حالة التسليم:** تم إعداد مصدر المشروع والحزمة والتقارير. جرت محاولة تشغيل `npx shadcn@latest add @react-bits/SpecularButton-TS-TW` لكنها انتهت بمهلة انتظار ضمن بيئة npm غير المتصلة؛ كان `SpecularButton` موجودًا أصلًا في المشروع، لذلك جرى دمج/تحديث الكود الموجود مباشرة دون إضافة Dependency. توجد قيود تحقق موضحة في هذا التقرير؛ لم أتمكن من تشغيل `npm ci` أو Typecheck/Lint/Vitest/Production Build في هذه البيئة بسبب إصدار Node غير المدعوم وعدم توفر اتصال npm registry.

## 2. بنية المشروع كما استلمتها

المشروع يستخدم:

| التقنية | النسخة/الحالة المكتشفة |
|---|---|
| React | `^19.3.1` |
| TypeScript | `^5.9.3` |
| Vite | `^8.4.0` |
| Tailwind CSS | `^4.3.5` |
| Radix | `radix-ui ^1.8.2` |
| Package manager | npm مع `package-lock.json` |
| Node target | `.nvmrc = 24.22.1`، و`engines = ^22.22.2 || ^24.15.0 || >=26.0.0` |

الهيكل المعماري الموجود:

- `src/app`: App Shell وSPA Router.
- `src/api`: HTTP client وDTOs/Contracts وAPI services.
- `src/components`: مكونات UI ومكونات Features وStorefront وMerchant.
- `src/pages`: صفحات Customer وMerchant وPlatform.
- `src/state`: state وtenant-scoped browser storage.
- `src/lib`: helpers وformatting وlocalization وpreferences.
- `src/styles`: design tokens وglobal styles وtheme overrides.
- `public`: logos وicons وNexaCore image assets.
- `e2e`: Playwright scenarios.
- `docs`: وثائق التصميم والتكامل.

## 3. تغييرات هذه الجولة

### 3.1 نظام الأزرار

**قبل التعديل:** كان `Button` الافتراضي يستخدم مسار styling تقليدي، بينما Specular effect يعتمد على اختيار `effect="specular"` صراحة في بعض مواضع المشروع. كانت توجد أيضًا native `<button>` elements مباشرة داخل المكونات، ولكل منها styling وevent contract خاص.

**بعد التعديل:**

- أصبح `effect="specular"` هو الوضع الافتراضي للـ shared `Button`.
- الـ shared button يستدعي `SpecularButton` ويستمد ألوانه من CSS design tokens.
- `default`, `secondary`, `outline`, `ghost`, `destructive`, `success` لها presets منفصلة.
- `link` action يبقى text-like عبر CSS subtle treatment، ولا يتحول إلى surface button ثقيل.
- `effect="default"` يتحول إلى CSS subtle effect حتى لا ينشئ استثناء بلا Specular visual treatment.
- جميع native buttons المخصصة تحصل على edge/hover/focus CSS treatment عبر selector عام منخفض specificity، دون تغيير DOM أو handlers.

### 3.2 إدارة WebGL

تأثير WebGL في `SpecularButton` قائم على WebGL2، ويمتلك Canvas/Context وObservers وAnimation Frame lifecycle. إن إنشاء Context مستقل لكل زر ضمن Product Grid أو Data Table غير مناسب. لذلك أصبحت السياسة:

- WebGL الكامل تلقائيًا فقط للـ Primary Large buttons ضمن `Button`.
- CSS fallback لجميع الأحجام والـ variants الأخرى، بما فيها icon buttons والـ dense actions.
- يمكن لزر محدد طلب WebGL عبر `specularProps={ webgl: true }`.
- `SpecularButton` المستقل يحتفظ بخيار `webgl`، ويستخدم CSS fallback عند `webgl={false}`.
- عند عدم دعم WebGL2 أو فشل shader/resource creation، يستمر الزر في العمل ويظهر fallback بدل فقدانه.
- تم تحسين تنظيف GPU resources، والتعامل مع context lost/restored، وReduced Motion، وResize/Intersection observers.

هذه السياسة تحقق اللغة البصرية لجميع الأزرار دون التضحية باستقرار الصفحات المليئة بالأزرار. لا أزعم أن الأداء قيس عبر Browser Profiler؛ هذه استراتيجية حماية معقولة للمصادر وليست benchmark.

### 3.3 Button contracts وAccessibility

تم الحفاظ على:

- `onClick`, `disabled`, `type`, `name`, `value`, `form`, `autoFocus`.
- `aria-*`, `title`, `data-*`, `className`, `style`.
- `ref` forwarding.
- `asChild` مع Radix Slot.
- روابط `<a>` تظل روابط ولا تتحول إلى `<button>`.
- `disabled` على child anchor يمنع click handler ويطبق `aria-disabled` و`tabIndex=-1`.
- كل من `Button asChild` و`SpecularButton asChild` يحافظان على نوع الـ native child الصريح؛ لا يتم استبدال `type="button"` أو `type="reset"` بالافتراضي `submit` أو `button`.
- النموذج الافتراضي للـ native Button يبقى `submit` كما في HTML semantics عند عدم تحديد type.
- Canvas غير تفاعلي (`pointer-events: none`) ومخفي عن assistive technology.

### 3.4 Layout وFooter

تمت مراجعة الهيكل الموجود دون إعادة كتابة CSS Layout. القواعد الأساسية لـ App Shell موجودة مسبقًا في النسخة المستلمة: `#root` و`.rf-app-shell` يعملان كـ Flex Column، و`#main-content` قابل للتمدد، والـ Footer عنصر عادي في Normal Flow. توجد أيضًا قواعد خاصة بـ NexaCore/Checkout وFixed controls.

لم أضف padding/height overrides جديدة لمشكلة سبق إصلاحها في الحزمة. تقارير `FRONTEND-REFACTORING-REPORT.md` و`e2e/layout-css-regression.spec.ts` المرفقة توثق الإصلاحات السابقة؛ لم أعد تشغيل Browser geometry tests لهذه الجولة بسبب عدم توفر dependencies/بيئة التشغيل.

## 4. الجرد الفني

- صفحات React غير الاختبارية في `src/pages`: **15**.
- ملفات source داخل `src/components` (تشمل ملفات TS helpers/hooks وليس renderable components فقط): **56**.
- وحدات UI في `src/components/ui`: **16**.
- ملفات Unit Test داخل `src`: **31**.
- ملفات Playwright E2E: **4**.
- ملفات CSS داخل `src`: **8**.
- ملفات Public assets: **10**.
- ملفات TypeScript/TSX source بما فيها الاختبارات: **122**.
- مسارات `Button` JSX في مسح static: **246**.
- عناصر native `<button>` في مسح static: **86** (منها عنصر الزر الأساسي داخل `SpecularButton`؛ والباقي custom markup).

هذه الأرقام هي Source scan counts وليست Runtime DOM counts، ولا تعني أن كل عنصر ظهر في جميع الصفحات أثناء جلسة Browser.

## 5. الملفات المتأثرة

Modified source files:

- `src/components/SpecularButton.tsx`
- `src/components/SpecularButton.test.tsx`
- `src/components/ui/button.tsx`
- `src/components/ui/variants.ts`
- `src/styles/specular.css`

أضيفت تقارير الصيانة المطلوبة الخمسة. جرى تحديث `FRONTEND-REFACTORING-MANIFEST.json` ليعكس حالة الحزمة الحالية. لم يتم حذف ملفات مصدرية من النسخة التي استلمتها في هذه الجولة.

## 6. API / Security / Backend Preservation

لم تتغير ملفات `src/api` أو Request/Response DTOs أو Endpoints. لم يتم تعديل:

- Authentication/session lifecycle أو cookie transport.
- CSRF token/header handling.
- Tenant/store context.
- Authorization behavior.
- Backend contracts أو server-side code.

هذا تقرير عن عدم إجراء تغييرات على هذه المناطق ومقارنة ملفاتها مع النسخة المستلمة؛ ليس ادعاءً بإجراء اختبار تكامل حي مع Backend.

## 7. ما تم التحقق منه فعليًا

- TypeScript/TSX Parser: **122 ملفًا، صفر Syntax diagnostics**.
- CSS parser: **8/8 ملفات CSS تم تحليلها دون parse errors**.
- `package.json` و`package-lock.json`: JSON valid.
- مقارنة SHA-256: تم التحقق من الملفات الأصلية مقابل الحزمة العاملة، ولم يتم حذف أي ملف من الملفات الأصلية.
- ملف lockfile وpackage scripts وdependencies بقيت كما هي.

## 8. قيود التحقق المتبقية

البيئة المتاحة كانت Node `v22.16.0` بينما `.nvmrc` يطلب `24.22.1` ويشترط package engine `^22.22.2 || ^24.15.0 || >=26.0.0`. كما لم يكن هناك اتصال إلى `registry.npmjs.org`، ولذلك فشل تثبيت dependencies (`npm ci`) ولم تتوفر executables الخاصة بـ `tsc`, `eslint`, `vitest`, `vite` داخل `node_modules/.bin`.

لذلك لم يتم إعادة تشغيل:

- TypeScript semantic typecheck (`npm run typecheck`).
- ESLint (`npm run lint`).
- Unit tests (`npm test`).
- Playwright E2E (`npm run e2e`).
- Production build (`npm run build`).
- Visual screenshot regression أو Browser performance profiling.
- Live API integration tests.

الحزمة تحتوي نتائج سابقة داخل التقرير السابق: `FRONTEND-REFACTORING-REPORT.md` يذكر أن Typecheck وLint سابقًا نجحا، وأن اختبار Layout Playwright كان 3/3 ناجحًا، بينما تعذر Vitest/Build بسبب native Rolldown binding. هذه **نتائج تاريخية من الجولة السابقة** وليست نتائج أعيد تشغيلها بعد تغييرات SpecularButton الحالية.

تم الاحتفاظ بمجلد `dist/` الذي كان في المصدر دون إعادة Build، ويجب عدم اعتباره Build حديثًا من هذه التعديلات.

## 9. إجراءات ما بعد التسليم

قبل تشغيل المشروع أو اعتماده للنشر، استخدم إصدار Node من `.nvmrc` أو إصدارًا يحقق `engines`، ثم نفّذ من مجلد `web`:

```bash
npm ci
npm run typecheck
npm run lint
npm test
npm run e2e
npm run build
```

يجب اختبار الصفحات المحمية مع Backend وبيانات اختبار حقيقية، وتأكيد تجربة buttons في Browser على RTL/LTR وReduced Motion وWebGL2 unavailable، خصوصًا أزرار Primary Large التي تختار WebGL تلقائيًا.

## 10. الحكم النهائي

تم تنفيذ صيانة حقيقية لنظام الأزرار، وتحسين contracts وfallback وWebGL allocation strategy، مع الحفاظ على الملفات الأصلية والـ API boundary. الحزمة كاملة من ناحية الملفات والمصادر، لكن **التحقق التنفيذي النهائي غير مكتمل** بسبب قيود بيئة التثبيت والتشغيل المذكورة. لا أعتبر نجاح Parser أو إنشاء ZIP بديلًا عن Typecheck وUnit/E2E وProduction Build.
