# فابریک هویت و دسترسی (Identity Fabric / IGA)

نسخهٔ ۱ — ۲۸ دسامبر ۲۰۲۶

این سند طراحی و وضعیت پیاده‌سازی کارگاه یکپارچهٔ هویت و دسترسی در `/Identity` را ثبت می‌کند. هدف، جایگزینی تجربهٔ پراکندهٔ صفحه‌های قدیمی با یک مسیر واحد برای تعریف کاربر در SSO، کاتالوگ نقش برنامه‌ها، چارت و سیت سازمانی، تخصیص مستقیم، ارزیابی دیتاپلین و شواهد ممیزی است.

## ۱. قاب تصمیم و مرز

| لایه | مسئولیت در این پیاده‌سازی | مرجع |
| --- | --- | --- |
| هویت ورود | تعریف کاربر در Keycloak یا دایرکتوری شبیه‌سازی‌شده؛ `sub` پایدار، بدون ذخیرهٔ گذرواژه یا refresh token | Keycloak / `SsoDirectory` |
| کنترل‌پلین | کاربر SSO، عضویت چندسازمانی، کاتالوگ برنامه و نقش، اتصال نقش به سیت، تخصیص مستقیم، SSO اجباری، ممیزی | `/Identity` و `/api/iga` |
| چارت سازمانی | واحد، سیت (سمت)، انتصاب زمان‌دار و نسخه‌ها در `OrganizationStore` موجود | `/Organization` و `OrganizationStore` |
| دیتاپلین | محاسبهٔ زندهٔ نقش مؤثر از عضویت فعال، انتصاب فعال، سیت فعال، اتصال نقش و تخصیص مستقیم؛ تصمیم fail-closed با الزام SSO | `IgaFabricStore.Decide` |
| اجرای محصول | هر برنامه باید مجوز را در API و رابط خودش اعمال کند؛ `Permit` این شبیه‌ساز اجرای عملیاتی نیست | مسئولیت هر محصول |

تصمیم معماری: همان modular monolith و `FabricDatabase` موجود؛ مرز دامنهٔ IGA در namespace `Fanasa.AccessManagement.Web.IdentityFabric` جدا شده و از `PersistentAccessManagement`، `OrganizationStore` و `FabricDatabase` استفاده می‌کند. سرویس توزیع‌شده یا موتور XACML عمومی جدیدی ساخته نشد.

## ۲. استاندارد نام‌گذاری نقش

کلید هر نقش محصول از الگوی ثابت زیر ساخته می‌شود:

```text
{app-key}.{role-slug}
```

- `app-key`: کلید برنامه با حروف کوچک انگلیسی، رقم و خط تیره؛ مثال `dabir`، `kharid`، `simorgh`، `access`.
- `role-slug`: حروف کوچک انگلیسی، رقم و خط تیره؛ با حرف شروع می‌شود؛ مثال `tenant-admin`، `finance-approver`.
- کلید نهایی در سراسر کاتالوگ یکتاست: `dabir.tenant-admin`، `kharid.finance-approver`، `access.role-admin`.
- کلید نقش در ویرایش تغییر نمی‌کند؛ هر ویرایش نسخهٔ بعدی (`version`) را می‌سازد. برای کلید تازه باید نقش تازه تعریف شود.
- کلید نقش اصلی در محصول مبدأ در فیلد `sourceRoleKey` نگه داشته می‌شود (مثلاً `tenant_admin` یا `procurement_manager`) تا ردگیری به کد محصول ممکن باشد.
- مجوزهای داخل نقش با نام محصول مبدأ سازگارند؛ برای برنامه‌هایی که کدشان از `:` استفاده می‌کند (مثل ATS) فقط در کاتالوگ IGA به `.` و پیشوند برنامه نگاشت شده‌اند.

اعتبارسنجی در `IgaRoleNaming` و `IgaFabricStore.SaveRole` انجام می‌شود و در UI هنگام تعریف نقش پیش‌نمایش زندهٔ کلید نمایش داده می‌شود.

## ۳. کاتالوگ برنامه‌ها و نقش‌ها

۹ برنامه از workspace فن‌آسا در کاتالوگ IGA ثبت شده‌اند. ۵۴ نقش اولیه از کد و مستندات همان برنامه‌ها استخراج شده است:

