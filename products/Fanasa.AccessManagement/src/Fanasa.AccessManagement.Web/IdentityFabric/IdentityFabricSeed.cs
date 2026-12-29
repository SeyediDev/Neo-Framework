namespace Fanasa.AccessManagement.Web.IdentityFabric;

public sealed record IgaSeedApp(string Key, string Name, string Category, string ProductKey, string ClientId, string? Url, string SsoStatus, string Evidence, string Color, string Center, string Source);

public sealed record IgaSeedRole(string AppKey, string Slug, string SourceRoleKey, string Name, string Description, string Scope, string Evidence, string[] Permissions);

public sealed record IgaSeedUnit(string Key, string Name, string Code, string? ParentKey, string Kind);

public sealed record IgaSeedSeat(string Key, string UnitKey, string Name, string Code, int Capacity, (string AppKey, string RoleKey)[] Bindings);

public sealed record IgaSeedAppointment(string Subject, string SeatKey);

public sealed record IgaSeedTenant(string Key, string Name, IgaSeedUnit[] Units, IgaSeedSeat[] Seats, IgaSeedAppointment[] Appointments);

public sealed record IgaSeedIdentity(string Subject, string Username, string Name, string Email, bool Mfa, string[] TenantKeys, string Source);

public sealed record IgaSeedDirect(string TenantKey, string Subject, string AppKey, string RoleKey, string Reason);

public sealed record IgaSeedLogin(string Subject, string AppKey, string TenantKey, int MinutesAgo, string Result, string Reason);

public static class IdentityFabricSeed
{
    public const string Version = "iga-seed-2026-12-28-v1";
    public const string HoldingTenantKey = "entekhab-group";
    public const string SnowaTenantKey = "entekhab-snowa";
    public const string BasalamTenantKey = "entekhab-basalam";
    public const string ChartSourceNote = "چارت نمونهٔ گروه انتخاب از شواهد کد و seed سیمرغ (مدیران و شرکت‌ها) ساخته شده است؛ سند مصوب رسمی چارت در این workspace یافت نشد و باید پیش از استقرار عملیاتی تأیید شود.";

    private static string[] P(string appKey, params string[] sourcePermissions)
        => sourcePermissions.Select(x => appKey + "." + x.Replace(':', '.').Replace('_', '.')).ToArray();

    private static string[] Sim(string prefix, params string[] rest) => rest.Select(x => "simorgh." + x).ToArray();

    public static IReadOnlyList<IgaSeedApp> Applications { get; } =
    [
        new("dabir", "دبیر", "جلسات، مصوبات و کارتابل", "dabir", "fanasa-dabir-web", "https://dabir.app.fanasacloud.ir", "enforced", "Dabir/apps/api/src/auth/oidc/* و packages/contracts/src/common.ts (ROLES)", "lapis", "fanasa.ayin", "source-evidence"),
        new("amlak", "املاک و دارایی‌ها", "مدیریت دارایی و پروژه", "amlak", "fanasa-estate-web", "https://amlak.app.fanasacloud.ir", "enforced", "Amlak/apps/api/src/auth/oidc/* و modules/estate/roles.ts", "teal", "fanasa.ayin", "source-evidence"),
        new("kharid", "خرید و تدارکات", "تأمین، تأیید و سفارش", "kharid", "fanasa-procurement-web", "https://kharid.app.fanasacloud.ir", "enforced", "Kharid/apps/api/src/auth/oidc/* و modules/procurement/roles.ts", "amber", "fanasa.ayin", "source-evidence"),
        new("modiran", "رویدادهای مدیران", "برنامه‌ریزی و برگزاری رویداد", "modiran", "fanasa-modiran-web", "https://modiran.app.fanasacloud.ir", "enforced", "Modiran مستقل بر پایهٔ همان ماژول OIDC پلتفرم؛ README: کلاینت اختصاصی Keycloak لازم است", "violet", "fanasa.ayin", "source-evidence"),
        new("portal", "پنجره واحد فن‌آسا", "کشف و ورود به سامانه‌های مجاز", "portal", "fanasa-portal-web", "https://portal.app.fanasacloud.ir", "enforced", "UnifiedPortal/docs/SSO.md و SSO-RETURN-2026-10-26.md", "blue", "fanasa.abrgan", "source-evidence"),
        new("access", "فابریک هویت و دسترسی", "IGA، RBAC و مدیریت سازمان", "access", "fanasa-access-management-web", "https://app.app.fanasacloud.ir", "enforced", "AccessManagement/Program.cs: OIDC Authorization Code + PKCE", "navy", "fanasa.ayin", "source-evidence"),
        new("simorgh", "سیمرغ", "داشبورد مدیریتی و تصمیم‌سازی", "simorgh", "fanasa-simorgh-web", "https://simorgh.app.fanasacloud.ir", "migration-required", "Simorgh/src/lib/auth/sso/* و tests/auth/sso.test.ts: OIDC/PKCE پیاده شد و ورود محلی 403 است؛ پیکربندی Keycloak و آزمون ورود زنده هنوز ثبت نشده", "rose", "fanasa.dana", "migration-evidence"),
        new("ats", "سامانه جذب استعداد (ATS)", "استخدام، کارجو و پیشنهاد شغلی", "ats", "fanasa-ats-web", "https://ats.app.fanasacloud.ir", "migration-required", "Ats/app/src/lib/sso.ts، oidc.ts و app/tests/sso.test.mjs: OIDC/PKCE و رد ورود محلی پیاده شد؛ پیکربندی Keycloak و آزمون ورود زنده هنوز ثبت نشده", "teal", "fanasa.ayin", "migration-evidence"),
        new("eyvaneman", "ایوان‌من", "باشگاه مشتریان، خانواده و خدمات", "eyvaneman", "fanasa-eyvaneman-web", "https://eyvaneman.app.fanasacloud.ir", "migration-required", "Eyvaneman/src/modules/identity/sso.ts، oidc.ts و tests/identity/sso.test.ts: OIDC/PKCE و SSO-only شدن ورود پیاده شد؛ پیکربندی Keycloak و آزمون ورود زنده هنوز ثبت نشده", "violet", "fanasa.abrgan", "migration-evidence")
    ];

