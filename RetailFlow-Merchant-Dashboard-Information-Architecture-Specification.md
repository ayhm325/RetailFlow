# RetailFlow Merchant Dashboard
## Information Architecture & Content Specification

**Document type:** Product / UX / Frontend reference specification  
**Version:** 1.1  
**Date:** 16 December 2026  
**Primary language:** Arabic-first with English technical labels where useful  
**Reference platforms:** Shopify Admin, BigCommerce Control Panel, WooCommerce Analytics  
**Status:** Historical IA reference (16 Dec 2026). Current authenticated Merchant shell omits the global top header bar and organizes all **15 implemented routes** into 7 sidebar domains (`Workspace`, `Sales`, `Catalog`, `Inventory`, `Customers & Delivery`, `Analytics & Finance`, `Store Management`). See [`web/DESIGN.md`](./web/DESIGN.md) for current visual tokens. Backend capabilities, API contracts, authorization, and business rules remain authoritative.

---

## 1. Purpose and intended use

تحدد هذه الوثيقة الطريقة المقترحة لتنظيم معلومات **RetailFlow Merchant Dashboard** ومحتوى كل صفحة ومكوّناتها وسلوكها. الهدف ليس تقليد واجهة منصة أخرى، بل الاستفادة من الأنماط الناضجة في أنظمة التجارة الإلكترونية لبناء لوحة تاجر مفهومة، قابلة للتوسع، وتساعد التاجر على تنفيذ العمل اليومي بسرعة ودقة.

تُستخدم هذه الوثيقة كمرجع عند:

1. مراجعة الصفحات الحالية وتحديد النواقص والتكرار وسوء ترتيب المعلومات.
2. توحيد Sidebar وHeader والبطاقات والجداول والنماذج والحالات المرئية.
3. كتابة Acceptance Criteria لكل صفحة ومكوّن.
4. ربط كل معلومة ظاهرة بحقل فعلي في API/DTO أو بمصدر حسابي موثق.
5. ترتيب التنفيذ على مراحل صغيرة من دون تغيير نطاق المنتج.

### 1.1 ما الذي لا تمثله هذه الوثيقة؟

- ليست موافقة على إنشاء APIs جديدة.
- ليست موافقة على تغيير DTOs أو أسماء الحقول أو شكل الاستجابات.
- ليست موافقة على تغيير Authentication أو Session Management أو CSRF.
- ليست موافقة على تغيير Cart أو Checkout أو Order State Transitions أو قواعد التسعير والمخزون.
- ليست تأكيداً بأن كل قسم مقترح موجود حالياً في RetailFlow.
- ليست مبرراً لإظهار بيانات تجريبية على أنها بيانات حقيقية.

### 1.2 قاعدة التنفيذ الأساسية

**The existing backend is the source of truth.** يجب أن تعرض الواجهة ما يدعمه النظام فعلياً. أي عنصر لا يملك مصدراً حقيقياً في API أو Domain Model يُصنّف `Not available / Not in current scope`، ولا يُنشأ له زر أو نموذج يوحي بأن العملية تعمل.

---

## 2. حدود المشروع والثوابت الهندسية

يجب الحفاظ على الثوابت التالية خلال أي عمل على لوحة التاجر:

- API endpoints وDTO contracts الحالية.
- Authentication, Authorization, Cookies, Session Management وCSRF integration.
- Store/Tenant context وعزل بيانات كل متجر.
- Cart وCheckout workflows.
- Business rules والقيود والتحقق من البيانات.
- Order, payment, inventory وأي state transitions معتمدة في Domain.
- أسماء الحقول والمعاني الحسابية التي يعتمد عليها Backend.

### 2.1 فصل مسؤوليات الواجهة

| الطبقة | مسؤوليتها | ما لا يجوز لها فعله |
|---|---|---|
| Page | ترتيب المعلومات وربط مناطق الصفحة | إعادة تنفيذ Business Logic في React |
| Component | عرض عنصر قابل لإعادة الاستخدام | امتلاك قواعد تسعير أو انتقال حالات مستقلة |
| API client | استدعاء endpoints وتحويل الأخطاء المتفق عليها | تجاوز Authentication/CSRF mechanisms |
| Backend | التحقق من الصلاحيات والقواعد وحفظ التغييرات | الاعتماد على إخفاء أزرار الواجهة كحماية |
| Domain | تعريف المعاني والحالات والانتقالات | ترك الواجهة تخترع حالات بديلة |

### 2.2 مستويات الاعتماد

استخدم التصنيفات التالية في مراجعة كل عنصر:

- **Core / Confirmed:** جزء من رحلة RetailFlow المعروفة أو له مصدر واضح في النظام الحالي.
- **Verify API:** عنصر منطقي في لوحة تاجر احترافية، لكن يجب التأكد من وجود endpoint/DTO/permission قبل تنفيذه.
- **Conditional:** لا يظهر إلا إذا كانت capability مفعّلة فعلياً في المتجر.
- **Out of scope:** لا يُنفذ ضمن التحسين البصري الحالي ما لم يتغير نطاق المشروع بموافقة منفصلة.

---

## 3. أهداف تجربة التاجر ومبادئ تنظيم المعلومات

### 3.1 الأهداف الأساسية

1. أن يعرف التاجر خلال ثوانٍ ما الذي يحتاج إلى إجراء اليوم.
2. أن يصل إلى الطلب المطلوب بأقل عدد ممكن من الخطوات.
3. أن يفهم الفرق بين المبيعات والطلبات والمدفوعات والمبالغ المحصلة.
4. أن يكتشف المنتجات التي نفدت أو اقترب مخزونها من النفاد.
5. أن يتمكن من إدارة المنتجات ومتغيراتها بوضوح.
6. أن يرى بيانات العميل والطلب والتوصيل في سياق واحد عند الحاجة.
7. أن تكون كل معلومة قابلة للتتبع إلى صفحة تفاصيل أو تقرير أو إجراء صحيح.
8. أن تبقى التجربة متناسقة بين جميع الصفحات وعلى الشاشات الصغيرة.

### 3.2 مبادئ المعلومات

**A. Information hierarchy**  
رتّب المعلومات من الأكثر إلحاحاً وتأثيراً إلى التفاصيل الثانوية. لا تضع كل شيء في مستوى بصري واحد.

**B. Progressive disclosure**  
اعرض الملخص أولاً، ثم التفاصيل عند فتح سجل أو قسم أو Drawer. لا تحوّل كل صفحة إلى لوحة مليئة بالبطاقات.

**C. Contextual actions**  
يجب أن تكون الأزرار مرتبطة بالسجل الحالي وحالته وصلاحية المستخدم، لا قائمة عامة بإجراءات قد تكون غير صالحة.

**D. Operational clarity**  
كل حالة يجب أن تجيب عن سؤال: ماذا حدث؟ وما الذي يحتاج إلى عمل؟ وهل يستطيع التاجر تنفيذه الآن؟

**E. Consistent terminology**  
لا تستخدم المصطلح نفسه بمعنيين. مثال: `Sales` ليست `Collected Payments`، و`Order Status` ليست `Payment Status`.

**F. Truthful data**  
لا تعرض قيمة صفرية عندما تكون البيانات غير متاحة، ولا تعرض نسبة تغير عندما لا توجد فترة مقارنة صالحة.

**G. Tenant safety**  
كل بيانات الصفحة وسجل التفاصيل والبحث والتصدير يجب أن تبقى ضمن Store/Tenant context الحالي الذي يفرضه Backend.

---

## 4. الهيكل العام للوحة التاجر (Application Shell)

### 4.1 Sidebar Navigation

التقسيم المقترح:

| المجموعة | الصفحات | الأولوية | ملاحظات |
|---|---|---:|---|
| Workspace | Overview | أساسية | صفحة الدخول الرئيسية |
| Sales | Orders | أساسية | لا تفصل العمليات المتصلة بالطلب إلى صفحات كثيرة دون حاجة |
| Catalog | Products, Categories | أساسية/تحقق | Categories تظهر إذا كانت مدعومة في النطاق الحالي |
| Inventory | Inventory | أساسية/تحقق | يجب أن تتوافق مع نموذج مخزون RetailFlow |
| Customers | Customers | تحقق | تعرض بيانات العملاء المرتبطة بالمتجر فقط |
| Delivery | Delivery Zones | أساسية بحسب النطاق | موجودة ضمن قدرات RetailFlow المعروفة؛ يجب الحفاظ على قواعد checkout |
| Insights | Analytics / Reports | تحقق | لا تظهر تقارير لا يوجد لها مصدر بيانات موثوق |
| Promotions | Discounts | مشروطة | تظهر فقط إذا كانت قواعد الخصم مدعومة فعلياً |
| Store Management | Store Profile, Settings, Team & Permissions | مشروطة | حسب الـ APIs والصلاحيات الموجودة |

**قواعد Sidebar:**

- استخدم مجموعات واضحة، ولا تضع كل الروابط في قائمة طويلة مسطحة.
- عنصر الصفحة الحالية يجب أن يكون مميزاً بصرياً بشكل ثابت.
- يمكن طي المجموعات، لكن لا تُخفِ الوجهة الحالية أو تجعلها غير واضحة.
- لا تعرض عناصر غير متاحة لمجرد ملء القائمة.
- استخدم أيقونات موحدة من مكتبة واحدة وبأحجام ثابتة.
- أظهر أسماء واضحة؛ لا تجعل الأيقونة وحدها هي وسيلة فهم الصفحة على Desktop.
- على Mobile يتحول Sidebar إلى Drawer أو Navigation مناسبة، مع إبقاء اسم الصفحة الحالية واضحاً.

### 4.2 Top Header

الترتيب المقترح من اليمين إلى اليسار في واجهة RTL:

1. زر فتح/طي القائمة الجانبية عند الحاجة.
2. Breadcrumb أو اسم الصفحة الحالية.
3. مساحة مرنة.
4. Global Search إذا كان البحث العام مدعوماً فعلياً.
5. Notifications إذا كان لدى النظام مصدر إشعارات حقيقي.
6. Store/Account menu إذا كان لدى المستخدم أكثر من سياق أو إعدادات حساب.
7. Avatar أو قائمة المستخدم.

**لا تضف** جرس إشعارات يعرض أرقاماً وهمية، ولا Store Switcher قبل وجود دعم متعدد المتاجر أو آلية تبديل حقيقية.

### 4.3 قواعد الصفحة المشتركة

كل صفحة رئيسية تتبع هذا التسلسل قدر الإمكان:

1. Page Header: العنوان، وصف قصير عند الحاجة، والـ Primary Action.
2. Context Controls: الفترة الزمنية أو فلاتر النطاق إن كانت ذات معنى للصفحة.
3. Summary: بطاقات ملخص محدودة عند وجود مؤشرات مفيدة.
4. Main Content: الجدول أو الرسم أو محتوى الصفحة.
5. Supporting Content: تفاصيل ثانوية أو معلومات مساعدة.
6. Pagination / Load More عند الحاجة.

لا تكرر نفس الإحصائية في عنوان الصفحة والبطاقة والجدول إلا إذا كانت هناك حاجة عملية واضحة.

---

## 5. Overview — الصفحة الرئيسية للتاجر

### 5.1 الغرض

تجيب صفحة Overview عن أربعة أسئلة:

- كيف أداء المتجر في الفترة المختارة؟
- ما الطلبات أو المشاكل التي تحتاج إلى تدخل؟
- كيف تبدو حالة الطلبات والتوصيل؟
- هل توجد مخاطر تشغيلية في المخزون أو المنتجات؟

هذه الصفحة ليست بديلاً عن صفحات الإدارة التفصيلية؛ هي نقطة انطلاق إلى العمل.

### 5.2 ترتيب الصفحة المقترح

| الترتيب | القسم | السبب |
|---:|---|---|
| 1 | Page Header + Date Range | تحديد سياق الأرقام قبل قراءتها |
| 2 | Sales & Orders KPIs | أهم مؤشرات أداء المتجر |
| 3 | Action Center | إبراز ما يحتاج إلى إجراء |
| 4 | Sales Trend | فهم الاتجاه عبر الزمن |
| 5 | Order Pipeline | معرفة التوزيع التشغيلي للطلبات |
| 6 | Inventory Snapshot | اكتشاف مشاكل التوفر |
| 7 | Top Products | تحديد المنتجات ذات الأداء الأعلى |
| 8 | Recent Orders | اختصار الوصول إلى آخر العمليات |

يُسمح بتعديل مواضع الأقسام وفق نتائج الاستخدام، لكن لا ينبغي دفن Action Center أسفل الصفحة إذا كانت هناك مهام عاجلة.

### 5.3 Global Date Range

العناصر:

- Presets مثل Today، Yesterday، Last 7 Days، Last 30 Days، This Month، Previous Month.
- Custom Range ببداية ونهاية واضحتين.
- Compare To لإظهار مقارنة بفترة سابقة مماثلة عندما تكون المقارنة صالحة.
- تاريخ آخر تحديث أو توضيح حداثة البيانات إذا كان Backend يعيد هذه المعلومة.

**قواعد:**

- يجب أن تطبق الفترة نفسها على كل مؤشرات الصفحة التي تدعمها.
- لا تخلط Order Date مع Payment Date في البطاقة نفسها.
- اعرض المنطقة الزمنية المعتمدة أو وضّح أن الفترات حسب توقيت المتجر.
- عند تغيير الفترة، حدّث جميع العناصر المرتبطة بها، ولا تترك رسماً يعرض فترة قديمة بجانب KPI محدث.
- إذا لم تكن المقارنة متاحة، أخفِ المقارنة بدلاً من اختلاق نسبة.

### 5.4 KPI Cards

اقترح عدداً محدوداً من البطاقات؛ لا يلزم عرض كل المؤشرات الممكنة دفعة واحدة.

| KPI | التعريف المطلوب | ما يجب توضيحه |
|---|---|---|
| Net Sales | صافي قيمة المنتجات المباعة وفق التعريف المالي المعتمد في النظام | هل يشمل الخصومات والمرتجعات؟ وهل يستثني الشحن والضريبة؟ |
| Orders | عدد الطلبات ضمن الفترة وفق تاريخ مرجعي واضح | هل يشمل الملغى أو المسودات أو الاختبار؟ |
| Average Order Value (AOV) | قيمة المبيعات المحددة ÷ عدد الطلبات المؤهلة وفق تعريف موثق | ما الحالات الداخلة في المقام؟ |
| Items Sold | مجموع وحدات المنتجات المباعة وفق التقارير | هل الوحدات المسترجعة تخصم؟ |
| Collected / Captured | المبالغ التي تم تحصيلها/تسجيلها فعلياً وفق Payment model | لا تعرضها باسم Sales |
| Outstanding / Due | المبالغ التي لا تزال مستحقة، إذا كان النظام يوفّرها | لا تستنتجها بطرح غير مضمون |

**قاعدة حاسمة:** يجب ألا تُجمع `Sales` و`Collected` في بطاقة واحدة. المبيعات تقيس قيمة النشاط التجاري وفق سياسة التقرير، والتحصيل يقيس المال الذي تم استلامه أو تسجيله وفق حالة الدفع. قد يقع البيع في فترة والتحصيل في فترة أخرى، وقد يكون الطلب COD أو غير مدفوع بعد.

#### تعريف مالي مرجعي مقترح

استخدم التعريفات التالية كـ **اقتراح توثيق** فقط، واعتمد القيم النهائية الموجودة في Backend أو قرارات المنتج:

- Gross Product Sales: مجموع سعر بيع البنود × الكميات المؤهلة قبل الخصومات والمرتجعات، مع استبعاد الشحن والضرائب إن كانت سياسة التقرير تعتبرها مبالغ منفصلة.
- Discounts: قيمة الخصومات المطبقة على البنود/الطلبات وفق توزيع الخصم المعتمد.
- Product Refunds/Returns: قيمة المنتجات التي تم ردها للعميل وفق تسجيل النظام.
- Net Product Sales: Gross Product Sales − Discounts − Product Refunds، وفق ما إذا كان النظام يخصم المرتجعات في تاريخ الطلب أو تاريخ رد المبلغ.
- Shipping Collected: رسوم الشحن المحصلة؛ لا تدمجها تلقائياً في صافي مبيعات المنتجات.
- Tax Collected: الضرائب المسجلة؛ لا تخلطها مع إيراد المنتجات.
- Payment Collected: مجموع الدفعات التي أصبحت محصلة/مؤكدة في النظام، وفق Payment Status والـ payment events.

