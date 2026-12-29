using System.Security.Claims;
using Fanasa.AccessManagement.Web.Application.Access;
using Fanasa.AccessManagement.Web.IdentityFabric;
using Fanasa.AccessManagement.Web.Persistence;

namespace Fanasa.AccessManagement.Web.Rbac;

/// <summary>
/// Tenant-scoped RBAC authoring: product entitlements, organization-specific roles, member assignments,
/// effective permissions and a read-only decision preview. Reuses the IGA application/role catalogue and
/// its effective caller access; every command is one Fabric transaction with an audit record.
/// </summary>
public sealed class RbacStudioStore(FabricDatabase db, IAccessManagement access, IgaFabricStore iga, TimeProvider clock)
{
    private const string KindProduct = RbacEntitlements.ProductKind;
    private const string KindRole = RbacEntitlements.RoleKind;
    private const string KindAssignment = RbacEntitlements.AssignmentKind;
    private const string KindAudit = RbacEntitlements.AuditKind;

    public IgaCallerAccess Caller(ClaimsPrincipal? user) => iga.GetCallerAccess(user);

    private static string ProductKey(Guid tenantId, string appKey) => RbacEntitlements.ProductKey(tenantId, appKey);
    private static string RoleId(Guid tenantId, string appKey, string slug) => RbacEntitlements.RoleId(tenantId, appKey, slug);

    private (string Status, string Source, bool Entitled) Entitlement(Guid tenantId, IgaApplication app, DateTimeOffset now)
        => RbacEntitlements.Resolve(db, access, tenantId, app, now);

    private void Audit(string actor, Guid tenantId, string? appKey, string kind, string summary, string reason, DateTimeOffset at)
    {
        var id = Guid.NewGuid().ToString("N");
        db.Put(KindAudit, id, new RbacAuditEvent(id, at, actor, tenantId, appKey, kind, summary, reason));
    }

    private void RequireTenant(IgaCallerAccess caller, Guid tenantId)
    {
        if (!RbacRules.Visible(caller, tenantId)) throw new UnauthorizedAccessException("این سازمان در دامنهٔ دسترسی شما نیست.");
        if (!access.GetTenants().Any(x => x.Id == tenantId && x.IsActive)) throw new KeyNotFoundException("سازمان فعال یافت نشد.");
        if (!RbacRules.CanEditTenant(caller, tenantId)) throw new UnauthorizedAccessException("اجازهٔ تعریف RBAC این سازمان را ندارید.");
    }

    private IgaApplication RequireApp(string appKey)
    {
        var app = db.Read<IgaApplication>("iga.application", RbacRules.AppKey(appKey))
            ?? throw new KeyNotFoundException("برنامه در کاتالوگ فابریک هویت ثبت نشده است.");
        if (!app.Active) throw new InvalidOperationException("برنامه غیرفعال است.");
        return app;
    }

    private void RequireEntitled(Guid tenantId, IgaApplication app, DateTimeOffset now)
    {
        if (!Entitlement(tenantId, app, now).Entitled)
            throw new InvalidOperationException($"محصول «{app.DisplayName}» برای این سازمان فعال نیست؛ ابتدا آن را از تب محصولات فعال کنید.");
    }

    /// <summary>A read-only, tenant-scoped view of everything needed by the authoring workspace.</summary>
    public RbacStudioView View(ClaimsPrincipal user, Guid? tenantId)
    {
        var caller = Caller(user);
        if (!caller.CanRead) throw new UnauthorizedAccessException("برای مشاهدهٔ استودیوی RBAC به نقش مؤثر IGA یا مجوز مدیریت سازمان نیاز دارید.");
        var tenants = access.GetTenants().Where(x => x.IsActive && RbacRules.Visible(caller, x.Id))
            .OrderBy(x => x.DisplayName).ToArray();
        var selected = tenantId.HasValue ? tenants.FirstOrDefault(x => x.Id == tenantId.Value) : tenants.FirstOrDefault();
        if (tenantId.HasValue && selected is null) throw new UnauthorizedAccessException("این سازمان در دامنهٔ دسترسی شما نیست.");
        var capabilities = new RbacCapabilities(true, selected is not null && RbacRules.CanEditTenant(caller, selected.Id), caller.IsPlatformAdmin);
        var tenantViews = tenants.Select(x => new RbacTenantView(x.Id, x.Key, x.DisplayName,
            RbacRules.CanEditTenant(caller, x.Id), selected?.Id == x.Id)).ToArray();
        if (selected is null)
            return new RbacStudioView(clock.GetUtcNow(), Guid.Empty, "", tenantViews, [], [], [], [], [], [], capabilities,
                new RbacStats(0, 0, 0, 0, 0, 0, 0, 0, 0, 0));
        return db.ReadSnapshot(() => BuildView(selected, tenantViews, capabilities));
    }

