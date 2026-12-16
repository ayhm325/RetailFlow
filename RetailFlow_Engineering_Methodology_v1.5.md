# RETAILFLOW | ENGINEERING METHODOLOGY

## المنهجية الهندسية الشاملة — الإصدار 1.5

> نسخة نصية قابلة للقراءة والبحث، مستخرجة من ملف DOCX الرسمي الموجود في مكتبة المستندات.
> تاريخ الإصدار كما يظهر في المصدر: 6 ديسمبر 2026. لم تُضف قواعد هندسية جديدة ولم يُعاد تفسير المحتوى.

**Source:** `RetailFlow_Engineering_Methodology_v1.5.docx`

---

RETAILFLOW

المنهجية الهندسية الشاملة

مرجع تشغيلي لتحليل المشكلات والبحث واتخاذ القرار والتنفيذ والتحقق والتسليم الموثّق

|  |
|  |

Evidence-Based Delivery  ·  Test-Driven Implementation  ·  Research-Driven Engineering

الإصدار 1.5  |  6 ديسمبر 2026

> المبدأ الحاكم<br>لا نكتب كوداً لمجرد تنفيذ فكرة. نفهم المشكلة ونثبتها، نبحث عن الحل الأنسب، نجهّز الكود والاختبارات وخطة التراجع، ننفّذ وفق PoC وTDD عند انطباقهما، ثم نراجع النتيجة بأدلة مستقلة قبل اعتمادها.

ما الجديد في الإصدار 1.5

•  توثيق بيئة Antigravity الحالية: Plugins وSkills & Rules وMCP Servers وSwarm.

•  إضافة Chrome DevTools وPlaywright CLI إلى دورة فحص المتصفح والتشخيص والتحقق.

•  فصل خوادم MCP العامة عن إعدادات Workspace الخاصة بمشروع RetailFlow.

•  إضافة قواعد لاستخدام الوكلاء المتوازيين وتوزيع ملكية الملفات والتحقق المستقل.

•  استكمال جرد Skills & Rules: توثيق 15 Built-In Skills وملف GEMINI.md العام، مع حدود الاستخدام ومتى تُستدعى كل مهارة.

•  إضافة لقطة تفصيلية لقائمة Skills & Rules وتصحيح التمييز بين عدد عناصر الواجهة وعدد المهارات الفعلية.

وثيقة تشغيلية داخلية لمراجعة وتنفيذ العمل الهندسي في RetailFlow


## 00  سجل الإصدارات

| الإصدار | التاريخ | التغييرات الرئيسية |
| --- | --- | --- |
| 1.3 | 4 ديسمبر 2026 | إضافة سياسات البحث عبر Context7 وMicrosoft Learn MCP. |
| 1.4 | 6 ديسمبر 2026 | توثيق بيئة Antigravity وPlaywright CLI وChrome DevTools وSwarm؛ إضافة ضوابط MCP وBrowser Verification وAgent Orchestration وتحسين التنسيق. |
| 1.5 | 6 ديسمبر 2026 | استكمال جرد Skills & Rules: 15 Built-In Skills وGlobal GEMINI.md؛ توثيق أغراضها الظاهرة وحدود الاستدعاء؛ إضافة لقطة تفصيلية وتوضيح نطاق التعليمات العامة. |


## 01  دليل المحتويات

| القسم | الموضوع |
| --- | --- |
| 01 | الغاية والمبادئ الأساسية |
| 02 | الخريطة العامة وتصنيف المهام Task Tiers |
| 03 | فهم المهمة وتثبيت السياق |
| 04 | التحقيق الهندسي وتحليل السبب الجذري |
| 05 | البحث والقرار الهندسي وبيئة الأدوات وSkills & Rules |
| 06 | إثبات المشكلة وتصميم الاختبارات PoC / TDD |
| 07 | تصميم الحل والكود والتراجع |
| 08 | إعداد Implementation Prompt |
| 09 | التنفيذ على الملفات المحلية |
| 10 | التحقق الشامل والاختبارات والـ Browser Verification |
| 11 | مراجعة الكود والأمن والواجهة الأمامية |
| 12 | التوثيق والأدلة والتسليم |
| 13 | الضوابط الهندسية المستمرة |
| 14 | الاستثناءات المسموح بها |
| 15 | التعاون وتوزيع العمل وSwarm |
| 16 | قالب Prompt التنفيذ |
| 17 | تقرير إغلاق المهمة |
| 18 | التطبيق العملي على RetailFlow |
| ملحق A | لقطة Customizations وقائمة الأدوات |
| ملحق B | المراجع الرسمية وروابط التوثيق |

> قاعدة الاستخدام<br>هذه المنهجية مرجع تشغيلي لطريقة تنفيذ ومراجعة العمل في RetailFlow. لا يعني ذلك نسخ قسم توزيع الأدوار أو آلية التعاون إلى وثائق المستودع؛ وثائق المشروع يجب أن تحتوي فقط على المعلومات الهندسية التي يحتاجها المطورون.


## 01  الغاية والمبادئ الأساسية

المنهجية ليست وصفة لإصلاح Bugs فقط؛ إنها دورة هندسية تغطي المتطلبات والتحقيق والبحث والتصميم والاختبار والتنفيذ والمراقبة والتسليم. معيارنا هو الوصول إلى تغيير صحيح ومفهوم وآمن وقابل للصيانة والتراجع، مع أدلة تثبت تحقق السلوك المطلوب وعدم تضرر السلوك غير المستهدف.

| المبدأ | التطبيق العملي |
| --- | --- |
| Research-Driven Engineering | اختيار الحل بناءً على مصادر رسمية موثوقة وتحليل التنفيذ الفعلي، لا على الانطباع أو التخمين. |
| Test-Driven Implementation | كتابة الاختبارات المناسبة قبل كود الإصلاح، وإثبات RED ثم GREEN عند انطباق TDD. |
| Evidence-Based Delivery | كل ادعاء بالنجاح مرتبط باختبار أو فحص أو نتيجة قابلة للمراجعة ومرتبطة بنسخة Commit محددة. |
| Root Cause First | معالجة السبب الجذري البنيوي بدلاً من إخفاء العرض الظاهري. |
| Security & Data Integrity | إدخال الأمن وعزل المتاجر وسلامة البيانات والتزامن في التصميم منذ البداية. |
| Least Necessary Complexity | اختيار أبسط حل متماسك يفي بالمتطلبات دون تعقيد زائد. |
| Preserve Existing Behavior | الحفاظ على السلوك خارج النطاق المقصود وإثبات عدم حدوث Regression. |
| Version-Aware Research | التحقق من الإصدارات الفعلية للمكتبات والأطر قبل اعتماد التوثيق أو الأمثلة. |
| Independent Verification | لا يُعتمد تقرير الوكيل المنفذ وحده؛ تُراجع الأدلة والـ Diff والاختبارات بصورة مستقلة. |


## 02  الخريطة العامة لدورة العمل وتصنيف المهام

تسير المهمة وفق التسلسل التالي. قد تتكرر بعض المراحل عند ظهور أدلة جديدة، لكن لا يجوز تجاوز إثبات المشكلة أو التحقق النهائي دون سبب تقني موثق ووفق مستوى المهمة.

| # | المرحلة | الناتج المطلوب |
| --- | --- | --- |
| 01 | Requirements, Context & Tier | متطلبات ونطاق ومعايير قبول وخط أساس ومستوى المهمة. |
| 02 | Investigation & Root Cause | مسار تنفيذ مفهوم وسبب جذري مدعوم بالكود والأدلة. |
| 03 | Research & Engineering Decision | مصادر تمت مراجعتها وحل موصى به والبدائل المستبعدة. |
| 04 | PoC & Test Design | إعادة إنتاج المشكلة وتصميم الاختبارات المناسبة. |
| 05 | TDD - RED | اختبار يفشل بسبب المشكلة نفسها قبل تعديل كود الإنتاج. |
| 06 | Solution, Code & Rollback | تصميم مترابط وكود واختبارات وخطة تراجع وتوافق عكسي. |
| 07 | Implementation Prompt | تعليمات تنفيذ دقيقة وقابلة للتحقق وفق Task Tier. |
| 08 | Local Implementation & GREEN | تطبيق الحل ونجاح الاختبار نفسه بعد الإصلاح. |
| 09 | Regression & Specialized Testing | أدلة عدم كسر السلوك المحيط والاختبارات المتخصصة. |
| 10 | Review, Evidence & Closure | مراجعة مستقلة للكود والأمن والتوثيق وCommit وتقرير الإغلاق. |


### 2.1 تصنيف المهام ومسارات التنفيذ (Task Tiers)