| برنامه (`app-key`) | نقش‌ها | شاهد اصلی | وضعیت SSO |
| --- | --- | --- | --- |
| دبیر (`dabir`) | ۱۰ | `Dabir/packages/contracts/src/common.ts`، `module-access.ts` و `auth/oidc` | متصل (`enforced`) |
| املاک (`amlak`) | ۵ | `Amlak/apps/api/src/modules/estate/roles.ts` و `auth/oidc` | متصل (`enforced`) |
| خرید (`kharid`) | ۶ | `Kharid/apps/api/src/modules/procurement/roles.ts` و `packages/contracts/src/procurement.ts` | متصل (`enforced`) |
| رویدادهای مدیران (`modiran`) | ۴ | `Modiran` بر پایهٔ همان OIDC پلتفرم و `packages/contracts/src/module-access.ts` | متصل (`enforced`) |
| پنجره واحد (`portal`) | ۲ | `UnifiedPortal/docs/SSO.md` و `NAVIGATION-CONTEXT-2026-10-26.md` | متصل (`enforced`) |
| فابریک هویت (`access`) | ۵ | `Program.cs` (OIDC Authorization Code + PKCE) و طراحی IGA | متصل (`enforced`) |
| سیمرغ (`simorgh`) | ۱۱ | `Simorgh/src/lib/auth/rbac.ts` و `prisma/seed.ts` | کد و استقرار SSO انجام شد؛ در کاتالوگ: مهاجرت لازم |
| ATS (`ats`) | ۶ | `Ats/app/src/lib/perm.ts` | کد و استقرار SSO انجام شد؛ در کاتالوگ: مهاجرت لازم |
| ایوان‌من (`eyvaneman`) | ۵ | `Eyvaneman/src/modules/family/types.ts`، `services-hub/providers/types.ts` و `identity/idp.ts` | کد و استقرار SSO انجام شد؛ در کاتالوگ: مهاجرت لازم |

نکته‌های شاهد:

- نقش‌های «پشتیبان عملیات ایوان‌من» و «مدیر سازمان پنجره واحد» در کد فعلی محصول وجود ندارند و در کاتالوگ صریحاً «پیشنهادی» علامت خورده‌اند.
- نقش‌های املاک و خرید در کد فعلی زیر دامنهٔ دبیر هستند؛ در کاتالوگ IGA به برنامهٔ مقصد (`amlak` و `kharid`) نسبت داده شده‌اند تا تخصیص نقش «برنامه‌محور» باشد.
- کاتالوگ در محیط پویا از تب «برنامه‌ها و نقش‌ها» یا `POST /api/iga/roles` قابل افزودن، ویرایش، پیش‌نویس و بازنشسته‌کردن است.

## ۴. هویت و SSO

### تعریف کاربر

- UI: دکمهٔ «تعریف کاربر در SSO» در `/Identity` → تب «کاربران SSO».
- API: `POST /api/iga/identities` با CSRF؛ ورودی شامل نام کاربری، نام نمایشی، ایمیل، رمز موقت، الزام تغییر رمز و فهرست سازمان‌هاست.
- در حالت `Sso:Mode=keycloak-admin`، سرور با `client_credentials` از Keycloak توکن مدیریتی می‌گیرد، کاربر را در `admin/realms/{realm}/users` می‌سازد و رمز موقت را با `PUT .../reset-password` و `temporary` ثبت می‌کند. خطاهای Keycloak بدون بازتاب بدنهٔ حساس برگردانده می‌شوند.
- در حالت پیش‌فرض توسعه/preview (`mock`)، یک `sub` تصادفی شبیه OIDC ساخته می‌شود و دایرکتوری در UI با برچسب «شبیه‌سازی محلی» مشخص است. رمز موقت نه در Fabric و نه در هیچ سند IGA ذخیره نمی‌شود.
- هر کاربر می‌تواند در چند سازمان عضو باشد؛ عضویت‌ها در `PersistentAccessManagement` ثبت می‌شوند و UI تعداد سازمان، تعداد سیت و نقش‌های مؤثر هر سازمان را جدا نشان می‌دهد.

### وضعیت SSO و الزام مرکزی

- همهٔ برنامه‌ها در کاتالوگ IGA `ssoMode=oidc-pkce` دارند. برنامه‌ای که `ssoStatus=enforced` نداشته باشد در `Decide` با دلیل `sso-migration-required` منع می‌شود، حتی اگر نقش آن از سیت آمده باشد.
- بر اساس شواهد کد اولیه، سه برنامه `simorgh`، `ats` و `eyvaneman` ورود محلی داشتند یا OIDC آن‌ها پیاده نشده بود. کد ورود SSO برای هر سه در مخازن خودشان اضافه شد (جزئیات و آزمون‌ها در بخش ۱۳). در ۲۸ دسامبر ۲۰۲۶ کلاینت‌های Keycloak آن‌ها (`fanasa-simorgh-web`، `fanasa-ats-web`، `fanasa-eyvaneman-web`) با Authorization Code + PKCE S256 ساخته شد، متغیرهای SSO در `runtime.env` هر استک تنظیم شد و تصاویر CI با digest روی سرور ۱۳۵ مستقر شدند. `/login` هر سه برنامه به Keycloak هدایت می‌شود و ورود محلی مسدود است (سیمرغ `403 sso_required` برای `POST /api/auth/login`؛ ایوان‌من `403 sso_required` برای درخواست OTP؛ ATS مسیر ورود محلی ندارد). با این حال کاتالوگ IGA تا ثبت آزمون ورود زنده با کاربر واقعی (تبادل کد و callback) و ثبت شاهد در `/Identity`، آن‌ها را `migration-required` نگه می‌دارد و تصمیم دیتاپلین برای آن‌ها منع است.
- ثبت اتصال SSO یک اقدام مدیر پلتفرم با شاهد و دلیل است: `POST /api/iga/apps/{appKey}/sso` با `ssoClientId`، `evidence` و `reason`. این کار وضعیت را `enforced` می‌کند و در ممیزی ثبت می‌شود؛ بدون شاهد واقعی (کلاینت Keycloak و آزمون ورود) نباید انجام شود.
- شواهد ورود و تصمیم دیتاپلین در تب «کنترل‌پلین و دیتاپلین» با برچسب «دادهٔ ماک» نمایش داده می‌شوند.