يجب توثيق ما يلي لكل KPI: source endpoint، date basis، included statuses، exclusions، currency، rounding، refund treatment، refresh/caching behavior.

### 5.5 Action Center

هذا القسم يعرض مهاماً تستلزم قراراً أو إجراءً، لا مجرد قائمة أرقام.

كل Action Item يتضمن:

- Priority: Urgent / High / Normal أو درجات يحددها المنتج.
- Title: وصف قصير محدد، مثل "طلب ينتظر المعالجة".
- Reason: لماذا يحتاج إلى تدخل؟
- Age: منذ متى ينتظر؟ أو تاريخ الاستحقاق.
- Related Entity: Order / Product / Delivery Zone.
- Count: عدد العناصر المتأثرة إن كانت المهمة مجموعة.
- Primary Action: الإجراء المتاح فعلياً.
- Secondary Link: فتح التفاصيل أو القائمة المفلترة.

**أمثلة مشروطة بتوفر البيانات:**

- Orders تحتاج إلى مراجعة أو تجهيز.
- طلبات تأخر تحديثها أو تعثرت في مرحلة توصيل، إذا كان النظام يسجل ذلك.
- منتجات منخفضة المخزون أو غير متوفرة.
- منتجات غير منشورة أو غير مكتملة، إذا كانت حالة النشر موجودة.

**لا تعرض مهمة** إذا لم يكن هناك سجل مصدر يمكن الوصول إليه، أو إذا لم يكن لدى المستخدم إجراء مسموح به. لا تضع Action Button لا ينفذ شيئاً.

### 5.6 Sales Trend Chart

محتوى الرسم:

- X-axis: الزمن وفق التجميع المختار (ساعة/يوم/أسبوع/شهر) وبما يناسب الفترة.
- Y-axis: قيمة المبيعات مع العملة الظاهرة.
- Series أساسية: Net Sales وفق تعريف التقرير.
- Series اختيارية: Comparison Period بخط أو نمط مختلف.
- Tooltip: التاريخ/الفترة والقيمة الدقيقة والمقارنة إن وجدت.
- Legend واضحة وقابلة للإظهار/الإخفاء إذا تعددت السلاسل.

لا تضع عدد الطلبات والمبالغ المالية على المحور نفسه دون مقياس واضح؛ الأفضل رسم مستقل أو محور ثانوي موضح. لا تستخدم Area/Stacked Chart بما يوحي أن المقاييس مكونات متجانسة إذا لم تكن كذلك.

### 5.7 Order Pipeline

يعرض توزيع الطلبات حسب **الحالات الحقيقية التي يعرفها Domain**.

المحتوى:

- حالة الطلب/المعالجة.
- عدد الطلبات في كل حالة.
- نسبة من إجمالي الطلبات إن كان المقام معرّفاً.
- رابط يفتح Orders مع Filter مطابق.
- إبراز الحالات التي تتطلب عملاً حالياً دون تغيير اسمها الرسمي.

**لا تخلط في Pipeline واحد** بين حالة الطلب وحالة الدفع وحالة التوصيل. يمكن أن تكون هناك ثلاثة ملخصات أو شريط حالات متصلة، لكن يجب أن تظهر على أنها أبعاد مستقلة.

### 5.8 Inventory Snapshot

المؤشرات المقترحة:

- Out of Stock count.
- Low Stock count وفق حد إعادة الطلب الموجود فعلياً.
- In Stock count.
- Products/Variants not tracking inventory إن كانت capability موجودة.

اعرض توضيحاً هل الرقم للمنتجات أم للـ Variants/SKUs. لا تجمع parent products مع variants بطريقة تسبب ازدواجاً.

### 5.9 Top Products

الجدول/القائمة تعرض:

- صورة صغيرة.
- اسم المنتج.
- Variant/SKU عند الحاجة.
- Items Sold.
- Net Sales.
- Stock Status أو Available Quantity إذا كان ذلك مهماً.
- رابط إلى Product Details أو تقرير المنتج.

يجب توفير معيار ترتيب واضح، مثل الأكثر مبيعاً بالوحدات أو الأعلى في صافي المبيعات. لا تستخدم عنواناً عاماً `Top Products` إذا لم يكن معيار الترتيب معروفاً؛ سمّها `Best-selling by units` أو `Highest net sales`.

### 5.10 Recent Orders

تعرض عدداً محدوداً من الطلبات الأحدث، مع:

- Order Number.
- Customer.
- Order Date.
- Total.
- Payment Status.
- Order/Fulfillment Status بحسب البيانات المتاحة.
- رابط إلى Order Details.

لا تعرض كل تفاصيل الطلب في الجدول؛ اجعل الهدف فتح السجل بسرعة.

### 5.11 حالات Overview

- Loading: skeleton يحافظ على شكل الصفحة.
- Empty Store: توجيه واضح لإضافة أول منتج أو إعداد منطقة التوصيل بحسب الخطوة الناقصة فعلياً.
- No Orders Yet: شرح أن التقرير لا يحتوي على طلبات في الفترة المختارة، مع رابط لتغيير الفترة أو إدارة المنتجات.
- No Data for Range: لا تعرض أصفاراً مضللة عندما يكون مصدر البيانات غير متاح.
- Partial Failure: إذا فشل Widget واحد، أبقِ بقية الصفحة تعمل واعرض خطأ داخل القسم المتأثر.
- Permission Restricted: لا تظهر البيانات أو روابط التفاصيل التي لا يملك المستخدم صلاحية الوصول إليها.

---

## 6. Orders — إدارة الطلبات

### 6.1 الغرض

Orders هي مساحة العمل التشغيلية الأساسية للتاجر. يجب أن تساعده على العثور على الطلب، فهم ما جرى، ثم تنفيذ الإجراء الصحيح وفق حالة الطلب وصلاحياته.

### 6.2 Orders List — تنظيم الصفحة

1. Header: `Orders` ووصف مختصر، وPrimary Action فقط إذا كان إنشاء الطلب يندرج فعلياً ضمن قدرات المنتج.
2. Summary strip: أعداد الحالات أو الطلبات التي تحتاج إلى تدخل، لا مجموعة KPIs مكررة بلا فائدة.
3. Saved Views / Tabs: مثل All وNeeds Attention إذا كانت الفلاتر قابلة للحفظ أو محددة في النظام.
4. Search and Filters.
5. Orders Table.
6. Pagination.

### 6.3 البحث والفلاتر

البحث العام داخل الطلبات يمكن أن يشمل فقط الحقول التي يدعمها API، مثل:

- Order Number / Public Reference.
- Customer Name.
- Customer Email أو Phone إذا كانت متاحة ومسموحاً بها.
- Product Name أو SKU إذا كان endpoint يدعم البحث بها.

الفلاتر المقترحة:

- Date range مع تحديد نوع التاريخ المستخدم.
- Order status.
- Payment status.
- Fulfillment/Preparation status.
- Delivery status إذا كان موجوداً.
- Customer.
- Payment method إذا كان موجوداً.
- Total amount range إذا كان endpoint يدعم ذلك.

**مهم:** لا تضع قائمة حالات Shopify نفسها داخل RetailFlow. استخدم enums/labels التي يعرفها Domain الحالي، ولا تُنشئ حالات جديدة في Frontend.

### 6.4 Orders Table — الأعمدة

| العمود | المحتوى | السلوك |
|---|---|---|
| Select | تحديد السجل | يظهر فقط عند وجود Bulk Actions حقيقية |
| Order | رقم الطلب | رابط إلى التفاصيل |
| Date | تاريخ الطلب | تنسيق موحد حسب Locale/Timezone |
| Customer | الاسم | يفتح صفحة العميل إن كانت متاحة |
| Items | عدد البنود أو ملخص مختصر | لا تعرض كل البنود داخل الخلية |
| Total | إجمالي الطلب والعملة | يجب أن يطابق تعريف Order Total |
| Payment | حالة الدفع | Badge مستقلة |
| Fulfillment | حالة التجهيز/التنفيذ | Badge مستقلة |
| Delivery | الحالة اللوجستية | تظهر فقط إذا كانت مدعومة |
| Actions | قائمة إجراءات محدودة | وفق الحالة والصلاحية |

**قواعد الجدول:**

- ترتيب افتراضي منطقي، غالباً الأحدث أولاً، وفق ما يدعمه endpoint.
- إبقاء أهم الأعمدة ظاهرة على Desktop.
- على Mobile تتحول بيانات السجل إلى Card أو جدول قابل للتمرير بعناية، دون إخفاء Order Number أو Total أو أهم Status.
- لا تجعل كل صف يحتوي على 5 أزرار؛ ضع الإجراءات الثانوية في overflow menu.
- اعرض empty state يتضمن إمكانية مسح الفلاتر.
- اعرض Filter Chips للفلاتر النشطة مع خيار إزالة كل فلتر.

### 6.5 فصل الحالات (Status Dimensions)

يجب عرض الأبعاد التالية مستقلة إذا كانت موجودة في النظام:

1. **Order Status:** حالة السجل ضمن دورة الطلب.
2. **Payment Status:** هل المبلغ بانتظار الدفع، مدفوع، جزئي، مسترد، أو غير ذلك وفق الحالات الفعلية.
3. **Fulfillment/Preparation Status:** هل لم يبدأ التجهيز، جارٍ، مكتمل، أو متوقف وفق Domain.
4. **Delivery Status:** حالة التسليم والنقل إن كان هناك تتبع لهذه المرحلة.
5. **Return/Refund Status:** حالة الإرجاع أو الاسترداد إن كانت مدعومة.

لا تستخدم Badge واحدة باسم `Status` لتمثيل كل هذه المعاني.

### 6.6 Order Details — صفحة تفاصيل الطلب

**Header region:**

- Order Number.
- Created Date/Time.
- Current order status.
- Customer short identity.
- Primary action المسموح بها في الحالة الحالية.
- Secondary actions داخل قائمة واضحة.

**المحتوى الرئيسي يفضّل أن يكون عمودين على Desktop:**

**العمود الأساسي:**

A. Items Ordered
- Product thumbnail.
- Product name.
- Variant/options.
- SKU إن وجد.
- Quantity.
- Unit price.
- Discount allocation إن كانت متاحة.
- Line total.

B. Order Timeline / Activity
- Event label.
- Timestamp.
- Actor (system / merchant / customer) إن كان محفوظاً.
- وصف الحدث.
- لا تخلط سجل أحداث الواجهة مع بيانات غير محفوظة في Backend.

C. Notes / Internal Notes
- لا تظهر إلا إذا كانت capability موجودة.
- ميّز بوضوح بين الملاحظة الداخلية والملاحظة الظاهرة للعميل.

**العمود الجانبي:**

D. Payment Summary
- Payment method.
- Payment status.
- Amount due/paid/refunded إذا كان متاحاً.
- Payment events أو reference إن كان موجوداً.

E. Customer Card
- الاسم.
- الهاتف والبريد إن كانا متاحين.
- عدد الطلبات أو قيمة المشتريات فقط إذا كان مصدرها واضحاً.
- رابط إلى ملف العميل.

F. Delivery / Shipping Card
- اسم المستلم.
- العنوان المسجل.
- منطقة التوصيل.
- رسوم التوصيل.
- تعليمات التوصيل إن كانت محفوظة.
- Delivery state أو tracking reference إن وجد.

G. Totals
- Subtotal.
- Discounts.
- Shipping.
- Tax إذا كان مدعوماً.
- Refunds إذا كانت مسجلة.
- Grand Total.
- اجعل طريقة الحساب مفهومة ولا تجمع أو تطرح القيم مرتين.

### 6.7 Order Actions

كل إجراء يجب أن يتحقق من ثلاثة شروط:

1. Backend يدعم العملية.
2. الانتقال مسموح وفق Domain state machine.
3. المستخدم الحالي لديه الصلاحية.

إجراءات قد تكون موجودة أو مشروطة:

- قبول/تأكيد طلب.
- بدء التجهيز.
- تحديث مرحلة التنفيذ.
- إكمال/تأكيد التسليم.
- إلغاء الطلب.
- تحديث بيانات مسموح بتعديلها.
- طباعة/تصدير تفاصيل الطلب إذا كان ذلك مدعوماً.

**لا تنفذ أي انتقال حالة محلياً في React على أنه حقيقة قبل تأكيد استجابة Backend.** استخدم confirmation dialog للإجراءات التي لا يمكن التراجع عنها، واعرض سبب الرفض إذا أعاد Backend validation/business error.

---

## 7. Products — إدارة المنتجات والكتالوج

### 7.1 الغرض

تجعل صفحة Products من السهل اكتشاف المنتجات وتعديل معلوماتها الأساسية وحالتها، مع إظهار العلاقة بين المنتج ومتغيراته وتصنيفاته ومخزونه.

### 7.2 Products List

**Page Header:**
- Title: Products.
- عدد المنتجات إن توفر.
- Primary Action: Add Product فقط إذا كان الإنشاء مدعوماً.
- Import/Export فقط إذا كانت قدرات الاستيراد/التصدير موجودة فعلياً.

**Filters:**
- Search by Product Name.
- SKU/Barcode عند الدعم.
- Category.
- Publication/Active status إذا كان موجوداً.
- Stock status.
- Product type/tags إذا كانت محفوظة ومدعومة.

**Table columns:**

| العمود | المحتوى |
|---|---|
| Product | صورة + الاسم |
| SKU | SKU أو قيمة واضحة مثل — إذا لم يوجد |
| Category | التصنيف |
| Price | السعر أو نطاق أسعار Variants عند اختلافها |
| Inventory | الكمية وفق تعريف النظام |
| Status | حالة النشر/التفعيل وفق Domain |
| Updated | آخر تعديل إذا كان محفوظاً |
| Actions | View/Edit أو إجراءات حقيقية فقط |

**التمييز بين المنتج والمتغير:**
- Product هو العنصر الأب الذي يراه التاجر كمنتج.
- Variant هو تركيبة خيارات لها SKU/سعر/مخزون خاص إذا كان نموذج RetailFlow يدعم ذلك.
- لا تعرض كمية واحدة مضللة على مستوى المنتج عندما تختلف كميات المتغيرات؛ اعرض الإجمالي مع توضيح أنه مجموع Variants أو اعرض `Multiple` ورابط للتفاصيل.

### 7.3 Product Details / Create / Edit

قسّم النموذج إلى Sections واضحة بدلاً من نموذج طويل:

**A. Basic Information**
- Product Name.
- Description.
- Category.
- Product identifier/slug إذا كان النظام يستخدمه.
- Tags إذا كانت capability موجودة.

**B. Media**
- Main Image.
- Additional Images.
- ترتيب الصور.
- Preview للصورة المختارة.
- حدود الحجم والصيغ ورسائل الرفع.
- لا تعرض Media uploader إذا لم يكن endpoint أو upload flow جاهزاً.

**C. Pricing**
- Base price.
- Compare-at price أو sale price فقط إن كان Domain يدعم الاثنين.
- Currency.
- أي validation في Backend هو المرجع النهائي.

**D. Inventory**
- Track quantity toggle إذا كان مدعوماً.
- SKU.
- Barcode إذا كان موجوداً.
- Quantity/stock summary.
- Low-stock threshold فقط إذا كان محفوظاً بالفعل.

**E. Variants**
- Options مثل Color/Size إن كانت مدعومة.
- Variant combinations.
- لكل Variant: name/options، SKU، price، quantity/status، image عند الدعم.
- منع تكرار نفس تركيبة الخيارات وفق validation الموجود.
- يجب أن يكون واضحاً هل تعديل السعر/المخزون يتم على المنتج أم المتغير.

**F. Availability / Publishing**
- Active/Draft/Archived أو الحالات الفعلية في Domain.
- لا تستخدم أسماء Shopify كحالات افتراضية.

