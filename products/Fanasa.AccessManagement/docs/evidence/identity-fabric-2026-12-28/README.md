# شواهد رابط فابریک هویت و دسترسی (IGA) — ۲۸ دسامبر ۲۰۲۶

این پوشه فقط شاهد اجرای **fixture محلی** (`tests/Organization.Tests --preview`) است و پذیرش عملیاتی، اتصال واقعی Keycloak یا اعمال مجوز در محصولات را اثبات نمی‌کند.

- `identity-fabric-browser-results.json`: خروجی ۱۳ بررسی مرورگر روی `http://127.0.0.1:5198/Identity`؛ هیچ درخواست بیرونی یا خطای کنسول ثبت نشده است.
- `iga-overview-desktop.png` و `iga-overview-mobile.png`: نمای کلی کنترل‌پلین/دیتاپلین در ۱۴۴۰ و ۳۹۰ پیکسل.
- `iga-people-desktop.png`: کاربران SSO، عضویت چندسازمانی و نقش‌های مؤثر (سیت + مستقیم).
- `iga-apps-desktop.png`: کاتالوگ برنامه‌ها، وضعیت SSO و نقش‌های استاندارد `{app-key}.{role-slug}`.
- `iga-org-desktop.png` و `iga-org-mobile.png`: چارت نمونهٔ گروه انتخاب، سیت‌ها و اتصال نقش‌ها.
- `iga-access-desktop.png`: انتخاب برنامه و نقش‌های همان برنامه برای تخصیص مستقیم.
- `iga-plane-desktop.png` و `iga-plane-mobile.png`: کنترل‌پلین، ارزیابی تصمیم دیتاپلین و شواهد ورود ماک.
- `iga-evidence-desktop.png`: ممیزی، فیلتر شواهد و منابع/محدودیت‌های شاهد.

اجرای دوباره:

```powershell
dotnet run --project tests/Organization.Tests --no-build -- --preview
# در ترمینال دیگر، با مسیر playwright در دسترس:
$env:FANASA_UI_PLAYWRIGHT_MODULE = '<path-to-playwright>'
node tests/identity-fabric-browser.cjs docs/evidence/identity-fabric-2026-12-28
```

آزمون دامنهٔ متناظر `IdentityFabricTests` بخشی از `dotnet run --project tests/Organization.Tests` است (در آخرین اجرا مجموعاً ۷۹۲ بررسی پاس شد).