## ۵. چارت سازمانی، سیت و نقش خودکار

- «سیت» همان `OrgPosition` موجود در چارت است: نام، کد، واحد، ظرفیت و وضعیت.
- `IgaSeatBinding` نقش یک برنامه را به یک سیت در یک سازمان متصل می‌کند (با دامنهٔ `organization` یا `unit`، بازهٔ اعتبار اختیاری، عامل، دلیل و زمان).
- `OrgAppointment` انتصاب فرد به سیت را در بازهٔ `[from,to)` نگه می‌دارد. نقش مؤثر از سیت فقط وقتی محاسبه می‌شود که هم‌زمان: عضویت سازمانی فعال باشد، انتصاب در زمان ارزیابی فعال باشد، سیت فعال باشد، اتصال نقش فعال و در بازه باشد، نقش و برنامه فعال باشند.
- نتیجهٔ زنده و بدون worker محاسبه می‌شود؛ پایان انتصاب، لغو اتصال یا غیرفعال‌شدن نقش در ارزیابی بعدی اثر می‌کند.
- یک فرد می‌تواند در چند سازمان و چند سیت باشد؛ نقش‌ها از همهٔ آن‌ها با هم جمع می‌شوند اما عضویت در سازمان دیگر به‌صورت خودکار دسترسی ایجاد نمی‌کند. بالابودن در چارت نیز به‌تنهایی ارث‌بری دسترسی به زیرواحدها ایجاد نمی‌کند.
- `SeatRoleBinding` جای `position.RoleId` (نقش سازمانی) را نمی‌گیرد؛ نقش سازمانی همچنان مفهوم جداگانه‌ای در `OrganizationStore` است.

## ۶. تخصیص مستقیم و ارزیابی دیتاپلین

- `IgaDirectAssignment` نقش یک برنامه را مستقیماً به یک کاربر در یک سازمان می‌دهد؛ با بازهٔ اعتبار و دلیل. لغو آن در ارزیابی بعدی اثر می‌کند.
- UI تخصیص مستقیم فقط نقش‌های همان برنامهٔ انتخاب‌شده را نشان می‌دهد؛ نقش‌هایی که از قبل تخصیص مستقیم دارند غیرفعال‌اند.
- `Decide` فقط‌خواندنی است و هیچ رکوردی نمی‌نویسد. ترتیب بررسی: هویت فعال → برنامهٔ فعال → SSO اجباری → عضویت فعال سازمان(ها) → نقش‌های مؤثر → پوشش مجوز درخواستی.
- در استقرار کاتالوگمحور (بدون `SeedDemo`) ممکن است رکورد `iga.identity` وجود نداشته باشد؛ در این حالت **عضویت فعال در سازمانهای مجاز** بهعنوان منبع هویت پذیرفته میشود تا ارزیابی بیهوا مسدود نشود. `GET /api/iga/overview` فهرست `subjects` (اعضای معتبر تننتها، غنیشده با رکورد IGA در صورت وجود) برمیگرداند تا کمبوی هویت در «دیتاپلین · ارزیابی تصمیم» خالی نماند؛ همچنین میتوان `sub` دلخواه را مستقیم وارد کرد. هویت ناشناخته و غیرعضو همچنان `identity-not-found` میگیرد.
- دلایل تصمیم: `permitted`، `identity-not-found`، `identity-inactive`، `application-not-found`، `application-inactive`، `sso-migration-required`، `organization-not-allowed`، `no-active-organization`، `no-role-assignment`، `permission-not-granted`.
- خروجی شامل منبع هر نقش (سیت/تخصیص مستقیم)، سازمان، نام سیت، مجوزها و پرچم `allowedBySso` است.
- **دسترسی خود IGA هم از همین نقش‌ها می‌آید:** `GetCallerAccess` نقش‌های مؤثر برنامهٔ `access` را از همان موتور محاسبه می‌کند. `access.platform-admin` مدیر پلتفرم می‌شود؛ `access.role-admin` فقط تعریف/نسخه‌دهی نقش و تخصیص در سازمان‌های مجاز را می‌دهد؛ `access.identity-admin` تعریف کاربر SSO را فقط برای سازمان‌های دارای همان نقش مجاز می‌کند؛ `access.auditor` فقط‌خواندنی است. بنابراین یک فرد می‌تواند صرفاً با انتصاب در سیت (مثلاً `ENT-CIO` یا `BSL-TECH-MGR`) بدون grant قدیمی `tenancy.manage` وارد کارگاه IGA شود، اما دامنهٔ سازمانی او محدود می‌ماند. claim صریح `platform.admin` و grantهای قدیمی مدیریت سازمان برای سازگاری حفظ شده‌اند.