    private static readonly string[] SimViewAll = Sim("dashboard",
        "dashboard.view", "dashboard.finance.view", "dashboard.sales.view", "dashboard.operations.view", "dashboard.hr.view", "dashboard.it.view", "dashboard.security.view", "dashboard.data.view",
        "projects.view", "risks.view", "alerts.view", "forecast.view", "scenario.view", "twin.view", "reports.view");

    private static readonly string[] AtsAll = P("ats",
        "dashboard:view", "job:view", "job:manage", "candidate:view", "candidate:manage", "candidate:sensitive", "candidate:export", "application:move",
        "interview:view", "interview:manage", "requisition:view", "requisition:create", "requisition:approve", "requisition:manage", "org:manage", "settings:manage", "user:manage", "audit:view",
        "candidate:files", "message:send", "offer:view", "offer:manage", "offer:approve", "onboarding:manage", "assessment:manage", "pool:manage", "report:view", "billing:manage");

    public static IReadOnlyList<IgaSeedRole> Roles { get; } =
    [
        // Dabir: workspace roles from packages/contracts/src/common.ts and module-access.ts
        new("dabir", "tenant-admin", "tenant_admin", "مدیر سازمان دبیر", "مدیریت کاربران، فضاهای کاری، جلسات، مصوبات و گزارش‌های دبیر.", "organization", "Dabir/packages/contracts/src/common.ts", P("dabir", "workspace.manage", "members.manage", "meetings.manage", "resolutions.manage", "workitems.manage", "reports.view", "directory.sync")),
        new("dabir", "secretary", "secretary", "دبیر جلسات", "ثبت و ادارهٔ جلسات، صورت‌جلسه، مصوبات و پیگیری کارها.", "workspace", "Dabir/packages/contracts/src/common.ts", P("dabir", "meetings.manage", "resolutions.manage", "workitems.manage", "reports.view")),
        new("dabir", "member", "member", "عضو کارتابل", "مشاهده و انجام کارهای ارجاع‌شده و مشاهدهٔ جلسات.", "workspace", "Dabir/packages/contracts/src/common.ts", P("dabir", "workitems.view", "workitems.complete", "meetings.view")),
        new("dabir", "observer", "observer", "ناظر", "مشاهدهٔ کارها، جلسات و گزارش‌ها بدون تغییر.", "workspace", "Dabir/packages/contracts/src/common.ts", P("dabir", "workitems.view", "meetings.view", "reports.view")),
        new("dabir", "executive-viewer", "executive_viewer", "بازدید مدیر ارشد", "نمای مدیریتی و فقط‌خواندنی جلسات، مصوبات و گزارش‌ها.", "organization", "Dabir/packages/contracts/src/common.ts", P("dabir", "dashboard.view", "meetings.view", "resolutions.view", "reports.view")),
        new("dabir", "office-head", "office_head", "رئیس دفتر", "مشاهده و ارجاع کارها، مشاهدهٔ جلسات و گزارش‌ها.", "workspace", "Dabir/packages/contracts/src/common.ts", P("dabir", "workitems.view", "workitems.assign", "meetings.view", "reports.view")),
        new("dabir", "manager", "manager", "مدیر", "مدیریت کارهای واحد، ارجاع کار و مشاهدهٔ گزارش‌ها.", "workspace", "Dabir/packages/contracts/src/common.ts", P("dabir", "workitems.view", "workitems.assign", "reports.view", "meetings.view")),
        new("dabir", "events-admin", "events_admin", "مدیر رویدادهای مدیران", "مدیریت رویدادهای مدیران و گزارش‌های آن.", "workspace", "Dabir/packages/contracts/src/common.ts", P("dabir", "events.manage", "events.view", "reports.view")),
        new("dabir", "procurement-user", "procurement_user", "کاربر پایهٔ ماژول خرید", "نقش پایه برای ورود به ماژول خرید؛ نقش‌های خرید در برنامهٔ خرید تعریف می‌شوند.", "workspace", "Dabir/packages/contracts/src/common.ts", P("dabir", "procurement.access")),
        new("dabir", "estate-user", "estate_user", "کاربر پایهٔ ماژول املاک", "نقش پایه برای ورود به ماژول املاک؛ نقش‌های املاک در برنامهٔ املاک تعریف می‌شوند.", "workspace", "Dabir/packages/contracts/src/common.ts", P("dabir", "amlak.access")),

        // Kharid: procurement roles from Amlak/Dabir packages/contracts/src/procurement.ts and modules/procurement/roles.ts
        new("kharid", "manager", "procurement_manager", "مدیر خرید", "مدیریت کامل درخواست‌ها، سفارش‌ها، تأمین‌کنندگان، تنظیمات و اعضا.", "organization", "Dabir/apps/api/src/modules/procurement/roles.ts", P("kharid", "request.create", "item.search.read", "request.read.all", "request.review", "request.assign", "request.cancel_any", "request.approve.finance", "request.approve.executive", "order.read", "order.manage", "settings.read", "settings.manage", "members.manage", "report.read", "supplier.read", "supplier.manage", "supplier.import", "supplier.delete", "supplier.grade", "supplier.blacklist", "supplier.activate", "supplier.settings", "category.manage", "uom.manage", "item.read", "item.manage", "item.import", "item.delete", "lookups.people")),
        new("kharid", "officer", "procurement_officer", "کارپرداز", "بررسی درخواست‌ها، مدیریت سفارش، تأمین‌کننده و اقلام.", "organization", "Dabir/apps/api/src/modules/procurement/roles.ts", P("kharid", "request.create", "item.search.read", "request.read.all", "request.review", "order.read", "order.manage", "settings.read", "lookups.people", "supplier.read", "supplier.manage", "supplier.import", "supplier.activate", "item.read", "item.manage", "item.import")),
        new("kharid", "viewer", "procurement_viewer", "ناظر خرید", "مشاهدهٔ درخواست‌ها، سفارش‌ها، تأمین‌کنندگان، اقلام و گزارش‌ها.", "organization", "Dabir/apps/api/src/modules/procurement/roles.ts", P("kharid", "request.create", "item.search.read", "request.read.all", "order.read", "settings.read", "report.read", "supplier.read", "item.read")),
        new("kharid", "requester", "procurement_requester", "درخواست‌دهندهٔ خرید", "ثبت درخواست خرید و جست‌وجوی اقلام.", "organization", "Dabir/packages/contracts/src/procurement.ts", P("kharid", "request.create", "item.search.read")),
        new("kharid", "finance-approver", "procurement_finance_approver", "تأییدکنندهٔ مالی", "تأیید مالی درخواست‌ها و مشاهدهٔ سفارش و گزارش.", "organization", "Dabir/packages/contracts/src/procurement.ts", P("kharid", "request.approve.finance", "request.read.all", "item.search.read", "order.read", "report.read")),
        new("kharid", "executive-approver", "procurement_executive_approver", "تأییدکنندهٔ ارشد", "تأیید سطح مدیر ارشد درخواست‌ها و مشاهدهٔ سفارش و گزارش.", "organization", "Dabir/packages/contracts/src/procurement.ts", P("kharid", "request.approve.executive", "request.read.all", "item.search.read", "order.read", "report.read")),

        // Amlak: estate roles from packages/contracts/src/estate.ts and modules/estate/roles.ts
        new("amlak", "manager", "estate_manager", "مدیر املاک", "مدیریت دارایی‌ها، ساختمان‌ها، قراردادها، مالی و گزارش‌های املاک.", "organization", "Dabir/apps/api/src/modules/estate/roles.ts", P("amlak", "hello.read", "hello.manage", "asset.read", "asset.manage", "building.read", "building.manage", "contract.read", "contract.manage", "finance.read", "legal.read", "legal.review", "report.read", "report.finance.read")),
        new("amlak", "agent", "estate_agent", "کارشناس املاک", "ثبت و به‌روزرسانی دارایی‌ها و ساختمان‌ها و مشاهدهٔ گزارش‌ها.", "organization", "Dabir/apps/api/src/modules/estate/roles.ts", P("amlak", "hello.read", "hello.manage", "asset.read", "asset.manage", "building.read", "building.manage", "report.read")),
        new("amlak", "viewer", "estate_viewer", "ناظر املاک", "مشاهدهٔ دارایی‌ها، ساختمان‌ها و گزارش‌های املاک.", "organization", "Dabir/apps/api/src/modules/estate/roles.ts", P("amlak", "hello.read", "asset.read", "building.read", "report.read")),
        new("amlak", "finance", "estate_finance", "کارشناس مالی املاک", "مشاهدهٔ دارایی‌ها و گزارش‌های مالی املاک.", "organization", "Dabir/apps/api/src/modules/estate/roles.ts", P("amlak", "hello.read", "asset.read", "building.read", "report.read", "report.finance.read")),
        new("amlak", "legal", "estate_legal", "کارشناس حقوقی املاک", "بررسی حقوقی قراردادها و مشاهدهٔ دارایی‌ها.", "organization", "Dabir/apps/api/src/modules/estate/roles.ts", P("amlak", "hello.read", "asset.read", "contract.read", "legal.review")),

        // Modiran: module roles from events/module-access
        new("modiran", "events-admin", "events_admin", "مدیر رویدادها", "مدیریت کامل رویدادها، حاضران و گزارش‌ها.", "organization", "Dabir/packages/contracts/src/module-access.ts و packages/contracts/src/common.ts", P("modiran", "events.manage", "events.view", "agenda.manage", "attendees.manage", "reports.view")),
        new("modiran", "manager", "manager", "مدیر رویداد", "مشاهدهٔ رویداد و مدیریت دستور جلسه، حاضران و گزارش‌ها.", "organization", "Dabir/packages/contracts/src/common.ts", P("modiran", "events.view", "agenda.manage", "attendees.manage", "reports.view")),
        new("modiran", "office-head", "office_head", "رئیس دفتر", "مشاهدهٔ رویداد و مدیریت دستور جلسه و گزارش‌ها.", "organization", "Dabir/packages/contracts/src/common.ts", P("modiran", "events.view", "agenda.manage", "reports.view")),
        new("modiran", "executive-viewer", "executive_viewer", "بازدید مدیر ارشد", "مشاهدهٔ فقط‌خواندنی رویدادها و گزارش‌ها.", "organization", "Dabir/packages/contracts/src/module-access.ts", P("modiran", "events.view", "reports.view")),

        // Simorgh: RoleKey enum and ROLE_PERMISSIONS from src/lib/auth/rbac.ts + prisma/seed.ts
        new("simorgh", "admin", "ADMIN", "مدیر سامانه سیمرغ", "دسترسی کامل به پیکربندی، کاربران، KPI، قواعد، عامل‌ها و داده.", "organization", "Simorgh/src/lib/auth/rbac.ts", Sim("ALL", "dashboard.view", "dashboard.finance.view", "dashboard.sales.view", "dashboard.operations.view", "dashboard.hr.view", "dashboard.it.view", "dashboard.security.view", "dashboard.data.view", "projects.view", "risks.view", "alerts.view", "alerts.manage", "forecast.view", "scenario.view", "scenario.run", "twin.view", "ai.ask", "reports.view", "reports.manage", "reports.export", "admin.users", "admin.kpis", "admin.rules", "admin.agents", "admin.data", "admin.audit")),
        new("simorgh", "ceo", "CEO", "مدیرعامل", "دید کامل روی گروه، سناریو، هوش مصنوعی، هشدارها و گزارش‌ها.", "organization", "Simorgh/src/lib/auth/rbac.ts", [.. SimViewAll, .. Sim("extra", "alerts.manage", "scenario.run", "ai.ask", "reports.manage", "reports.export")]),
        new("simorgh", "cfo", "CFO", "معاون مالی", "دید کامل مالی و گروهی، سناریو، هوش مصنوعی و گزارش‌ها.", "organization", "Simorgh/src/lib/auth/rbac.ts", [.. SimViewAll, .. Sim("extra", "alerts.manage", "scenario.run", "ai.ask", "reports.manage", "reports.export")]),
        new("simorgh", "coo", "COO", "معاون عملیات", "دید کامل عملیات و گروه، سناریو، هوش مصنوعی و گزارش‌ها.", "organization", "Simorgh/src/lib/auth/rbac.ts", [.. SimViewAll, .. Sim("extra", "alerts.manage", "scenario.run", "ai.ask", "reports.manage", "reports.export")]),
        new("simorgh", "cio", "CIO", "معاون فناوری", "دید کامل، سناریو، هوش مصنوعی و مدیریت داده، KPI، قواعد و عامل‌ها.", "organization", "Simorgh/src/lib/auth/rbac.ts", [.. SimViewAll, .. Sim("extra", "alerts.manage", "scenario.run", "ai.ask", "reports.manage", "reports.export", "admin.data", "admin.kpis", "admin.rules", "admin.agents")]),
        new("simorgh", "ciso", "CISO", "مدیر امنیت اطلاعات", "دید کامل امنیت و گروه، هشدارها، سناریو، گزارش و ممیزی.", "organization", "Simorgh/src/lib/auth/rbac.ts", [.. SimViewAll, .. Sim("extra", "alerts.manage", "ai.ask", "reports.manage", "reports.export", "admin.audit")]),
        new("simorgh", "investment", "INVESTMENT", "مدیر سرمایه‌گذاری", "سبد سرمایه‌گذاری، سناریو، هوش مصنوعی و گزارش‌ها.", "organization", "Simorgh/src/lib/auth/rbac.ts", [.. SimViewAll, .. Sim("extra", "scenario.run", "ai.ask", "reports.manage", "reports.export")]),
        new("simorgh", "vertical-manager", "VERTICAL_MANAGER", "مدیر ورتیکال", "دید محدود به ورتیکال خود، سناریو، هوش مصنوعی و گزارش‌ها.", "organization", "Simorgh/src/lib/auth/rbac.ts", [.. SimViewAll, .. Sim("extra", "alerts.manage", "scenario.run", "ai.ask", "reports.manage", "reports.export")]),
        new("simorgh", "company-manager", "COMPANY_MANAGER", "مدیر شرکت", "دید محدود به شرکت خود، هشدارها، هوش مصنوعی و خروجی گزارش.", "organization", "Simorgh/src/lib/auth/rbac.ts", [.. SimViewAll, .. Sim("extra", "alerts.manage", "ai.ask", "reports.export")]),
        new("simorgh", "analyst", "ANALYST", "تحلیلگر", "دید تحلیلی، سناریو، هوش مصنوعی، گزارش‌ها و خروجی.", "organization", "Simorgh/src/lib/auth/rbac.ts", [.. SimViewAll, .. Sim("extra", "scenario.run", "ai.ask", "reports.manage", "reports.export")]),
        new("simorgh", "viewer", "VIEWER", "بیننده", "فقط مشاهدهٔ داشبورد اصلی، پروژه‌ها، ریسک‌ها، هشدارها و گزارش‌ها.", "organization", "Simorgh/src/lib/auth/rbac.ts", Sim("view", "dashboard.view", "projects.view", "risks.view", "alerts.view", "reports.view")),

        // ATS: BUILTIN_ROLES in Ats/app/src/lib/perm.ts
        new("ats", "owner", "owner", "مدیر سیستم سازمان", "همهٔ دسترسی‌های سازمان در ATS.", "organization", "Ats/app/src/lib/perm.ts", AtsAll),
        new("ats", "hr-manager", "hr_manager", "مدیر منابع انسانی", "همهٔ امکانات جذب در شرکت‌های تخصیص‌یافته.", "organization", "Ats/app/src/lib/perm.ts", P("ats", "dashboard:view", "job:view", "job:manage", "candidate:view", "candidate:manage", "candidate:sensitive", "candidate:export", "application:move", "interview:view", "interview:manage", "requisition:view", "requisition:create", "requisition:approve", "requisition:manage", "audit:view", "candidate:files", "message:send", "offer:view", "offer:manage", "offer:approve", "onboarding:manage", "assessment:manage", "pool:manage", "report:view")),
        new("ats", "recruiter", "recruiter", "کارشناس جذب", "غربالگری، تغییر مرحله، زمان‌بندی مصاحبه و پیگیری کارجو.", "organization", "Ats/app/src/lib/perm.ts", P("ats", "dashboard:view", "job:view", "job:manage", "candidate:view", "candidate:manage", "candidate:sensitive", "application:move", "interview:view", "interview:manage", "requisition:view", "candidate:files", "message:send", "offer:view", "offer:manage", "onboarding:manage", "assessment:manage", "pool:manage", "report:view")),
        new("ats", "hiring-manager", "hiring_manager", "مدیر استخدام‌کننده", "ثبت درخواست تأمین نیرو و مشاهدهٔ آگهی‌ها و کارجویان شرکت.", "organization", "Ats/app/src/lib/perm.ts", P("ats", "dashboard:view", "job:view", "candidate:view", "candidate:files", "requisition:view", "requisition:create")),
        new("ats", "approver", "approver", "تأییدکنندهٔ درخواست", "تأیید یا رد درخواست‌های تأمین نیرو.", "organization", "Ats/app/src/lib/perm.ts", P("ats", "requisition:view", "requisition:approve")),
        new("ats", "interviewer", "interviewer", "مصاحبه‌کننده", "فقط مصاحبه‌های تخصیص‌یافته و ثبت ارزیابی.", "organization", "Ats/app/src/lib/perm.ts (نقش بدون permission ثابت؛ دسترسی از تخصیص مصاحبه می‌آید)", P("ats", "interview:assigned", "interview:evaluate")),

        // Eyvaneman: family roles + provider permissions; staff support role is explicitly proposed.
        new("eyvaneman", "family-owner", "owner", "مالک خانواده", "مدیریت اعضای خانواده و کیف پول در فضای خانوادهٔ ایوان‌من.", "self", "Eyvaneman/src/modules/family/types.ts", P("eyvaneman", "family.manage", "family.members.manage", "wallet.self")),
        new("eyvaneman", "family-co-manager", "co_manager", "هم‌مدیر خانواده", "مشاهدهٔ اعضای خانواده و استفاده از کیف پول؛ بدون اختیار مالی.", "self", "Eyvaneman/src/modules/family/types.ts", P("eyvaneman", "family.members.view", "wallet.self")),
        new("eyvaneman", "family-member", "member", "عضو خانواده", "استفاده از کیف پول و درخواست خدمات در فضای خانواده.", "self", "Eyvaneman/src/modules/family/types.ts", P("eyvaneman", "wallet.self", "services.request")),
        new("eyvaneman", "provider", "provider", "ارائه‌دهندهٔ خدمت", "مدیریت کاتالوگ، پیشنهاد، سفارش و پشتیبانی ارائه‌دهنده.", "self", "Eyvaneman/src/modules/services-hub/providers/types.ts (PROVIDER_PERMISSIONS)", P("eyvaneman", "catalog:read", "offer:create", "order:create", "order:read", "support:create")),
        new("eyvaneman", "operations-support", "operations_support", "پشتیبان عملیات ایوان‌من (پیشنهادی)", "نقش کارکنان برای پشتیبانی مشتریان و کاتالوگ؛ در کد فعلی ایوان‌من هنوز تعریف نشده و پیشنهاد هم‌راستاسازی است.", "organization", "پیشنهاد IGA؛ Eyvaneman/src/modules/identity/idp.ts نقش‌های کارکنان را پوشش نمی‌دهد", P("eyvaneman", "customer.read", "catalog.manage", "order.manage", "report.read")),

        // Unified Portal: access is read from the central registry; tenant-admin role is proposed for delegated management.
        new("portal", "user", "end_user", "کاربر پنجره واحد", "مشاهدهٔ کاتالوگ مجاز و ورود به سامانه‌های دارای دسترسی.", "self", "UnifiedPortal/docs/NAVIGATION-CONTEXT-2026-10-26.md", P("portal", "catalog.read", "launch.authorized")),
        new("portal", "tenant-admin", "tenant_admin", "مدیر سازمان در پنجره واحد (پیشنهادی)", "نمای سازمانی کاتالوگ و مدیریت ورود اعضای همان سازمان؛ پیشنهاد برای تکمیل delegation.", "organization", "پیشنهاد IGA بر پایهٔ کاتالوگ مصرف‌کنندهٔ مرکزی", P("portal", "catalog.read", "launch.authorized", "tenant.manage")),

        // Access Management: central IGA roles.
        new("access", "platform-admin", "platform_admin", "مدیر پلتفرم", "مدیریت کامل برنامه‌ها، نقش‌ها، هویت‌ها، تخصیص‌ها و سیاست‌های IGA.", "organization", "Identity Fabric design + AccessManagement Program.cs", P("access", "apps.manage", "roles.manage", "identities.manage", "assignments.manage", "audit.read", "policy.manage")),
        new("access", "identity-admin", "identity_admin", "مدیر هویت و SSO", "تعریف کاربر در SSO، اتصال برنامه‌ها به SSO و مدیریت هویت‌ها.", "organization", "Identity Fabric design", P("access", "identities.manage", "apps.read", "audit.read")),
        new("access", "role-admin", "role_admin", "مدیر نقش‌ها", "تعریف نقش‌های استاندارد برنامه‌ها و تخصیص آن‌ها به کاربران و سیت‌ها.", "organization", "Identity Fabric design", P("access", "roles.manage", "apps.read", "assignments.manage", "audit.read")),
        new("access", "security-admin", "security_admin", "مدیر امنیت دسترسی", "کنترل تخصیص‌های حساس، سیاست‌ها و بررسی رویدادهای دسترسی.", "organization", "Identity Fabric design", P("access", "assignments.manage", "audit.read", "policy.manage")),
        new("access", "auditor", "auditor", "حسابرس دسترسی", "مشاهدهٔ فقط‌خواندنی نقش‌ها، برنامه‌ها و شواهد ممیزی.", "organization", "Identity Fabric design", P("access", "apps.read", "roles.read", "audit.read"))
    ];