| المستوى | أمثلة | المراحل والتحقق | المخرجات |
| --- | --- | --- | --- |
| Tier 1 - منخفض | تعديلات UI/CSS أو نصوص أو توثيق أو Refactoring داخلي محدود لا يمس البيانات. | فهم النطاق ← تنفيذ محدود ← تحقق محلي مناسب ← Git Review. | Prompt مختصر ومعايير قبول وتقرير إغلاق موجز. |
| Tier 2 - قياسي | ميزة جديدة أو Endpoint غير حساس أو Bug وظيفي قابل لإعادة الإنتاج أو تعديل حالة React. | الدورة الكاملة، مع دمج البحث وPoC/RED/GREEN بحسب طبيعة المشكلة. | Prompt قياسي، اختبارات ذات صلة، تقرير إغلاق. |
| Tier 3 - حرج | Security وIdentity وTenant Isolation وCheckout وConcurrency وInventory وMigrations والتغييرات المعمارية. | الدورة الكاملة دون اختصار، مراجعة أمن وتزامن، Rollback، وتدقيق مستقل. | Prompt كامل، أدلة مستقلة، خطة تراجع وتقرير إغلاق مفصل. |

> قاعدة التصعيد (Escalation Rule)<br>إذا كشف التحقيق في مهمة Tier 1 أو Tier 2 عن أثر يمس الأمن أو عزل المتاجر أو سلامة البيانات، تُرقّى المهمة فوراً إلى Tier 3 قبل كتابة أي كود.


## 03  المرحلة الأولى: فهم المهمة وتثبيت السياق


### 3.1 تحليل المتطلبات والنطاق

•  ما المشكلة أو الحاجة؟ ولماذا نحتاج هذا التغيير الآن؟

•  ما السلوك الحالي وما السلوك المتوقع بدقة؟

•  ما Business Rules والمتطلبات الوظيفية وغير الوظيفية المرتبطة؟

•  من أو ما الذي يتأثر بالتغيير؟ وما حدود المهمة ومعايير القبول Acceptance Criteria؟

•  ما الذي يجب ألا يتغير؟ وما العناصر خارج النطاق Out of Scope؟


### 3.2 تثبيت خط الأساس (Repository & Commit Baseline)

•  المستودع Repository والفرع Branch ومعرّف النسخة Commit SHA.

•  بنية المشاريع والطبقات والاعتماديات Dependencies وإصداراتها الفعلية.

•  الملفات والاختبارات والوثائق وقرارات المعمارية ذات الصلة.

•  حالة التعديلات المحلية غير المحفوظة عندما تكون متاحة للفحص.

•  التمييز بين Product Host وExperiments وSpikes وProofs of Concept.

> بوابة الانتقال<br>لا ننتقل إلى تصميم الحل قبل وضوح المتطلبات والنطاق والنسخة ومستوى المهمة. وإذا كانت معلومة أساسية غير متاحة، نحددها كافتراض أو Gap بدلاً من عرضها كحقيقة.


## 04  المرحلة الثانية: التحقيق الهندسي


### 4.1 التتبع والتحقيق (Investigation)

نفحص الكود الفعلي ونتتبع المسار من نقطة الدخول حتى الأثر النهائي، ولا نكتفي بقراءة اسم Class أو README:

•  Control Flow وData Flow والاعتماديات Dependencies.

•  Validation وAuthorization وException Handling.

•  Transaction Boundaries وPersistence والآثار الجانبية Side Effects.

•  State Changes وRetry وCancellation وTimeout.

•  الاختبارات الحالية وما تغطيه فعلياً وما لا تغطيه.

> مسار التتبع المعتاد<br>API Endpoint → Application Service → Domain Rules → Infrastructure → Database / Transaction. وفي الواجهة: Route / Entry → Component → Hook / State → API Client → HTTP Contract.


### 4.2 تحليل السبب الجذري (Root Cause Analysis)

| العنصر | المعنى |
| --- | --- |
| Root Cause | السبب المباشر أو البنيوي للخلل. |
| Contributing Factors | عوامل تزيد احتمال حدوثه أو شدته. |
| Observable Symptoms | الأعراض التي يراها المستخدم أو النظام. |
| Consequences | الأثر على البيانات أو الأمن أو الأداء أو تجربة الاستخدام. |


### 4.3 تحليل الأثر والمخاطر (Impact & Risk Analysis)

•  تأثير التغيير على APIs وDomain وApplication Boundaries والواجهة الأمامية.

•  تأثيره على Authentication وAuthorization وTenant Isolation.

•  الحاجة إلى Database Migration أو Breaking Contract Changes.

•  مخاطر البيانات الحالية والتزامن Race Conditions وإعادة المحاولة Retry.

•  الاعتماديات والعمليات التي قد تتأثر بصورة غير مباشرة.


## 05  المرحلة الثالثة: البحث واتخاذ القرار الهندسي وبيئة الأدوات


### 5.1 ترتيب مصادر البحث

| الأولوية | نوع المصدر | قاعدة الاستخدام |
| --- | --- | --- |
| 1 | التوثيق الرسمي والمواصفات | المرجع الأول لسلوك APIs والإصدارات والمعايير. |
| 2 | مصادر الخبراء الموثوقة | تُستخدم لفهم الممارسة والقيود وتجارب الإنتاج، مع تمييز الرأي عن المواصفة. |
| 3 | المشاريع مفتوحة المصدر | فحص Source Code والاختبارات والترخيص والإصدار، لا README فقط. |
| 4 | التجربة على المشروع | PoC وTests وProfiling تثبت ملاءمة القرار للتنفيذ الفعلي. |

> قاعدة الاعتماد<br>أدوات استرجاع التوثيق تساعد على الوصول للمصدر ولا تحل محله. تُراجع الصفحة الأصلية ومدى انطباقها على إصدار المشروع؛ وصحة التنفيذ تثبت بتحليل RetailFlow والاختبارات والمراجعة المستقلة.


### 5.2 جرد بيئة Antigravity الحالية

الجرد التالي يوثق ما ظهر في لقطة Customizations بتاريخ 6 ديسمبر 2026، مضافاً إليه إعداد shadcn على مستوى Workspace وPlaywright CLI الذي أُضيف إلى بيئة التطوير وتعليمات Antigravity. يُحدّث الجرد عندما تتغير الإضافات أو الأدوات.

| الفئة | العنصر | الحالة / الوظيفة |
| --- | --- | --- |
| Plugins | Chrome DevTools | مثبت. فحص المتصفح الحي، التشخيص، Network، Console، Performance وعمليات Puppeteer وفق الأدوات المتاحة. |
| Plugins | Swarm (Built In) | متاح. تنسيق عدة Agents لأعمال مستقلة مع لوحة مشتركة وVerifier؛ يُستخدم انتقائياً. |
| Skills & Rules | 16 إدخالاً في الواجهة: 15 Built-In Skills + ملف Global GEMINI.md | تم فتح القائمة في لقطة 6 ديسمبر 2026 وتوثيق أسماء المهارات الخمس عشرة في القسم 5.9. يظهر GEMINI.md كملف Global منفصل، وليس Skill Built-In. |
| Custom Agents | 0 | لا توجد Custom Agents مخصصة مسجلة في اللقطة. هذا ليس نقصاً بحد ذاته ولا يستلزم إنشاء Agents دون حاجة. |
| MCP - Global | Context7 | أداتان: resolve-library-id وquery-docs. استرجاع توثيق المكتبات والأطر. |
| MCP - Global | Microsoft Learn | 3 أدوات: microsoft_docs_search وmicrosoft_code_sample_search وmicrosoft_docs_fetch. استرجاع توثيق Microsoft الرسمي. |
| MCP - Global | Serena | 3 أدوات: activate_project وinitial_instructions وserena_repl. فهم المشروع والتنقل/الاستكشاف البرمجي. |
| MCP - Workspace | shadcn | 7 أدوات لاكتشاف Registries والبحث وعرض المكونات والأمثلة وأوامر الإضافة وقائمة التدقيق. إعداد RetailFlow منفصل عن MCP العام. |
| CLI - Development | Playwright CLI | أضيف إلى بيئة التطوير ودُمج استخدامه في تعليمات Antigravity لفحص تفاعلات المتصفح وإنتاج Snapshots وScreenshots. |


### 5.3 نطاق إعدادات MCP

يجب التمييز بين الإعداد العام Global والإعداد المحلي Workspace. لا تُنقل إعدادات مشروع إلى جميع المشاريع دون سبب، ولا يُنشأ تعريف ثانٍ للخادم نفسه في أكثر من نطاق إذا كان ذلك يؤدي إلى تضارب.