**G. Additional Information**
- حقول خاصة أو SEO أو ملفات إضافية فقط إذا كانت مدعومة حالياً.

### 7.4 Variant Matrix

عندما يحتوي المنتج على عدة متغيرات، استخدم جدولاً واضحاً:

| Variant | SKU | Options | Price | Available Qty | Status | Action |
|---|---|---|---:|---:|---|---|

يجب أن تتيح الصفحة فتح متغير واحد وتعديله، وألا تخفي اختلاف المخزون أو السعر بين الخيارات. Bulk editing لا يُضاف إلا إذا كان Backend يدعم عمليات التحديث المتعدد بأمان.

### 7.5 Categories

إذا كانت Categories جزءاً من API الحالي، تكون لها صفحة مستقلة تتضمن:

- Category Name.
- Description عند الدعم.
- Parent Category إذا كان التسلسل الهرمي موجوداً.
- عدد المنتجات المرتبطة.
- Status/Visibility إذا كان مدعوماً.
- Create/Edit/Delete وفق صلاحيات وقواعد النظام.

قبل حذف تصنيف، وضّح أثر الحذف على المنتجات المرتبطة وفق سلوك Backend؛ لا تفترض أن المنتجات ستحذف أو تنتقل تلقائياً.

---

## 8. Inventory — إدارة المخزون

### 8.1 الغرض

مساعدة التاجر على فهم ما يمكن بيعه الآن، وما هو محجوز، وما هو غير متاح، ومتابعة التغييرات التي تؤثر على الكميات.

### 8.2 مبادئ المخزون

لا تستخدم كلمة `Stock` وحدها عندما تكون هناك أكثر من كمية ذات معنى.

تعريفات مرجعية شائعة في أنظمة التجارة:

- **On Hand:** إجمالي الوحدات الموجودة فعلياً/المسجلة في الموقع وفق نموذج المخزون.
- **Available:** الوحدات المتاحة للبيع.
- **Committed/Reserved:** وحدات محجوزة لطلبات أو حجوزات ولا ينبغي بيعها مرة أخرى.
- **Unavailable:** وحدات موجودة لكنها مستبعدة من البيع لسبب مثل التلف أو الفحص.
- **Incoming:** وحدات متوقع وصولها؛ لا تعاملها على أنها متاحة قبل الاستلام.

هذه التعريفات مفاهيم تنظيمية مرجعية. يجب مطابقتها مع Inventory Domain في RetailFlow قبل عرض أي عمود بهذا الاسم.

### 8.3 Inventory Overview

بطاقات محدودة:
- In Stock.
- Low Stock.
- Out of Stock.
- Inventory items / tracked variants.

لا تعرض قيمة Low Stock إلا إذا كان للنظام Threshold واضح. لا تخترع threshold في الواجهة بناءً على نسبة عامة.

### 8.4 Inventory Table

| العمود | التفاصيل |
|---|---|
| Product / Variant | اسم المنتج والمتغير |
| SKU | معرف المخزون |
| Available | كمية قابلة للبيع إن كانت معرفة |
| Committed | كمية محجوزة إن كانت معرفة |
| Unavailable | كمية غير متاحة إن كانت معرفة |
| On Hand | إجمالي الموجود إن كان محسوباً ومعرفاً |
| Stock Status | In Stock / Low / Out وفق Domain |
| Updated | آخر تعديل إن كان محفوظاً |
| Action | View History / Adjust إذا كانت العمليات مدعومة |

الفلاتر:
- Search by product/SKU.
- Stock status.
- Category.
- Variant.
- Location فقط عند وجود locations متعددة في Backend.

### 8.5 Stock Adjustment

إذا كان تعديل المخزون مدعوماً، يكون في Dialog أو Drawer مخصص، ويحتوي على:

- Product + Variant + SKU.
- Current quantity/state.
- Adjustment mode: Set quantity أو Increase/Decrease حسب ما يدعمه API.
- Quantity change.
- Reason مثل Received / Count Correction / Damaged / Return Restock، لكن استخدم فقط الأسباب الموجودة في Domain.
- Optional note إذا كان النظام يحفظها.
- Confirmation يوضح القيمة الحالية والقيمة الجديدة.

**قواعد السلامة:**
- لا تسمح بتعديل كمية متغير عبر parent product بشكل غامض.
- لا تحدث الجدول محلياً قبل نجاح الطلب.
- اعرض validation الخاصة بالمخزون من Backend.
- إذا منع Backend التعديل بسبب Checkout/Reservation/Concurrency، اعرض السبب للمستخدم دون الالتفاف عليه.

### 8.6 Inventory History

إذا كان هناك سجل تعديلات، اعرض:

- Timestamp.
- Product/Variant/SKU.
- Previous value / Change / New value إذا كانت متاحة.
- Reason.
- Actor (Merchant/Staff/System) إن كان مسجلاً.
- Related Order/Adjustment إن وجد.

السجل يجب أن يكون قابلاً للفرز والتصفية عند وجود بيانات كثيرة. لا تعرض ممثلاً وهمياً لـ `who changed it` إذا لم يكن محفوظاً.

---

## 9. Customers — إدارة العملاء

### 9.1 الغرض

تقديم ملف موحد للعميل يربط معلومات الاتصال والطلبات السابقة والعناوين والنشاط المرتبط بالمتجر، مع مراعاة الخصوصية والصلاحيات.

### 9.2 Customers List

الأعمدة المقترحة:

| العمود | المحتوى |
|---|---|
| Customer | الاسم أو الاسم المسجل |
| Contact | Email/Phone وفق ما هو متاح ومسموح |
| Orders | عدد الطلبات |
| Total Spent | مجموع الإنفاق وفق تعريف موثق |
| AOV | متوسط قيمة الطلب إن أمكن حسابه بشكل موثوق |
| Last Order | تاريخ آخر طلب |
| Location | مدينة/منطقة إذا كانت متوفرة ومصرحاً بعرضها |
| Customer Since | تاريخ الإنشاء إذا كان محفوظاً |

فلاتر:
- الاسم.
- البريد/الهاتف.
- تاريخ آخر طلب.
- عدد الطلبات.
- إجمالي الإنفاق إذا كانت التقارير تدعم ذلك.
- مدينة/منطقة عند توفر البيانات.

لا تجعل `Total Spent` رقماً غير موثق؛ وضّح هل يحسب الطلبات المدفوعة فقط، وهل يخصم المرتجعات، وما إذا كان يشمل الشحن والضريبة.

### 9.3 Customer Profile

**Header:** الاسم + معلومات تواصل أساسية + Customer Identifier إن وجد.

**Summary Cards:**
- Orders Count.
- Lifetime Spend وفق تعريف واضح.
- Average Order Value.
- Last Order Date.

**Sections:**

A. Contact Information
- الاسم.
- الهاتف.
- البريد.
- اللغة أو معلومات إضافية فقط إذا كانت موجودة.

B. Addresses
- عناوين الشحن/التوصيل المحفوظة.
- عنوان افتراضي إذا كان هناك مفهوم default address.
- لا تعرض عناوين قديمة على أنها العنوان الحالي.

C. Order History
- Order Number.
- Date.
- Total.
- Payment Status.
- Order Status.
- Link to Order Details.

D. Customer Notes / Tags
- تظهر فقط إذا كان Backend يحفظها.
- تمييز الملاحظات الداخلية عن المعلومات المرئية للعميل.
- لا تخزن معلومات حساسة أو زائدة لا يحتاجها العمل.

E. Activity
- أحداث فعلية من مصدر مسجل، لا نشاطات UI غير محفوظة.

### 9.4 Customer Segments — مشروط

يمكن أن تكون هناك Segments مثل New Customers أو Repeat Customers أو High-value Customers، لكن لا تُبنى تلقائياً في الواجهة إلا إذا كانت هناك خدمة أو endpoint يحدد قواعدها.

إذا دعمت مستقبلاً:
- اسم الشريحة.
- وصف القاعدة.
- عدد العملاء.
- وقت آخر تحديث.
- شروط الفلترة.
- رابط لعرض العملاء المطابقين.

لا تجعل القائمة ثابتة يدوياً إذا كان المطلوب أن تتغير تلقائياً مع بيانات العملاء.

---

## 10. Delivery Zones — مناطق التوصيل

### 10.1 الغرض

إدارة المناطق التي يمكن التوصيل إليها والقواعد المرتبطة بها، مع الحفاظ الكامل على توافقها مع Checkout وDelivery calculation في Backend.

### 10.2 Zones List

الأعمدة المحتملة بحسب DTO:

| العمود | المحتوى |
|---|---|
| Zone Name | اسم المنطقة |
| Coverage | المدينة/المنطقة أو النطاق المدعوم |
| Fee | رسوم التوصيل |
| Minimum Order | الحد الأدنى إذا كان موجوداً |
| Estimated Delivery | وقت تقريبي إذا كان مخزناً ومدعوماً |
| Status | Active/Inactive وفق Domain |
| Updated | آخر تحديث إن وجد |
| Actions | View/Edit/Deactivate وفق الصلاحية |

إذا كان نموذج Delivery Zones في RetailFlow يعتمد أسماء مناطق أو رموزاً إدارية، فلا تستبدله بخريطة Polygon دون تعديل منفصل للنطاق والـ Backend.

### 10.3 Zone Details / Form

حقول محتملة، لا يظهر منها إلا ما يدعمه النموذج الفعلي:

- Zone Name.
- Country/City/Administrative Area أو Region Code.
- Coverage rules.
- Delivery Fee.
- Minimum/Maximum Order Value.
- Availability/Status.
- Delivery notes أو estimate.

قواعد الواجهة:
- عرض ملخص واضح لما تغطيه المنطقة.
- توضيح أن تغيير القاعدة قد يؤثر على Checkout القادم.
- عدم السماح بمدخلات تتعارض مع validation في Backend.
- عند تعطيل منطقة، لا تفترض سلوك الطلبات الحالية؛ اعرض توضيحاً وفق Domain.
- إذا كانت المناطق متداخلة أو لها أولوية، يجب عرض ترتيب الأولوية كما يحدده النظام، لا اختراعه في Frontend.

### 10.4 Delivery Settings — خارج الصفحة إلا إذا كانت مدعومة

قد تتضمن مستقبلاً إعدادات رسوم أو طرق توصيل أو أوقات عمل، لكن لا تضفها تحت اسم عام `Delivery Settings` قبل تحديد نموذج البيانات الحقيقي والمسؤول عن حساب Checkout.

---

## 11. Analytics & Reports — التحليلات والتقارير

### 11.1 الغرض

توفير رؤية قابلة للتحقق عن الأداء، مع إمكان الانتقال من المؤشر إلى السجلات التي تكوّنه.

### 11.2 قالب موحد لجميع صفحات التقارير

كل Report يحتوي على:

1. Report Title + وصف المقياس.
2. Date Range.
3. Comparison Range إذا كان صالحاً.
4. Filters خاصة بالتقرير.
5. Summary Metrics.
6. Chart.
7. Detailed Table.
8. Export action إذا كان مدعوماً.
9. Metric definition / tooltip.

يجب أن تستخدم جميع عناصر التقرير نفس الفترة الزمنية ونوع التاريخ ما لم يوضح العكس.

### 11.3 Sales Report

المحتوى:
- Gross Product Sales.
- Discounts.
- Product Refunds.
- Net Product Sales.
- Shipping amounts منفصلة.
- Tax منفصل إذا كان النظام يحفظه.
- حسب اليوم/الأسبوع/الشهر.
- حسب Category/Product إذا توفرت أبعاد التقرير.

**تنبيه:** لا تستخدم `Revenue` و`Sales` و`Collected` كمرادفات. عرّف كل مصطلح، واستخدم واحداً متسقاً في جميع الصفحات.

### 11.4 Orders Report

- Orders Count.
- Orders by status.
- Orders by date.
- Orders by payment method إذا متاح.
- Average Order Value مع تعريف المقام.
- عدد/قيمة الإلغاءات أو المرتجعات إذا كان المصدر يدعمها.

### 11.5 Products Report

- Product/Variant.
- SKU.
- Items Sold.
- Net Sales.
- Orders Count.
- Category.
- Stock Status/Quantity إن كان مرتبطاً بمصدر حديث.

دعم ترتيب الجدول حسب Units Sold أو Net Sales مع تسمية المعيار بوضوح.

### 11.6 Inventory Report

- Current stock by product/variant.
- Low/Out of Stock.
- Inventory adjustments خلال فترة محددة إذا كان سجل التغييرات متاحاً.
- قيم المخزون فقط إذا كان Cost/Valuation model موجوداً؛ لا تضرب سعر البيع في الكمية وتسميه Inventory Value.

### 11.7 Customers Report

- New Customers.
- Returning Customers إذا كان تعريف returning موثقاً.
- Orders per customer.
- Total Spend/Lifetime Value فقط إذا كان المصدر والحساب معتمدين.
- Customer distribution حسب المنطقة عند توفرها.

### 11.8 Report Tables and Export

- الأعمدة تتغير حسب التقرير ولا تُجبر كل التقارير على جدول واحد.
- Sortable columns يجب أن تعكس ترتيباً حقيقياً على الخادم أو على dataset كامل، لا على الصفحة الحالية فقط إذا كانت Pagination server-side.
- CSV Export يجب أن يصدر البيانات المطابقة للفلاتر الحالية.
- عند فشل التصدير، اعرض رسالة واضحة ولا تدّعِ أن الملف أُنشئ.
- راعِ أن بعض التقارير قد تستخدم cached data؛ إذا كانت هناك معلومة عن آخر تحديث، أظهرها.

---

## 12. Discounts / Promotions — قسم مشروط

لا يظهر هذا القسم في Sidebar إلا إذا كانت قواعد الخصومات متاحة فعلياً في RetailFlow.

### 12.1 Discounts List

أعمدة مقترحة:
- Discount Name/Code.
- Discount Type.
- Value (percentage/fixed).
- Applies To.
- Start/End Date.
- Usage Count/Limits إذا كانت محفوظة.
- Status: Active/Scheduled/Expired/Disabled وفق Domain.

### 12.2 Discount Details/Form

المحتوى المحتمل:
- Discount Name.
- Code أو Automatic rule.
- Type: fixed amount / percentage / free delivery أو غيرها حسب ما يدعمه المحرك.
- Scope: products/categories/order.
- Eligibility.
- Minimum purchase/quantity.
- Start and end date.
- Usage limits.
- Combinations/stacking rules إن كانت موجودة في Domain.

لا تعرض حالات الخصم أو أنواعاً مأخوذة من Shopify بوصفها حالات RetailFlow. لا تضف محرك خصومات أو منطق دمج أكواد من خلال الواجهة فقط.

---

## 13. Store Settings / Team & Permissions — أقسام مشروطة

### 13.1 Store Profile

قد يحتوي على:
- Store Name.
- Store Identifier/Slug.
- Contact information.
- Logo/branding.
- Default currency / locale / timezone إذا كانت قابلة للتعديل في النظام.

لا تعرض إعداداً كقابل للتعديل إذا لم يوجد endpoint أو permission واضح.

### 13.2 Team & Permissions

إذا كان النظام يدعم حسابات متعددة لكل متجر:

**Team List:**
- Name.
- Email/Username.
- Role.
- Account Status.
- Last Activity/Login إذا كان مسجلاً.

**Role Structure:**
- Store Owner / Admin.
- Order Manager.
- Catalog Manager.
- Inventory Manager.
- Read-only Analyst.

هذه أسماء أدوار مقترحة فقط وليست متطلبات جاهزة. يجب أن تتوافق مع Authorization Policies الحالية. الأفضل استخدام Least Privilege: أقل صلاحية تكفي لتنفيذ مهمة المستخدم.

### 13.3 Security and Account Settings

- لا تعرض إدارة الجلسات أو MFA أو مفاتيح Data Protection أو إعدادات أمنية داخل Merchant Dashboard إلا إذا كان المنتج يملك واجهة إدارية مقصودة وآمنة لهذه الوظائف.
- لا تجعل تعديل إعدادات الحساب يتجاوز سياسات Authentication/Authorization المركزية.
- يجب أن تكون العمليات الحساسة محمية في Backend، لا بمجرد تعطيل زر في الواجهة.