    public static IReadOnlyList<IgaSeedTenant> Tenants { get; } =
    [
        new(HoldingTenantKey, "گروه توسعه سرمایه‌گذاری انتخاب",
        [
            new("ENT-HOLDING", "هیئت‌مدیره و مدیرعامل", "ENT", null, "division"),
            new("ENT-INV", "سرمایه‌گذاری و پرتفوی", "ENT-INV", "ENT-HOLDING", "department"),
            new("ENT-FIN", "مالی و خزانه", "ENT-FIN", "ENT-HOLDING", "department"),
            new("ENT-TECH", "فناوری اطلاعات و تحول دیجیتال", "ENT-TECH", "ENT-HOLDING", "department"),
            new("ENT-TECH-INFRA", "زیرساخت و عملیات فناوری", "ENT-INFRA", "ENT-TECH", "team"),
            new("ENT-TECH-DATA", "داده و هوش مصنوعی", "ENT-DATA", "ENT-TECH", "team"),
            new("ENT-SEC", "امنیت و زیرساخت", "ENT-SEC", "ENT-HOLDING", "department"),
            new("ENT-HR", "سرمایه انسانی", "ENT-HR", "ENT-HOLDING", "department"),
            new("ENT-LEGAL", "حقوقی و انطباق", "ENT-LEGAL", "ENT-HOLDING", "department"),
            new("ENT-OPS", "عملیات و ورتیکال‌ها", "ENT-OPS", "ENT-HOLDING", "department"),
            new("ENT-PROC", "تدارکات و خرید مرکزی", "ENT-PROC", "ENT-HOLDING", "department"),
            new("ENT-PMO", "دفتر تحول و مدیریت پروژه", "ENT-PMO", "ENT-HOLDING", "team")
        ],
        [
            new("ENT-BOARD", "ENT-HOLDING", "عضو هیئت‌مدیره", "ENT-BOARD", 1, [("simorgh", "simorgh.viewer"), ("dabir", "dabir.executive-viewer"), ("modiran", "modiran.executive-viewer"), ("portal", "portal.user")]),
            new("ENT-CEO", "ENT-HOLDING", "مدیرعامل گروه", "ENT-CEO", 1, [("simorgh", "simorgh.ceo"), ("dabir", "dabir.executive-viewer"), ("modiran", "modiran.executive-viewer"), ("portal", "portal.user")]),
            new("ENT-INV-MGR", "ENT-INV", "مدیر سرمایه‌گذاری", "ENT-INV-MGR", 1, [("simorgh", "simorgh.investment"), ("dabir", "dabir.observer"), ("portal", "portal.user")]),
            new("ENT-CFO", "ENT-FIN", "معاون مالی", "ENT-CFO", 1, [("simorgh", "simorgh.cfo"), ("amlak", "amlak.finance"), ("kharid", "kharid.finance-approver"), ("portal", "portal.user")]),
            new("ENT-CIO", "ENT-TECH", "معاون فناوری اطلاعات و تحول دیجیتال", "ENT-CIO", 1, [("simorgh", "simorgh.cio"), ("dabir", "dabir.executive-viewer"), ("portal", "portal.user"), ("access", "access.role-admin")]),
            new("ENT-IT-OPS", "ENT-TECH-INFRA", "کارشناس ارشد زیرساخت و هویت", "ENT-IT-OPS", 2, [("access", "access.identity-admin"), ("dabir", "dabir.observer"), ("portal", "portal.user")]),
            new("ENT-DATA-ANALYST", "ENT-TECH-DATA", "تحلیلگر داده", "ENT-DATA-ANALYST", 2, [("simorgh", "simorgh.analyst"), ("portal", "portal.user")]),
            new("ENT-CISO", "ENT-SEC", "مدیر امنیت و زیرساخت", "ENT-CISO", 1, [("simorgh", "simorgh.ciso"), ("access", "access.security-admin"), ("access", "access.auditor"), ("portal", "portal.user")]),
            new("ENT-SEC-OPS", "ENT-SEC", "کارشناس امنیت و دسترسی", "ENT-SEC-OPS", 1, [("access", "access.identity-admin"), ("access", "access.auditor"), ("portal", "portal.user")]),
            new("ENT-HR-MGR", "ENT-HR", "مدیر سرمایه انسانی", "ENT-HR-MGR", 1, [("ats", "ats.hr-manager"), ("dabir", "dabir.office-head"), ("portal", "portal.user")]),
            new("ENT-LEGAL-MGR", "ENT-LEGAL", "مدیر حقوقی و انطباق", "ENT-LEGAL-MGR", 1, [("amlak", "amlak.legal"), ("dabir", "dabir.office-head"), ("portal", "portal.user")]),
            new("ENT-OPS-MGR", "ENT-OPS", "مدیر عملیات و ورتیکال‌ها", "ENT-OPS-MGR", 1, [("simorgh", "simorgh.vertical-manager"), ("modiran", "modiran.manager"), ("portal", "portal.user")]),
            new("ENT-PROC-MGR", "ENT-PROC", "مدیر خرید مرکزی", "ENT-PROC-MGR", 1, [("kharid", "kharid.manager"), ("dabir", "dabir.procurement-user"), ("portal", "portal.user")]),
            new("ENT-PMO-MGR", "ENT-PMO", "مدیر تحول و پروژه‌ها", "ENT-PMO-MGR", 1, [("simorgh", "simorgh.analyst"), ("modiran", "modiran.office-head"), ("portal", "portal.user")])
        ],
        [
            new("m.diani", "ENT-CEO"),
            new("r.taheri", "ENT-BOARD"),
            new("n.mousavi", "ENT-INV-MGR"),
            new("s.karimi", "ENT-CFO"),
            new("a.hosseini", "ENT-CIO"),
            new("demo", "ENT-IT-OPS"),
            new("s.amini", "ENT-DATA-ANALYST"),
            new("m.sarlak", "ENT-CISO"),
            new("h.rahimi", "ENT-HR-MGR"),
            new("m.ahmadi", "ENT-LEGAL-MGR"),
            new("h.najafi", "ENT-OPS-MGR"),
            new("f.karimi", "ENT-PROC-MGR"),
            new("p.nouri", "ENT-PMO-MGR")
        ]),
        new(SnowaTenantKey, "اسنوا (گروه انتخاب)",
        [
            new("SNW-ROOT", "شرکت اسنوا", "SNW", null, "division"),
            new("SNW-FIN", "مالی و خزانه اسنوا", "SNW-FIN", "SNW-ROOT", "department"),
            new("SNW-HR", "سرمایه انسانی اسنوا", "SNW-HR", "SNW-ROOT", "department"),
            new("SNW-PROC", "خرید و تدارکات اسنوا", "SNW-PROC", "SNW-ROOT", "department"),
            new("SNW-OPS", "عملیات و فروش اسنوا", "SNW-OPS", "SNW-ROOT", "department")
        ],
        [
            new("SNW-BOARD", "SNW-ROOT", "عضو هیئت‌مدیره اسنوا", "SNW-BOARD", 1, [("simorgh", "simorgh.viewer"), ("dabir", "dabir.executive-viewer"), ("portal", "portal.user")]),
            new("SNW-CEO", "SNW-ROOT", "مدیرعامل اسنوا", "SNW-CEO", 1, [("simorgh", "simorgh.company-manager"), ("dabir", "dabir.executive-viewer"), ("modiran", "modiran.executive-viewer"), ("portal", "portal.user")]),
            new("SNW-CFO", "SNW-FIN", "مدیر مالی اسنوا", "SNW-CFO", 1, [("amlak", "amlak.finance"), ("kharid", "kharid.finance-approver"), ("portal", "portal.user")]),
            new("SNW-HR-MGR", "SNW-HR", "مدیر منابع انسانی اسنوا", "SNW-HR-MGR", 1, [("ats", "ats.hr-manager"), ("ats", "ats.approver"), ("portal", "portal.user")]),
            new("SNW-PROC-OFFICER", "SNW-PROC", "کارپرداز ارشد اسنوا", "SNW-PROC-OFF", 2, [("kharid", "kharid.officer"), ("dabir", "dabir.procurement-user"), ("portal", "portal.user")]),
            new("SNW-PROC-MGR", "SNW-PROC", "مدیر خرید اسنوا", "SNW-PROC-MGR", 1, [("kharid", "kharid.manager"), ("kharid", "kharid.executive-approver"), ("portal", "portal.user")]),
            new("SNW-OPS-MGR", "SNW-OPS", "مدیر عملیات و فروش اسنوا", "SNW-OPS-MGR", 1, [("modiran", "modiran.manager"), ("portal", "portal.user")])
        ],
        [
            new("b.sadeghi", "SNW-CEO"),
            new("s.karimi", "SNW-CFO"),
            new("m.diani", "SNW-BOARD"),
            new("z.mohammadi", "SNW-HR-MGR"),
            new("k.rezaei", "SNW-PROC-OFFICER"),
            new("s.ghasemi", "SNW-PROC-MGR"),
            new("h.najafi", "SNW-OPS-MGR")
        ]),
        new(BasalamTenantKey, "باسلام (گروه انتخاب)",
        [
            new("BSL-ROOT", "شرکت باسلام", "BSL", null, "division"),
            new("BSL-OPS", "عملیات و پشتیبانی باسلام", "BSL-OPS", "BSL-ROOT", "department"),
            new("BSL-TECH", "فناوری و محصول باسلام", "BSL-TECH", "BSL-ROOT", "department"),
            new("BSL-SEC", "امنیت اطلاعات باسلام", "BSL-SEC", "BSL-TECH", "team"),
            new("BSL-FIN", "مالی باسلام", "BSL-FIN", "BSL-ROOT", "department"),
            new("BSL-DATA", "داده و تحلیل باسلام", "BSL-DATA", "BSL-TECH", "team")
        ],
        [
            new("BSL-BOARD", "BSL-ROOT", "عضو هیئت‌مدیره باسلام", "BSL-BOARD", 1, [("simorgh", "simorgh.viewer"), ("dabir", "dabir.executive-viewer"), ("portal", "portal.user")]),
            new("BSL-OPS-MGR", "BSL-OPS", "مدیر عملیات باسلام", "BSL-OPS-MGR", 1, [("modiran", "modiran.manager"), ("portal", "portal.user")]),
            new("BSL-TECH-MGR", "BSL-TECH", "مدیر فناوری و محصول باسلام", "BSL-TECH-MGR", 1, [("dabir", "dabir.tenant-admin"), ("access", "access.identity-admin"), ("portal", "portal.user")]),
            new("BSL-SEC-OFFICER", "BSL-SEC", "کارشناس امنیت باسلام", "BSL-SEC-OFF", 1, [("access", "access.auditor"), ("portal", "portal.user")]),
            new("BSL-FIN-MGR", "BSL-FIN", "مدیر مالی باسلام", "BSL-FIN-MGR", 1, [("kharid", "kharid.finance-approver"), ("amlak", "amlak.finance"), ("portal", "portal.user")]),
            new("BSL-DATA-ANALYST", "BSL-DATA", "تحلیلگر داده باسلام", "BSL-DATA-AN", 1, [("simorgh", "simorgh.analyst"), ("portal", "portal.user")])
        ],
        [
            new("a.hosseini", "BSL-TECH-MGR"),
            new("n.mousavi", "BSL-BOARD"),
            new("m.sarlak", "BSL-SEC-OFFICER"),
            new("s.amini", "BSL-DATA-ANALYST"),
            new("a.karimi", "BSL-OPS-MGR"),
            new("n.hosseini", "BSL-FIN-MGR")
        ])
    ];