    private RbacStudioView BuildView(Domain.Access.Tenant tenant, RbacTenantView[] tenantViews, RbacCapabilities capabilities)
    {
        var now = clock.GetUtcNow();
        var apps = db.All<IgaApplication>("iga.application").OrderBy(x => x.DisplayName).ToArray();
        var catalogRoles = db.All<IgaRole>("iga.role");
        var customRoles = db.All<RbacRole>(KindRole).Where(x => x.TenantId == tenant.Id).ToArray();
        var assignments = db.All<RbacAssignment>(KindAssignment).Where(x => x.TenantId == tenant.Id).OrderByDescending(x => x.CreatedAt).ToArray();
        var members = access.GetUsers(tenant.Id).OrderBy(x => x.DisplayName ?? x.KeycloakSubject).ToArray();
        var audit = db.All<RbacAuditEvent>(KindAudit).Where(x => x.TenantId == tenant.Id).OrderByDescending(x => x.At).Take(100).ToArray();

        var roleViews = new List<RbacRoleView>();
        foreach (var role in catalogRoles)
            roleViews.Add(new RbacRoleView(role.RoleKey, role.AppKey, role.Slug, role.RoleKey, role.DisplayName, role.Description,
                role.Permissions, role.Status, role.Version, null, RbacRules.OriginCatalog, role.UpdatedAt,
                assignments.Count(x => x.RoleKey == role.RoleKey && x.Status == RbacRules.Active)));
        foreach (var role in customRoles)
            roleViews.Add(new RbacRoleView(role.Id, role.AppKey, role.Slug, role.RoleKey, role.DisplayName, role.Description,
                role.Permissions, role.Status, role.Version, role.BasedOn, RbacRules.OriginCustom, role.UpdatedAt,
                assignments.Count(x => x.RoleKey == role.RoleKey && x.Status == RbacRules.Active)));
        roleViews = roleViews.OrderBy(x => x.AppKey).ThenBy(x => x.Origin).ThenBy(x => x.DisplayName).ToList();

        var productViews = apps.Select(app =>
        {
            var entitlement = Entitlement(tenant.Id, app, now);
            var permissions = catalogRoles.Where(x => x.AppKey == app.Key).SelectMany(x => x.Permissions)
                .Concat(customRoles.Where(x => x.AppKey == app.Key).SelectMany(x => x.Permissions))
                .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToArray();
            return new RbacProductView(app.Key, app.DisplayName, app.Category, app.ProductKey, app.SsoStatus, app.Center,
                app.Active, entitlement.Status, entitlement.Source, entitlement.Entitled,
                app.SsoMode == "oidc-pkce" && app.SsoStatus == "enforced",
                catalogRoles.Count(x => x.AppKey == app.Key), customRoles.Count(x => x.AppKey == app.Key),
                assignments.Count(x => x.AppKey == app.Key && x.Status == RbacRules.Active), permissions);
        }).ToArray();

        var roleNames = roleViews.GroupBy(x => x.RoleKey, StringComparer.Ordinal)
            .ToDictionary(x => x.Key, x => x.First().DisplayName, StringComparer.Ordinal);
        var memberNames = members.ToDictionary(x => x.KeycloakSubject, x => x.DisplayName ?? x.KeycloakSubject, StringComparer.Ordinal);
        var assignmentViews = assignments.Select(x => new RbacAssignmentView(x.Id, x.AppKey, x.RoleKey,
            roleNames.GetValueOrDefault(x.RoleKey, x.RoleKey), x.Subject, memberNames.GetValueOrDefault(x.Subject, x.Subject),
            x.ValidFrom, x.ValidTo, x.Status, x.CreatedBy, x.Reason, x.CreatedAt,
            x.Status == RbacRules.Active && RbacRules.InWindow(x.ValidFrom, x.ValidTo, now)
                && IsEffectiveRole(x, catalogRoles, customRoles, apps, now))).ToArray();

        var effective = Effective(tenant.Id, now, apps, catalogRoles, customRoles, assignments);
        var memberViews = members.Select(x =>
        {
            var own = effective.TryGetValue(x.KeycloakSubject, out var value) ? value : new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
            var permissions = own.SelectMany(p => p.Value).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToArray();
            return new RbacMemberView(x.KeycloakSubject, x.DisplayName ?? x.KeycloakSubject, x.IsActive,
                assignmentViews.Count(a => a.Subject == x.KeycloakSubject && a.Effective), permissions);
        }).ToArray();

        var allPermissions = productViews.SelectMany(x => x.Permissions).Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToArray();
        var stats = new RbacStats(productViews.Length, productViews.Count(x => x.Entitled),
            catalogRoles.Length, customRoles.Length, roleViews.Count(x => x.Status == RbacRules.Active),
            members.Length, assignments.Count(x => x.Status == RbacRules.Active), assignmentViews.Count(x => x.Effective),
            allPermissions.Length, audit.Length);
        return new RbacStudioView(now, tenant.Id, tenant.DisplayName, tenantViews, productViews, roleViews.ToArray(),
            memberViews, assignmentViews, allPermissions, audit, capabilities, stats);
    }