| النطاق | الموقع المعتاد | الموجود في RetailFlow |
| --- | --- | --- |
| Global | ~/.gemini/config/mcp_config.json | Context7 وMicrosoft Learn وSerena. |
| Workspace | RetailFlow/.agents/mcp_config.json | shadcn MCP، مع cwd مضبوط على مجلد web لقراءة web/components.json. |

> ضابط اتصال وأمان<br>قبل استخدام أي MCP Server، تحقق من اتصاله وأسماء الأدوات المتاحة وصلاحياتها. لا تضع Tokens أو API Keys أو بيانات اعتماد في ملفات المستودع؛ استخدم آلية المصادقة والإعداد الآمن التي يوفرها العميل أو الخادم.


### 5.4 Context7 - Documentation Retrieval

•  افحص أسماء الحزم وإصداراتها الفعلية قبل طلب التوثيق؛ الإصدار المطلوب هو إصدار المشروع لا أحدث إصدار افتراضياً.

•  استخدم resolve-library-id لتحديد المكتبة عند الحاجة، ثم query-docs لسؤال محدد بدلاً من طلب عام.

•  مرّر رقم الإصدار الفعلي كلما أمكن، وافحص الإصدار الذي تغطيه النتيجة؛ لا تفترض التطابق تلقائياً.

•  قارن النتائج ذات الأثر المعماري أو الأمني أو المتعلق بسلامة البيانات مع التوثيق الرسمي للمورد أو المواصفة.

•  سجّل المكتبة ومعرّفها وإصدار المشروع والإصدار المسترجع والموضوع وروابط المراجع وأي فجوة مؤثرة.

•  لا تستخدم Context7 بديلاً عن تحليل Business Rules أو Root Cause من كود المشروع أو تشغيل الاختبارات.


### 5.5 Microsoft Learn MCP

•  microsoft_docs_search: بحث دلالي عن صفحات Microsoft Learn الرسمية باستخدام استعلام يذكر التقنية والسلوك وAPI والإصدار.

•  microsoft_docs_fetch: جلب محتوى الصفحة ذات الصلة وقراءته؛ لا يُتخذ القرار من عنوان أو مقتطف قصير.

•  microsoft_code_sample_search: العثور على أمثلة Microsoft/Azure الرسمية؛ المثال إرشادي ولا يُنسخ دون مواءمة.

•  ثبّت Target Framework و.NET SDK والحزم من ملفات المشروع قبل البحث.

•  تحقق من Moniker أو إصدار الوثائق ونطاق انطباق الصفحة، وراجع Signatures وOverloads وBreaking Changes.

•  سجّل رابط الصفحة ونسخة التقنية وأداة Search / Fetch / Code Sample المستخدمة.

يُفضّل Microsoft Learn MCP لتوثيق Microsoft. ويُستخدم Context7 للمكتبات والأطر المتنوعة أو لاسترجاع موضوع محدد بسرعة. في الحالتين تبقى الصفحة الرسمية أو المواصفة الأصلية هي المرجع.


### 5.6 Serena - Project Context & Code Exploration

تُستخدم Serena لفهم بنية المشروع والتنقل في الكود وتنشيط سياق المستودع عند توفرها. الأدوات الظاهرة في الإعداد الحالي هي activate_project وinitial_instructions وserena_repl.

•  استخدم activate_project لتثبيت سياق المستودع قبل التحقيقات التي تعتمد على فهم متكرر للكود.

•  راجع initial_instructions لمعرفة تعليمات Serena المرتبطة بالمشروع.

•  استخدم serena_repl للاستكشاف والتحليل الموجّه، لا لاستبدال تشغيل الاختبارات أو التحقق من الملفات المعدلة.

•  اربط الاستنتاجات بمسارات ملفات ورموز فعلية، ولا تعتبر ملخص الأداة دليلاً كافياً وحده.


### 5.7 shadcn MCP وReact Bits Registry

يعمل shadcn MCP على مستوى Workspace في RetailFlow، ويُوجّه مجلد التشغيل إلى web حتى يقرأ web/components.json. لا يُفترض أن الخادم العام يقرأ إعدادات مجلد فرعي تلقائياً.

| الأداة | الاستخدام |
| --- | --- |
| get_project_registries | عرض Registries المعرفة للمشروع. |
| list_items_in_registries | عرض عناصر Registry. |
| search_items_in_registries | البحث عن Component أو Item. |
| view_items_in_registries | عرض تفاصيل العنصر وملفاته. |
| get_item_examples_from_registries | استخراج أمثلة الاستخدام. |
| get_add_command_for_items | توليد أمر الإضافة؛ نجاحه لا يثبت وحده أن العنصر موجود أو مثبت. |
| get_audit_checklist | عرض قائمة تدقيق للمكون. |

> سير تثبيت المكونات<br>افحص Registry أولاً، ثم ابحث واعرض تفاصيل المكون وإصداراته وتبعياته، وافحص بنية المشروع والـ Aliases، وبعدها فقط نفّذ أمر الإضافة من مجلد web. راجع الملفات التي أُنشئت، ثم شغّل TypeScript وLint وBuild. لا تثبّت مكونات لمجرد التجربة داخل مسارات Production.

> حدود مرحلة تجهيز البيئة<br>تثبيت MCP أو Registry أو CLI أو التحقق من Component هو تجهيز لقدرات التطوير فقط، وليس تصريحاً ببدء تصميم الواجهة أو إنشاء Design System أو تعديل صفحات المنتج أو دمج مكونات في Production. لا تبدأ هذه الأعمال إلا عندما يطلب صاحب المنتج الانتقال صراحةً إلى مرحلة Frontend Development.


### 5.8 Chrome DevTools Plugin

Chrome DevTools مثبت ضمن Plugins. توثيق Antigravity يصف التكامل بأنه يوفر أدوات ومهارات لفحص المتصفح الحي وطلبات الشبكة وعمليات Puppeteer والتشخيص وتحليل الأداء. قد تختلف الأدوات المتاحة حسب حالة الاتصال والإصدار؛ لذلك يتحقق الوكيل من الأدوات التي تظهر فعلياً قبل استخدامها.

•  استخدمه للتحقيق في Console Errors وNetwork Requests وRuntime behavior.

•  استخدم أدوات الأداء عند الحاجة إلى Core Web Vitals مثل LCP وCLS وINP أو تشخيص البطء واستهلاك الذاكرة.

•  استفد منه في فحص Accessibility والتشخيص المباشر داخل Chrome.

•  لا تعتبر فتح الصفحة أو خلو Console من الأخطاء دليلاً كافياً على صحة Business Behavior.


### 5.9 Swarm وSkills & Rules وCustom Agents

Swarm (Built In) يتيح توزيع مهمة واحدة على Agents بأسماء وملكية واضحة، مع لوحة عمل مشتركة ومرحلة تحقق. يستخدم عندما يمكن تقسيم العمل إلى مسارات مستقلة بوضوح، مثل ملفات أو حزم منفصلة أو بحث ومراجعة مستقلة.

•  لا تستخدم Swarm افتراضياً لكل مهمة؛ الوكيل الواحد أنسب للأعمال الصغيرة والمتسلسلة.

•  حدّد لكل Worker نطاقاً وملفات يملكها وملفات ممنوع تعديلها ومعيار Done واضحاً.

•  خصص Verifier مستقلاً لمراجعة الفروق وتشغيل الاختبارات؛ لا تساوِ بين اكتمال عمل Worker واعتماد النتيجة.

•  لا تسمح لوكلاء متعددين بتعديل الملف نفسه بالتوازي دون تنسيق وملكية متفق عليها.

•  خذ بالحسبان أن كل Worker يستهلك سياقاً وحصة استخدام إضافية؛ استخدمه عندما تبرر الفائدة التكلفة.

Skills & Rules: بعد فتح القائمة في لقطة 6 ديسمبر 2026 ظهرت 15 مهارة Built In، كما ظهر ملف GEMINI.md واحد بنطاق Global ضمن القسم الذي يحمل عداد 16. لذلك يوثق هذا الإصدار 15 Skill وملف تعليمات عام منفصلاً؛ لا نعدّ GEMINI.md مهارة Built In.


#### 5.9.1 جرد Skills & Rules الظاهرة

الأوصاف أدناه مستخلصة من النصوص الظاهرة في الواجهة، وبعضها مقطوع بعلامة الحذف. هي ملخصات تعريفية وليست بديلاً عن فتح Skill وقراءة تعليماتها الفعلية قبل التنفيذ. لا تُستدعى المهارة لمجرد وجودها؛ يجب أن تتطابق المهمة مع نطاقها.