    public static IReadOnlyList<IgaSeedIdentity> Identities { get; } =
    [
        new("m.diani", "m.diani", "محمدرضا دیانی", "ceo@entekhab.local", true, [HoldingTenantKey, SnowaTenantKey], "Simorgh/prisma/seed.ts: مدیرعامل گروه انتخاب"),
        new("s.karimi", "s.karimi", "سعید کریمی", "cfo@entekhab.local", true, [HoldingTenantKey, SnowaTenantKey], "Simorgh/prisma/seed.ts: معاون مالی گروه"),
        new("a.hosseini", "a.hosseini", "علی حسینی", "cio@entekhab.local", true, [HoldingTenantKey, BasalamTenantKey], "Simorgh/prisma/seed.ts: معاون فناوری اطلاعات و تحول دیجیتال"),
        new("m.sarlak", "m.sarlak", "مرتضی سرلک", "ciso@entekhab.local", true, [HoldingTenantKey, BasalamTenantKey], "Simorgh/prisma/seed.ts: مدیر امنیت و زیرساخت"),
        new("n.mousavi", "n.mousavi", "نرگس موسوی", "investment@entekhab.local", false, [HoldingTenantKey, BasalamTenantKey], "Simorgh/prisma/seed.ts: مدیر سرمایه‌گذاری"),
        new("h.najafi", "h.najafi", "حمید نجفی", "vm.appliance@entekhab.local", false, [HoldingTenantKey, SnowaTenantKey], "Simorgh/prisma/seed.ts: مدیر ورتیکال لوازم خانگی"),
        new("b.sadeghi", "b.sadeghi", "بابک صادقی", "cm.snowa@entekhab.local", false, [SnowaTenantKey], "Simorgh/prisma/seed.ts: مدیرعامل اسنوا"),
        new("s.amini", "s.amini", "سارا امینی", "analyst@entekhab.local", false, [HoldingTenantKey, BasalamTenantKey], "Simorgh/prisma/seed.ts: تحلیلگر ارشد"),
        new("r.taheri", "r.taheri", "رضا طاهری", "viewer@entekhab.local", true, [HoldingTenantKey], "Simorgh/prisma/seed.ts: عضو هیئت‌مدیره"),
        new("demo", "demo", "مدیر نمونه IGA", "demo@fanasa.local", true, [HoldingTenantKey], "هویت آزمایشی پیش‌نمایش برای بررسی رابط"),
        new("h.rahimi", "h.rahimi", "حمیدرضا رحیمی", "hr@entekhab.local", false, [HoldingTenantKey], "نمونهٔ آزمایشی برای سیت سرمایه انسانی"),
        new("m.ahmadi", "m.ahmadi", "مریم احمدی", "legal@entekhab.local", false, [HoldingTenantKey], "نمونهٔ آزمایشی برای سیت حقوقی"),
        new("f.karimi", "f.karimi", "فرهاد کریمی", "procurement@entekhab.local", false, [HoldingTenantKey], "نمونهٔ آزمایشی برای سیت خرید مرکزی"),
        new("p.nouri", "p.nouri", "پریسا نوری", "pmo@entekhab.local", false, [HoldingTenantKey], "نمونهٔ آزمایشی برای سیت تحول و پروژه"),
        new("z.mohammadi", "z.mohammadi", "زهرا محمدی", "hr@snowa.local", false, [SnowaTenantKey], "نمونهٔ آزمایشی برای سیت منابع انسانی اسنوا"),
        new("k.rezaei", "k.rezaei", "کامران رضایی", "procurement@snowa.local", false, [SnowaTenantKey], "نمونهٔ آزمایشی برای سیت کارپردازی اسنوا"),
        new("s.ghasemi", "s.ghasemi", "سعید قاسمی", "procurement.manager@snowa.local", false, [SnowaTenantKey], "نمونهٔ آزمایشی برای سیت مدیریت خرید اسنوا"),
        new("a.karimi", "a.karimi", "امیر کریمی", "ops@basalam.local", false, [BasalamTenantKey], "نمونهٔ آزمایشی برای سیت عملیات باسلام"),
        new("n.hosseini", "n.hosseini", "نگار حسینی", "finance@basalam.local", false, [BasalamTenantKey], "نمونهٔ آزمایشی برای سیت مالی باسلام")
    ];