## ۷. APIهای `/api/iga`

همهٔ مسیرها احراز هویت‌شده‌اند؛ تغییرها CSRF با هدر `X-CSRF-TOKEN` می‌خواهند. عملیات کاتالوگ برنامه/نقش/هویت نیازمند `platform.admin` است. عملیات سازمانی با `tenancy.manage` یا `organization.write` همان سازمان (یا `platform.admin`) مجازند. `Overview` و `Decide` برای غیرمدیر پلتفرم فقط سازمان‌های مجاز را برمی‌گردانند.

| متد و مسیر | کار |
| --- | --- |
| `GET /api/iga/overview` | نمای کامل: سازمان‌ها، چارت و سیت‌ها، هویت‌ها، نقش‌های مؤثر، برنامه‌ها، نقش‌ها، تخصیص‌ها، ممیزی، لاگ‌های ماک، آمار و فهرست `subjects` (گزینه‌های معتبر ارزیابی تصمیم) |
| `POST /api/iga/identities` | تعریف کاربر در SSO و عضویت در سازمان‌های انتخابی |
| `POST /api/iga/apps/{appKey}/sso` | ثبت شاهد اتصال SSO و الزام‌آور کردن آن |
| `POST /api/iga/roles` | تعریف یا نسخهٔ تازهٔ نقش برنامه |
| `POST /api/iga/orgs/{tenantId}/seats` | ساخت سیت تازه در چارت |
| `POST /api/iga/orgs/{tenantId}/seats/{positionId}/bindings` | اتصال نقش برنامه به سیت |
| `POST /api/iga/orgs/{tenantId}/seat-bindings/{bindingId}/revoke` | برداشتن اتصال نقش از سیت |
| `POST /api/iga/orgs/{tenantId}/seats/{positionId}/assign` | انتصاب فرد به سیت |
| `POST /api/iga/orgs/{tenantId}/appointments/{appointmentId}/end` | پایان انتصاب |
| `POST /api/iga/assignments/direct` | تخصیص مستقیم یک یا چند نقش از یک برنامه |
| `POST /api/iga/assignments/direct/{id}/revoke` | لغو تخصیص مستقیم |
| `POST /api/iga/decisions` | ارزیابی شبیه‌سازی‌شدهٔ تصمیم دیتاپلین |

خطاها: ۴۰۰ ورودی نامعتبر، ۴۰۳ نبود مجوز، ۴۰۴ نبود رکورد، ۴۰۹ تعارض/وضعیت تکراری. همهٔ تغییرها در یک تراکنش `FabricDatabase` با ممیزی ثبت می‌شوند.

## ۸. دادهٔ نمونه و محدودیت شاهد چارت گروه انتخاب

`IdentityFabric:SeedDemo=true` (فقط با تنظیم صریح محیطی/پیکربندی؛ پیش‌فرض خاموش) دادهٔ نمونهٔ زیر را فقط یک‌بار و به‌صورت idempotent ایجاد می‌کند. برای اجرای محلی demo می‌توان از `IdentityFabric__SeedDemo=true` و `Sso__Mode=mock` استفاده کرد؛ هیچ‌کدام در فایل‌های appsettings پیش‌فرض فعال نیستند تا استقرار Development سرور به‌اشتباه دادهٔ نمونه یا دایرکتوری mock نسازد:

- سه سازمان: «گروه توسعه سرمایه‌گذاری انتخاب» (`entekhab-group`)، «اسنوا (گروه انتخاب)» (`entekhab-snowa`) و «باسلام (گروه انتخاب)» (`entekhab-basalam`).
- چارت نمونه شامل واحدهای هلدینگ، سرمایه‌گذاری، مالی، فناوری اطلاعات، زیرساخت، داده، امنیت، سرمایه انسانی، حقوقی، عملیات، خرید مرکزی و تحول؛ به‌همراه ۲۷ سیت و بیش از ۸۰ اتصال نقش.
- ۱۹ هویت نمونه که ۸ نفر در بیش از یک سازمان و ۷ نفر در بیش از یک سیت‌اند؛ از جمله `a.hosseini` (CIO هلدینگ + مدیر فناوری باسلام)، `s.karimi` (CFO هلدینگ + CFO اسنوا)، `m.diani` (CEO هلدینگ + عضو هیئت‌مدیره اسنوا) و `m.sarlak` (CISO هلدینگ + امنیت باسلام).
- ۴ تخصیص مستقیم نمونه و ۱۲ ردیف لاگ ورود/تصمیم ماک (شامل منع سیمرغ، ATS و ایوان‌من به دلیل نداشتن SSO اجباری).

**استقرار واقعی:** در startup میزبان، `IdentityFabric:BootstrapCatalog` (پیش‌فرض `true`) فقط کاتالوگ ۹ برنامه و ۵۴ نقش را یک‌بار و به‌صورت idempotent ثبت می‌کند و هیچ سازمان، هویت، چارت یا لاگ نمونه‌ای نمی‌سازد (`EnsureCatalog`). `SeedDemo` جداگانه و پیش‌فرض خاموش است؛ بنابراین استقرار Development روی سرور ۱۳۵ دادهٔ نمونهٔ گروه انتخاب را به پایگاه دادهٔ واقعی اضافه نمی‌کند. کاتالوگ تازه‌سازی/تغییر نقش‌ها پس از آن از طریق UI و `POST /api/iga/roles` انجام می‌شود.

**محدودیت مهم:** سند رسمی مصوب چارت سازمانی گروه توسعه سرمایه‌گذاری انتخاب در workspace این مخزن یافت نشد. چارت و انتصاب‌های بالا از نام مدیران و شرکت‌های موجود در `Simorgh/prisma/seed.ts` و ساختار نمونه ساخته شده و در UI با برچسب «چارت نمونه» و در تب شواهد با همین هشدار نمایش داده می‌شوند. این داده‌ها شاهد نمونه‌اند، نه چارت رسمی منابع انسانی؛ پیش از استفادهٔ عملیاتی باید با سند مصوب HR تطبیق و تأیید شوند. `fanasa-internal` نیز به‌عنوان سازمان پیش‌فرض Access Management در نمای کلی دیده می‌شود ولی چارت seed ندارد.

## ۹. UI/UX و دسترس‌پذیری

- صفحهٔ `/Identity` تنها نقطهٔ ورود IGA است؛ `/`، `/Users`، `/Roles` و `/Tenants` به آن هدایت می‌شوند و ناوبری اصلی حول «فابریک هویت (IGA)» بازچینی شده است.
- هفت تب: نمای کلی، کاربران SSO، برنامه‌ها و نقش‌ها، چارت و سیت‌ها، تخصیص دسترسی، کنترل‌پلین و دیتاپلین، شواهد.
- اصول برند فن‌آسا در `brand-refresh.css` و `identity.css`: پوستهٔ گچ گرم، ناوبری لاجوردی، یک اقدام اصلی زعفرانی با متن سرمه‌ای، کارت ۱۰، فیلد ۶، دکمه‌های کپسولی، اعداد و تاریخ فارسی، `dir="rtl"`، `bdi`/`code dir="ltr"` برای شناسه‌ها، بدون `letter-spacing` فارسی.
- دسترس‌پذیری: تب‌ها با `role=tablist/tab/tabpanel`، پیمایش کلیدهای جهت‌دار/Home/End، دیالوگ با `aria-modal`، بستن با Escape، محدودسازی Tab در دیالوگ، بازگشت فوکوس، برچسب قابل مشاهده، `aria-live` برای پیام‌ها، فوکوس واضح، کنترل‌های حداقل ۴۴ پیکسل، `prefers-reduced-motion`.
- موبایل/تبلت: چیدمان تک‌ستونی، جدول‌ها با اسکرول درون‌قاب، نبود سرریز افقی در ۳۷۵، ۳۹۰، ۷۶۸ و ۱۴۴۰ پیکسل (آزمون مرورگر).
- حالت‌ها: بارگذاری، خطای مجوز/سرور، نتیجهٔ خالی، ذخیرهٔ در حال انجام، خطای فرم کنار فرم با حفظ ورودی، پیام موفقیت.

## ۱۰. پیکربندی

```json
{
  "IdentityFabric": { "SeedDemo": false },
  "Sso": {
    "Mode": "keycloak-admin",
    "Realm": "fanasa",
    "Authority": "https://sso.fanasa.net.local/realms/fanasa",
    "ClientId": "fanasa-access-management-iga",
    "ClientSecret": "<server-side-secret>"
  }
}
```