| Skill | الوصف الظاهر باختصار | قاعدة الاستخدام |
| --- | --- | --- |
| agy-customizations | دليل شامل ومرجع لنظام تخصيص Antigravity. | تهيئة أو فهم إعدادات Customizations؛ اقرأ الدليل قبل تغييرها. |
| antigravity-guide | دليل شامل ومرجع سريع وخريطة صفحات Google Antigravity. | التعرّف على قدرات Antigravity أو الرجوع إلى مرجع استخدامه. |
| automation | دليل تفاعلي لتصميم وإنشاء Scheduled Background Automation. | عند وجود حاجة واضحة لمهمة مجدولة أو شرطية؛ لا تنشئ Automation دون اعتماد المستخدم. |
| conversations | إدارة محادثات Antigravity المحلية برمجياً عبر HTTP+JSON. | عند طلب إدارة المحادثات محلياً أو أتمتة عملياتها؛ تحقق من النطاق والعمليات قبل التنفيذ. |
| generative_ui | عرض HTML Widgets تفاعلية داخل المحادثة أو كـ Standalone Artifacts. | عندما يتطلب الطلب واجهة تفاعلية أو Artifact مدعوماً، وليس لمجرد تحسين شكل الرد. |
| mcp-app-development | بناء وتغليف وتصحيح MCP Apps لـ Antigravity. | عند تطوير MCP App أو أدواتها؛ لا تخلطه مع مجرد إعداد MCP Server. |
| migrate-agent-settings | نقل إعدادات Agent مثل MCP Servers وSkills وSlash Commands وSubagents والتعليمات. | لعمليات ترحيل إعدادات Agent المقصودة فقط؛ افحص المصدر والوجهة وخطة التراجع. |
| migrate-workflows | ترحيل Workflows القديمة إلى Skills حديثة عبر النطاقين Global وWorkspace. | عند طلب ترحيل Workflow؛ لا تنفّذ ترحيلاً تلقائياً أثناء مهمة أخرى. |
| permissioned-github | إرشادات التعامل مع GitHub وطلب الأذونات من المستخدم. | قبل عمليات GitHub التي تتطلب صلاحيات؛ التزم بموافقة المستخدم ونطاق الإذن. |
| plugin | إدارة وإنشاء Plugins بوصفها حزمًا ذات أسماء تضم Skills وAgents وRules وMCP Servers. | عند إدارة Plugin أو تطويره؛ افحص مكوناته وصلاحياته وتبعياته. |
| run-workflow | كتابة وتشغيل Workflow Script ديناميكي باستخدام أداة run_workflow؛ والوصف الظاهر يشير إلى Python. | عند الحاجة إلى Workflow Script محدد؛ راجع تعليمات المهارة والقيود قبل التشغيل. |
| swarm | تشغيل عدة Agents بالتوازي على مهمة واحدة؛ مرفق بوصف Preview & Quota Heavy. | للمهام الكبيرة القابلة للتقسيم إلى مسارات مستقلة فقط، وبعد موازنة الفائدة مع استهلاك الحصة والسياق. |
| swarm_monitor | مخصص فقط لعامل Native Swarm الذي ينص تكليفه على دور Monitor. | لا تستدعِه كمنسق أو Worker عام؛ استخدمه فقط عندما يكون Brief العامل هو المراقبة. |
| swarm_pane | مخصص فقط لمنسق جلسة /swarm نشطة. | لا تستدعِه من Worker أو خارج جلسة Swarm نشطة؛ دوره خاص بالمنسق. |
| ui-plugin-navigation | اكتشاف لوحات UI Plugins ذات الصلة بالمهمة وإظهار وسيلة انتقال إليها. | عند الحاجة لاكتشاف لوحة Plugin مناسبة داخل واجهة Antigravity. |

> قاعدة استدعاء Skills<br>اقرأ تعليمات Skill الفعلية قبل استخدامها، وطبّق قيود الدور والنطاق المذكورة فيها. الأوصاف هنا مختصرة من لقطة واجهة وبعضها مبتور؛ عند التعارض تكون تعليمات Skill الحالية والواجهة الفعلية هي المرجع. مهارات Swarm الثلاث ليست قابلة للاستبدال: swarm للتنسيق/التشغيل، swarm_monitor للمراقب المكلّف، وswarm_pane للمنسق في جلسة نشطة.


#### 5.9.2 ملف GEMINI.md العام

| العنصر | المعلومات الظاهرة | قاعدة التعامل |
| --- | --- | --- |
| GEMINI.md | المسار الظاهر: C:\Users\ayhm3\.gemini\GEMINI.md. موسوم Global، ويظهر عنوان Global User Preferences ومقتطف يبدأ بتفضيلات إنشاء Isolated Visual Prototypes. | ملف تعليمات/تفضيلات عامة للمستخدم، وليس Skill Built In ولا ملف Workspace خاصاً بـ RetailFlow. اقرأ محتواه قبل تفسير أثره؛ لا تنسخ تفضيلاته الشخصية إلى المستودع ولا تعدّله ضمن مهمة أخرى دون طلب صريح. |

> فصل Global عن Workspace<br>تؤثر تعليمات GEMINI.md العامة في سياقات أوسع من RetailFlow. أما ملفات تعليمات المشروع مثل AGENTS.md أو إعدادات .agents فتنطبق بحسب نطاق المشروع. عند التعارض، افحص مصدر كل تعليمات وأولويتها المعلنة في Antigravity ولا تدمجها أو تنقلها بصمت.

Custom Agents: العدد الظاهر صفر. لا تنشئ Custom Agents لمجرد ملء القسم؛ أنشئها عند وجود دور متكرر واضح بمدخلات ومخرجات وصلاحيات وحدود ومسؤولية يمكن اختبارها.


### 5.10 Playwright CLI - Browser Automation for Coding Agents

Playwright CLI أداة سطر أوامر لأتمتة المتصفح ومصممة لتناسب Coding Agents. أُضيفت إلى بيئة التطوير ودُمج استخدامها في تعليمات Antigravity. وهي مميزة عن Playwright Test Runner: CLI للتفاعل والفحص وإنتاج Snapshots وScreenshots، أما Test Runner فينظم مجموعات الاختبارات الآلية القابلة للتكرار في CI.

| الأمر | الغرض |
| --- | --- |
| playwright-cli --help | عرض الأوامر والخيارات المتاحة في النسخة المثبتة. |
| playwright-cli open <url> --headed | فتح الموقع في متصفح مرئي. |
| playwright-cli snapshot | استخراج Accessibility Snapshot ومراجع العناصر. |
| playwright-cli find "text" | العثور على نص أو عنصر دون Snapshot كامل عند الحاجة. |
| playwright-cli click <ref> | تنفيذ النقر باستخدام مرجع Snapshot حديث. |
| playwright-cli fill <ref> "value" | ملء حقل أو نموذج. |
| playwright-cli press Enter | اختبار مفاتيح لوحة المفاتيح. |
| playwright-cli resize 390 844 | فحص سلوك Responsive على Viewport محدد. |
| playwright-cli screenshot --full-page | التقاط صورة للصفحة أو للـ Viewport. |
| playwright-cli close | إنهاء جلسة المتصفح. |

> ملاحظة الإصدار والتثبيت<br>توثيق Playwright الحالي يصف الحزمة @playwright/cli والأمر playwright-cli، كما يتيح استخدام npx playwright cli عند توفر إصدار Playwright متوافق محلياً. قبل أي مهمة، افحص playwright-cli --help أو npx playwright cli --help وسجّل الإصدار الفعلي وطريقة التثبيت؛ لا تفترض أن CLI وPlaywright Test Runner حزمة أو واجهة واحدة.


### 5.11 اختيار الأداة المناسبة

| الحاجة | الأداة الأساسية | متى نضيف غيرها؟ |
| --- | --- | --- |
| توثيق مكتبة عامة | Context7 ثم المصدر الرسمي | عند الحاجة لمقارنة إصدار أو مصدر أصلي. |
| توثيق Microsoft | Microsoft Learn MCP | استخدم Context7 فقط لتغطية ما لا يغطيه المصدر الرسمي بوضوح. |
| استكشاف الكود | Serena + قراءة الملفات | لاستنتاجات كبيرة، أرفق أدلة محلية واختبارات. |
| اكتشاف/إضافة UI registry | shadcn MCP | CLI مباشرة إذا لزم التحقق من cwd أو التشخيص. |
| تفاعل Browser متكرر ولقطات | Playwright CLI | Playwright Test عندما يلزم اختبار regression آلي متكرر/CI. |
| Console/Network/Performance حي | Chrome DevTools | استخدم Playwright لإعادة السيناريو وتكراره. |
| عمل متوازٍ مستقل | Swarm | استخدم Single Agent أو Subagent للمهمة المركزة أو الصغيرة. |


## 06  المرحلة الرابعة: إثبات المشكلة وتصميم الاختبارات


### 6.1 إثبات المفهوم (PoC)

