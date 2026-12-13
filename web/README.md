# RetailFlow Web Frontend

واجهة React + TypeScript + Vite الخاصة بـ RetailFlow، مع واجهات المتجر والعميل والتاجر وإدارة المنصة.

## المتطلبات

- Node.js `24.22.1` (المحدد في `.nvmrc`).
- npm المرفق مع إصدار Node.
- اتصال بالـ Backend عند اختبار الوظائف التي تعتمد على API.

## التشغيل المحلي

في Windows PowerShell باستخدام nvm-windows:

```powershell
nvm install 24.22.1
nvm use 24.22.1
npm ci
npm run dev
```

## التحقق والبناء

```powershell
npm run typecheck
npm run lint
npm test
npm run build
```

لتشغيل اختبارات Playwright، تأكد أولًا من تشغيل Product Host وتهيئة متغيرات البيئة المطلوبة في `playwright.config.ts`، ثم نفّذ `npm run e2e`.

## تنظيم المصدر

- `src/app`: App shell، تجميع المسارات، ومكونات الـ shell مثل `AppHeader`.
- `src/features/*`: صفحات ومكونات وحالة المجال داخل Feature واحدة، مع فصل Hooks وView Models ومكونات العرض حسب المسؤولية.
- `src/components/shared` و`src/components/ui`: المكونات المشتركة وDesign System.
- `src/api`: HTTP client وDTO contracts وendpoint adapters.
- `src/lib`: أدوات مشتركة خفيفة، دون اعتماد على صفحات أو مكونات Features.
- `src/state`: جلسة المتجر وأحداث التطبيق المشتركة فقط.
- `src/features/catalog`: التحقق من بيانات المنتجات المؤرشفة وذاكرة صور المنتجات المشتركة.
- `src/styles`: ملفات الأساس والميزات وطبقات NexaCore، مع ترتيب imports موثق.
- `src/test/integration`: اختبارات تتنقل عبر أكثر من Feature.

التفاصيل وقواعد اتجاه الاعتماديات وخريطة تفكيك الصفحات الكبيرة في `docs/ARCHITECTURE-AND-FOLDER-STRUCTURE.md`.

## ملاحظات التسليم

- لا تُضمّن الحزمة مجلد `node_modules` أو `dist` قديمًا. أنشئ `dist` من جديد باستخدام `npm run build` بعد تثبيت الاعتماديات.
- فصل المسؤوليات في صفحات التاجر وإدارة المنصة والهيدر لم يغيّر API endpoints أو DTOs أو Authentication أو CSRF أو تدفقات Cart وCheckout.
- حافظنا على ترتيب CSS الأصلي عند تقسيم ملف RetailFlow الكبير إلى وحدات؛ تسلسل الاستيراد في `src/styles/retailflow.css` مقصود.

## Storefront background

Public store pages share one `FloatingLines` atmosphere layer mounted by `AppShell`. It is intentionally excluded from merchant dashboard and platform-admin routes. See `docs/STOREFRONT-FLOATING-LINES-BACKGROUND.md` for the integration scope, responsive settings, WebGL fallback and reduced-motion behavior.