---

## 14. Design System — قواعد موحدة لجميع الصفحات

### 14.1 Visual Hierarchy

- Page title واضح وصغير نسبياً مقارنة بالـ Dashboard marketing pages.
- Primary Action واحد بارز قدر الإمكان.
- Secondary Actions أقل بروزاً.
- Cards لا تُستخدم لمجرد وضع حدود حول كل عنصر؛ استخدمها عندما توجد وحدة معلومات مستقلة.
- الجداول هي الخيار الأساسي للبيانات التشغيلية المتكررة.
- التفاصيل الطويلة توزّع إلى Sections أو Tabs إذا كان ذلك يقلل الحمل المعرفي.

### 14.2 Color and Status Semantics

استخدم ألوان الحالة بدلالة ثابتة في جميع الصفحات:

- Success: عملية مكتملة أو وضع سليم.
- Warning: يحتاج انتباهاً لكنه ليس فشلاً مؤكداً.
- Danger: مشكلة أو إجراء عالي المخاطر.
- Neutral: حالة عادية أو غير محددة.
- Info: معلومات غير تحذيرية.

لا تغيّر معنى اللون بين الصفحات. لا تعتمد على اللون وحده؛ يجب أن يحتوي Badge على نص/أيقونة مفهومة.

### 14.3 Typography and RTL

- دعم RTL بشكل أصلي في التخطيط والجداول والنماذج.
- الحفاظ على أسماء Technical Terms بالإنجليزية عند الحاجة.
- عزل الأرقام والمعرفات والـ SKU وOrder Number بحيث لا تنعكس أو تختلط علامات الترقيم.
- استخدام صيغة موحدة للعملة والتاريخ والوقت.
- تجنب النصوص الصغيرة جداً في الجداول.

### 14.4 Tables

- Header ثابت عند الجداول الطويلة إن كان مناسباً.
- Row height مريح وقابل للمس.
- محاذاة الأرقام المالية والكميات بشكل ثابت.
- Empty state داخل مساحة الجدول.
- Sort indicator واضح.
- لا تستخدم horizontal scrolling كحل افتراضي لكل شاشة؛ حدد الأعمدة الأساسية على Mobile أو اعرض Row Card.
- حافظ على اختيار الصفوف والفلاتر عند العودة من التفاصيل إذا كان ذلك ممكناً دون تعقيد.

### 14.5 Forms

- Labels ثابتة وليست Placeholder فقط.
- Group related fields.
- Inline validation قريب من الحقل.
- رسائل Backend validation تظهر بلغة واضحة ولا يتم استبدالها برسالة عامة دائماً.
- Save/Cancel واضحان.
- حماية من فقدان تعديلات غير محفوظة عند التنقل إذا كان ذلك عملياً.
- لا تعتمد على تعطيل زر Save وحده للتحقق؛ Backend هو المرجع النهائي.

### 14.6 Dialogs and Drawers

استخدم Dialog للتأكيد أو المهام القصيرة، وDrawer لعرض تفاصيل جانبية أو تعديل سريع. استخدم صفحة مستقلة للنماذج الطويلة أو الكيانات ذات تفاصيل كثيرة.

### 14.7 Common UI States

كل Page/Widget يجب أن يحدد بوضوح:

- Loading.
- Initial Empty.
- Filtered Empty.
- Error.
- Permission Denied.
- Not Available / Feature Disabled.
- Partial Data / Partial Failure.
- Stale or delayed data إذا كان المصدر يكشف ذلك.

لا تجعل `0` تعني `Unknown` أو `Unavailable`.

---

## 15. Responsive Layout

### Desktop

- Sidebar ثابت أو قابل للطي.
- Header موحد.
- Dashboard grid مرن، مع ترتيب منطقي للبطاقات والرسوم.
- Tables واسعة مع أعمدة ذات أولوية.

### Tablet

- Sidebar أضيق أو قابل للطي.
- بطاقات KPI في صفين عند الحاجة.
- الجداول تعرض الأعمدة الأساسية فقط أو تسمح بتفاصيل صف موسعة.

### Mobile

- Navigation عبر Drawer/Navigation مناسب.
- لا تصغّر Desktop Table حتى يصبح النص غير مقروء.
- استخدم cards أو row expansion لسجلات Orders/Products إذا كان ذلك أوضح.
- حافظ على الأزرار الأساسية قابلة للمس.
- النماذج تتحول إلى عمود واحد.
- الرسوم تستخدم Tooltip/summary بديل واضح للمس.

---

## 16. Data Integrity, Error Handling, and Security UX

1. كل بيانات Merchant page يجب أن تأتي من السياق المخوّل الحالي.
2. لا تستخدم client-side filtering لإخفاء سجلات متجر آخر؛ العزل مسؤولية Backend.
3. لا تخزن أسرار أو بيانات حساسة في local storage أو query strings.
4. حافظ على مسار CSRF المعتمد في كل mutation request.
5. لا تنفذ تغيير الحالة Optimistically إذا كان فشل العملية قد يسبب تضليلاً أو تعارضاً.
6. عند HTTP 401/403، اتبع آلية الجلسة والصلاحيات الحالية؛ لا تعالجها بتجاوز الحماية.
7. عند Conflict/Concurrency error، اعرض أن البيانات تغيرت واطلب إعادة تحميل السياق، ولا تعاود الإرسال تلقائياً بلا ضوابط.
8. رسائل الخطأ لا تكشف stack traces أو تفاصيل داخلية.
9. سجلات النشاط المعروضة يجب أن تكون من مصدر موثوق محفوظ.
10. التصدير والبحث والتفاصيل يجب أن تحترم Store/Tenant scope.

---

## 17. Page Acceptance Criteria

تعتبر الصفحة جاهزة للمراجعة عندما تتحقق النقاط التالية:

- [ ] لها هدف واضح ومستخدم معروف.
- [ ] ترتيب المعلومات يعكس أهمية العمل.
- [ ] كل Label يطابق معنى الحقل في Backend.
- [ ] جميع الأرقام المالية لها تعريف ومصدر وفترة.
- [ ] لا توجد حالات أو خيارات مخترعة في Frontend.
- [ ] جميع الأزرار مرتبطة بعملية حقيقية ومصرح بها.
- [ ] الفلاتر والبحث يطابقان ما يدعمه API.
- [ ] حالات Loading/Empty/Error/Forbidden مكتملة.
- [ ] الصفحة تعمل في RTL وعلى Desktop/Tablet/Mobile.
- [ ] لا يوجد تداخل أو قصّ أو Footer/Header overlay.
- [ ] لا توجد بيانات ثابتة أو placeholders تظهر كأنها بيانات حقيقية.
- [ ] روابط التفاصيل تفتح السجل الصحيح ضمن Tenant context.
- [ ] لا يوجد تغيير غير مقصود في API/DTO/Auth/CSRF/Cart/Checkout/Business Logic.
- [ ] الاختبارات الحالية ذات الصلة ما زالت ناجحة.

### 17.1 Acceptance Criteria إضافية لـ Overview

- [ ] Date Range يغيّر كل الـ widgets المرتبطة به باتساق.
- [ ] Sales منفصلة عن Collected Payments.
- [ ] AOV له denominator واضح.
- [ ] Chart لا يخلط مقاييس بوحدات غير متجانسة.
- [ ] Action Center يعرض سجلات حقيقية وروابط صحيحة.
- [ ] Order pipeline لا يخلط Order/Payment/Delivery statuses.
- [ ] Top Products يوضح هل الترتيب حسب الوحدات أم صافي المبيعات.

### 17.2 Acceptance Criteria إضافية لـ Orders

- [ ] البحث والفلاتر تعمل مع Pagination دون فقدان السياق.
- [ ] حالات Order وPayment وFulfillment وDelivery منفصلة.
- [ ] كل Action يظهر فقط عندما يسمح به Backend والصلاحية.
- [ ] Details totals تتطابق مع بيانات الطلب.
- [ ] Timeline يعرض أحداثاً محفوظة فقط.

### 17.3 Acceptance Criteria إضافية لـ Inventory

- [ ] لا يتم الخلط بين On Hand وAvailable وCommitted وUnavailable.
- [ ] المخزون المعروض يحدد مستوى التجميع: Product أم Variant/SKU.
- [ ] تعديل المخزون يتطلب سبباً إذا كان Backend يتطلبه.
- [ ] History يعكس القيمة والتغيير والفاعل بقدر ما يوفره المصدر.

---

## 18. تنفيذ تدريجي مقترح (No Big-Bang Redesign)

### Phase 0 — Evidence and Contract Mapping

- جرد صفحات Merchant Dashboard الحالية.
- جرد المكونات المشتركة.
- ربط كل حقل ظاهر بـ API/DTO/source.
- توثيق ما هو غير متاح أو غير موصول.
- توثيق الحالات الحقيقية للطلبات والمخزون.

**Deliverable:** Current UI Inventory + API/UI Mapping Matrix.

### Phase 1 — Design System and Shell

- Sidebar.
- Header.
- Page Header.
- Buttons.
- Cards.
- Tables.
- Badges.
- Forms.
- Dialogs/Drawers.
- Empty/Loading/Error States.
- RTL and Responsive foundations.

**Deliverable:** Shared Merchant UI Foundation.

### Phase 2 — Overview

- Date range consistency.
- KPI definitions.
- Action Center.
- Sales Chart.
- Order Pipeline.
- Inventory Snapshot.
- Top Products.
- Recent Orders.

**Deliverable:** Verified Merchant Overview.

### Phase 3 — Core Operations

- Orders List.
- Order Details.
- Products List.
- Product Details/Edit.
- Variants.
- Inventory.
- Delivery Zones.

**Deliverable:** Core operational flows visually consistent and contract-safe.

### Phase 4 — Supporting Workspaces

- Customers.
- Analytics/Reports.
- Discounts only if supported.
- Store/team settings only if supported.

**Deliverable:** Complete supported merchant navigation, without dead links.

### Phase 5 — Verification

- Responsive audit.
- Accessibility/keyboard audit.
- Loading/empty/error audit.
- Tenant isolation and permissions UX audit.
- API contract regression.
- Cart/Checkout regression.
- End-to-end merchant workflows.

---

## 19. API/UI Mapping Matrix Template

استخدم الجدول التالي قبل تنفيذ أي حقل أو Action جديد:

| Page | UI Element | Meaning / Formula | API Endpoint | DTO Field | Domain Source | Permission | State / Validation | Status |
|---|---|---|---|---|---|---|---|---|
| Overview | Net Sales | Must be explicitly defined | TBD | TBD | TBD | TBD | Date/status basis | Verify API |
| Overview | Orders | Count within selected range | TBD | TBD | TBD | TBD | Included statuses | Verify API |
| Orders | Payment Status | Actual payment state | TBD | TBD | TBD | View Orders | Actual enum only | Core/Verify |
| Products | SKU | Variant/product identifier | TBD | TBD | TBD | View/Edit Products | Unique constraints | Verify API |
| Inventory | Available Quantity | Sellable quantity | TBD | TBD | TBD | View Inventory | Reservation semantics | Verify API |
| Delivery | Zone Fee | Checkout delivery fee | TBD | TBD | TBD | Manage Delivery Zones | Checkout parity | Core/Verify |

**لا تتحول أي خانة `TBD` إلى implementation assumption.** يجب أن يملأها المراجع من الكود الفعلي والـ API contracts.

---

## 20. المرجع المقارن: ما الذي نتعلمه من المنصات؟

### Shopify Admin

نمط مفيد في تقسيم لوحة الإدارة إلى مجالات العمل الأساسية (Orders, Products, Customers, Analytics/Reports, Discounts, Settings) مع Sidebar وبحث مركزي. كما يفصل Shopify حالات الطلب والدفع والتنفيذ والإرجاع، ويعطي أدوات لتصفية الطلبات وتخصيص لوحات التحليلات. نستفيد من التنظيم وليس من نسخ الحالات أو الخصائص حرفياً.

### WooCommerce Analytics

نمط مفيد في توثيق تعريف المقاييس، وتقارير المبيعات والطلبات والمنتجات والعملاء والمخزون، مع Filters وجداول قابلة للفرز والتصدير. أهم درس لـ RetailFlow هو ضرورة تعريف Gross Sales وNet Sales وAOV والمرتجعات بوضوح قبل عرض أرقام Dashboard.

### BigCommerce

مرجع مقارن إضافي لفكرة توحيد إدارة عمليات المتجر داخل Control Panel، لكن ينبغي تقييم أي نمط بصري أو وظيفي على ضوء API/Domain في RetailFlow، لا على أساس أن المنصة المرجعية تدعمه.

---

## 21. المصادر الرسمية

> المصادر التالية للمقارنة وفهم الأنماط. لا تعني أن RetailFlow يجب أن ينسخ جميع الخصائص أو الحالات أو قيود الخطط الخاصة بهذه المنصات.

### Shopify