يجيب PoC عن سؤال محدد: هل يمكن إعادة إنتاج المشكلة على التنفيذ الحالي؟ ويفضل أن يكون آلياً:

•  Automated Test أو Integration Test.

•  Concurrency Test أو Focused Test Harness.

•  Minimal Reproduction أو SQL Reproduction عند الضرورة، مع تسجيل الظروف والمدخلات والنتيجة الفعلية.


### 6.2 تصميم الاختبارات

•  Happy Path وValidation Failures وBoundary Conditions.

•  Null / Empty / Invalid State Transitions.

•  Authorization Failures ومحاولات Cross-Tenant Access.

•  Duplicate Requests والعمليات المتزامنة Concurrent Operations.

•  Transaction / Retry / Recovery / Cancellation / Timeout.

•  Browser behavior: navigation وkeyboard وresponsive وnetwork وconsole عند وجود أثر على الواجهة.


### 6.3 مرحلة الفشل المثبت (TDD - RED)

•  اكتب Regression Test قبل تعديل Production Code.

•  يصف الاختبار السلوك المطلوب ويعيد إنتاج المشكلة على الحالة الصحيحة.

•  Assertions دقيقة ولا تعتمد على تفاصيل تنفيذ غير ضرورية.

•  تحقق أن الفشل ليس بسبب إعداد خاطئ أو Fixture أو Assertion معيبة.

•  إذا نجح الاختبار قبل الإصلاح، راجع السيناريو ولا تدّعِ تحقيق RED.

> قاعدة PoC وTDD<br>يمكن أن يكون اختبار PoC نفسه هو Regression Test المستخدم في TDD. لا ننشئ اختبارين متطابقين لمجرد اختلاف الاسم؛ المهم وجود إعادة إنتاج صحيحة وفشل RED موثق قبل الإصلاح.


## 07  المرحلة الخامسة: تصميم الحل وتجهيز الكود والتراجع


### 7.1 تصميم التنفيذ

•  Contracts وInterfaces وServices وDomain Rules.

•  Repositories وDependency Injection وError Handling.

•  Persistence وTransactions وتغييرات قاعدة البيانات.

•  Logging وSecurity Controls والاعتبارات التشغيلية.

•  قائمة صريحة بالملفات التي ستتغير والملفات التي يجب ألا تتغير.


### 7.2 تجهيز كود الإنتاج والاختبارات

يُجهّز الكود المقترح مترابطاً وقابلاً للدمج، شاملاً عند الحاجة Classes وMethods وInterfaces وDTOs وValidation وMigrations وConstraints وDI Registration وConfiguration ومعالجة الأخطاء، مع توضيح ترتيب الدمج.

يجب أن يوضح كل اختبار: ما الذي يثبته، الإعداد والمدخلات، السلوك المتوقع، شرط الفشل قبل الإصلاح، والـ Assertions.


### 7.3 استراتيجية التراجع والتوافق العكسي

•  للمهام Tier 3 أو ما يمس قاعدة البيانات أو عقود API: وثّق Rollback قبل التنفيذ.

•  استخدم Expand-and-Contract للتغييرات الحساسة: أضف الجديد، رحّل البيانات، ثم أزل القديم في إصدار لاحق.

•  تحقق من Down Migration أو وثّق صراحة عدم قابلية التراجع الآلي مع Backup/Restore Plan.

•  لا تكسر API Consumers الحاليين دون إصدار/ترحيل متوافق ومعلن.

•  في التغييرات التجارية الحساسة، قيّم Feature Flags أو Configuration Switches للإيقاف السريع.


## 08  المرحلة السادسة: إعداد Implementation Prompt

الـ Prompt ليس تكليفاً مفتوحاً مثل "أصلح Checkout" أو "استخدم أفضل الممارسات"؛ إنه Implementation Specification يضم الحل المختار والكود والاختبارات وخطوات الدمج ومعايير القبول وفق Task Tier.

| القسم | المحتوى المطلوب |
| --- | --- |
| Context & Tier | المشكلة والسياق ونسخة المشروع ومستوى Tier وحدود النطاق. |
| Evidence & Root Cause | أدلة الملفات ومسارات التنفيذ والسبب الجذري ودرجة اليقين. |
| Research | المصادر الرسمية والخبراء وOpen Source؛ مع إصدار Context7 وMoniker وروابط Microsoft Learn عند الاستخدام. |
| Engineering Decision | الحل المعتمد وأسباب الاختيار والبدائل المستبعدة. |
| Architecture | التصميم والتكاملات وحدود الطبقات والملفات المتأثرة. |
| Production Code | الكود المقترح المترابط والقابل للدمج. |
| Test Code & TDD | الاختبارات والحالات والAssertions وRED/GREEN/REFACTOR. |
| Migration / Rollback / Security | تغييرات DB وخطة التراجع والضوابط الأمنية والتزامن والمراقبة. |
| Acceptance Criteria | شروط نجاح محددة وشروط توقف عند التعارض. |
| Validation & Evidence | الأوامر والنتائج والأدلة المطلوبة وبيانات Commit. |


## 09  المرحلة السابعة: التنفيذ على الملفات المحلية


### 9.1 فحص التوافق المحلي

قبل تعديل أي ملف، يفحص Coding Agent الملفات المحلية والنسخة الفعلية للتأكد من توافق الحل معها: صحة Namespaces وContracts وDI Registrations، وتوافق Package Versions وDatabase Schema، وعدم وجود تنفيذ أحدث أو تعديل محلي متداخل أو تعارض مع قرارات المشروع.


### 9.2 التعامل مع التعارض

إذا وجد تعارض يمنع تطبيق الحل، يجمع الوكيل File Path وExact Difference وRelevant Code وImpact، ويتوقف عن الجزء المتأثر. يُمنع استبدال الحل بمعمارية أو مكتبة بديلة بصمت أو من تلقاء نفسه.


### 9.3 التنفيذ والنجاح والتحسين الآمن

•  نفّذ أقل تغيير متماسك يعالج السبب الجذري ويحافظ على السلوك خارج النطاق.

•  شغّل اختبار RED نفسه بعد التنفيذ؛ يجب أن ينجح بسبب الإصلاح، لا بسبب تعطيل الاختبار أو تخفيف شروطه.

•  بعد GREEN، يمكن إزالة التكرار وتبسيط Control Flow وفصل المسؤوليات وتقليل Coupling دون تغيير السلوك المثبت.

•  أعد تشغيل الاختبارات بعد أي Refactor.


## 10  المرحلة الثامنة: التحقق الشامل والاختبارات المتخصصة والمراقبة


### 10.1 اختبارات التراجع (Regression Testing)

حدد مجموعة الاختبارات المتأثرة وفق Impact Analysis. إصلاح Checkout قد يؤثر على Cart وInventory وOrders وReservations وIdempotency ومصادقة العميل وعزل المتاجر؛ لا يكفي اختبار واحد لإعلان سلامة النظام.


### 10.2 أنواع الاختبارات

| نوع الاختبار | متى نستخدمه؟ |
| --- | --- |
| Unit Testing | منطق معزول وقواعد نطاق صغيرة ومحددة. |
| Integration Testing | التفاعل بين الخدمات والـ Infrastructure. |
| API Testing | HTTP Contracts وStatus Codes وAuthorization. |
| Database Testing | Persistence وConstraints وTransactions الفعلية. |
| Concurrency Testing | الطلبات المتزامنة والتعارض وRace Conditions. |
| Security Testing | تجاوز الصلاحيات وعزل المتاجر والهجمات وحدود الثقة. |
| Component Testing | تفاعل React وحالات التحميل والخطأ والفراغ والتحقق من المدخلات. |
| End-to-End Testing | رحلة المستخدم الكاملة عبر النظام. |
| Performance Testing | Latency وThroughput واستهلاك الموارد. |
| Migration Testing | ترقية قاعدة البيانات والبيانات والقيود والتوافق والتراجع. |

> لا تخلط بين أنواع الإثبات<br>نجاح Unit Test لا يثبت وحده أن SQL Server يمنع Duplicate Claims، ونجاح Authentication لا يثبت Tenant Isolation، ونجاح API Test لا يثبت Browser Security. يجب أن يطابق مستوى الاختبار طبيعة الادعاء.


### 10.3 Browser Verification باستخدام Playwright CLI

يُستخدم Playwright CLI عندما يتطلب التغيير إثبات سلوك داخل المتصفح، خصوصاً في Component/E2E/Runtime Verification. لا يُطلب في كل تعديل Backend أو توثيق لا يؤثر على المتصفح.