    private bool IsEffectiveRole(RbacAssignment assignment, IgaRole[] catalogRoles, RbacRole[] customRoles, IgaApplication[] apps, DateTimeOffset now)
    {
        var app = apps.FirstOrDefault(x => x.Key == assignment.AppKey);
        if (app is null || !app.Active || !Entitlement(assignment.TenantId, app, now).Entitled) return false;
        var catalog = catalogRoles.FirstOrDefault(x => x.RoleKey == assignment.RoleKey && x.AppKey == assignment.AppKey && x.Status == RbacRules.Active);
        if (catalog is not null) return true;
        return customRoles.Any(x => x.TenantId == assignment.TenantId && x.RoleKey == assignment.RoleKey
            && x.AppKey == assignment.AppKey && x.Status == RbacRules.Active);
    }

    private Dictionary<string, Dictionary<string, string[]>> Effective(Guid tenantId, DateTimeOffset now,
        IgaApplication[] apps, IgaRole[] catalogRoles, RbacRole[] customRoles, RbacAssignment[] assignments)
    {
        var result = new Dictionary<string, Dictionary<string, string[]>>(StringComparer.Ordinal);
        foreach (var assignment in assignments.Where(x => x.TenantId == tenantId && x.Status == RbacRules.Active
            && RbacRules.InWindow(x.ValidFrom, x.ValidTo, now) && IsEffectiveRole(x, catalogRoles, customRoles, apps, now)))
        {
            if (!result.TryGetValue(assignment.Subject, out var byApp)) { byApp = new(StringComparer.OrdinalIgnoreCase); result[assignment.Subject] = byApp; }
            var permissions = catalogRoles.FirstOrDefault(x => x.RoleKey == assignment.RoleKey && x.Status == RbacRules.Active)?.Permissions
                ?? customRoles.FirstOrDefault(x => x.TenantId == tenantId && x.RoleKey == assignment.RoleKey && x.Status == RbacRules.Active)?.Permissions
                ?? [];
            byApp[assignment.AppKey] = (byApp.TryGetValue(assignment.AppKey, out var existing) ? existing : [])
                .Concat(permissions).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        }
        return result;
    }

    public RbacTenantProduct SetProduct(ClaimsPrincipal user, Guid tenantId, RbacProductCommand command)
    {
        var caller = Caller(user);
        RequireTenant(caller, tenantId);
        var appKey = RbacRules.AppKey(command.AppKey);
        var reason = RbacRules.Reason(command.Reason);
        return db.Transaction(() =>
        {
            var app = RequireApp(appKey);
            var now = clock.GetUtcNow();
            var key = ProductKey(tenantId, appKey);
            var existing = db.Read<RbacTenantProduct>(KindProduct, key);
            var status = command.Active ? RbacRules.Active : RbacRules.Suspended;
            if (existing?.Status == status) throw new InvalidOperationException("وضعیت محصول همین است؛ تغییری ثبت نشد.");
            var actor = RbacRules.Actor(user);
            var record = new RbacTenantProduct(tenantId, appKey, status, RbacRules.SourceManual, actor, now, reason);
            db.Put(KindProduct, key, record);
            Audit(actor, tenantId, appKey, command.Active ? "product.enabled" : "product.suspended",
                $"محصول «{app.DisplayName}» برای سازمان {(command.Active ? "فعال" : "معلق")} شد.", reason, now);
            return record;
        });
    }