- `Sso:Mode=mock` فقط وقتی فعال می‌شود که هم محیط Development باشد و هم `Sso:Mode=mock` صریحاً تنظیم شده باشد؛ در UI صریحاً اعلام می‌شود. در هر محیط دیگری (یا نبود `Sso:Mode`) دایرکتوری در حالت `unconfigured` قرار می‌گیرد و تعریف کاربر با خطا مسدود می‌شود. `IdentityFabric:SeedDemo` نیز فقط با تنظیم صریح فعال می‌شود.
- در حالت `keycloak-admin`، `Sso:ClientId` و `Sso:ClientSecret` باید به نقش مدیریتی Keycloak با حداقل دسترسی `manage-users` متصل باشند؛ secret فقط در سرور می‌ماند. در استقرار سرور ۱۳۵، کلاینت confidential و service-account با نام `fanasa-access-management-iga` (بدون ورود تعاملی و بدون direct grant) ساخته شده و فقط نقش‌های `realm-management` با نام‌های `manage-users`، `view-users` و `query-users` به آن داده شده است. متغیرهای `Sso__Mode=keycloak-admin`، `Sso__Realm=fanasa`، `Sso__Authority=https://sso.fanasa.net.local/realms/fanasa`، `Sso__ClientId` و `Sso__ClientSecret` در `/etc/fanasa-access-management/development.env` (root 0600) تنظیم شده‌اند و `IdentityFabric__BootstrapCatalog=true` بدون `SeedDemo` و بدون `Sso__Mode=mock` فعال است.
- `IdentityFabric:SeedDemo` در production باید `false` بماند؛ دادهٔ نمونه جای دادهٔ واقعی سازمان را نمی‌گیرد.
- SQLite همان `Fabric:DataDirectory/fabric.db` است؛ کلیدهای `iga.application`، `iga.role`، `iga.identity`، `iga.seat-binding`، `iga.direct`، `iga.audit`، `iga.login` و `iga.meta` در همان الگوی key/value موجود ذخیره می‌شوند.

## ۱۱. اعتبارسنجی و شواهد

- آزمون دامنه: `dotnet run --project tests/Organization.Tests --no-build` — شامل `IdentityFabricTests`؛ در آخرین اجرا ۸۶۰ بررسی پاس شد.
- آزمون مرورگر رابط (فقط preview موقت): `node tests/identity-fabric-browser.cjs <output-dir>` با `FANASA_UI_PLAYWRIGHT_MODULE` در صورت نیاز؛ ۱۳ بررسی شامل ایجاد کاربر، نقش و نسخه، سیت، اتصال، انتصاب، پایان انتصاب، تخصیص مستقیم، سه نوع تصمیم، هدایت مسیرهای قدیمی و نبود سرریز در چهار عرض.
- آزمون ناوبری: `node --test tests/platform-navigation.test.cjs` (آزمون قدیمی `Architecture` مستقل از این تغییر است).
- شواهد تصویری و JSON در `docs/evidence/identity-fabric-2026-12-28/`.
- بازاجرای نهایی در ۲۸ دسامبر ۲۰۲۶ پس از تغییرات نهایی JS و آزمون مرورگر: ۸۶۰ بررسی دامنه و ۳۰ بررسی مرورگر (۱۳ IGA، ۱۲ استودیو، ۵ کاتالوگمحور) پاس شد (شواهد JSON بدون خطای کلاینت و بدون درخواست مسدودشده).
- آزمون مرورگر حالت کاتالوگمحور (بدون دادهٔ نمونه): `FANASA_PREVIEW_CATALOG_ONLY=1 dotnet run --project tests/Organization.Tests -- --preview` و `node tests/iga-catalog-only-browser.cjs <output-dir>`؛ ۵ بررسی برای پر بودن کمبوی هویت از اعضای تننت، ارزیابی عضو بدون رکورد IGA و ورود شناسهٔ دلخواه.

## ۱۲. شکاف‌های باز