    public static IReadOnlyList<IgaSeedDirect> DirectAssignments { get; } =
    [
        new(HoldingTenantKey, "demo", "access", "access.platform-admin", "دسترسی راهبری IGA برای هویت آزمایشی پیش‌نمایش"),
        new(HoldingTenantKey, "r.taheri", "access", "access.auditor", "نظارت مستقل هیئت‌مدیره بر شواهد دسترسی"),
        new(SnowaTenantKey, "s.karimi", "kharid", "kharid.executive-approver", "اختیار تأیید ارشد خرید اسنوا برای معاون مالی گروه"),
        new(BasalamTenantKey, "a.hosseini", "portal", "portal.tenant-admin", "نمای سازمانی پنجره واحد باسلام برای مدیر فناوری گروه")
    ];

    public static IReadOnlyList<IgaSeedLogin> LoginEvents { get; } =
    [
        new("a.hosseini", "access", HoldingTenantKey, 8, "permit", "ورود موفق با OIDC/SSO و نقش مدیر نقش‌ها"),
        new("a.hosseini", "portal", BasalamTenantKey, 15, "permit", "ورود موفق با OIDC/SSO و نقش مدیر سازمان در پنجره واحد"),
        new("s.karimi", "kharid", SnowaTenantKey, 24, "permit", "ورود موفق با OIDC/SSO و نقش تأییدکنندهٔ مالی/ارشد"),
        new("m.sarlak", "access", HoldingTenantKey, 31, "permit", "ورود موفق با OIDC/SSO و نقش مدیر امنیت دسترسی"),
        new("m.diani", "dabir", HoldingTenantKey, 43, "permit", "ورود موفق با OIDC/SSO و نقش بازدید مدیر ارشد"),
        new("s.amini", "dabir", HoldingTenantKey, 51, "permit", "ورود موفق با OIDC/SSO و نقش ناظر"),
        new("demo", "access", HoldingTenantKey, 55, "permit", "ورود موفق با OIDC/SSO و نقش مدیر پلتفرم"),
        new("m.diani", "simorgh", HoldingTenantKey, 62, "deny", "ورود رد شد: برنامه هنوز به SSO مرکزی متصل نشده است"),
        new("z.mohammadi", "ats", SnowaTenantKey, 70, "deny", "ورود رد شد: ATS هنوز ورود محلی دارد و به SSO متصل نشده است"),
        new("s.karimi", "portal", SnowaTenantKey, 77, "permit", "ورود موفق با OIDC/SSO به پنجره واحد"),
        new("n.mousavi", "dabir", BasalamTenantKey, 84, "permit", "ورود موفق با OIDC/SSO و نقش بازدید مدیر ارشد"),
        new("b.sadeghi", "simorgh", SnowaTenantKey, 96, "deny", "ورود رد شد: برنامه هنوز به SSO مرکزی متصل نشده است")
    ];