    public RbacRole SaveRole(ClaimsPrincipal user, Guid tenantId, RbacRoleCommand command)
    {
        var caller = Caller(user);
        RequireTenant(caller, tenantId);
        var appKey = RbacRules.AppKey(command.AppKey);
        var slug = (command.Slug ?? "").Trim().ToLowerInvariant();
        var status = (command.Status ?? "").Trim().ToLowerInvariant();
        var reason = RbacRules.Reason(command.Reason);
        var displayName = (command.DisplayName ?? "").Trim();
        var description = (command.Description ?? "").Trim();
        var permissions = RbacRules.Permissions(command.Permissions);
        if (!IgaRoleNaming.IsValidSegment(slug)) throw new ArgumentException("شناسهٔ نقش باید با حرف کوچک انگلیسی شروع شود و فقط حروف، رقم و خط تیره داشته باشد.");
        if (!caller.IsPlatformAdmin && permissions.Contains("access.apps.manage", StringComparer.OrdinalIgnoreCase))
            throw new UnauthorizedAccessException("تعریف مجوز مدیریت پلتفرم فقط توسط مدیر پلتفرم مجاز است.");
        if (displayName.Length is < 2 or > 120) throw new ArgumentException("نام نقش باید بین ۲ تا ۱۲۰ نویسه باشد.");
        if (description.Length > 600) throw new ArgumentException("توضیح نقش بیش از حد طولانی است.");
        if (status is not (RbacRules.Draft or RbacRules.Active or RbacRules.Retired)) throw new ArgumentException("وضعیت نقش معتبر نیست.");
        return db.Transaction(() =>
        {
            var app = RequireApp(appKey);
            var now = clock.GetUtcNow();
            RequireEntitled(tenantId, app, now);
            var roleKey = IgaRoleNaming.RoleKey(appKey, slug);
            if (db.Read<IgaRole>("iga.role", roleKey) is not null)
                throw new InvalidOperationException($"نقش استاندارد {roleKey} در کاتالوگ مرکزی است و در سطح سازمان بازنویسی نمیشود.");
            var id = command.Id is { Length: > 0 } ? command.Id : RoleId(tenantId, appKey, slug);
            var existing = db.Read<RbacRole>(KindRole, id);
            if (existing is not null && (existing.TenantId != tenantId || existing.AppKey != appKey || existing.Slug != slug))
                throw new InvalidOperationException("سازمان، برنامه یا شناسهٔ نقش قابل تغییر نیست؛ نقش تازهای تعریف کنید.");
            if (existing is null && RoleId(tenantId, appKey, slug) != id)
                throw new InvalidOperationException("شناسهٔ نقش تازه با الگوی سازمان/برنامه/شناسه سازگار نیست.");
            string? basedOn = null;
            if (!string.IsNullOrWhiteSpace(command.BasedOn))
            {
                var source = db.Read<IgaRole>("iga.role", command.BasedOn.Trim())
                    ?? throw new KeyNotFoundException("نقش الگو در کاتالوگ استاندارد یافت نشد.");
                if (source.AppKey != appKey) throw new ArgumentException("نقش الگو باید از همان برنامه باشد.");
                basedOn = source.RoleKey;
            }
            if (existing?.Status == RbacRules.Retired && status != RbacRules.Retired)
                throw new InvalidOperationException("نقش بازنشسته قابل فعالسازی مجدد نیست؛ نقش تازهای تعریف کنید.");
            var actor = RbacRules.Actor(user);
            var version = (existing?.Version ?? 0) + 1;
            var role = new RbacRole(id, tenantId, appKey, slug, roleKey, displayName, description, permissions,
                status, version, basedOn, actor, now, reason);
            db.Put(KindRole, id, role);
            Audit(actor, tenantId, appKey, existing is null ? "role.defined" : "role.versioned",
                $"نقش سازمانی «{displayName}» ({roleKey}) نسخهٔ {version} با {permissions.Length} مجوز ذخیره شد.", reason, now);
            return role;
        });
    }

    public RbacAssignment Assign(ClaimsPrincipal user, Guid tenantId, RbacAssignmentCommand command)
        => AssignMany(user, tenantId, command).Single();