| الخطوة | الإجراء والأدلة المطلوبة |
| --- | --- |
| 1. Start | شغّل التطبيق أو Preview بالبيئة والـ configuration المقصودتين. سجّل URL وPort وCommit ونسخة Node/Browser عند الحاجة. |
| 2. Open | افتح URL باستخدام playwright-cli open، وتأكد من تحميل الصفحة. |
| 3. Snapshot | التقط Accessibility Snapshot وحدد عناصر الاختبار من مراجع حديثة؛ أعد Snapshot بعد التنقل أو تغيّر الصفحة. |
| 4. Interact | نفّذ click / fill / press / select / hover حسب سيناريو القبول. لا تعتمد على refs قديمة بعد تغيّر DOM. |
| 5. Keyboard & A11y | اختبر Tab وEnter وSpace وEscape عند انطباقها، Accessible Names وFocus Visibility وحالات Disabled. |
| 6. Responsive | اختبر Viewports ذات صلة، مثل Desktop وTablet وMobile، وتحقق من عدم وجود Horizontal Overflow أو عناصر مخفية. |
| 7. Runtime & Network | راجع Console وNetwork والأخطاء والاستجابات غير المتوقعة؛ لا تسجل Tokens أو PII. |
| 8. Visual Evidence | التقط Screenshot للـ Viewport أو Full Page عند الحاجة، واربطه بسيناريو الاختبار وCommit. |
| 9. Motion & Lifecycle | اختبر Reduced Motion وMount/Unmount/Reload أو تغير البيانات عند ارتباطها بالمكون. |
| 10. Cleanup | أغلق جلسة المتصفح وأوقف الخادم المؤقت عند انتهاء الاختبار، واحفظ الأدلة المطلوبة فقط. |

> ما لا يثبته Playwright CLI وحده<br>المرور اليدوي عبر CLI أو نجاح Snapshot لا يساوي Regression Suite دائم. إذا كان السيناريو حرجاً ومتكرراً، أنشئ Playwright Test آلياً قابلاً لإعادة التشغيل في CI، واحتفظ بـ CLI كأداة استكشاف وتشخيص وتفاعل للوكيل.


### 10.4 Chrome DevTools للتحقيق والتشخيص

•  استخدم Console وNetwork لتحديد Runtime Errors وFailed Requests وCORS ووقت الاستجابة.

•  استخدم Performance/Memory/Profiling عند وجود ادعاء متعلق بالبطء أو الذاكرة أو Rendering.

•  استخدم فحوص Accessibility وCore Web Vitals عندما تكون ذات صلة بالتغيير.

•  قارن نتيجة DevTools مع إعادة إنتاج Playwright؛ DevTools تشخيص حي، وPlaywright يوفّر تسلسلاً قابلاً للتكرار.

•  وثّق الأدوات والنتائج والقيود؛ لا تذكر Core Web Vitals أو Accessibility audit بوصفها Passed دون تشغيل القياس الفعلي.


### 10.5 التحليل الساكن والتحقق من البناء

شغّل Build وTests وFormatters وLinters وAnalyzers وفحص الأنواع مثل tsc، وفحوص الاعتماديات والثغرات عند ارتباطها بالمهمة. سجّل الأوامر والنتائج الفعلية، ولا تستخدم نجاح البناء بديلاً عن إثبات Business Behavior.


### 10.6 المراقبة والسجلات (Observability)

•  Structured Context: CorrelationId وTraceId وTenantId وUserId عند توفره ومعرّف العملية.

•  Zero PII/Secrets: لا تسجل كلمات المرور أو Tokens أو API Keys أو بيانات البطاقات أو Request Bodies كاملة.

•  Log Levels: استخدم Warning لأخطاء الأعمال المتوقعة أو محاولات التجاوز، وError للأعطال غير المتوقعة فقط.

•  تحقق من القياسات والتنبيهات والتعافي عند التغيير Tier 2 أو Tier 3 بحسب المخاطر.


## 11  المرحلة التاسعة: مراجعة الكود والأمن والواجهة الأمامية


### 11.1 Code Review

راجع التغييرات كما لو كانت مساهمة هندسية مستقلة: Correctness وReadability وMaintainability وSeparation of Concerns وSOLID عند انطباقها، ومعالجة الأخطاء وإدارة الموارد والسجلات والأداء وعدم وجود تعقيد أو تغييرات خارج النطاق.


### 11.2 Security Review

راجع الضوابط المرتبطة بالتغيير وفق OWASP والمراجع المعيارية: Authentication وAuthorization وTenant Isolation وIDOR وCSRF وXSS وSQL Injection وSession Security وRate Limiting وReplay وMass Assignment وSensitive Data Exposure وSecure Error Handling. لا تعلن OWASP Compliance لمجرد تنفيذ بعض الضوابط.


### 11.3 Concurrency & Data Integrity Review

في العمليات التجارية راجع Atomicity وIsolation وUnique Constraints وRowVersion وOptimistic/Pessimistic Locking وTransaction Boundaries وIdempotency وRetry Safety وDeadlocks وRecovery after Failure. ضمانات سلامة البيانات تكون في الطبقة المناسبة؛ لا يعتمد على UI وحده لمنع التكرار أو التعارض.


### 11.4 Frontend & React Engineering

•  Contract Synchronization: أي تعديل في DTOs أو Endpoints يجب أن ينعكس في TypeScript/OpenAPI Client، مع tsc للتحقق.

•  Client Concurrency: استخدم AbortController عند الحاجة لمنع Stale Responses، وIdempotency-Key للعمليات التي تتطلبه.

•  Browser Security: لا تخزن الأسرار أو Tokens الحساسة في localStorage خلافاً لنموذج المصادقة المعتمد.

•  تجنب HTML injection غير المعقم وراجع Session Expiry و401/403 وعزل سياق المتجر عند التبديل.

•  لا تعتمد Component جديداً من Registry قبل فحص API والتبعيات والـ License والـ Bundle والـ Accessibility والـ Runtime.

•  افصل Development Preview عن Production؛ لا تسمح بتحميل أدوات أو مكونات تجريبية في Bundle الإنتاج دون قرار صريح.


## 12  المرحلة العاشرة: التوثيق والأدلة والتسليم


### 12.1 تحديث التوثيق

بعد نجاح التغيير، حدّث الوثائق المتأثرة فقط وفق One Topic - One Canonical Source. حدّث ADR وAPI وDomain وDatabase وSecurity وTesting وTraceability عند الحاجة، ولا تنشئ وثيقة منفصلة لكل إصلاح.


### 12.2 جمع الأدلة

•  Commit SHA والفرع والملفات المتغيرة.

•  أوامر ونتائج Tests وBuild وRegression.

•  PoC / RED وGREEN عند انطباقهما.

•  نتائج Security وConcurrency وMigration وObservability عند الحاجة.

•  Browser URL والـ Viewport وسيناريو Playwright CLI وSnapshots/Screenshots وConsole/Network findings عند الحاجة.

•  نسخ Node.js وPackage/Tool versions عندما تؤثر في إعادة الإنتاج.

•  القيود والمخاطر المتبقية. إذا تغير الكود بعد الاختبار، أعد التحقق واربط الأدلة بالنسخة الجديدة.


### 12.3 Git Review & Delivery

> git status<br>git diff --check<br>git diff --stat<br>git diff

لا نضمّن تغييرات المستخدم بالخطأ، ولا نستخدم Force Push، ولا نخلط إصلاحات غير مرتبطة دون مبرر. لا نعمل مباشرة على main عندما تتطلب سياسة المشروع فرعاً مستقلاً.


### 12.4 Independent Audit & Final Closure

تتم مراجعة مستقلة تقارن المشكلة والسبب والحل والكود والاختبارات والنتائج والـ Commit والتوثيق. تقرير Coding Agent ليس وحده دليلاً كافياً. يوضح تقرير الإغلاق ما نُفّذ وما أُثبت وما بقي مفتوحاً وأي مخاطر أو قيود لم تُعالج.


## 13  الضوابط الهندسية المستمرة

| الضابط | المعنى التطبيقي |
| --- | --- |
| No Blind Fixes | لا إصلاح دون فهم وتحقيق موثق. |
| No Fake RED | لا ندعي فشل اختبار لسبب غير المشكلة المستهدفة. |
| No Testless Fixes | لا نترك سلوكاً قابلاً للاختبار دون اختبار مناسب. |
| No Scope Creep | لا تغييرات غير مرتبطة دون مبرر واعتماد. |
| Root Cause First | نعالج السبب الجذري لا العرض الظاهري فقط. |
| Preserve Existing Behavior | نحافظ على السلوك خارج نطاق التغيير. |
| Evidence-Based Decisions | القرارات مبنية على أدلة قابلة للمراجعة. |
| Version-Aware Research | نراعي إصدارات التقنيات المستخدمة فعلياً. |
| No Unsupported Claims | لا ندعي نجاحاً أو توافقاً لم نثبته. |
| Least Necessary Complexity | لا نفرط في التصميم أو نضيف تعقيداً بلا حاجة. |
| Security by Design | الأمن وعزل المتاجر جزء من التصميم منذ البداية. |
| Data Integrity First | سلامة البيانات أولوية في طبقة القاعدة والنطاق. |
| No Hidden Failures | لا نخفي فشلاً أو اختباراً لم يُشغّل. |
| Independent Verification | لا نعتمد على تقرير التنفيذ دون تدقيق مستقل. |
| Tool Scope & Least Privilege | لا نستخدم إلا الأدوات والصلاحيات اللازمة للنطاق، ونميز Global عن Workspace. |