1. **اجرای زندهٔ SSO در محصولات:** کد ورود OIDC/PKCE در `simorgh`، `ats` و `eyvaneman` پیاده شد، کلاینت‌های Keycloak و `runtime.env` تنظیم شد و تصاویر با digest روی سرور ۱۳۵ مستقر شدند؛ `/login` هر سه به Keycloak هدایت می‌شود و ورود محلی مسدود است. با این حال تبادل کد و callback با یک کاربر واقعی هنوز آزمون نشده و کاتالوگ IGA تا ثبت شاهد در `/Identity` آن‌ها را `migration-required` نگه می‌دارد؛ نباید بدون شاهد واقعی `enforced` شوند.
2. **اتصال واقعی Keycloak Admin API:** پیاده‌سازی و با حساب سرویس اختصاصی `fanasa-access-management-iga` روی Keycloak عملیاتی آزمون شد: گرفتن توکن `client_credentials`، فهرست کاربران، ایجاد کاربر آزمایشی (۲۰۱)، ثبت رمز موقت با `UPDATE_PASSWORD` (۲۰۴) و حذف پاک‌سازی (۲۰۴). ایجاد کاربر از رابط `/Identity` با ورود واقعی مدیر هنوز آزمون نشده است.
3. **چارت رسمی گروه انتخاب:** سند مصوب HR در workspace نبود؛ چارت فعلی نمونه است و باید جایگزین یا تأیید شود.
4. **اعمال مجوز در API محصولات:** `Decide` شبیه‌سازی PDP است؛ محصولات باید تصمیم را از مسیر امن (Gateway/PEP) مصرف کنند و مجوز را در backend خودشان اعمال کنند.
5. **یکپارچگی با Governance قدیمی:** الگوهای سیاست، PIP، تقویم و چرخهٔ IdentityLifecycle در `/Governance` و `/Organization` باقی مانده‌اند و هنوز به تصمیم‌های IGA متصل نشده‌اند.
6. **جانشینی/تفویض و دامنهٔ زیرشاخه:** مدل فعلی اتصال سیت را در کل سازمان معتبر می‌داند؛ دامنهٔ `unit` فقط به‌عنوان مقدار آمادهٔ توسعه ذخیره می‌شود و ارث‌بری زیرشاخه‌ای پیاده نشده است.
7. **حسابرسی تغییرناپذیر:** ممیزی IGA در همان SQLite با actor/reason/evidence ثبت می‌شود اما tamper-proof یا دارای outbox خارجی نیست.

## ۱۳. وضعیت مهاجرت کد SSO برنامه‌ها

| برنامه | پیاده‌سازی کد | آزمون محلی | پیکربندی لازم برای `enforced` |
| --- | --- | --- | --- |
| سیمرغ (`simorgh`) | OIDC Authorization Code + PKCE S256 در `src/lib/auth/sso/*`؛ ورود محلی `POST /api/auth/login` همیشه `403 sso_required`؛ migration `20261228000000_sso_identity` | `npm test` → ۱۱ تست SSO pass؛ `tsc --noEmit` و `next build` pass | `SSO_ISSUER`، `SSO_CLIENT_ID=fanasa-simorgh-web`، `SSO_REDIRECT_URI=https://<host>/api/auth/sso/callback`، `SSO_POST_LOGOUT_REDIRECT_URI`، migration و آزمون ورود زنده |
| ATS (`ats`) | OIDC/PKCE در `app/src/lib/oidc.ts` و `sso.ts`؛ `/login` به SSO هدایت می‌شود و `loginAction` همیشه رد می‌کند؛ حذف رمز موقت از provisioning؛ migration `20261228000000_sso_identity` | `node --test app/tests/sso.test.mjs` → ۱۳ تست pass؛ `tsc --noEmit`، `next build` و `prisma validate` pass | `SSO_ISSUER`، `SSO_CLIENT_ID=fanasa-ats-web`، `SSO_REDIRECT_URI=https://<host>/api/auth/sso/callback`، `SSO_POST_LOGOUT_REDIRECT_URI=https://<host>/login`، migration و آزمون ورود زنده |
| ایوان‌من (`eyvaneman`) | OIDC/PKCE در `src/modules/identity/oidc.ts`، `sso.ts` و `api/sso.ts`؛ مسیرهای `/api/v1/auth/sso/login` و `/api/v1/auth/sso/callback`؛ در production/SSO ورود OTP محلی `403 sso_required` است (سوییچ اضطراری `AUTH_LEGACY_LOCAL_LOGIN` پیش‌فرض خاموش)؛ ستون‌های `ssoIssuer/ssoSubject` در `identity.prisma` | `node node_modules/vitest/vitest.mjs run tests/identity/sso.test.ts` → ۲۰ تست pass؛ `tsc --noEmit` pass | `SSO_ISSUER`، `SSO_CLIENT_ID=fanasa-eyvaneman-web`، `SSO_REDIRECT_URI=https://<host>/api/v1/auth/sso/callback`، `SSO_POST_LOGOUT_REDIRECT_URI`، اعمال schema و آزمون ورود زنده |

### استقرار روی سرور ۱۳۵ (۲۸ دسامبر ۲۰۲۶)