    public RbacAssignment[] AssignMany(ClaimsPrincipal user, Guid tenantId, RbacAssignmentCommand command)
    {
        var caller = Caller(user);
        RequireTenant(caller, tenantId);
        var appKey = RbacRules.AppKey(command.AppKey);
        var roleKey = (command.RoleKey ?? "").Trim();
        var subjects = (command.Subjects is { Length: > 0 } ? command.Subjects : [command.Subject ?? ""])
            .Select(x => (x ?? "").Trim()).Where(x => x.Length > 0).Distinct(StringComparer.Ordinal).ToArray();
        if (subjects.Length == 0) throw new ArgumentException("دستکم یک عضو برای تخصیص لازم است.");
        if (subjects.Length > 50) throw new ArgumentException("حداکثر ۵۰ عضو در یک تخصیص گروهی مجاز است.");
        var reason = RbacRules.Reason(command.Reason);
        return db.Transaction(() =>
        {
            var app = RequireApp(appKey);
            var now = clock.GetUtcNow();
            RequireEntitled(tenantId, app, now);
            var members = access.GetUsers(tenantId);
            var resolved = subjects.Select(subject => (Subject: subject,
                Member: members.FirstOrDefault(x => x.KeycloakSubject == subject)
                    ?? throw new KeyNotFoundException("کاربر در اعضای این سازمان یافت نشد."))).ToArray();
            foreach (var (_, member) in resolved)
                if (!member.IsActive) throw new InvalidOperationException("عضویت کاربر در سازمان غیرفعال است.");
            var catalog = db.Read<IgaRole>("iga.role", roleKey);
            var custom = db.All<RbacRole>(KindRole).FirstOrDefault(x => x.TenantId == tenantId && x.RoleKey == roleKey);
            if (catalog is null && custom is null) throw new KeyNotFoundException("نقش فعالی برای این برنامه یافت نشد.");
            if (catalog is not null && catalog.AppKey != appKey) throw new ArgumentException("نقش کاتالوگ متعلق به این برنامه نیست.");
            if (custom is not null && custom.AppKey != appKey) throw new ArgumentException("نقش سازمانی متعلق به این برنامه نیست.");
            var roleStatus = catalog?.Status ?? custom?.Status;
            if (roleStatus != RbacRules.Active)
                throw new InvalidOperationException("نقش انتخابشده فعال نیست؛ نقش پیشنویس یا بازنشسته قابل تخصیص نیست.");
            var grantedPermissions = catalog?.Permissions ?? custom?.Permissions ?? [];
            if (!caller.IsPlatformAdmin && grantedPermissions.Contains("access.apps.manage", StringComparer.OrdinalIgnoreCase))
                throw new UnauthorizedAccessException("تخصیص نقش مدیریت پلتفرم فقط توسط مدیر پلتفرم مجاز است.");
            var from = command.ValidFrom ?? now;
            var to = command.ValidTo;
            if (to.HasValue && to <= from) throw new ArgumentException("پایان اعتبار باید پس از آغاز باشد.");
            var existing = db.All<RbacAssignment>(KindAssignment).Where(x => x.TenantId == tenantId
                && x.AppKey == appKey && x.RoleKey == roleKey && x.Status == RbacRules.Active).ToArray();
            var actor = RbacRules.Actor(user);
            var created = new List<RbacAssignment>();
            foreach (var (subject, member) in resolved)
            {
                if (existing.Any(x => x.Subject == subject && (x.ValidTo is null || x.ValidTo > from) && (to is null || x.ValidFrom < to)))
                    throw new InvalidOperationException("تخصیص فعالی با همین نقش و بازهٔ همپوشان وجود دارد.");
                var assignment = new RbacAssignment(Guid.NewGuid().ToString("N"), tenantId, appKey, roleKey, subject,
                    from, to, RbacRules.Active, actor, reason, now, null, null);
                db.Put(KindAssignment, assignment.Id, assignment);
                Audit(actor, tenantId, appKey, "assignment.created",
                    $"نقش {roleKey} به {member.DisplayName ?? subject} در برنامهٔ «{app.DisplayName}» تخصیص یافت.", reason, now);
                created.Add(assignment);
            }
            return created.ToArray();
        });
    }

    public RbacAssignment Revoke(ClaimsPrincipal user, Guid tenantId, string id, string? reason)
    {
        var caller = Caller(user);
        RequireTenant(caller, tenantId);
        var text = RbacRules.Reason(reason);
        return db.Transaction(() =>
        {
            var now = clock.GetUtcNow();
            var assignment = db.Read<RbacAssignment>(KindAssignment, id)
                ?? throw new KeyNotFoundException("تخصیص یافت نشد.");
            if (assignment.TenantId != tenantId) throw new UnauthorizedAccessException("تخصیص متعلق به سازمان دیگری است.");
            if (assignment.Status != RbacRules.Active) throw new InvalidOperationException("این تخصیص قبلاً لغو شده است.");
            var actor = RbacRules.Actor(user);
            var updated = assignment with { Status = RbacRules.Revoked, RevokedBy = actor, RevokedAt = now };
            db.Put(KindAssignment, id, updated);
            Audit(actor, tenantId, assignment.AppKey, "assignment.revoked",
                $"تخصیص {assignment.RoleKey} از {assignment.Subject} لغو شد.", text, now);
            return updated;
        });
    }