1. [Navigating the Shopify admin](https://help.shopify.com/en/manual/shopify-admin/shopify-admin-overview) — بنية Admin والـ Sidebar والبحث والأقسام الرئيسية.
2. [Managing orders](https://help.shopify.com/en/manual/fulfillment/managing-orders) — دورة الطلب وإدارته.
3. [Viewing and filtering orders](https://help.shopify.com/en/manual/fulfillment/managing-orders/viewing-orders) — البحث والفلاتر والـ Views.
4. [How order statuses work](https://help.shopify.com/en/manual/fulfillment/managing-orders/order-status) — فصل Order / Payment / Fulfillment / Return statuses.
5. [Products](https://help.shopify.com/en/manual/products) — تنظيم الكتالوج ومحتوى المنتج.
6. [Product details](https://help.shopify.com/en/manual/products/details/index) — تفاصيل المنتج وطرق تنظيمه وتعريف SKU.
7. [Adding and updating products](https://help.shopify.com/en/manual/products/add-update-products) — إنشاء وتعديل المنتج والـ Tags.
8. [Variants](https://help.shopify.com/en/manual/products/variants) — المنتج والمتغيرات وإدارة كل Variant.
9. [Inventory states](https://help.shopify.com/en/manual/inventory-and-locations/fundamentals/inventory-states) — On Hand / Available / Committed / Unavailable / Incoming.
10. [Managing inventory quantities](https://help.shopify.com/en/manual/inventory-and-locations/adjusting-inventory) — التعديل والفلاتر وسجل التغييرات.
11. [Inventory adjustment history](https://help.shopify.com/en/manual/inventory-and-locations/adjusting-inventory/adjustment-history) — من غيّر الكمية ومتى ولماذا.
12. [Customers](https://help.shopify.com/en/manual/customers) — ملفات العملاء وإدارة القائمة والشرائح.
13. [Managing customers](https://help.shopify.com/en/manual/customers/manage-customers) — بيانات العميل والملاحظات والعناوين والوسوم.
14. [Customer segmentation](https://help.shopify.com/en/manual/customers/customer-segmentation/create-customer-segments) — بناء الشرائح من شروط وفلاتر.
15. [Analytics overview dashboard](https://help.shopify.com/en/manual/reports-and-analytics/shopify-reports/overview-dashboard/index) — بطاقات المقاييس والفترات والمقارنات.
16. [Shopify reports](https://help.shopify.com/en/manual/reports-and-analytics/shopify-reports/report-types) — تصنيف التقارير حسب موضوع البيانات.
17. [Getting started with shipping](https://help.shopify.com/en/manual/fulfillment/getting-started) — إعداد المواقع ومجموعات الشحن والمناطق والأسعار.
18. [Shipping zones and rates](https://help.shopify.com/en/manual/fulfillment/setup/shipping-rates/setting-up-shipping-rates) — المناطق والرسوم والحدود.
19. [Discount types](https://help.shopify.com/en/manual/discounts/discount-types) — الأنواع والنطاق وشروط الخصم.
20. [User roles](https://help.shopify.com/en/manual/your-account/users/roles) — تنظيم الأدوار والصلاحيات.
21. [Store permissions](https://help.shopify.com/en/manual/your-account/users/roles/permissions/store-permissions) — صلاحيات الوصول إلى أجزاء الإدارة.

### WooCommerce

22. [Analytics and Sales Reports](https://woocommerce.com/document/woocommerce-analytics/) — تعريفات المقاييس وأدوات التصفية والتقارير والتصدير.
23. [Orders Report](https://woocommerce.com/document/woocommerce-analytics/orders-report/) — تقرير الطلبات والفلاتر والترتيب.
24. [Products Report](https://woocommerce.com/document/woocommerce-analytics/products-report/) — أعمدة تقرير المنتجات وصافي المبيعات.
25. [Customers Report](https://woocommerce.com/document/woocommerce-analytics/customers-report/) — حقول تقرير العملاء وطرق التصفية.
26. [Stock Report](https://woocommerce.com/document/woocommerce-analytics/stock-report/) — حالة المخزون والكمية والمنتج/المتغير.

---

## 22. القرار التصميمي النهائي

التنظيم الموصى به لـ RetailFlow هو:

**Overview → Orders → Products/Catalog → Inventory → Customers → Delivery Zones → Analytics/Reports → Conditional Settings/Promotions**.

ويجب تنفيذ هذا التنظيم تدريجياً، بعد mapping لكل صفحة مع API/DTO/Domain. الأولوية ليست إضافة المزيد من الصفحات؛ الأولوية جعل كل صفحة موجودة صحيحة المعنى، كاملة الحالات، سهلة الاستخدام، ومتصلة بإجراءات حقيقية.

**قاعدة الإغلاق:** لا تُعتبر Merchant Dashboard مكتملة لمجرد أن كل الروابط موجودة أو أن الواجهة تبدو متناسقة. تُعتبر مكتملة عندما يستطيع التاجر فهم بياناته وتنفيذ العمليات المدعومة بأمان، وعندما تكون كل الأرقام والحالات والإجراءات صحيحة ومتوافقة مع Backend.

---

## 23. Professionalization Addendum — Purpose, Authority, and Traceability

هذا الملحق جزء ملزم من المواصفة الأساسية، ويحوّل المبادئ العامة في الأقسام السابقة إلى متطلبات قابلة للتصميم والتنفيذ والاختبار. لا يلغي الأقسام 1–22 ولا يغيّر حدود المشروع أو قواعده؛ بل يضيف طبقة من الدقة التشغيلية والقياس والتحقق.

### 23.1 ترتيب أولوية المصادر

عند وجود تعارض أو غموض، اتبع هذا الترتيب:

1. **RetailFlow Domain and application behavior**: القواعد والحالات والانتقالات الفعلية في الكود.
2. **RetailFlow API contracts and DTOs**: شكل البيانات والعمليات المتاحة.
3. **RetailFlow authorization policies and security controls**: الصلاحيات والعزل وآليات الحماية.
4. **Approved product decisions and this specification**: متطلبات تجربة الاستخدام والتنظيم التي لا تتعارض مع ما سبق.
5. **External reference platforms**: مصادر إلهام ومقارنة، وليست مصدراً لحالات RetailFlow أو قواعده.

لا يجوز استخدام توثيق Shopify أو WooCommerce أو BigCommerce لإثبات أن RetailFlow يدعم ميزة أو حالة أو عملية بعينها.

### 23.2 Requirement classification

أضف أحد التصنيفات التالية إلى كل عنصر جديد أو معدل:

| Classification | Meaning | Implementation rule |
|---|---|---|
| `Confirmed` | مدعوم ومثبت من كود RetailFlow الحالي | يجوز توثيقه وتنفيذه ضمن العقد الحالي |
| `Contract-Verified` | موجود في API/DTO ومطابق لسلوك Domain | يجوز تنفيذه بعد اختبار contract المناسب |
| `UI-only` | تغيير عرض أو تنقل لا يضيف قدرة أعمال | يجوز بشرط عدم تغيير معنى البيانات |
| `Conditional` | يعتمد على Feature/Permission/Store capability | لا يظهر إلا عند تحقق الشرط من مصدر موثوق |
| `Not Available` | لا يوجد مصدر أو عملية فعلية | يعرض كغير متاح عند الحاجة، ولا يعرض كإجراء قابل للتنفيذ |
| `Out of Scope` | يتطلب تغييراً في Backend أو Business Rules أو Security | يتطلب قرار نطاق منفصلاً وموافقة صريحة |

### 23.3 Traceability requirement

كل UI Element له أثر على قرار التاجر أو بياناته أو عملياته يجب أن يكون قابلاً للتتبع إلى واحد أو أكثر من التالي:

- Requirement ID.
- Page / Component ID.
- API endpoint and HTTP method، إن وجد.
- Request/Response DTO field، إن وجد.
- Domain entity/property/state/transition، إن وجد.
- Authorization policy/permission، إن وجد.
- Validation and error codes.
- Automated test أو test case.

يُمنع اعتماد عبارة عامة مثل “backend supports it” دون تحديد الدليل. وعندما لا ينطبق حقل على عنصر عرضي، اكتب `N/A` مع السبب بدلاً من ترك خانة فارغة.

---

## 24. Metric Dictionary and Reporting Contract

### 24.1 الهدف

إنشاء مرجع واحد لتعريف كل مقياس مالي أو تشغيلي يظهر في Overview أو Analytics أو Orders أو Products أو Customers. يجب ألا يُعرّف المقياس مرة في Overview بطريقة ومرة أخرى في Report بطريقة مختلفة.

### 24.2 Metric Definition Record

يجب أن يحتوي كل Metric على سجل موثق بالحقول التالية:

| Field | Required content |
|---|---|
| Metric ID | معرف ثابت مثل `METRIC-NET-SALES` |
| Display name | الاسم الظاهر بالعربية/الإنجليزية |
| Business meaning | المعنى التجاري بدقة، لا وصف واجهة فقط |
| Formula | المعادلة أو قاعدة التجميع الرسمية |
| Numerator / Denominator | مكونات النسبة أو المتوسط، عند انطباقها |
| Date basis | Order Created / Payment Captured / Refund Processed / غير ذلك حسب المصدر |
| Included states | الحالات الفعلية الداخلة في الحساب |
| Excluded states | الحالات المستبعدة وسبب الاستبعاد |
| Refund treatment | هل تخصم المرتجعات؟ وفي أي تاريخ؟ |
| Discount treatment | كيف تعامل الخصومات؟ |
| Shipping and tax | هل تدخل في المؤشر أم تعرض منفصلة؟ |
| Currency | عملة المؤشر ومصدرها وقاعدة التعامل مع تعدد العملات |
| Precision and rounding | عدد المنازل وقاعدة التقريب |
| Source | endpoint/DTO أو مصدر التقرير المعتمد |
| Freshness | متى تحدث البيانات وكيف يعلن عمرها |
| Empty/unknown behavior | الفرق بين صفر وغياب البيانات وعدم توفر المقياس |
| Owner and approval | الجهة التي اعتمدت تعريف المقياس وتاريخ الاعتماد |

لا يُعد أي KPI معتمداً قبل اكتمال جميع الحقول المنطبقة عليه. إذا لم يوفر Backend مكوناً مطلوباً، لا تستنتجه الواجهة بعملية حسابية غير معتمدة.

### 24.3 Financial metrics — rules to verify, not assumed formulas

المعادلات التالية أمثلة تعريفية من WooCommerce Analytics، وليست سياسة مالية ملزمة لـ RetailFlow:

| Reference metric | WooCommerce documented meaning | RetailFlow decision |
|---|---|---|
| Gross Sales | سعر بيع المنتجات × الكمية، قبل إرجاع المنتجات والخصومات والضرائب والشحن | TBD — verify backend/report definition |
| Net Sales | Gross Sales − Returns − Coupons | TBD — verify backend/report definition |
| Total Sales | Gross Sales − Returns − Coupons + Taxes + Shipping | TBD — verify backend/report definition |
| Orders | عدد الطلبات الجديدة في الفترة | TBD — define included order states and date basis |
| AOV | Net Sales ÷ Orders | TBD — define eligible order denominator |
| Items Sold | عدد الوحدات المباعة | TBD — define returns/cancellations treatment |

مرجع WooCommerce يوضح أيضاً أن المرتجعات في تحليلاته قد تظهر بتاريخ الإرجاع، بينما يعتمد نوع التاريخ في تقارير الإيراد والطلبات على إعداد Date Type. هذا مثال واضح على أن اختيار التاريخ جزء من تعريف المقياس، وليس مجرد تنسيق في الواجهة. المصدر: [WooCommerce Analytics and Sales Reports](https://woocommerce.com/document/woocommerce-analytics/).

### 24.4 Date semantics

يجب توثيق Date Basis على مستوى التقرير والمؤشر، وعدم استخدام كلمة “Date” وحدها في الفلاتر أو عناوين الأعمدة عندما يكون المعنى ملتبساً.

قيم محتملة للتوثيق فقط، ولا تُستخدم إلا إذا كان النظام يوفرها:

- `Order Created At`.
- `Payment Captured At` / `Paid At`.
- `Refund Processed At`.
- `Order Completed At`.
- `Inventory Adjustment At`.

قواعد التطبيق:

1. يوضح كل تقرير التاريخ الذي يحدد انتماء السجل إلى الفترة.
2. لا تقارن تقريرين يستخدمان تاريخين مرجعيين مختلفين دون تحذير ظاهر.
3. يجب أن تستخدم Widgets في Overview نفس Date Range ونفس Date Basis عندما تزعم أنها تعرض السياق نفسه.
4. قد تحتاج مؤشرات مختلفة إلى Date Basis مختلف؛ لا تفرض تاريخاً واحداً عليها لمجرد توحيد واجهة الفلترة.
5. المنطقة الزمنية المستخدمة في الحدود اليومية والأسبوعية يجب أن تكون معروفة ومحددة من إعداد معتمد أو من Backend.
6. وضّح هل نهاية الفترة شاملة أم حصرية، واستخدم القاعدة نفسها في الواجهة والطلبات والـ exports.

### 24.5 Comparison calculations

عند عرض نسبة التغير:

`Change % = ((Current Period - Comparison Period) / Comparison Period) × 100`

لكن يجب تحديد السلوك للحالات الخاصة:

- إذا كانت قيمة المقارنة صفراً، لا تعرض `Infinity` أو نسبة غير معرفة؛ اعرض `No comparable baseline` أو وصفاً معتمداً.
- إذا كانت بيانات المقارنة غير متاحة، أخفِ النسبة ولا تستبدلها بصفر.
- إذا كانت قيمة المقارنة سالبة أو كان المقياس غير قابل للمقارنة حسابياً، لا تستخدم المعادلة آلياً؛ عرّف سلوكاً خاصاً بالمقياس.
- اعرض القيمة الحالية وقيمة المقارنة أو توضيح الفترة حتى لا تكون النسبة وحدها بلا سياق.
- لا تستخدم اللون وحده للدلالة على تحسن أو تراجع؛ اعرض نصاً أو رمزاً واضحاً، ولا تفترض أن ارتفاع كل مؤشر إيجابي.

### 24.6 Zero, null, unavailable, and partial data

يجب التمييز بين الحالات التالية في جميع التقارير والبطاقات والجداول:

| State | Meaning | UI treatment |
|---|---|---|
| `0` | المصدر أكد أن القيمة تساوي صفراً | اعرض 0 مع وصف طبيعي |
| `null` / absent | لا توجد قيمة في الاستجابة | اعرض Not available أو — وفق السياق، ولا تخترع صفراً |
| `Loading` | المصدر لم يكتمل بعد | Loading state دون قيمة نهائية مضللة |
| `Error` | تعذر الحصول على القيمة | Error state وإمكانية إعادة المحاولة إذا كانت آمنة |
| `Partial` | جزء من مصادر الصفحة لم يكتمل | اذكر أن البيانات جزئية وحدد الجزء المتأثر |
| `Stale` | المصدر يعلن أن القيمة قديمة | اعرض وقت آخر تحديث أو إشارة واضحة |

### 24.7 Currency and rounding

- لا تجمع مبالغ بعملات مختلفة في KPI واحد ما لم يوفر النظام عملية تحويل معتمدة وسعر صرف وتاريخاً موثقين.
- العملة الظاهرة يجب أن تأتي من سياق المتجر/الطلب أو من عقد التقرير، لا من قيمة مكتوبة ثابتة في React.
- لا تقرّب القيم قبل التجميع إذا كان التقريب المبكر يغيّر الإجمالي؛ اتبع precision المعتمد في Backend.
- اعرض تنسيق المبالغ بصورة موحدة في KPI والجدول والتفاصيل والتصدير.
- يجب أن يحافظ Order Total في القائمة والتفاصيل والتقارير على التعريف نفسه.

### 24.8 Metric acceptance gate

لا يُعتمد أي KPI حتى يمر بالآتي:

- [ ] تعريف العمل واضح ومعتمد.
- [ ] المعادلة ومكونات البسط/المقام محددة.
- [ ] Date Basis والحالات الداخلة والمستبعدة موثقة.
- [ ] معالجة الخصومات والمرتجعات والشحن والضريبة موثقة.
- [ ] المصدر الفعلي في API/DTO/Domain أو Reporting Service معروف.
- [ ] العملة والتقريب وحدود الفترة معروفة.
- [ ] الصفر والبيانات المفقودة والفشل الجزئي لها حالات عرض منفصلة.
- [ ] اختبار يطابق قيمة UI مع dataset أو نتيجة backend مرجعية.

---

## 25. Merchant Workflows and Action Model

### 25.1 Workflow inventory

يجب تصميم صفحات RetailFlow حول مهام التاجر الفعلية، لا حول أسماء المكونات فقط. على الأقل، وثّق الرحلات التالية بحسب القدرات الموجودة:

| Workflow ID | User goal | Entry point | Successful outcome | Dependency |
|---|---|---|---|---|
| `WF-MER-001` | معرفة حالة المتجر وأهم المهام | Overview | الوصول إلى إجراء أو تقرير مناسب | Overview data sources |
| `WF-MER-002` | العثور على طلب وفهم حالته | Orders | فتح الطلب الصحيح دون خلط status dimensions | Orders API and authorization |
| `WF-MER-003` | تنفيذ إجراء مسموح على طلب | Order Details | نجاح transition مع تأكيد Backend | Domain transition and permission |
| `WF-MER-004` | إنشاء أو تعديل منتج | Products | حفظ المنتج والتحقق من البيانات | Product endpoints and validations |
| `WF-MER-005` | فهم متغيرات المنتج | Product Details | تمييز SKU والسعر والكمية لكل Variant | Variant contract |
| `WF-MER-006` | مراجعة أو تعديل المخزون | Inventory | رؤية الكمية الصحيحة أو حفظ adjustment مصرح به | Inventory domain and concurrency |
| `WF-MER-007` | مراجعة منطقة توصيل | Delivery Zones | فهم أثر الإعداد على الطلبات المستقبلية | Delivery zone contract |
| `WF-MER-008` | فهم أداء المتجر | Analytics | الانتقال من KPI إلى تفاصيل السجلات | Metric dictionary and report source |
| `WF-MER-009` | مراجعة ملف عميل | Customers | رؤية بيانات المتجر المصرح بها فقط | Customer scope and privacy |

هذه الرحلات توثيق لتجربة الاستخدام؛ ليست تأكيداً على وجود كل endpoint أو قدرة في RetailFlow.

### 25.2 Workflow specification template

لكل رحلة، اكتب:

1. Actor and required permission.
2. Preconditions.
3. Entry point and current context.
4. User steps.
5. Expected API calls (إن وجدت) بالترتيب.
6. Domain validation and allowed transitions.
7. Success state and visible confirmation.
8. Validation failure state.
9. Authorization failure state.
10. Conflict/concurrency behavior.
11. Network/server failure and retry rules.
12. Navigation/back behavior and context retention.
13. Audit/event evidence عند توفره.
14. Automated tests and manual acceptance cases.

### 25.3 Action contract

كل زر أو menu item أو bulk action يجب أن يملك تعريفاً موحداً:

| Field | Requirement |
|---|---|
| Action ID | معرف ثابت وفريد |
| Label | فعل واضح يصف النتيجة المتوقعة |
| Entity | السجل أو مجموعة السجلات المستهدفة |
| Preconditions | الحالة الحالية والشروط المطلوبة |
| Permission | الصلاحية الفعلية المطلوبة |
| Backend operation | endpoint/method أو command المعتمد |
| Confirmation | هل يلزم تأكيد؟ ولماذا؟ |
| Pending state | كيفية منع التكرار أثناء التنفيذ |
| Success feedback | رسالة وتحديث سياق موثوق |
| Failure feedback | Validation / Forbidden / Conflict / Network / Server |
| Idempotency | هل يمكن إعادة المحاولة بأمان؟ ومن يحدد ذلك؟ |
| Tests | الاختبارات التي تثبت السلوك |

لا تُظهر إجراءً لمجرد أن له معنى شائعاً في منصة تجارة أخرى. يجب أن يكون متاحاً في Domain وAPI ومسموحاً للمستخدم.

### 25.4 Action Center lifecycle

يجب أن تكون كل Action Item قابلة للتفسير والتتبع. أضف إلى مواصفة Action Center ما يلي:

- **Source record:** المرجع الحقيقي للسجل أو مجموعة السجلات.
- **Eligibility rule:** الشرط الذي يجعل العنصر يظهر.
- **Priority rule:** قاعدة الأولوية ومصدرها؛ لا تستخدم ترتيباً اعتباطياً.
- **Age basis:** الحدث أو timestamp الذي يبدأ منه حساب العمر.
- **Freshness:** وقت آخر تحقق من صلاحية المهمة، إذا كان المصدر يوفره.
- **Resolution rule:** متى تختفي المهمة أو تتحول إلى حالة مكتملة.
- **Stale action protection:** أعد التحقق من الحالة قبل تنفيذ إجراء على سجل ربما تغير.
- **Permission behavior:** لا تعرض إجراءً لا يملكه المستخدم، ولا تعتمد على إخفائه كحماية وحيدة.
- **Grouping:** لا تجمع عناصر مختلفة في المعنى أو الإجراء تحت عداد واحد مضلل.
- **Empty state:** اشرح عدم وجود مهام، ولا تخلق تحذيرات لمجرد ملء المساحة.

### 25.5 Operational feedback

- اقرأ حالة النجاح من استجابة Backend أو من إعادة قراءة موثوقة، لا من تغيير محلي متفائل عندما تكون العملية حساسة.
- في حالة Conflict، أوقف إعادة الإرسال التلقائي، وضّح أن السجل تغير، ووفّر إعادة تحميل صريحة.
- عند فشل عنصر واحد ضمن إجراء متعدد، اعرض نتائج كل سجل أو مجموعة نتائج واضحة؛ لا تعرض نجاحاً شاملاً إذا كانت النتيجة جزئية.
- لا تعرض Toast نجاح قبل تأكيد العملية.
- لا تفقد فلاتر القائمة أو موضع المستخدم بعد فتح التفاصيل والعودة، ما لم يسبب ذلك تضارباً مع سياق أمني أو بيانات قديمة.

---

## 26. Saved Views, Search, Filters, and Bulk Operations

### 26.1 الهدف

تطوير صفحات Orders وProducts وأي قائمة تشغيلية إلى Workspaces تساعد التاجر على تكرار المهام الشائعة بسرعة. هذا نمط موجود في Shopify، حيث يمكن تخصيص Views عبر filters وsorting وcolumns وحفظها، مع دعم bulk actions. نستفيد من الفكرة فقط إذا كانت قابلة للتنفيذ ضمن قدرات RetailFlow.

مرجع: [Shopify — Searching and viewing orders](https://help.shopify.com/en/manual/fulfillment/managing-orders/viewing-orders/searching-orders).

### 26.2 Search contract

لكل حقل بحث، وثّق:

- Entity and fields searched.
- Exact vs partial matching.
- Case/diacritic/whitespace normalization rules.
- Whether search spans all records or current page only.
- Minimum input behavior and debounce behavior.
- Empty query behavior.
- No-results state.
- Error and retry behavior.
- Authorization and tenant scope enforced by Backend.

لا تعرض عبارة “Search all orders” إذا كان التنفيذ يبحث في السجلات الموجودة في الصفحة الحالية فقط.

### 26.3 Filter contract

لكل Filter:

- المصدر: API field أو server-supported query parameter.
- نوع القيمة: enum/date range/text/numeric range/boolean.
- قواعد التوافق بين الفلاتر.
- هل الفلتر يتطلب صلاحية أو capability معينة؟
- هل يعمل Server-side أم Client-side؟
- كيف يظهر ضمن Active Filter Chips؟
- كيف يتم مسحه منفرداً أو مع جميع الفلاتر؟
- هل يحافظ على الفلاتر عند الانتقال للتفاصيل والعودة؟

استخدم Server-side filtering عندما تكون القائمة paginated من الخادم، إلا إذا ثبت أن dataset كامل موجود في العميل ومسموح بذلك. لا تطبق فلترة على صفحة واحدة ثم تعرض النتيجة باعتبارها نتيجة كل السجلات.

### 26.4 Saved Views — conditional capability

إذا كان حفظ Views مدعوماً حالياً أو أُجيز ضمن نطاق مستقل، يجب أن تتضمن View:

- Name and optional description.
- Filter definition.
- Sort field and direction.
- Visible columns and column order.
- Page size preference إذا كان ذلك مناسباً.
- Owner/scope: personal أو shared، ويجب أن يكون هذا محدداً من المنتج والـ Backend.
- Created/updated metadata إذا كان المصدر يوفرها.

قواعد مهمة:

1. يجب ألا تتجاوز View صلاحيات المستخدم أو نطاق Store/Tenant.
2. يجب التحقق من صحة الفلاتر والأعمدة عند تحميل View قديمة إذا تغير API contract.
3. لا تفترض أن Views مشتركة بين المستخدمين؛ حدد ملكيتها صراحة.
4. لا تخزن بيانات حساسة في URL أو local storage.
5. إذا لم تدعم RetailFlow حفظ Views، يمكن حفظ حالة عرض مؤقتة ضمن الصفحة فقط، مع تسميتها بوضوح وعدم الإيحاء بأنها دائمة.

### 26.5 Bulk selection and bulk actions

لا تضف Selection Checkboxes إلا إذا كان هناك Action حقيقي ومصرح به على مجموعة سجلات.

يجب تحديد:

- هل التحديد يقتصر على الصفحة الحالية أم يشمل جميع نتائج الفلتر؟
- كيف يعلن العدد المحدد؟
- ماذا يحدث عند تغيير الصفحة أو الفلاتر؟
- كيف يتم التعامل مع سجل لم يعد مطابقاً أو لم يعد مسموحاً؟
- هل العملية Atomic أم Partial Success؟
- هل لكل سجل نتيجة منفصلة؟
- هل هناك حد أعلى لحجم المجموعة؟
- هل الإجراء قابل لإعادة المحاولة بأمان؟
- ما Confirmation المطلوب؟

لا تنفذ Bulk Update عبر تكرار استدعاءات Frontend غير المنضبطة إذا لم يكن هناك عقد موثوق يدعمها. ولا تنشئ endpoint جماعياً ضمن هذه الوثيقة.

### 26.6 Table workspace requirements

- وضّح عدد النتائج وإجماليها إذا كان الخادم يعيد الإجمالي.
- اجعل حالة الفرز والفلاتر مرئية.
- حافظ على ترتيب الأعمدة ومعناها على Desktop.
- أعطِ لكل عمود وصفاً واضحاً وقيمة fallback سليمة.
- لا تخفِ معلومة حرجة مثل Order Number أو Total أو حالة أساسية عند الانتقال إلى Mobile.
- استخدم رابطاً واضحاً للتفاصيل، ولا تجعل الصف كله clickable إذا كان يحتوي على controls متداخلة تسبب التباساً بلوحة المفاتيح.
- اجعل اختيار الصف والإجراءات الجماعية قابلة للاستخدام دون فأرة.
- عرّف Pagination: page index/size، total count إن توفر، وسلوك العودة.

---

## 27. Merchant Design System and Component Contracts

### 27.1 Design system objective

يجب أن تنتقل المواصفة من وصف بصري عام إلى نظام مكونات يمكن تنفيذه ومراجعته. BigCommerce توثق BigDesign بوصفه مجموعة React components وdesign guidelines وUX patterns وأدوات Figma متناسقة؛ الدرس لـ RetailFlow هو توحيد التصميم والتوثيق والسلوك، وليس استخدام BigDesign نفسه أو نسخ مظهره.

مرجع: [BigCommerce — Designing the UI / BigDesign](https://docs.bigcommerce.com/developer/docs/integrations/apps/guide/ui).

### 27.2 Design tokens

يجب إنشاء Token Reference مركزي وعدم استخدام قيم ألوان أو مسافات متفرقة داخل الصفحات.

المجموعات المطلوبة:

| Token group | Required tokens |
|---|---|
| Color | canvas, surface, surface-raised, border, text-primary, text-secondary, accent, success, warning, danger, info, focus-ring |
| Typography | font-family, font-size scale, font-weight scale, line-height scale, letter spacing |
| Spacing | spacing scale موحد |
| Radius | radius scale للمكونات والأسطح |
| Shadow | elevation levels المستخدمة فعلياً |
| Layout | sidebar width/collapsed width, header height, content max width, page gutters |
| Motion | durations/easing مع احترام reduced-motion |
| Z-index | طبقات header/sidebar/dropdown/dialog/toast بما يمنع التداخل غير المقصود |
| Breakpoints | نقاط الانتقال المعتمدة من المشروع |

لا تضع قيماً رقمية جديدة إذا كان RetailFlow يملك Tokens مستخدمة بالفعل؛ راجعها أولاً ثم وحّد أو صحح التناقضات. لا تعتمد اللون وحده لعرض الحالة، ولا تضف ألواناً زخرفية لكل بطاقة.

### 27.3 Typography and content system

- استخدم Font family موحداً ومتاحاً في بيئة النشر.
- عرّف Scale للعناوين والنصوص والبيانات الرقمية والنص المساعد.
- لا تستخدم حجم خط صغيراً لإخفاء كثافة المعلومات؛ أعد تنظيم المحتوى أولاً.
- حافظ على محاذاة الأرقام والكميات والمبالغ.
- استخدم الأسماء التقنية بالإنجليزية عندما يكون ذلك أوضح، مع شرح عربي عند الحاجة.
- يجب أن تكون رسائل الخطأ والتعليمات محددة وقابلة للتصرف، لا رسائل مثل “Something went wrong” دون سياق.

### 27.4 Shared component inventory

يجب أن تكون للمكونات التالية مواصفات موحدة قبل اعتمادها في صفحات متعددة:

| Component | Required variants/states |
|---|---|
| App Shell | expanded/collapsed sidebar, mobile drawer, active navigation |
| Page Header | title, description, breadcrumb, primary/secondary actions |
| Button | primary, secondary, tertiary/ghost, danger, loading, disabled |
| Icon Button | accessible name, tooltip behavior, focus state |
| KPI Card | default, loading, unavailable, error, comparison, clickable/non-clickable |
| Status Badge | semantic type, text label, optional icon; never color-only |
| Data Table | default, sortable, selected, loading, empty, error, responsive representation |
| Filter Bar | active chips, clear one, clear all, applied/pending states |
| Search Field | idle, typing, results, empty, error, clear |
| Pagination | disabled edges, current page, page size, loading |
| Form Field | default, hint, required, invalid, disabled, read-only |
| Dialog/Drawer | open, close, loading, validation, focus management |
| Toast/Inline Alert | success, info, warning, error, persistent/dismissible behavior |
| Empty State | first-use, no-data, filtered-empty, unavailable |
| Skeleton | shape matching content; no misleading fake values |
| Chart | loading, no-data, error, tooltip, legend, accessible data alternative |

### 27.5 Component behavior contract

لكل Component مستخدم عبر أكثر من صفحة يجب توثيق:

- Component name and purpose.
- Props / accepted inputs.
- Events / callbacks.
- Controlled vs uncontrolled behavior.
- Semantic HTML and accessibility name/role/value.
- Visual variants and design tokens.
- Interaction states.
- Responsive behavior.
- RTL behavior.
- Loading and error behavior.
- Empty/disabled behavior.
- Unit and visual regression tests.
- Example usage and prohibited usage.

لا تضع Business Logic أو قواعد تسعير أو انتقال حالات Domain داخل Shared UI Components.

### 27.6 Layout and density

- احتفظ بهرمية ثابتة: Page Header ثم Controls ثم Summary عند الحاجة ثم Main Content ثم Supporting Content.
- استخدم 12-column grid كخيار تنظيمي على الشاشات الواسعة فقط إذا كان متوافقاً مع layout الحالي؛ لا تجبر كل صفحة على نفس توزيع البطاقات.
- وفّر density مناسبة للبيانات التشغيلية دون التضحية بوضوح النص أو قابلية النقر.
- لا تجعل كل قسم Card مستقلة؛ استخدم الحدود والأسطح عندما توضح وحدة معلومات حقيقية.
- حدّد عرض محتوى مناسباً؛ لا تجعل الجداول والرسوم تمتد بلا حدود على الشاشات فائقة الاتساع.
- اعتمد تبايناً واضحاً بين الخلفية والأسطح وحدود العناصر والنصوص.

### 27.7 Visual consistency rules

- Primary action واحد واضح لكل مساحة عمل قدر الإمكان.
- Danger color محجوز للعمليات الخطرة أو الحالات التي تعني خطراً حقيقياً.
- الألوان الدلالية ثابتة بين الصفحات.
- كل Status Badge تحتوي على نص الحالة الرسمي أو تسمية معتمدة.
- أيقونات من مكتبة واحدة، بحجم وسماكة متسقين.
- لا تستخدم Animation لعرض معلومات أساسية أو لإخفاء تأخر البيانات.
- احترم `prefers-reduced-motion`.
- لا تجعل hover هو الوسيلة الوحيدة لاكتشاف إجراء أو معلومة.

---

## 28. RTL, Localization, and Responsive Behavior — Detailed Rules

### 28.1 RTL correctness

يجب اختبار العربية والإنجليزية والأرقام المختلطة معاً. لا يكفي ضبط `direction: rtl` على مستوى الصفحة فقط.

- استخدم logical CSS properties مثل `margin-inline` و`padding-inline` و`inset-inline` بدلاً من left/right عندما يكون ذلك مناسباً.
- افصل اتجاه النص عن اتجاه الواجهة عند عرض Order IDs وSKUs والبريد الإلكتروني والروابط والهواتف.
- استخدم `dir="ltr"` أو عزل BiDi مناسباً للقيم التي يجب أن تقرأ من اليسار إلى اليمين.
- لا تعكس الأيقونات غير الاتجاهية؛ اعكس فقط الرموز التي تتغير دلالتها مع اتجاه الحركة أو التقدم.
- Breadcrumbs وPagination وStepper وDrawer يجب أن تتبع RTL دون قلب دلالة الأيقونات خطأً.
- اختبر النص الطويل المختلط مثل اسم عربي + SKU لاتيني + رقم طلب + مبلغ.
- اعتمد صيغة واحدة للتاريخ والوقت والعملة، ولا تخلط التقويم أو المنطقة الزمنية بين الأقسام.

### 28.2 Responsive behavior matrix

| Area | Desktop | Tablet | Mobile |
|---|---|---|---|
| Navigation | Sidebar expanded/collapsed | Collapsed or drawer based on space | Drawer with clear current page |
| Header | Full actions and breadcrumb | Reduced secondary controls | Compact title and prioritized actions |
| KPI | Multi-column grid | Wrapped grid | One/two columns according to readability |
| Tables | Full priority columns | Essential columns or expandable row | Record cards or carefully scoped horizontal table |
| Forms | Multi-column where useful | Reduced columns | Single column |
| Charts | Full chart and legend | Responsive chart | Summary plus touch-friendly chart |
| Dialogs | Centered dialog | Dialog sized to viewport | Full-screen/sheet when appropriate |
| Action Center | Detailed task rows/cards | Condensed | Stacked cards with primary action accessible |

### 28.3 Table behavior on narrow screens

لا يُسمح بتصغير خط الجدول حتى يصبح غير مقروء كحل responsive.

- حدّد الأعمدة الأساسية لكل جدول.
- انقل التفاصيل الثانوية إلى Row Details أو صفحة السجل.
- احتفظ بعناصر التعريف والحالة والإجمالي التي يحتاجها التاجر لاتخاذ قرار سريع.
- استخدم horizontal scrolling فقط عندما يكون الجدول ثنائي الأبعاد بطبيعته ولا يوجد بديل أوضح؛ وضّح للمستخدم وجوده.
- لا تخفِ controls خلف hover على الأجهزة اللمسية.

### 28.4 Responsive acceptance

اختبر على الأقل:

- عرض 320 CSS px لتدفق المحتوى الرأسي وفق WCAG Reflow، مع مراعاة الاستثناءات الخاصة بالجداول الثنائية الأبعاد.
- عرض هاتف شائع أكبر من ذلك.
- Tablet portrait/landscape.
- Desktop viewport متوسط وواسع.
- Browser zoom 200% و400% حيث ينطبق معيار Reflow.
- شريط جانبي مفتوح ومغلق، وDialog/Drawer مفتوح، ورسائل Toast ظاهرة.

لا تعتمد أسماء Breakpoints قياسية من إطار عمل دون فحص إعدادات مشروع RetailFlow الحالية.

---

## 29. Accessibility Requirements — WCAG 2.2 AA Target

### 29.1 Conformance target

هدف المواصفة هو **WCAG 2.2 Level AA** للصفحات والعمليات التي تقع ضمن نطاق Merchant Dashboard. هذا هدف قبول يجب اختباره، وليس ادعاءً بأن المنتج متوافق بالفعل.

المصدر المعياري: [W3C — Web Content Accessibility Guidelines (WCAG) 2.2](https://www.w3.org/TR/WCAG22/).

### 29.2 Keyboard and focus

- كل وظيفة قابلة للاستخدام عبر Keyboard دون الحاجة إلى Mouse، باستثناء الوظائف التي تعتمد طبيعتها الأساسية على مسار حركة حر.
- ترتيب Tab منطقي ومتوافق مع ترتيب المحتوى وRTL.
- لا توجد Keyboard Traps.
- Focus indicator ظاهر ومميز.
- العناصر التي تستقبل Focus يجب ألا تُحجب بالكامل بواسطة Header أو Footer ثابت أو Dialog غير مناسب.
- عند فتح Dialog/Drawer، ينتقل Focus إلى موضع مناسب، ويبقى ضمن المحتوى modal عند الحاجة، ويعود إلى العنصر الذي فتحه عند الإغلاق.
- القوائم المنسدلة والجداول ذات التفاعل يجب أن تتبع Keyboard patterns مفهومة ومتسقة.

المراجع: [Keyboard](https://www.w3.org/WAI/WCAG22/Understanding/keyboard) و[Focus Not Obscured (Minimum)](https://www.w3.org/WAI/WCAG22/Understanding/focus-not-obscured-minimum).

### 29.3 Contrast and non-color cues

- النص العادي: Contrast ratio لا يقل عن 4.5:1.
- النص الكبير: لا يقل عن 3:1.
- يجب فحص النص داخل Buttons وBadges وTables وDisabled states ذات النص المقروء.
- لا تعتمد على اللون وحده لتمييز الحالة أو الخطأ أو النجاح؛ أضف نصاً أو رمزاً أو وصفاً.
- لا تستخدم لوناً فاتحاً جداً للنص الثانوي بحيث يتعذر قراءته.

المرجع: [W3C — Contrast Minimum](https://www.w3.org/WAI/WCAG22/Understanding/contrast-minimum).

### 29.4 Target size and pointer interaction

- يجب أن تحقق أهداف التفاعل متطلبات WCAG 2.2 SC 2.5.8، ومنها شرط 24×24 CSS px أو الاستثناء المناسب المنصوص عليه في المعيار.
- عند وجود أيقونات صغيرة أو عناصر متقاربة، عالج المسافات أو وفر مساحة تفاعل مناسبة.
- لا تجعل Hover-only هو المدخل الوحيد لعمليات أو معلومات ضرورية.
- يجب أن تكون Tooltip والمحتويات التي تظهر عند hover/focus قابلة للوصول والديمومة والإغلاق وفق الحالات المنطبقة.

المرجع: [W3C — Target Size (Minimum)](https://www.w3.org/WAI/WCAG22/Understanding/target-size-minimum).

### 29.5 Reflow and zoom

- يجب أن يعاد تدفق المحتوى دون فقد المعلومات أو الوظيفة عند عرض مكافئ لـ 320 CSS px، مع الاستثناءات المعيارية للمحتوى ثنائي الأبعاد مثل بعض الجداول.
- لا تفرض التمرير الأفقي على الصفحة بأكملها؛ إن لزم التمرير في جدول، فليكن محصوراً في الجدول.
- لا يُفقد محتوى أو إجراء أساسي عند تكبير المتصفح.

المرجع: [W3C — Reflow](https://www.w3.org/WAI/WCAG22/Understanding/reflow).

### 29.6 Forms and validation

- لكل Input Label واضح مرتبط به دلالياً.
- لا تستخدم Placeholder كبديل وحيد عن Label.
- وضّح الحقول المطلوبة قبل الإرسال.
- اربط رسالة الخطأ بالحقل المعني، واذكر المشكلة وطريقة إصلاحها عند الإمكان.
- لا تكتفِ بتغيير لون الحد لإظهار الخطأ.
- حافظ على البيانات المدخلة عند ظهور validation error ما لم يكن الاحتفاظ بها غير آمن.

المرجع: [W3C — Labels or Instructions](https://www.w3.org/WAI/WCAG22/Understanding/labels-or-instructions).

### 29.7 Charts and data visualization

- لا تجعل الرسم الوسيلة الوحيدة للوصول إلى بيانات مهمة؛ وفر ملخصاً نصياً أو جدول بيانات متاحاً.
- يجب أن تكون نقاط الرسم وTooltip والـ Legend قابلة للفهم باستخدام لوحة المفاتيح أو بديلاً مناسباً.
- وضّح الوحدة والعملة والفترة على الرسم.
- لا تعتمد على اللون وحده للتمييز بين السلاسل؛ استخدم أسماء وأنماطاً أو رموزاً مساعدة.
- لا تضع معلومات مالية مهمة داخل صورة أو SVG بلا بديل نصي.

### 29.8 Accessibility test checklist

- [ ] Keyboard-only pass للرحلات الأساسية.
- [ ] Focus visible وFocus order صحيحان.
- [ ] لا يوجد keyboard trap.
- [ ] Dialog/Drawer focus management صحيح.
- [ ] Contrast ratios مفحوصة آلياً ويدوياً.
- [ ] Touch targets تحقق WCAG 2.2 AA أو تنطبق حالة استثناء موثقة.
- [ ] Forms لها labels وأخطاء مرتبطة.
- [ ] Status لا يعتمد على اللون فقط.
- [ ] Charts لها بديل بيانات مناسب.
- [ ] Reflow/zoom لا يفقدان المعلومات أو العمليات.
- [ ] فحص قارئ شاشة أساسي للـ navigation والجداول والنماذج والحالات الديناميكية.

---

## 30. Data Freshness, Performance, and Resilience

### 30.1 Freshness contract

لكل Data Source أو Report، حدّد:

- مصدر البيانات.
- هل هو real-time أم cached أم pre-aggregated؟
- آخر وقت تحديث متاح من المصدر.
- مدة freshness المطلوبة إن كانت محددة من المنتج.
- هل يستطيع المستخدم إعادة التحديث؟
- هل إعادة التحديث آمنة ولا تسبب عبئاً غير مقبول؟
- كيف تظهر البيانات القديمة أو المؤقتة؟

لا تعرض `Live` أو `Real-time` إلا إذا كان العقد يثبت ذلك. لا تستخدم وقت تحميل الصفحة بديلاً عن وقت تحديث بيانات التقرير.

WooCommerce Analytics يوثق caching وتحديثات البيانات وData Status Indicator وUpdate Now في إصداراته الحديثة، وهو مرجع جيد لفصل زمن تحميل الصفحة عن زمن حداثة البيانات. لا يعني ذلك أن RetailFlow يجب أن يضيف عملية إعادة استيراد أو تحديث يدوي مماثلة. المرجع: [WooCommerce Analytics](https://woocommerce.com/document/woocommerce-analytics/).

### 30.2 Loading strategy

- استخدم Skeletons تحافظ على الأبعاد المتوقعة للمحتوى لتقليل layout shift.
- افصل تحميل الصفحة عن تحميل Widgets المستقلة إذا كان ذلك ممكناً ضمن العقود الحالية.
- لا تجعل فشل Widget واحدة يعطّل كل Overview.
- لا تعرض أرقام Skeleton على أنها أصفار حقيقية.
- امنع تكرار Requests غير الضروري عند تغيير state أو التنقل.
- لا تنفذ polling أو auto-refresh دون سبب واضح وسياسة موثقة.

### 30.3 Performance budgets

قبل وضع أرقام إلزامية، قِس baseline من التطبيق الحالي. ثم اعتمد Performance Budget لكل صفحة يتضمن:

- Initial route load / Largest Contentful Paint.
- Interaction responsiveness / INP.
- Layout stability / CLS.
- API request count and payload sizes.
- Table render time at representative data volume.
- Chart render time.
- Search/filter response time.

استخدم Core Web Vitals كإطار القياس الأساسي لتجربة الويب، وحدد أهدافاً رقمية بعد قياس baseline وبيئة الاختبار. لا تضع حدوداً غير مقاسة أو تعتبر score مختبرياً دليلاً وحيداً على جودة الأداء.

مرجع: [web.dev — Web Vitals](https://web.dev/articles/vitals).

### 30.4 Resilience and error boundaries

- عالج فشل كل Widget في نطاقه ولا تبتلع الخطأ بصمت.
- وفر Retry فقط للطلبات التي يمكن تكرارها بأمان.
- لا تعاود إرسال Mutation حساسة تلقائياً عند انقطاع الاتصال إذا كانت نتيجة الطلب غير معروفة.
- عند نتيجة غير معروفة بعد Mutation، أعد قراءة حالة السجل من مصدر موثوق قبل إعادة المحاولة.
- اعرض Request/Correlation ID للمستخدم أو للدعم فقط إذا كان النظام يوفره، دون كشف تفاصيل داخلية.
- سجّل الأخطاء تشغيلياً وفق سياسة التطبيق دون تسجيل بيانات حساسة.

### 30.5 Data consistency across widgets

- عند تغيير Date Range، يجب ألا تعرض الصفحة Widgets من فترتين مختلفتين دون توضيح.
- يجب أن تحمل كل نتيجة سياق الفترة والفلتر الذي أنتجها.
- عند فشل تحديث Widget بعد تغيير الفترة، لا تعرض نتيجة الفترة القديمة وكأنها جديدة.
- احفظ آخر نتيجة صحيحة فقط إذا كان ذلك مقصوداً، مع إظهار أنها stale.
- الترتيب والفلترة والتصدير يجب أن تتطابق على مستوى dataset الكامل، لا الصفحة الحالية فقط، عندما تكون Pagination server-side.

---

## 31. Security, Privacy, and Tenant-Scope UX

### 31.1 Security invariants

هذا القسم يعزز القسم 16 ولا يحل محله. يجب الحفاظ على Authentication وAuthorization وCookies وSession Management وCSRF وTenant Isolation كما هي في RetailFlow.

- الواجهة لا تعتبر إخفاء Button authorization control.
- كل endpoint يفرض الصلاحية ونطاق المتجر في Backend.
- كل query أو export أو search أو detail route يجب أن يبقى في Store/Tenant scope الحالي.
- لا تمرر identifiers أو filters قابلة للاستغلال لتجاوز scope.
- لا تخزن Session tokens أو secrets أو بيانات شخصية حساسة في Local Storage أو URL.
- لا تكشف stack traces أو تفاصيل داخلية في رسائل الواجهة.
- لا تعرض بيانات عميل إلا عند توفر الحاجة والصلاحية.

### 31.2 Permission-aware UX

لكل صفحة وإجراء، عرّف حالات:

- Permission granted.
- Permission denied.
- Feature disabled / not available.
- Session expired / unauthenticated.
- Tenant context unavailable or changed.

يجب أن تكون الرسالة مفهومة، وأن تتبع آلية الجلسة الحالية عند 401/403. لا تعالج 403 بإعادة محاولة تلقائية أو باستخدام هوية بديلة.

### 31.3 Customer data minimization

- اعرض أقل قدر من بيانات الاتصال اللازمة للمهمة.
- لا تكرر رقم الهاتف أو البريد في Widgets متعددة بلا فائدة.
- لا تضف Notes أو Tags أو Segments تخزن معلومات لا يحتاجها العمل أو لا يدعمها Backend.
- ميّز البيانات الداخلية عن الرسائل المرئية للعميل.
- لا تعرض بيانات نشاط أو سجل تعديلات غير موجودة في مصدر موثوق.

### 31.4 Security acceptance checks

- [ ] لا يمكن فتح سجل متجر آخر بتغيير identifier في URL.
- [ ] لا يمكن تنفيذ Mutation دون الصلاحية حتى باستدعاء API مباشرة.
- [ ] CSRF mechanism الحالي مستخدم لجميع العمليات التي تتطلبه.
- [ ] 401/403/Conflict لا تسبب تجاوزاً أو تسلسلاً تلقائياً غير آمن.
- [ ] Search and Export يطبقان Tenant scope في Backend.
- [ ] البيانات الحساسة لا تظهر في URLs أو client storage أو logs غير المناسبة.
- [ ] لا توجد روابط أو Actions وهمية في حالة عدم توفر capability.

---

## 32. QA Strategy and Acceptance Evidence

### 32.1 Testing layers

يجب أن يغطي التحقق أكثر من المظهر:

| Test layer | What it proves | Examples |
|---|---|---|
| Component tests | سلوك المكونات وحالاتها | Badge, Form Field, Table, Dialog |
| Page tests | ترتيب المحتوى والتفاعل | Overview, Orders, Products |
| API contract tests | مطابقة الحقول والطلبات والاستجابات | DTO mapping, validation responses |
| Integration tests | تفاعل واجهة/API/Backend | create/update product, permitted order action |
| E2E tests | إنجاز رحلة التاجر كاملة | order lookup → details → allowed action |
| Accessibility tests | معايير WCAG ذات الصلة | keyboard, contrast, labels, reflow |
| Visual regression | عدم حدوث انحراف بصري غير مقصود | desktop/tablet/mobile screenshots |
| Security regression | عدم كسر الضوابط | tenant scope, CSRF, authorization |
| Performance tests | الأداء عند حجم بيانات واقعي | large table, filters, charts |

### 32.2 Required scenario matrix

نفذ لكل صفحة أساسية، وحسب ما ينطبق:

- First load / Loading.
- Normal populated data.
- Empty store.
- No records for selected date range.
- Filtered empty result.
- Missing optional field.
- Permission restricted.
- API validation error.
- Network failure.
- Server error.
- Partial widget failure.
- Stale data.
- Narrow viewport / RTL.
- Keyboard-only interaction.
- Long text, large numbers, and mixed Arabic/Latin identifiers.

### 32.3 Overview acceptance evidence

- [ ] كل KPI له Metric ID وتعريف ومصدر معتمد.
- [ ] جميع Widgets التي تشارك Date Range تستخدم سياقاً متسقاً.
- [ ] مقارنة الفترة تتعامل مع صفر/غياب البيانات بصورة صحيحة.
- [ ] Sales وCollected منفصلتان تماماً.
- [ ] Action Center مرتبط بسجلات ومهام حقيقية.
- [ ] كل رسم له وحدة ومحور وفترة وبديل نصي مناسب.
- [ ] Order Pipeline يعرض status dimensions الصحيحة فقط.
- [ ] Inventory Snapshot يحدد مستوى Product/Variant ويطابق Domain.
- [ ] Top Products يحدد المعيار والفترة.
- [ ] Recent Orders تفتح السجل الصحيح وتحترم الصلاحيات.

### 32.4 Orders acceptance evidence

- [ ] Search scope ومطابقته موثقان.
- [ ] Filters تطبق على dataset الصحيح مع Pagination.
- [ ] كل Status Dimension معروضة مستقلة إذا كانت موجودة.
- [ ] Actions تظهر وفق Domain state وPermission.
- [ ] Mutation لا تعلن النجاح قبل تأكيد Backend.
- [ ] Conflict يعالج دون auto-resubmit غير آمن.
- [ ] Order totals في القائمة والتفاصيل متطابقة.
- [ ] أي Saved View أو Bulk Action، إذا كان مدعوماً، له اختبارات ownership/scope/partial success.

### 32.5 Products and Inventory acceptance evidence

- [ ] Product وVariant واضحان ولا توجد كمية مجمعة مضللة.
- [ ] SKU and price values مرتبطة بالكيان الصحيح.
- [ ] Stock semantics مطابقة للنموذج الفعلي.
- [ ] Inventory adjustment لا يلتف حول القيود أو concurrency.
- [ ] أسباب التعديل تأتي من القيم المدعومة.
- [ ] تاريخ التعديل يعرض فقط معلومات محفوظة وموثوقة.

### 32.6 Release evidence package

قبل إعلان إغلاق مرحلة، احفظ:

1. Scope and requirement IDs delivered.
2. Files/components/pages changed.
3. API/UI mapping updates.
4. Test commands and exact results.
5. Accessibility/responsive test evidence.
6. Visual screenshots for representative breakpoints.
7. Security/tenant-scope regression evidence.
8. Known limitations and items still `Not Available`.
9. Commit/PR reference when applicable.

لا تستخدم كلمة `Complete` إذا بقي شرط قبول إلزامي غير مختبر أو Capability غير موصولة.

---

## 33. Updated Implementation Sequence and Governance

### Phase 0 — Current-State Evidence and Capability Audit

**Objective:** معرفة ما هو موجود فعلياً قبل تعديل الواجهة.

Deliverables:

- Current page and route inventory.
- Shared component inventory.
- API/UI mapping matrix.
- Domain status and action inventory.
- Permission and Tenant-scope matrix.
- Metric dictionary draft.
- Capability ledger: Confirmed / Verify / Conditional / Not Available / Out of Scope.
- Baseline screenshots and responsive defects.

**Exit gate:** لا يوجد عنصر رئيسي في التصميم المقترح دون حالة Capability واضحة.

### Phase 1 — Design System and App Shell

**Objective:** بناء أساس بصري وسلوكي موحد.

Deliverables:

- Token inventory and approved token mapping.
- Sidebar and Header.
- Page Header and Breadcrumbs.
- Buttons, Inputs, Selects, Badges.
- Tables, Filters, Pagination.
- Dialogs, Drawers, Toasts.
- Loading, Empty, Error and Forbidden states.
- RTL/Responsive/Accessibility baseline.

**Exit gate:** Shared Components documented and tested before being rolled out across all pages.

### Phase 2 — Overview and Metric Governance

**Objective:** جعل الصفحة الرئيسية دقيقة ومفيدة تشغيلياً.

Deliverables:

- Approved KPI dictionary entries.
- Date range and comparison contract.
- Action Center source/priority/resolution rules.
- Sales trend and order pipeline.
- Inventory snapshot and top products.
- Recent orders and partial failure handling.

**Exit gate:** كل مقياس يتطابق مع مصدره، وكل إجراء يفتح السجل الصحيح.

### Phase 3 — Core Operations

**Objective:** إكمال مسارات العمل الأساسية.

Deliverables:

- Orders List and Details.
- Product List and Details/Edit.
- Variant matrix.
- Inventory workspace and adjustments if supported.
- Delivery Zones.
- Search, filters, pagination and state handling.

**Exit gate:** يستطيع المستخدم إتمام كل Workflow مدعوم دون تجاوز Backend أو فقدان سياق القائمة.

### Phase 4 — Supporting Workspaces

**Objective:** إضافة المساحات التي يدعمها المنتج فقط.

Deliverables بحسب Capability:

- Customers.
- Analytics/Reports.
- Saved Views.
- Bulk Operations.
- Promotions/Discounts.
- Store settings and team/permissions.

**Exit gate:** لا توجد روابط ميتة أو صفحات توحي بقدرات غير موجودة.

### Phase 5 — Verification and Release

**Objective:** إثبات الجودة قبل الإغلاق.

Deliverables:

- E2E merchant workflows.
- WCAG 2.2 AA verification for in-scope UI.
- Responsive and RTL audit.
- Tenant isolation / Authorization / CSRF regression.
- Visual regression.
- Performance baseline comparison.
- Release evidence package.

**Exit gate:** جميع Acceptance Criteria الإلزامية ناجحة، وأي استثناء موثق ومعتمد.

### 33.1 Change control

أي طلب يغيّر endpoint أو DTO أو Domain rule أو Authorization/CSRF behavior أو Cart/Checkout يجب أن يخرج من مسار تحسين الواجهة ويُدار كقرار Backend/Architecture مستقل.

أي Capability جديدة يجب أن تمر بالآتي قبل وضعها في Navigation أو UI:

1. Product requirement and rationale.
2. Domain/API/security impact assessment.
3. Permission and tenant-scope design.
4. Acceptance criteria and tests.
5. Explicit approval and implementation plan.

---

## 34. Definition of Done — Merchant Dashboard

لا تعتبر Merchant Dashboard جاهزة لأن الصفحات تظهر أو لأن التصميم متناسق فقط. يجب تحقق جميع النقاط المنطبقة التالية:

### Product and Information Architecture

- [ ] Sidebar لا يحتوي على أقسام غير مدعومة أو روابط ميتة.
- [ ] كل صفحة لها هدف ومستخدم ومخرج واضح.
- [ ] المعلومات ذات الأولوية تظهر قبل التفاصيل الثانوية.
- [ ] الإجراءات مرتبطة بالسجل الصحيح وبالحالة الحالية.
- [ ] لا يوجد تكرار أو تناقض في المصطلحات والحسابات.

### Data and Backend Contracts

- [ ] كل قيمة معروضة لها مصدر أو تعريف معتمد.
- [ ] جميع KPIs ذات Metric Dictionary مكتمل.
- [ ] لا توجد بيانات mock أو placeholders تظهر كأنها حقيقة.
- [ ] Zero وUnknown وUnavailable وError حالات مختلفة.
- [ ] كل الفلاتر والعمليات متوافقة مع API وDomain.
- [ ] لا توجد تغييرات جانبية على API/DTO/Auth/CSRF/Cart/Checkout/Business Logic.

### Interaction and Workflow

- [ ] الرحلات الأساسية موثقة ومختبرة.
- [ ] لا توجد أزرار لا تنفذ عملاً حقيقياً.
- [ ] لا يتم إعلان النجاح قبل تأكيد Backend.
- [ ] أخطاء validation و403 و409 وnetwork واضحة ومناسبة.
- [ ] حفظ سياق البحث والفلاتر يعمل بشكل صحيح.
- [ ] Saved Views وBulk Actions لا تظهر إلا إذا كانت مدعومة ومختبرة.

### Design and Responsive

- [ ] Design Tokens ومكونات مشتركة موثقة.
- [ ] الحالة المرئية متسقة بين جميع الصفحات.
- [ ] لا يوجد Footer/Header overlap أو clipping أو unwanted horizontal page scrolling.
- [ ] Desktop/Tablet/Mobile تم اختبارها.
- [ ] RTL والأرقام المختلطة وSKU/Order IDs سليمة.
- [ ] لا يوجد اعتماد على hover أو اللون وحده.

### Accessibility and Quality

- [ ] Accessibility target WCAG 2.2 AA تم تقييمه للصفحات والوظائف الداخلة في النطاق.
- [ ] Keyboard/focus/contrast/labels/reflow/target-size مفحوصة.
- [ ] Unit/Integration/E2E tests ذات الصلة ناجحة.
- [ ] Visual regression لم يكشف انحرافاً غير مقصود.
- [ ] Tenant and security regression ناجحة.
- [ ] Performance baseline موثق ولا توجد تراجعات غير مقبولة.
- [ ] Release evidence package مكتمل.

### Final closure rule

**A page is complete only when its information is correct, its workflow is real, its state handling is complete, its responsive and accessibility behavior is verified, and its security/data boundaries remain intact.**

---

## 35. Updated Official Reference Register and Evidence Mapping

> المراجع أدناه توثق أنماطاً ومعايير خارجية تمت مراجعتها عند تحديث هذه المواصفة بتاريخ 16 December 2026. تُستخدم كدليل تصميم ومقارنة، ولا تثبت وجود الوظائف نفسها في RetailFlow. عند تحديث المنصات لهذه الصفحات، تُراجع النسخ الرسمية قبل اعتماد أي تغيير جديد.

### 35.1 Shopify — Admin, Orders, Analytics, Permissions

1. [Navigating the Shopify admin](https://help.shopify.com/en/manual/shopify-admin/shopify-admin-overview) — تنظيم مناطق الإدارة والتنقل.
2. [Viewing and filtering orders](https://help.shopify.com/en/manual/fulfillment/managing-orders/viewing-orders) — البحث، الفلاتر، وطرق تضييق نتائج الطلبات.
3. [Searching and viewing orders](https://help.shopify.com/en/manual/fulfillment/managing-orders/viewing-orders/searching-orders) — Saved Views وتخصيص filters/sorting/columns وbulk actions.
4. [How order statuses work](https://help.shopify.com/en/manual/fulfillment/managing-orders/order-status) — فصل حالات الطلب والدفع والتنفيذ والإرجاع.
5. [Analytics overview dashboard](https://help.shopify.com/en/manual/reports-and-analytics/shopify-reports/overview-dashboard) — بطاقات مقاييس قابلة للتخصيص والفترات والمقارنات وInsights وTargets.
6. [User roles](https://help.shopify.com/en/manual/your-account/users/roles) — ربط أدوار الموظفين بالمهام والصلاحيات.
7. [Permissions](https://help.shopify.com/en/manual/your-account/users/roles/permissions) — صلاحيات دقيقة حسب نطاق الدور.

### 35.2 WooCommerce — Metrics, Reports, Freshness

8. [Analytics and Sales Reports](https://woocommerce.com/document/woocommerce-analytics/) — تعريف Gross Sales وNet Sales وTotal Sales وAOV، تواريخ التقارير، المقارنة، التصفية، التصدير، Pagination، وحالة تحديث البيانات.
9. [Orders Report](https://woocommerce.com/document/woocommerce-analytics/orders-report/) — تقرير الطلبات.
10. [Products Report](https://woocommerce.com/document/woocommerce-analytics/products-report/) — تقرير المنتجات والوحدات وصافي المبيعات.
11. [Customers Report](https://woocommerce.com/document/woocommerce-analytics/customers-report/) — تقرير العملاء.
12. [Stock Report](https://woocommerce.com/document/woocommerce-analytics/stock-report/) — تقرير المخزون.

### 35.3 BigCommerce — Design System

13. [Designing the UI / BigDesign](https://docs.bigcommerce.com/developer/docs/integrations/apps/guide/ui) — React components قابلة لإعادة الاستخدام، design guidelines، Figma libraries، patterns، وUX writing. المرجع يدعم قرار RetailFlow بامتلاك Design System موحد؛ لا يفرض استخدام مكتبة BigDesign.

### 35.4 W3C — Accessibility

14. [WCAG 2.2 Recommendation](https://www.w3.org/TR/WCAG22/) — المعيار الكامل للمطابقة.
15. [Keyboard](https://www.w3.org/WAI/WCAG22/Understanding/keyboard) — تشغيل الوظائف عبر لوحة المفاتيح.
16. [Focus Not Obscured (Minimum)](https://www.w3.org/WAI/WCAG22/Understanding/focus-not-obscured-minimum) — عدم حجب عنصر التركيز بالكامل.
17. [Contrast Minimum](https://www.w3.org/WAI/WCAG22/Understanding/contrast-minimum) — متطلبات تباين النص.
18. [Target Size (Minimum)](https://www.w3.org/WAI/WCAG22/Understanding/target-size-minimum) — حجم أهداف التفاعل.
19. [Reflow](https://www.w3.org/WAI/WCAG22/Understanding/reflow) — تدفق المحتوى عند عرض مكافئ لـ 320 CSS px.
20. [Labels or Instructions](https://www.w3.org/WAI/WCAG22/Understanding/labels-or-instructions) — تسمية الحقول والتعليمات.

### 35.5 Web performance

21. [web.dev — Web Vitals](https://web.dev/articles/vitals) — إطار قياس تجربة التحميل والاستجابة والاستقرار البصري.

### 35.6 Evidence-to-requirement map

| External evidence | RetailFlow requirement informed | Boundary |
|---|---|---|
| Shopify saved order views | Section 26: Saved Views / Filters / Columns | Implement only if RetailFlow contracts support it |
| Shopify Analytics customization | Sections 5 and 24: KPI/date comparison governance | Do not introduce unsupported metrics or custom dashboard persistence |
| WooCommerce metric definitions | Section 24: Metric Dictionary and Date Basis | WooCommerce formulas are examples, not RetailFlow's accounting policy |
| WooCommerce data freshness | Section 30: Freshness and reporting behavior | Do not add manual refresh/import capability without approval |
| BigDesign | Section 27: Shared design system and component contracts | No requirement to adopt BigDesign package |
| WCAG 2.2 | Section 29: Accessibility acceptance | Target for in-scope UI; verify by tests |
| Web Vitals | Section 30: Performance measurement | Establish measured baseline before budgets |

---

## 36. Revision History

| Version | Date | Summary |
|---|---|---|
| 1.0 | 16 December 2026 | Initial Information Architecture & Content Specification covering Application Shell, Overview, Orders, Products, Inventory, Customers, Delivery Zones, Analytics, conditional areas, design foundations, responsive behavior, and phased execution. |
| 1.1 | 16 December 2026 | Expanded the original specification with requirement traceability, a metric dictionary and date semantics, merchant workflows and action contracts, Saved Views and bulk-operation constraints, implementable Design System requirements, detailed RTL/responsive rules, WCAG 2.2 AA target, data freshness/performance/resilience, security and tenant-scope UX, QA evidence, updated delivery gates, and verified official references. |

---

## 37. Updated Final Decision

تعتمد RetailFlow الوثيقة الحالية بوصفها مرجع تنظيم تجربة التاجر ومحتواها، مع تطبيق الإضافات التنفيذية في الأقسام 23–36.

الترتيب الأساسي يبقى:

**Overview → Orders → Products/Catalog → Inventory → Customers → Delivery Zones → Analytics/Reports → Conditional Settings/Promotions**.

التغييرات المهمة في النسخة 1.1 هي:

1. لا يُعرض أي KPI قبل تعريفه وربطه بمصدره وتاريخه وحالاته.
2. لا يظهر أي Action دون Domain preconditions وPermission وBackend operation موثق.
3. لا تضاف Saved Views أو Bulk Actions أو إعدادات تخصيص إلا إذا كانت مدعومة فعلياً أو أُقرت ضمن نطاق منفصل.
4. يجب أن يصبح Design System قابلاً للتنفيذ والاختبار، لا مجرد مبادئ لونية وبصرية.
5. WCAG 2.2 AA هو هدف القبول لمكونات وصفحات Merchant Dashboard الداخلة في النطاق.
6. حداثة البيانات والأداء والفشل الجزئي يجب أن تكون حالات صريحة ومختبرة.
7. جميع التحسينات تحافظ على API/DTO/Domain/Auth/CSRF/Cart/Checkout/Tenant invariants الحالية.

**قاعدة الإغلاق النهائية:** لا تُعد Merchant Dashboard مكتملة إلا عندما يستطيع التاجر إتمام العمليات التي يدعمها RetailFlow بوضوح وأمان، وفهم أرقام موثوقة، والوصول إلى السجلات الصحيحة، مع واجهة متسقة وسريعة وقابلة للاستخدام عبر RTL وDesktop وTablet وMobile، واجتياز معايير القبول والاختبارات الموثقة.