    public static IReadOnlyList<IgaEvidenceSource> EvidenceSources { get; } =
    [
        new("نقش‌های پایه و ماژول دبیر", "D:/sjvs/Projects/Fanasa/Dabir/packages/contracts/src/common.ts", "فهرست ROLES و roleهای EVENT_ROLES/DABIR_ROLES/ESTATE_ROLES."),
        new("نقش‌های خرید (Kharid)", "D:/sjvs/Projects/Fanasa/Dabir/apps/api/src/modules/procurement/roles.ts", "نگاشت اقدام به نقش و کلیدهای PROC_ROLE_KEYS."),
        new("نقش‌های املاک (Amlak)", "D:/sjvs/Projects/Fanasa/Dabir/apps/api/src/modules/estate/roles.ts", "ESTATE_ROLE_KEYS و معنای نقش‌ها."),
        new("نقش‌ها و مجوزهای سیمرغ", "D:/sjvs/Projects/Fanasa/Simorgh/src/lib/auth/rbac.ts", "۲۷ مجوز و ۱۱ نقش ADMIN تا VIEWER."),
        new("نقش‌ها و هویت‌های نمونهٔ سیمرغ", "D:/sjvs/Projects/Fanasa/Simorgh/prisma/seed.ts", "نام مدیران گروه و شرکت اسنوا؛ مبنای بخشی از چارت نمونهٔ گروه انتخاب."),
        new("نقش‌های درون‌ساخت ATS", "D:/sjvs/Projects/Fanasa/Ats/app/src/lib/perm.ts", "شش نقش owner/hr_manager/recruiter/hiring_manager/approver/interviewer."),
        new("شکاف SSO در ایوان‌من", "D:/sjvs/Projects/Fanasa/Eyvaneman/src/modules/identity/idp.ts", "OIDC/SCIM فقط seam آینده است؛ برای همین برنامه وضعیت migration-required ثبت شده."),
        new("مجوزهای ارائه‌دهندهٔ ایوان‌من", "D:/sjvs/Projects/Fanasa/Eyvaneman/src/modules/services-hub/providers/types.ts", "PROVIDER_PERMISSIONS؛ نقش پشتیبان عملیات پیشنهادی است."),
        new("احراز هویت برنامهٔ دسترسی", "D:/sjvs/Projects/FanasaInfra/Neo/products/Fanasa.AccessManagement/src/Fanasa.AccessManagement.Web/Program.cs", "OIDC Authorization Code + PKCE برای fanasa-access-management-web."),
        new("طراحی چارت، سیت و اتصال نقش", "D:/sjvs/Projects/FanasaInfra/Neo/docs/fanasa-platform-control-center/ORGANIZATION-IDENTITY-ACCESS.md", "مرز نقش سازمانی و نقش محصول؛ binding صریح لازم است. چارت رسمی مصوب گروه انتخاب در workspace یافت نشد."),
        new("پنجره واحد و SSO", "D:/sjvs/Projects/FanasaInfra/Neo/products/Fanasa.UnifiedPortal/docs/SSO.md", "ورود کاربران از SSO مرکزی؛ کاتالوگ از رجیستری مرکزی خوانده می‌شود.")
    ];
}