    public RbacDecisionResult Decide(ClaimsPrincipal user, Guid tenantId, RbacDecisionCommand command)
    {
        var caller = Caller(user);
        if (!caller.CanRead) throw new UnauthorizedAccessException("اجازهٔ ارزیابی دسترسی را ندارید.");
        if (!RbacRules.Visible(caller, tenantId)) throw new UnauthorizedAccessException("این سازمان در دامنهٔ دسترسی شما نیست.");
        var appKey = RbacRules.AppKey(command.AppKey);
        var subject = (command.Subject ?? "").Trim();
        var permission = string.IsNullOrWhiteSpace(command.Permission) ? null : command.Permission.Trim();
        return db.ReadSnapshot(() =>
        {
            var now = clock.GetUtcNow();
            RbacDecisionResult Deny(string code, string explanation) => new("Deny", code, explanation, now, true, [], []);
            var apps = db.All<IgaApplication>("iga.application");
            var app = apps.FirstOrDefault(x => x.Key == appKey);
            if (app is null) return Deny("application-not-found", "برنامهای با این کلید در کاتالوگ ثبت نشده است.");
            if (!app.Active) return Deny("application-inactive", "برنامه غیرفعال است.");
            if (!Entitlement(tenantId, app, now).Entitled) return Deny("product-not-entitled", "این محصول برای سازمان انتخابشده فعال نیست.");
            if (app.SsoMode != "oidc-pkce" || app.SsoStatus != "enforced")
                return Deny("sso-migration-required", "اتصال SSO این برنامه به تأیید نرسیده است؛ تصمیم دیتاپلین منع است.");
            var member = access.GetUsers(tenantId).FirstOrDefault(x => x.KeycloakSubject == subject);
            if (member is null) return Deny("subject-not-found", "این کاربر عضو سازمان انتخابشده نیست.");
            if (!member.IsActive) return Deny("subject-inactive", "عضویت کاربر غیرفعال است.");
            var catalogRoles = db.All<IgaRole>("iga.role");
            var customRoles = db.All<RbacRole>(KindRole).Where(x => x.TenantId == tenantId).ToArray();
            var assignments = db.All<RbacAssignment>(KindAssignment).Where(x => x.TenantId == tenantId
                && x.Subject == subject && x.AppKey == appKey && x.Status == RbacRules.Active
                && RbacRules.InWindow(x.ValidFrom, x.ValidTo, now)).ToArray();
            var roles = new List<RbacEffectiveRole>();
            foreach (var assignment in assignments)
            {
                if (!IsEffectiveRole(assignment, catalogRoles, customRoles, apps, now)) continue;
                var catalog = catalogRoles.FirstOrDefault(x => x.RoleKey == assignment.RoleKey);
                var custom = customRoles.FirstOrDefault(x => x.RoleKey == assignment.RoleKey);
                if (catalog is not null) roles.Add(new(assignment.RoleKey, catalog.DisplayName, RbacRules.OriginCatalog, catalog.Permissions));
                else if (custom is not null) roles.Add(new(assignment.RoleKey, custom.DisplayName, RbacRules.OriginCustom, custom.Permissions));
            }
            var permissions = roles.SelectMany(x => x.Permissions).Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToArray();
            if (roles.Count == 0) return new("Deny", "no-role-assignment", "هیچ نقش مؤثری برای این کاربر در این محصول یافت نشد.", now, true, [], []);
            if (permission is not null && !permissions.Contains(permission, StringComparer.OrdinalIgnoreCase))
                return new("Deny", "permission-not-granted", $"نقشهای مؤثر مجوز «{permission}» را پوشش نمیدهند.", now, true, permissions, roles.ToArray());
            return new("Permit", "permitted",
                $"{roles.Count} نقش مؤثر، {permissions.Length} مجوز را پوشش میدهد. این پاسخ شبیهسازی است و مجوز را در محصول اجرا نمیکند.",
                now, true, permissions, roles.ToArray());
        });
    }
}