- **فابریک هویت:** انتشار `/opt/fanasa-access-management/development/releases/iga-20261228` روی `current`؛ نسخهٔ قبلی `architecture-redesign-20261215-bf64d8b4924a` حفظ شد. سرویس `fanasa-access-management@development.service` فعال و `/health/live` محلی و عمومی ۲۰۰ است. کاتالوگ پایگاه داده شامل ۹ برنامه و ۵۴ نقش است؛ `SeedDemo` خاموش است و هیچ هویت، اتصال سیت، تخصیص مستقیم یا لاگ ورود نمونه‌ای در دادهٔ زنده نیست. دایرکتوری SSO روی `keycloak-admin` با حساب سرویس اختصاصی تنظیم شد. پشتیبان فایل محیط: `/etc/fanasa-access-management/development.env.pre-iga-sso-20261228142535.bak`.
- **سیمرغ:** commit `93991f5b5c941937bda08bd5236101231c0dcc0a`؛ تصاویر `web@sha256:3ef5e918246b8f05177a184513885cb3116b1eb213313bfa03cf70c0934931cc`، `worker@sha256:d76db7efa8d198e5273d7609e5f0f9dca8e38c2a411f788dceac5e0282143eec` و `migrate@sha256:9219544f40be17415e90c2e50718540a28f167ebe793ac625dfe7e6ef3afde73`؛ migration `20261228000000_sso_identity` اعمال شد. `/api/health` محلی و عمومی ۲۰۰؛ `/login` → `/api/auth/sso/start` → Keycloak (`client_id=fanasa-simorgh-web`).
- **ATS:** commit `5f1797a4bded1f549ad7acb52f1d2892f11b3ad1`؛ تصاویر `app@sha256:ca7c2abe04077c36ae084b893a8b60875ea2037499ed137c0dff6570d16a2550`، `site@sha256:73e8ae25dc0c40a11866de428504a6538666785dcda0d9292076bd88e0e73037` و `migrate@sha256:cd1c7cbfa68b54daf7f6c731ffb72e5a03028a2f2fa38ddf086f7e52aa99b4d1`؛ migration `20261228000000_sso_identity` اعمال شد. `/api/health` محلی و عمومی ۲۰۰؛ `/login` → `/api/auth/sso/start` → Keycloak (`client_id=fanasa-ats-web`).
- **ایوان‌من:** commit `a825f3598aa3ad779026a954cd2efecf6f0e00e3`؛ تصاویر `web@sha256:ad3a2a8c09fdf1a7f178153217e83cc2430e6a31bd160c1bcb17038d344ec856` و `jobs@sha256:01eb23cb92af2aad062ead10887063d17492839ae9dd13eaf60fa860d8baad35`. ستون‌های `email`، `ssoIssuer` و `ssoSubject` با `prisma db push --skip-generate --accept-data-loss` یک‌بار روی پایگاه دادهٔ خالی (۰ کاربر) اعمال و سپس `deploy.sh` با موفقیت اجرا شد. `/api/health` محلی و عمومی ۲۰۰؛ `/login` → `/api/v1/auth/sso/login` → Keycloak (`client_id=fanasa-eyvaneman-web`).
- **شبکه و TLS استک‌های محصول:** `sso.fanasa.net.local` در کانتینرها با `extra_hosts: host-gateway` به میزبان نگاشت شد، گواهی `server.crt` به‌صورت فقط‌خواندنی در `/etc/fanasa/sso-ca.crt` mount و `NODE_EXTRA_CA_CERTS` تنظیم شد؛ دروازه‌ها و پورت‌ها طبق `release.yml` هر استک روی loopback و پشت nginx هستند. پشتیبان‌های `runtime.env` و `release.yml` با پسوند `.pre-iga-20261228.bak` نگه داشته شدند.
- **کلاینت‌های Keycloak:** `fanasa-simorgh-web` (`b9bf6eed-3791-425b-a30a-a2c372b1acd2`)، `fanasa-ats-web` (`c09bba1c-f4be-434d-8279-bea8685089ec`) و `fanasa-eyvaneman-web` (`d3391209-130e-4cc7-88f2-b47ecf5f66ce`)؛ عمومی، فقط Authorization Code، PKCE S256، redirect و post-logout دقیق دامنه‌های عمومی، بدون direct grant. حساب سرویس IGA: `fanasa-access-management-iga` (`16f13380-1ba6-4a01-9cc5-18976acc89fd`).
- **محدودیت باقی‌مانده:** تا آزمون ورود زنده با کاربر واقعی و ثبت شاهد در `/Identity`، این سه برنامه در کاتالوگ IGA `migration-required` می‌مانند و تصمیم دیتاپلین آن‌ها `Deny` است؛ دادهٔ چارت گروه انتخاب نیز همچنان نمونه و نیازمند تأیید HR است.

هیچ‌کدام از این سه برنامه تا زمان ثبت شاهد واقعی در `/Identity` نباید `enforced` شوند؛ در این وضعیت IGA عمداً تصمیم دیتاپلین آن‌ها را `Deny` با دلیل `sso-migration-required` نگه می‌دارد.