## 14  الاستثناءات المسموح بها

المنهجية ثابتة في المبادئ، وتتكامل مع Task Tiers لتحديد أسلوب التحقق بما يناسب السلوك المتغير والمخاطر دون فرض PoC وTDD على كل تعديل شكلي.

| نوع المهمة | أسلوب التحقق المناسب |
| --- | --- |
| Documentation فقط | فحص الروابط والمسارات والاتساق؛ لا يلزم PoC/TDD. |
| CSS أو Visual UI | Visual Regression أو Component/E2E Tests عند الحاجة. |
| إعادة تسمية داخلية لا تغير السلوك | اختبارات ذات صلة وإثبات عدم حدوث Regression. |
| Bug قابل لإعادة الإنتاج | PoC وRegression Test وفق RED/GREEN. |
| Authentication أو Transactions | Integration Tests واختبارات قاعدة بيانات وأمن بحسب النطاق. |
| Concurrency | Concurrent Integration Tests مع فحص النتائج الفعلية والقيود. |
| Migration | اختبار ترقية قاعدة البيانات والبيانات والقيود والتوافق وخطة التراجع. |
| Browser/UI behavior | Playwright CLI exploratory verification، واختبار آلي دائم إذا كان السلوك حرجاً ومتكرراً. |

> شرط الاستثناء<br>أي خطوة يتم تجاوزها يجب أن يكون سبب تجاوزها تقنياً ومحدداً وموثقاً، مع بديل تحقق مناسب عند الإمكان. لا يُستخدم الاستثناء لتجاوز الاختبارات أو إخفاء نقص الأدلة.


## 15  آلية التعاون وتوزيع العمل

هذا القسم يشرح طريقة العمل كمرجع تشغيلي للمحادثة؛ لا يُنسخ إلى وثائق المستودع أو Agent Instructions باعتباره جزءاً من حوكمة المنتج.

| الطرف | المسؤولية |
| --- | --- |
| AI Engineering Lead | التحليل الهندسي وتصنيف Tier والبحث واختيار الحل وتجهيز الكود والاختبارات وخطة التراجع وPrompt التنفيذ ومراجعة النتائج مستقلاً. |
| صاحب المنتج | تحديد الأولويات والنطاق التجاري ومتطلبات المنتج واعتماد القرارات التجارية التي تتطلب رأيه. |
| Coding Agent | فحص الملفات المحلية والتوافق وتطبيق الحل وتنفيذ PoC/TDD والاختبارات وفحص البناء والتكامل والسجلات وتسليم الأدلة وCommit. |
| Swarm Coordinator | تقسيم العمل المستقل، تحديد Worker/ملكية/حدود لكل مسار، متابعة اللوحة، ودمج مخرجات العاملين بعد التحقق. |
| Worker Agent | تنفيذ المهمة المحددة فقط ضمن ملكية الملفات والقيود ومعيار Done المتفق عليه. |
| Verifier Agent | مراجعة Diff مستقلة وتشغيل اختبارات النطاق والتحقق من أدلة العاملين وتحديد النواقص. |


### 15.1 متى نستخدم Swarm؟

استخدم /swarm عندما يمكن تقسيم المهمة إلى مسارات مستقلة لا تتصادم، مثل بحث أمني منفصل عن اختبارات ملفات مستقلة أو مراجعة حزم مختلفة. لا تستخدمه لمهمة صغيرة أو تعديل متسلسل أو عندما يشارك عدة Workers الملف نفسه دون تنسيق.

•  اكتب الهدف ومعايير القبول وطريقة التحقق قبل تشغيل Swarm.

•  اطلب من المنسق تعيين Worker واحد لكل نطاق/ملفات، وإعلان الملفات الممنوع لمسها.

•  استخدم Verifier بعد انتهاء التنفيذ، ولا تدمج النتائج اعتماداً على ملخصات العاملين فقط.

•  راجع أثر الاستهلاك والوقت والسياق؛ Swarm يستخدم عدة Agents وقد يزيد استهلاك الحصة.

•  إذا تعارض التنفيذ أو ظهرت ملفات مشتركة، أوقف التوازي في الجزء المتعارض ونفّذ تسلسلياً.


### 15.2 قاعدة التنسيق

لا يُطلب من Coding Agent إعادة البحث عن حل هندسي اختير ووُثّق. وإذا تعارض الحل المقترح مع التنفيذ المحلي، يقدم الأدلة الدقيقة ويتوقف عن الجزء المتأثر بدلاً من استبدال الحل بصمت.


## 16  قالب محتويات Implementation Prompt

•  عنوان المهمة ومستوى Task Tier والهدف والنطاق وما هو خارج النطاق.

•  Baseline: Repository وBranch وCommit SHA والملفات ذات الصلة.

•  وصف المشكلة مع الأدلة ومسار التنفيذ الحالي.

•  Root Cause والآثار والمخاطر ودرجة اليقين.

•  Research: المصادر الرسمية والخبراء وOpen Source وروابطها؛ إصدارات Context7 وأدوات Microsoft Learn وMoniker.

•  Engineering Decision: الحل المختار والبدائل المستبعدة وأسباب الاختيار.

•  التصميم والملفات والعقود والتكاملات المتأثرة، بما يشمل React/OpenAPI.

•  Production Code مترابط وقابل للدمج.

•  PoC وRegression Test وكود الاختبارات والحالات والAssertions.

•  TDD: تنفيذ RED ثم GREEN ثم REFACTOR.

•  Migration وRollback وSecurity وConcurrency وObservability عند الحاجة.

•  خطة Browser Verification عند انطباقها: Playwright CLI أو Playwright Test، Chrome DevTools، Viewports، Keyboard، Network، Snapshots/Screenshots.

•  خطوات التنفيذ والفحوص وأوامر Build/Test/Type Check ونسخ الأدوات.

•  Acceptance Criteria وشروط التوقف عند التعارض.

•  الأدلة المطلوبة في التقرير النهائي وبيانات Commit/Push.

•  قواعد Agent/Swarm عند استخدام التوازي: Worker ownership وملفات النطاق وVerifier.


## 17  تقرير إغلاق المهمة

| العنصر | ما يجب توثيقه |
| --- | --- |
| Task Tier | المستوى المعتمد وهل حدث تصعيد أثناء التحقيق. |
| Problem | المشكلة وحدود النطاق. |
| Root Cause | السبب الجذري والأدلة الداعمة. |
| Decision | الحل المعتمد وسبب اختياره وخطة التراجع إن وجدت. |
| Research | روابط المصادر، Context7 library/version، Microsoft Learn tools/Moniker، ومراجع الخبراء. |
| PoC / RED / GREEN | طريقة إعادة الإنتاج، الاختبار قبل الإصلاح، نجاح الاختبار نفسه بعد الإصلاح. |
| Refactor | التحسينات دون تغيير السلوك. |
| Regression & Observability | الاختبارات الإضافية وفحوص السجلات والقياسات. |
| Browser Verification | الصفحة والـ Viewport وسيناريو Playwright وSnapshots/Screenshots ونتائج DevTools عند الحاجة. |
| Tooling Baseline | إصدارات الأدوات التي أثرت في الاختبار، وحالة MCP/Plugins المستخدمة عند الحاجة. |
| Code Review | مطابقة التنفيذ للحل والنطاق والأمن والواجهة. |
| Documentation | الوثائق التي تم تحديثها. |
| Commit | Commit SHA والفرع والملفات المسلّمة. |
| Remaining Risks | المخاطر أو الفجوات أو القيود المفتوحة. |

> حالات الإغلاق المعتمدة<br>Verified أو Partially Verified أو Implemented - Evidence Missing أو Not Implemented أو Blocked. لا نستخدم Completed إذا بقي شرط أساسي دون إثبات.


## 18  التطبيق العملي على RetailFlow

بعد اكتمال التوثيق، لا نقفز مباشرة إلى Features جديدة؛ نراجع آخر Commit ثم نفحص التنفيذ الحالي ونستخرج فجوات حقيقية مرتبة حسب الخطورة والأثر والاعتماديات.

| مجال المراجعة | محاور الفحص |
| --- | --- |
| Security & Identity | Authentication وAuthorization وTenant Isolation وSessions وData Protection. |
| Commerce Integrity | Checkout وOrders وInventory وReservations وTransactions. |
| Concurrency & Idempotency | Duplicate Requests وRace Conditions وClaims وLease Recovery وRetry. |
| Data Integrity | Constraints وRelationships وMigrations/Rollback وConsistency. |
| API & Architecture | Contracts وLayer Boundaries وValidation وDependency Direction. |
| Frontend & Contract Integrity | OpenAPI/TypeScript وClient Concurrency وDouble-Submit Protection وBrowser Security وReact tests. |
| Testing & Reliability | Unit وIntegration وAPI وSecurity وConcurrency وComponent/E2E وRegression. |
| Production Readiness | Configuration وStructured Logging وObservability وRecovery وDeployment. |


### 18.1 طريقة تقسيم التنفيذ

1.  راجع آخر Commit والوثائق وتأكد من Baseline.

2.  دقّق الكود الحالي واستخرج الفجوات الفعلية.

3.  أنشئ Engineering Backlog مرتباً حسب Severity وBusiness Impact وTask Tier والاعتماديات.

4.  اختر مشكلة واحدة أو مجموعة تغييرات مترابطة ونفّذ دورة البحث وPoC وTDD والتحقق.

5.  راجع الأدلة والـ Commit وأغلق المهمة قبل الانتقال للعمل التالي.

> معيار نجاح RetailFlow<br>لا نعتبر Feature مكتملة لأنها تعمل في الحالة العادية فقط؛ نريد إثبات أنها تعمل في الحالات المتوقعة وتتعامل مع الأخطاء وتحافظ على الأمن وعزل المتاجر وسلامة البيانات تحت التزامن والفشل، ولا تكسر الميزات الموجودة، وتبقى قابلة للمراقبة والتراجع والصيانة. الهدف تقليل المخاطر والمشكلات الحقيقية، لا زيادة عدد الملفات أو الاختبارات أو Commits.


## ملحق A: لقطة بيئة Antigravity المسجلة

اللقطة التالية هي مرجع بصري لحالة Customizations التي زُوّدت بها المنهجية بتاريخ 6 ديسمبر 2026. تعرض العناصر العامة كما ظهرت في الواجهة، ولا تستبدل فحص الإعدادات الفعلية أو التحقق من الاتصال عند بدء مهمة جديدة.

![لقطة مضمّنة في المصدر — الشكل 1](RetailFlow_Engineering_Methodology_v1.5_assets/figure_01.png)

الشكل A-1: Customizations > Installed. يظهر Pluginان (Chrome DevTools وSwarm)، وعداد 16 ضمن Skills & Rules، و0 Custom Agents، وثلاثة Global MCP Servers.

![لقطة مضمّنة في المصدر — الشكل 2](RetailFlow_Engineering_Methodology_v1.5_assets/figure_02.png)

الشكل A-2: القائمة المفتوحة لـ Skills & Rules؛ تظهر 15 مهارة Built In وملف GEMINI.md بنطاق Global ضمن العداد 16.

| العنصر | المثبت في اللقطات |
| --- | --- |
| Plugins | Chrome DevTools؛ Swarm (Built In). |
| Skills & Rules | عداد 16: خمس عشرة مهارة Built In مسماة في اللقطة التفصيلية، وملف GEMINI.md واحد موسوم Global. |
| Custom Agents | 0. |
| MCP Servers | Context7 (أداتان)، Microsoft Learn (3 أدوات)، Serena (3 أدوات). |
| Workspace MCP منفصل | shadcn (7 أدوات) على مستوى RetailFlow/.agents/mcp_config.json، ويُوجّه إلى web. |
| Skills & Rules - Built In | agy-customizations؛ antigravity-guide؛ automation؛ conversations؛ generative_ui؛ mcp-app-development؛ migrate-agent-settings؛ migrate-workflows؛ permissioned-github؛ plugin؛ run-workflow؛ swarm؛ swarm_monitor؛ swarm_pane؛ ui-plugin-navigation. |
| Global instructions | GEMINI.md في ~/.gemini/GEMINI.md؛ ملف عام وليس Skill للمشروع. |
| CLI منفصل عن Customizations | Playwright CLI مضاف إلى بيئة التطوير وتعليمات Antigravity. |

> ضابط تحديث الجرد<br>عند إضافة أو إزالة Plugin أو Skill أو Rule أو MCP أو CLI، حدّث هذا الملحق وسجل تاريخ التغيير ونطاقه (Global/Workspace) والأدوات التي تم اختبارها فعلياً. لا تنسب أداة إلى خادم لمجرد تشابه الاسم.


## ملحق B: المراجع الرسمية

المراجع التالية تؤسس لطريقة استخدام Antigravity وPlaywright CLI وChrome DevTools وSwarm. راجع النسخة الحالية من الصفحة عند كل تغيير مؤثر في الأداة أو عند اختلاف ما يظهر في العميل.

Google Antigravity - MCP Servers — https://antigravity.google/docs/mcp

إدارة MCP العام وWorkspace، التكوين، والنطاقات.

Google Antigravity - Plugins — https://antigravity.google/docs/ide/plugins/

مفهوم Plugins ومكوناتها والمهارات والخوادم.

Google Antigravity - Swarm — https://antigravity.google/docs/swarm/

تقسيم العمل على Agents والتنسيق والـ Verifier.

Google Antigravity - Build with Google — https://antigravity.google/docs/build-with-google

قدرات Chrome DevTools والتكاملات.

Playwright - Agent CLI Introduction — https://playwright.dev/agent-cli/introduction

مقدمة CLI المخصص لـ Coding Agents.

Playwright - Agent CLI Installation — https://playwright.dev/agent-cli/installation

التثبيت ومتطلبات التشغيل.

Playwright - Agent CLI Quick Start — https://playwright.dev/agent-cli/quick-start

التنقل والتفاعل وسير Snapshots.

Playwright - CLI Command Reference — https://playwright.dev/agent-cli/capabilities

الأوامر والقدرات المتاحة.

Playwright - Command Line (Test Runner) — https://playwright.dev/docs/test-cli

واجهة Playwright Test Runner، وهي منفصلة عن Agent CLI.

> تفسير الأدوار<br>Chrome DevTools يساعد في الفحص والتشخيص الحي للمتصفح؛ Playwright CLI ينفّذ تفاعلات متتابعة ويولد Snapshots/Screenshots؛ Playwright Test ينظم اختبارات Regression قابلة للتكرار وCI. هذه الأدوات متكاملة وليست بدائل متطابقة.


### B.1 قائمة تحقق لتحديث جرد الأدوات

عند مراجعة البيئة أو تحديثها، تحقّق من العناصر التالية وسجّل تاريخ الفحص بدلاً من الاعتماد على لقطة قديمة:

•  Antigravity: نسخة التطبيق أو CLI، حالة Plugins، وعدد Skills & Rules وأسماء Built-In Skills، والتحقق مما إذا كان GEMINI.md أو Rule إضافي ضمن العدد.

•  Skills & Rules: افتح المهارات ذات الصلة واقرأ التعليمات الفعلية؛ تحقق من الدور الخاص لمهارات swarm_monitor وswarm_pane قبل استدعائهما.

•  Global GEMINI.md: سجّل وجوده ونطاقه فقط؛ لا تنسخ تفضيلاته الخاصة إلى Workspace ولا تعرض محتواه الشخصي في تقارير المشروع دون حاجة.

•  MCP: أسماء الخوادم، Global/Workspace scope، حالة الاتصال، الأدوات المتاحة فعلياً، ومجلد cwd عند استخدام stdio.

•  Playwright CLI: playwright-cli --help، نسخة الأداة، نطاق التثبيت، وتوفر المتصفح المطلوب.

•  Chrome DevTools: تأكيد ظهور أدوات الفحص الفعلية، وعدم افتراض أن تثبيت Plugin يعني اتصال كل خدمة تلقائياً.

•  Swarm: التحقق من توفر /swarm و/Swarm board وفق نسخة Antigravity وسياسة الحساب، واستخدامه فقط للمسارات المستقلة.

•  Security: عدم إدراج أسرار أو مفاتيح أو ملفات جلسات أو بيانات مستخدمين ضمن لقطات الشاشة أو تقارير الأدوات.

> قاعدة صلاحية الجرد<br>الأعداد والحالات المسجلة في هذه الوثيقة تمثل Snapshot بتاريخ 6 ديسمبر 2026. أي ادعاء عن حالة الاتصال أو إصدار أداة في مهمة جديدة يحتاج تحققاً جديداً من البيئة الفعلية.
