using System.Net.Mail;
using System.Security.Claims;
using System.Text.RegularExpressions;
using Fanasa.AccessManagement.Web.Application.Access;
using Fanasa.AccessManagement.Web.Application.Tenancy;
using Fanasa.AccessManagement.Web.Domain.Access;
using Fanasa.AccessManagement.Web.Organization;
using Fanasa.AccessManagement.Web.Persistence;
using Fanasa.AccessManagement.Web.Rbac;

namespace Fanasa.AccessManagement.Web.IdentityFabric;

/// <summary>
/// Identity Fabric (IGA) store: application role catalogue, SSO identities, explicit direct assignments,
/// organizational seat to application-role bindings, and computed effective access for the data-plane preview.
/// One SQLite transaction covers each command; derived seat access is computed from authoritative appointments and bindings.
/// </summary>
public sealed class IgaFabricStore(FabricDatabase db, IAccessManagement access, OrganizationStore organization, TimeProvider clock, ISsoDirectory directory)
{
    private static readonly Regex UsernamePattern = new("^[a-z0-9][a-z0-9._-]{1,63}$", RegexOptions.CultureInvariant | RegexOptions.Compiled);
    private static readonly Regex ClientPattern = new("^[a-z0-9][a-z0-9.-]{2,99}$", RegexOptions.CultureInvariant | RegexOptions.Compiled);
    private const string ScopeOrganization = "organization";
    private const string ScopeUnit = "unit";
    private const string RoleActive = "active";
    private const string SourceSeed = "seed-evidence";
    private const string SourceRuntime = "runtime";
    private const string SourceRbac = RbacEntitlements.GrantSource;

    public IgaDirectoryInfo Directory => directory.Info;

    /// <summary>Seeds only the canonical Fanasa application/role catalog; never creates demo organizations, people, charts or mock logs.</summary>
    public bool EnsureCatalog(string actor)
    {
        if (db.Read<IgaSeedMarker>("iga.meta", "catalog") is not null) return false;
        return db.Transaction(() =>
        {
            if (db.Read<IgaSeedMarker>("iga.meta", "catalog") is not null) return false;
            var now = clock.GetUtcNow();
            SeedApplications(actor, now);
            SeedRoles(actor, now);
            db.Put("iga.meta", "catalog", new IgaSeedMarker(IdentityFabricSeed.Version + ":catalog", now, actor));
            Audit(actor, "catalog.bootstrapped", "کاتالوگ استاندارد برنامه‌ها و نقش‌های فن‌آسا از شواهد کد/سند بارگذاری شد؛ هیچ دادهٔ نمونهٔ سازمان یا هویت ساخته نشد.", null, null, "IdentityFabricSeed " + IdentityFabricSeed.Version, SourceSeed, now);
            return true;
        });
    }

    public bool EnsureSeed(string actor)
    {
        if (db.Read<IgaSeedMarker>("iga.meta", "seed") is not null) return false;
        return db.Transaction(() =>
        {
            if (db.Read<IgaSeedMarker>("iga.meta", "seed") is not null) return false;
            var now = clock.GetUtcNow();
            SeedApplications(actor, now);
            SeedRoles(actor, now);
            var tenants = SeedTenants(actor, now);
            SeedIdentitiesAndMemberships(tenants, actor, now);
            SeedSeatBindings(tenants, actor, now);
            SeedAppointments(tenants, actor, now);
            SeedDirectAssignments(tenants, actor, now);
            SeedLoginEvidence(tenants, now);
            db.Put("iga.meta", "seed", new IgaSeedMarker(IdentityFabricSeed.Version, now, actor));
            Audit(actor, "seed.completed", $"دادهٔ نمونهٔ IGA نسخهٔ {IdentityFabricSeed.Version} بارگذاری شد.", null, null, IdentityFabricSeed.ChartSourceNote, SourceSeed, now);
            return true;
        });
    }

    private void SeedApplications(string actor, DateTimeOffset now)
    {
        foreach (var seed in IdentityFabricSeed.Applications)
        {
            if (db.Read<IgaApplication>("iga.application", seed.Key) is not null) continue;
            var app = new IgaApplication(seed.Key, seed.Name, seed.Category, seed.ProductKey, seed.ClientId, seed.Url, "oidc-pkce", seed.SsoStatus, seed.Evidence, seed.Color, seed.Center, true, seed.Source);
            db.Put("iga.application", app.Key, app);
            Audit(actor, "app.registered", $"برنامهٔ «{app.DisplayName}» در کاتالوگ IGA ثبت شد ({app.Key}).", null, null, seed.Evidence, SourceSeed, now);
        }
    }

    private void SeedRoles(string actor, DateTimeOffset now)
    {
        foreach (var seed in IdentityFabricSeed.Roles)
        {
            var roleKey = IgaRoleNaming.RoleKey(seed.AppKey, seed.Slug);
            if (db.Read<IgaRole>("iga.role", roleKey) is not null) continue;
            if (!IgaRoleNaming.IsStandard(roleKey, seed.AppKey)) throw new InvalidDataException("Invalid seed role key: " + roleKey);
            var role = new IgaRole(roleKey, seed.AppKey, seed.Slug, seed.SourceRoleKey, seed.Name, seed.Description, IgaRoleNaming.NormalizePermissions(seed.Permissions), seed.Scope, RoleActive, 1, seed.Evidence, now);
            db.Put("iga.role", role.RoleKey, role);
            Audit(actor, "role.defined", $"نقش «{role.DisplayName}» با کلید استاندارد {role.RoleKey} تعریف شد.", null, null, role.Evidence, SourceSeed, now);
        }
    }

    private Dictionary<string, Tenant> SeedTenants(string actor, DateTimeOffset now)
    {
        var result = new Dictionary<string, Tenant>(StringComparer.OrdinalIgnoreCase);
        foreach (var spec in IdentityFabricSeed.Tenants)
        {
            var tenant = access.GetTenants().FirstOrDefault(x => x.Key.Equals(spec.Key, StringComparison.OrdinalIgnoreCase))
                ?? access.CreateTenant(spec.Key, spec.Name);
            result[spec.Key] = tenant;
            var state = organization.Read(tenant.Id);
            var units = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);
            foreach (var existing in state.Units) units[existing.Code] = existing.Id;
            var unitSeeds = new Dictionary<string, IgaSeedUnit>(StringComparer.OrdinalIgnoreCase);
            foreach (var specUnit in spec.Units) unitSeeds[specUnit.Key] = specUnit;
            foreach (var unit in spec.Units)
            {
                if (units.ContainsKey(unit.Code)) continue;
                Guid? parentId = null;
                if (unit.ParentKey is not null)
                {
                    if (!units.TryGetValue(ParentKeyCode(unit.ParentKey, unitSeeds), out var parent)) throw new InvalidDataException("Seed parent unit missing: " + unit.Key);
                    parentId = parent;
                }
                state = organization.Execute(tenant.Id, new OrgCommand(state.Revision, "unit.save", null, unit.Name, unit.Code, parentId, unit.Kind, null, 1, null, null, null, null, "Seed IGA: " + IdentityFabricSeed.ChartSourceNote), actor);
                units[unit.Code] = state.Units.Single(x => x.Code.Equals(unit.Code, StringComparison.OrdinalIgnoreCase)).Id;
            }
            var seats = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);
            foreach (var existing in state.Positions) seats[existing.Code] = existing.Id;
            foreach (var seat in spec.Seats)
            {
                if (seats.ContainsKey(seat.Code)) continue;
                var unitSpec = spec.Units.Single(x => x.Key.Equals(seat.UnitKey, StringComparison.OrdinalIgnoreCase));
                state = organization.Execute(tenant.Id, new OrgCommand(state.Revision, "position.save", null, seat.Name, seat.Code, null, null, units[unitSpec.Code], seat.Capacity, null, null, null, null, "Seed IGA: سیت نمونهٔ چارت سازمانی"), actor);
                seats[seat.Code] = state.Positions.Single(x => x.Code.Equals(seat.Code, StringComparison.OrdinalIgnoreCase)).Id;
            }
        }
        return result;
    }

    private static string ParentKeyCode(string parentKey, Dictionary<string, IgaSeedUnit> specs)
    {
        if (!specs.TryGetValue(parentKey, out var parent)) throw new InvalidDataException("Seed parent spec missing: " + parentKey);
        return parent.Code;
    }

    private void SeedIdentitiesAndMemberships(Dictionary<string, Tenant> tenants, string actor, DateTimeOffset now)
    {
        foreach (var seed in IdentityFabricSeed.Identities)
        {
            if (db.Read<IgaIdentity>("iga.identity", seed.Subject) is null)
            {
                var identity = new IgaIdentity(seed.Subject, seed.Username, seed.Name, seed.Email, "active", "keycloak-simulated", true, now, seed.Source);
                db.Put("iga.identity", identity.Subject, identity);
                Audit(actor, "identity.created", $"هویت «{identity.DisplayName}» با شناسهٔ {identity.Subject} ثبت شد.", identity.Subject, null, seed.Source, SourceSeed, now);
            }
            var identityRecord = db.Read<IgaIdentity>("iga.identity", seed.Subject)!;
            foreach (var tenantKey in seed.TenantKeys)
            {
                if (!tenants.TryGetValue(tenantKey, out var tenant)) throw new InvalidDataException("Seed tenant missing: " + tenantKey);
                EnsureMembership(tenant, identityRecord, actor, "Seed IGA: عضویت سازمانی هویت نمونه");
            }
        }
    }

    private void SeedSeatBindings(Dictionary<string, Tenant> tenants, string actor, DateTimeOffset now)
    {
        foreach (var spec in IdentityFabricSeed.Tenants)
        {
            var tenant = tenants[spec.Key];
            var state = organization.Read(tenant.Id);
            foreach (var seat in spec.Seats)
            {
                var position = state.Positions.Single(x => x.Code.Equals(seat.Code, StringComparison.OrdinalIgnoreCase));
                foreach (var (appKey, roleKey) in seat.Bindings)
                {
                    if (db.All<IgaSeatBinding>("iga.seat-binding").Any(x => x.TenantId == tenant.Id && x.PositionId == position.Id && x.RoleKey == roleKey && x.Status == RoleActive)) continue;
                    BindSeatRole(tenant.Id, position.Id, new BindSeatRole(appKey, roleKey, ScopeOrganization, null, null, "Seed IGA: اتصال نقش برنامه به سیت سازمانی"), actor);
                }
            }
        }
    }

    private void SeedAppointments(Dictionary<string, Tenant> tenants, string actor, DateTimeOffset now)
    {
        foreach (var spec in IdentityFabricSeed.Tenants)
        {
            var tenant = tenants[spec.Key];
            var state = organization.Read(tenant.Id);
            foreach (var appointment in spec.Appointments)
            {
                var seatSpec = spec.Seats.SingleOrDefault(x => x.Key.Equals(appointment.SeatKey, StringComparison.OrdinalIgnoreCase))
                    ?? throw new InvalidDataException("Seed seat spec missing: " + appointment.SeatKey);
                var position = state.Positions.SingleOrDefault(x => x.Code.Equals(seatSpec.Code, StringComparison.OrdinalIgnoreCase) && x.Active)
                    ?? throw new InvalidDataException("Seed seat missing: " + appointment.SeatKey);
                if (state.Appointments.Any(x => x.PositionId == position.Id && x.Subject == appointment.Subject && (!x.To.HasValue || x.To > now))) continue;
                var from = now.AddDays(-90);
                state = organization.Execute(tenant.Id, new OrgCommand(state.Revision, "appointment.add", null, null, null, null, null, null, 1, position.Id, appointment.Subject, from, null, "Seed IGA: انتصاب نمونه در سیت سازمانی"), actor);
            }
        }
    }

    private void SeedDirectAssignments(Dictionary<string, Tenant> tenants, string actor, DateTimeOffset now)
    {
        foreach (var direct in IdentityFabricSeed.DirectAssignments)
        {
            var tenant = tenants[direct.TenantKey];
            var existing = db.All<IgaDirectAssignment>("iga.direct").Any(x => x.TenantId == tenant.Id && x.Subject == direct.Subject && x.RoleKey == direct.RoleKey && x.Status == RoleActive);
            if (existing) continue;
            AssignDirectCore(tenant, direct.Subject, direct.AppKey, [direct.RoleKey], null, null, direct.Reason, actor, now);
        }
    }

    private void SeedLoginEvidence(Dictionary<string, Tenant> tenants, DateTimeOffset now)
    {
        var apps = db.All<IgaApplication>("iga.application").ToDictionary(x => x.Key, StringComparer.OrdinalIgnoreCase);
        var identities = db.All<IgaIdentity>("iga.identity").ToDictionary(x => x.Subject, StringComparer.OrdinalIgnoreCase);
        foreach (var item in IdentityFabricSeed.LoginEvents)
        {
            var id = "seed-" + item.Subject + "-" + item.AppKey + "-" + item.MinutesAgo;
            if (db.Read<IgaLoginEvent>("iga.login", id) is not null) continue;
            var app = apps[item.AppKey];
            var tenant = tenants[item.TenantKey];
            var identity = identities[item.Subject];
            var log = new IgaLoginEvent(id, now.AddMinutes(-item.MinutesAgo), identity.Subject, identity.DisplayName, app.Key, app.DisplayName, tenant.Id, tenant.DisplayName, item.Result, item.Reason, "OIDC Authorization Code + PKCE", app.SsoClientId, "mock-evidence");
            db.Put("iga.login", id, log);
        }
    }

    // ------------------------------------------------------------------ commands

    public async Task<IgaIdentity> CreateIdentityAsync(CreateIgaIdentity command, string actor, Guid[]? allowedTenants = null, CancellationToken cancellationToken = default)
    {
        RequireLabel(actor, 200, "شناسهٔ عامل");
        var username = (command.Username ?? "").Trim().ToLowerInvariant();
        var displayName = (command.DisplayName ?? "").Trim();
        var email = (command.Email ?? "").Trim().ToLowerInvariant();
        if (!UsernamePattern.IsMatch(username)) throw new ArgumentException("نام کاربری باید با حرف کوچک انگلیسی یا رقم شروع شود و فقط شامل حروف کوچک، رقم، نقطه، خط تیره و زیرخط باشد.");
        RequireLabel(displayName, 200, "نام نمایشی");
        if (!MailAddress.TryCreate(email, out var parsed) || parsed.Address != email) throw new ArgumentException("نشانی ایمیل معتبر وارد کنید.");
        if (string.IsNullOrEmpty(command.TemporaryPassword) || command.TemporaryPassword.Length is < 8 or > 200) throw new ArgumentException("رمز موقت باید بین ۸ تا ۲۰۰ نویسه باشد و ذخیره نمی‌شود.");
        var tenantIds = (command.TenantIds ?? []).Distinct().ToArray();
        if (tenantIds.Length > 50) throw new ArgumentException("تعداد سازمان‌های انتخابی بیش از حد مجاز است.");
        if (db.All<IgaIdentity>("iga.identity").Any(x => x.Username.Equals(username, StringComparison.OrdinalIgnoreCase))) throw new InvalidOperationException("این نام کاربری قبلاً در فابریک هویت ثبت شده است.");
        if (db.All<IgaIdentity>("iga.identity").Any(x => x.Email.Equals(email, StringComparison.OrdinalIgnoreCase))) throw new InvalidOperationException("این ایمیل قبلاً در فابریک هویت ثبت شده است.");
        var tenants = access.GetTenants().Where(x => x.IsActive).ToDictionary(x => x.Id);
        foreach (var tenantId in tenantIds)
        {
            if (!tenants.ContainsKey(tenantId)) throw new ArgumentException("سازمان انتخاب‌شده معتبر یا فعال نیست.");
            if (allowedTenants is not null && !allowedTenants.Contains(tenantId)) throw new UnauthorizedAccessException("اجازهٔ تعریف کاربر برای یکی از سازمان‌های انتخاب‌شده را ندارید.");
        }

        var created = await directory.CreateUserAsync(new SsoUserRequest(username, email, displayName, command.TemporaryPassword, command.RequirePasswordChange), cancellationToken);
        return db.Transaction(() =>
        {
            var now = clock.GetUtcNow();
            var identity = new IgaIdentity(created.Subject, username, displayName, email, "active", created.Mode, false, now, created.Detail);
            db.Put("iga.identity", identity.Subject, identity);
            foreach (var tenantId in tenantIds) EnsureMembership(tenants[tenantId], identity, actor, "IGA: عضویت اولیه هنگام تعریف کاربر در SSO");
            Audit(actor, "identity.created", $"کاربر «{displayName}» در {created.Mode} تعریف شد و به {tenantIds.Length} سازمان متصل شد.", identity.Subject, null, created.Detail, SourceRuntime, now);
            return identity;
        });
    }

    public IgaApplication MarkSsoEnforced(MarkSsoEnforced command, string actor)
    {
        var appKey = NormalizeAppKey(command.AppKey);
        var clientId = (command.SsoClientId ?? "").Trim().ToLowerInvariant();
        if (!ClientPattern.IsMatch(clientId)) throw new ArgumentException("شناسهٔ کلاینت OIDC معتبر نیست (حروف کوچک، رقم، نقطه و خط تیره).");
        RequireLabel(command.Evidence, 500, "شاهد اتصال SSO");
        RequireLabel(command.Reason, 1000, "دلیل تغییر");
        RequireLabel(actor, 200, "شناسهٔ عامل");
        return db.Transaction(() =>
        {
            var now = clock.GetUtcNow();
            var app = db.Read<IgaApplication>("iga.application", appKey) ?? throw new KeyNotFoundException("برنامه پیدا نشد.");
            var updated = app with { SsoClientId = clientId, SsoMode = "oidc-pkce", SsoStatus = "enforced", SsoEvidence = command.Evidence.Trim(), Source = "sso-evidence" };
            db.Put("iga.application", updated.Key, updated);
            Audit(actor, "app.sso-updated", $"اتصال SSO برنامهٔ «{updated.DisplayName}» ثبت شد؛ کلاینت {updated.SsoClientId}.", null, null, updated.SsoEvidence, SourceRuntime, now);
            return updated;
        });
    }

    public IgaRole SaveRole(SaveIgaRole command, string actor)
    {
        var appKey = NormalizeAppKey(command.AppKey);
        var slug = (command.Slug ?? "").Trim().ToLowerInvariant();
        if (!IgaRoleNaming.IsValidSegment(slug)) throw new ArgumentException("بخش نقش در کلید باید با حرف کوچک انگلیسی شروع شود و فقط حروف کوچک، رقم و خط تیره داشته باشد.");
        if (!IgaRoleNaming.IsStandard(IgaRoleNaming.RoleKey(appKey, slug), appKey)) throw new ArgumentException("کلید نقش با استاندارد برنامه مطابقت ندارد.");
        RequireLabel(command.DisplayName, 200, "نام نقش");
        RequireLabel(command.Description, 1000, "توضیح نقش");
        RequireLabel(command.Evidence, 500, "شاهد تعریف نقش");
        RequireLabel(command.Reason, 1000, "دلیل تغییر");
        RequireLabel(actor, 200, "شناسهٔ عامل");
        var status = (command.Status ?? RoleActive).Trim().ToLowerInvariant();
        if (status is not (RoleActive or "draft" or "retired")) throw new ArgumentException("وضعیت نقش معتبر نیست.");
        var permissions = IgaRoleNaming.NormalizePermissions(command.Permissions);
        var roleKey = IgaRoleNaming.RoleKey(appKey, slug);
        return db.Transaction(() =>
        {
            if (db.Read<IgaApplication>("iga.application", appKey) is null) throw new KeyNotFoundException("برنامه پیدا نشد.");
            var existing = db.Read<IgaRole>("iga.role", roleKey);
            var now = clock.GetUtcNow();
            var role = new IgaRole(roleKey, appKey, slug, string.IsNullOrWhiteSpace(command.SourceRoleKey) ? slug : command.SourceRoleKey.Trim(), command.DisplayName.Trim(), command.Description.Trim(), permissions, "organization", status, existing is null ? 1 : existing.Version + 1, command.Evidence.Trim(), now);
            db.Put("iga.role", role.RoleKey, role);
            Audit(actor, "role.saved", $"نقش «{role.DisplayName}» با کلید {role.RoleKey} {(existing is null ? "تعریف" : "به‌روزرسانی")} شد (نسخهٔ {role.Version}).", null, null, role.Evidence, SourceRuntime, now);
            return role;
        });
    }

    public IgaSeatView CreateSeat(Guid tenantId, CreateIgaSeat command, string actor)
    {
        RequireLabel(command.Name, 200, "نام سیت");
        RequireLabel(command.Code, 80, "کد سیت");
        RequireLabel(command.Reason, 1000, "دلیل تغییر");
        RequireLabel(actor, 200, "شناسهٔ عامل");
        if (command.Capacity is < 1 or > 10000) throw new ArgumentException("ظرفیت سیت باید بین ۱ تا ۱۰۰۰۰ باشد.");
        var code = command.Code.Trim();
        return db.Transaction(() =>
        {
            var now = clock.GetUtcNow();
            var tenant = RequireTenant(tenantId);
            var state = organization.Read(tenantId);
            if (!state.Units.Any(x => x.Id == command.UnitId && x.Active)) throw new ArgumentException("واحد سازمانی انتخاب‌شده معتبر یا فعال نیست.");
            if (state.Positions.Any(x => x.Active && x.Code.Equals(code, StringComparison.OrdinalIgnoreCase))) throw new InvalidOperationException("سیتی با این کد در همین سازمان وجود دارد.");
            var updated = organization.Execute(tenantId, new OrgCommand(state.Revision, "position.save", null, command.Name.Trim(), code, null, null, command.UnitId, command.Capacity, null, null, null, null, command.Reason.Trim()), actor);
            var position = updated.Positions.Single(x => x.Code.Equals(code, StringComparison.OrdinalIgnoreCase));
            Audit(actor, "seat.created", $"سیت «{position.Name}» با کد {position.Code} در سازمان «{tenant.DisplayName}» ساخته شد.", null, tenantId, command.Reason.Trim(), SourceRuntime, now);
            return new IgaSeatView(position.Id, position.UnitId, updated.Units.Single(x => x.Id == position.UnitId).Name, position.Name, position.Code, position.Capacity, position.Active, [], []);
        });
    }

    public IgaSeatBinding BindSeatRole(Guid tenantId, Guid positionId, BindSeatRole command, string actor)
    {
        var appKey = NormalizeAppKey(command.AppKey);
        var roleKey = (command.RoleKey ?? "").Trim();
        var scope = NormalizeScope(command.Scope);
        RequireLabel(command.Reason, 1000, "دلیل تغییر");
        RequireLabel(actor, 200, "شناسهٔ عامل");
        return db.Transaction(() =>
        {
            var now = clock.GetUtcNow();
            var tenant = RequireTenant(tenantId);
            var state = organization.Read(tenantId);
            var position = state.Positions.SingleOrDefault(x => x.Id == positionId && x.Active) ?? throw new KeyNotFoundException("سیت انتخاب‌شده پیدا نشد یا بایگانی شده است.");
            var app = RequireApp(appKey);
            var role = RequireRole(roleKey, appKey);
            if (role.Status != RoleActive) throw new InvalidOperationException("فقط نقش فعال را می‌توان به سیت متصل کرد.");
            ValidateWindow(command.ValidFrom, command.ValidTo, now);
            if (db.All<IgaSeatBinding>("iga.seat-binding").Any(x => x.TenantId == tenantId && x.PositionId == positionId && x.RoleKey == roleKey && x.Status == RoleActive))
                throw new InvalidOperationException("این نقش از قبل به همین سیت متصل است.");
            var binding = new IgaSeatBinding(Guid.NewGuid().ToString("N"), tenantId, positionId, app.Key, role.RoleKey, scope, RoleActive, command.ValidFrom, command.ValidTo, actor, command.Reason.Trim(), now);
            db.Put("iga.seat-binding", binding.Id, binding);
            Audit(actor, "seat.binding.created", $"نقش «{role.DisplayName}» ({role.RoleKey}) به سیت «{position.Name}» در سازمان «{tenant.DisplayName}» متصل شد.", null, tenantId, role.Evidence, SourceRuntime, now);
            return binding;
        });
    }

    public IgaSeatBinding RevokeSeatBinding(Guid tenantId, string bindingId, string actor, string reason)
    {
        RequireLabel(reason, 1000, "دلیل تغییر");
        RequireLabel(actor, 200, "شناسهٔ عامل");
        return db.Transaction(() =>
        {
            var now = clock.GetUtcNow();
            var tenant = RequireTenant(tenantId);
            var binding = db.Read<IgaSeatBinding>("iga.seat-binding", bindingId) ?? throw new KeyNotFoundException("اتصال نقش به سیت پیدا نشد.");
            if (binding.TenantId != tenantId) throw new KeyNotFoundException("اتصال نقش به سیت پیدا نشد.");
            if (binding.Status != RoleActive) throw new InvalidOperationException("این اتصال قبلاً لغو شده است.");
            var updated = binding with { Status = "revoked", ValidTo = binding.ValidTo.HasValue && binding.ValidTo < now ? binding.ValidTo : now };
            db.Put("iga.seat-binding", updated.Id, updated);
            Audit(actor, "seat.binding.revoked", $"اتصال نقش {binding.RoleKey} از سیت برداشته شد؛ دسترسی مشتق‌شده در ارزیابی بعدی حذف می‌شود.", null, tenantId, reason.Trim(), SourceRuntime, now);
            return updated;
        });
    }

    public Guid AssignSeat(Guid tenantId, Guid positionId, string subject, DateTimeOffset? from, DateTimeOffset? to, string reason, string actor)
    {
        RequireLabel(reason, 1000, "دلیل تغییر");
        RequireLabel(actor, 200, "شناسهٔ عامل");
        return db.Transaction(() =>
        {
            var now = clock.GetUtcNow();
            var tenant = RequireTenant(tenantId);
            var identity = RequireActiveIdentity(subject);
            EnsureMembership(tenant, identity, actor, "IGA: عضویت هنگام انتصاب در سیت سازمانی");
            var start = from ?? now;
            ValidateWindow(start, to, now);
            var state = organization.Read(tenantId);
            if (!state.Positions.Any(x => x.Id == positionId && x.Active)) throw new KeyNotFoundException("سیت انتخاب‌شده پیدا نشد یا بایگانی شده است.");
            var updated = organization.Execute(tenantId, new OrgCommand(state.Revision, "appointment.add", null, null, null, null, null, null, 1, positionId, identity.Subject, start, to, reason.Trim()), actor);
            var appointment = updated.Appointments.SingleOrDefault(x => x.PositionId == positionId && x.Subject == identity.Subject && x.From == start && x.To == to)
                ?? throw new InvalidOperationException("انتصاب ساخته شد اما در وضعیت سازمان یافت نشد.");
            Audit(actor, "seat.assigned", $"«{identity.DisplayName}» در سیت «{updated.Positions.Single(x => x.Id == positionId).Name}» سازمان «{tenant.DisplayName}» منصوب شد؛ نقش‌های سیت به‌صورت خودکار محاسبه می‌شوند.", identity.Subject, tenantId, reason.Trim(), SourceRuntime, now);
            return appointment.Id;
        });
    }

    public void EndSeat(Guid tenantId, Guid appointmentId, DateTimeOffset? to, string reason, string actor)
    {
        RequireLabel(reason, 1000, "دلیل تغییر");
        RequireLabel(actor, 200, "شناسهٔ عامل");
        db.Transaction(() =>
        {
            var now = clock.GetUtcNow();
            var tenant = RequireTenant(tenantId);
            var state = organization.Read(tenantId);
            var appointment = state.Appointments.SingleOrDefault(x => x.Id == appointmentId) ?? throw new KeyNotFoundException("انتصاب پیدا نشد.");
            if (appointment.To.HasValue) throw new InvalidOperationException("این انتصاب قبلاً پایان یافته است.");
            var end = to ?? now;
            if (end <= appointment.From) throw new ArgumentException("زمان پایان انتصاب باید بعد از شروع آن باشد.");
            var updated = organization.Execute(tenantId, new OrgCommand(state.Revision, "appointment.end", null, null, null, null, null, null, 1, null, null, null, end, reason.Trim()) with { Id = appointmentId }, actor);
            if (!updated.Appointments.Any(x => x.Id == appointmentId && x.To == end)) throw new InvalidOperationException("انتصاب پایان یافت اما وضعیت تازه تأیید نشد.");
            var identity = db.Read<IgaIdentity>("iga.identity", appointment.Subject);
            Audit(actor, "seat.assignment.ended", $"انتصاب «{identity?.DisplayName ?? appointment.Subject}» در سازمان «{tenant.DisplayName}» پایان یافت؛ نقش‌های مشتق‌شده از این سیت دیگر محاسبه نمی‌شوند.", appointment.Subject, tenantId, reason.Trim(), SourceRuntime, now);
            return true;
        });
    }

    public IgaDirectAssignment[] AssignDirect(DirectAssignCommand command, string actor, Guid[]? allowedTenants = null)
    {
        var appKey = NormalizeAppKey(command.AppKey);
        var roleKeys = (command.RoleKeys ?? []).Select(x => x.Trim()).Where(x => x.Length > 0).Distinct(StringComparer.Ordinal).ToArray();
        if (roleKeys.Length == 0) throw new ArgumentException("حداقل یک نقش از برنامهٔ انتخاب‌شده را انتخاب کنید.");
        if (roleKeys.Length > 50) throw new ArgumentException("تعداد نقش‌های انتخابی بیش از حد مجاز است.");
        RequireLabel(command.Reason, 1000, "دلیل تغییر");
        RequireLabel(actor, 200, "شناسهٔ عامل");
        if (allowedTenants is not null && !allowedTenants.Contains(command.TenantId)) throw new UnauthorizedAccessException("اجازهٔ تخصیص دسترسی در این سازمان را ندارید.");
        return db.Transaction(() =>
        {
            var now = clock.GetUtcNow();
            var tenant = RequireTenant(command.TenantId);
            return AssignDirectCore(tenant, command.Subject, appKey, roleKeys, command.ValidFrom, command.ValidTo, command.Reason, actor, now);
        });
    }

    private IgaDirectAssignment[] AssignDirectCore(Tenant tenant, string subject, string appKey, string[] roleKeys, DateTimeOffset? validFrom, DateTimeOffset? validTo, string reason, string actor, DateTimeOffset now)
    {
        var identity = RequireActiveIdentity(subject);
        RequireApp(appKey);
        foreach (var roleKey in roleKeys) RequireRole(roleKey, appKey);
        var start = validFrom ?? now;
        ValidateWindow(start, validTo, now);
        EnsureMembership(tenant, identity, actor, "IGA: عضویت هنگام تخصیص مستقیم نقش");
        var existing = db.All<IgaDirectAssignment>("iga.direct");
        if (existing.Any(x => x.TenantId == tenant.Id && x.Subject == identity.Subject && x.AppKey == appKey && x.Status == RoleActive && roleKeys.Contains(x.RoleKey, StringComparer.Ordinal) && InWindow(x.ValidFrom, x.ValidTo, now)))
            throw new InvalidOperationException("برخی از نقش‌های انتخاب‌شده از قبل به‌صورت مستقیم به این کاربر در همین سازمان تخصیص یافته‌اند.");
        var created = new List<IgaDirectAssignment>();
        foreach (var roleKey in roleKeys)
        {
            var role = RequireRole(roleKey, appKey);
            if (role.Status != RoleActive) throw new InvalidOperationException($"نقش {role.RoleKey} فعال نیست و قابل تخصیص نیست.");
            var assignment = new IgaDirectAssignment(Guid.NewGuid().ToString("N"), tenant.Id, identity.Subject, appKey, roleKey, ScopeOrganization, RoleActive, start, validTo, actor, reason.Trim(), now);
            db.Put("iga.direct", assignment.Id, assignment);
            created.Add(assignment);
            Audit(actor, "direct.assigned", $"نقش «{role.DisplayName}» ({role.RoleKey}) به‌صورت مستقیم به «{identity.DisplayName}» در سازمان «{tenant.DisplayName}» تخصیص یافت.", identity.Subject, tenant.Id, role.Evidence, SourceRuntime, now);
        }
        return [.. created];
    }

    public IgaDirectAssignment RevokeDirect(string id, string actor, string reason, Guid[]? allowedTenants = null)
    {
        RequireLabel(reason, 1000, "دلیل تغییر");
        RequireLabel(actor, 200, "شناسهٔ عامل");
        return db.Transaction(() =>
        {
            var now = clock.GetUtcNow();
            var assignment = db.Read<IgaDirectAssignment>("iga.direct", id) ?? throw new KeyNotFoundException("تخصیص مستقیم پیدا نشد.");
            if (allowedTenants is not null && !allowedTenants.Contains(assignment.TenantId)) throw new UnauthorizedAccessException("اجازهٔ تغییر تخصیص در این سازمان را ندارید.");
            if (assignment.Status != RoleActive) throw new InvalidOperationException("این تخصیص قبلاً لغو شده است.");
            var updated = assignment with { Status = "revoked", ValidTo = assignment.ValidTo.HasValue && assignment.ValidTo < now ? assignment.ValidTo : now };
            db.Put("iga.direct", updated.Id, updated);
            Audit(actor, "direct.revoked", $"تخصیص مستقیم {assignment.RoleKey} از کاربر {assignment.Subject} در سازمان {assignment.TenantId} لغو شد.", assignment.Subject, assignment.TenantId, reason.Trim(), SourceRuntime, now);
            return updated;
        });
    }

    // ------------------------------------------------------------------ read models and decisions

    /// <summary>
    /// Resolves the caller's IGA capabilities from the same effective access used by the data plane.
    /// A seat-derived access.role-admin/identity-admin/auditor role therefore works without a parallel legacy grant.
    /// </summary>
    public IgaCallerAccess GetCallerAccess(ClaimsPrincipal? user)
    {
        if (user?.Identity?.IsAuthenticated != true) return IgaCallerAccess.None;
        string subject;
        try { subject = IgaAuthorization.Subject(user); }
        catch (UnauthorizedAccessException) { return IgaCallerAccess.None; }
        var now = clock.GetUtcNow();
        var contexts = BuildContexts(null, true, now);
        var apps = db.All<IgaApplication>("iga.application").ToDictionary(x => x.Key, StringComparer.OrdinalIgnoreCase);
        var roles = db.All<IgaRole>("iga.role").ToDictionary(x => x.RoleKey, StringComparer.Ordinal);
        var perTenant = EffectiveFor(subject, contexts, apps, roles, now)
            // Capability resolution stays authoritative to IGA seats/direct grants; studio assignments only grant product access.
            .Where(x => x.Source != SourceRbac)
            .Where(x => x.AppKey.Equals("access", StringComparison.OrdinalIgnoreCase))
            .GroupBy(x => x.TenantId)
            .ToDictionary(group => group.Key, group => group.SelectMany(x => x.Permissions).ToHashSet(StringComparer.OrdinalIgnoreCase));
        var effectivePlatformAdmin = IgaAuthorization.IsAdmin(user) || perTenant.Values.Any(x => x.Contains("access.apps.manage"));
        var visible = new List<Guid>();
        var identityTenants = new List<Guid>();
        var assignmentTenants = new List<Guid>();
        foreach (var ctx in contexts)
        {
            var tenantId = ctx.Tenant.Id;
            if (effectivePlatformAdmin)
            {
                visible.Add(tenantId); identityTenants.Add(tenantId); assignmentTenants.Add(tenantId);
                continue;
            }
            perTenant.TryGetValue(tenantId, out var permissions);
            permissions ??= [];
            var legacyManager = IgaAuthorization.CanManageTenant(user, tenantId);
            if (permissions.Count > 0 || legacyManager) visible.Add(tenantId);
            if (permissions.Contains("access.identities.manage")) identityTenants.Add(tenantId);
            if (permissions.Contains("access.assignments.manage") || legacyManager) assignmentTenants.Add(tenantId);
        }
        var canManageRoles = effectivePlatformAdmin || perTenant.Values.Any(x => x.Contains("access.roles.manage"));
        var canManageSso = effectivePlatformAdmin || identityTenants.Count > 0;
        return new IgaCallerAccess(effectivePlatformAdmin, effectivePlatformAdmin || visible.Count > 0, canManageRoles, effectivePlatformAdmin || identityTenants.Count > 0, canManageSso,
            [.. visible], [.. identityTenants], [.. assignmentTenants]);
    }

    public IgaOverview Overview(Guid[]? allowedTenants = null, bool isAdmin = true, IgaCallerAccess? callerAccess = null)
    {
        var now = clock.GetUtcNow();
        var contexts = BuildContexts(allowedTenants, isAdmin, now);
        var visibleTenantIds = contexts.Select(x => x.Tenant.Id).ToHashSet();
        // Non-platform managers see only identities that belong to one of their permitted organizations.
        var identityRecords = db.All<IgaIdentity>("iga.identity")
            .Where(x => isAdmin || contexts.Any(ctx => ctx.AllMembers.Contains(x.Subject)))
            .OrderBy(x => x.DisplayName).ToArray();
        var appRecords = db.All<IgaApplication>("iga.application").OrderBy(x => x.DisplayName).ToArray();
        var roleRecords = db.All<IgaRole>("iga.role").OrderBy(x => x.AppKey).ThenBy(x => x.DisplayName).ToArray();
        var directRecords = db.All<IgaDirectAssignment>("iga.direct").OrderByDescending(x => x.CreatedAt).ToArray();
        var bindingRecords = db.All<IgaSeatBinding>("iga.seat-binding").OrderByDescending(x => x.CreatedAt).ToArray();
        var appViews = appRecords.Select(app => new IgaApplicationView(app.Key, app.DisplayName, app.Category, app.SsoClientId, app.CanonicalUrl, app.SsoMode, app.SsoStatus, app.SsoEvidence, app.Color, app.Center, app.Active, app.Source,
            roleRecords.Count(x => x.AppKey == app.Key), roleRecords.Count(x => x.AppKey == app.Key && x.Status == RoleActive),
            bindingRecords.Count(x => x.AppKey == app.Key && x.Status == RoleActive), app.SsoStatus == "enforced" ? "sso-enforced" : "migration-required")).ToArray();
        var roleViews = roleRecords.Select(role => new IgaRoleView(role.RoleKey, role.AppKey, appRecords.FirstOrDefault(x => x.Key == role.AppKey)?.DisplayName ?? role.AppKey, role.Slug, role.SourceRoleKey, role.DisplayName, role.Description, role.Permissions, role.Scope, role.Status, role.Version, role.Evidence, role.UpdatedAt)).ToArray();
        var bindingViews = bindingRecords.Where(x => visibleTenantIds.Contains(x.TenantId)).Select(x => ToView(x, appRecords, roleRecords)).ToArray();
        var directVisible = directRecords.Where(x => visibleTenantIds.Contains(x.TenantId)).ToArray();
        var organizationViews = contexts.Select(ctx => BuildOrganizationView(ctx, bindingRecords, appRecords, roleRecords, now)).ToArray();
        var appByKey = appRecords.ToDictionary(x => x.Key, StringComparer.OrdinalIgnoreCase);
        var roleByKey = roleRecords.ToDictionary(x => x.RoleKey, StringComparer.Ordinal);
        var identityViews = identityRecords.Select(identity =>
        {
            var grants = EffectiveFor(identity.Subject, contexts, appByKey, roleByKey, now);
            var orgs = new List<IgaIdentityOrgView>();
            foreach (var ctx in contexts)
            {
                var member = ctx.ActiveMembers.Contains(identity.Subject);
                var seats = ctx.State.Positions.Where(p => ctx.State.Appointments.Any(a => a.PositionId == p.Id && a.Subject == identity.Subject && IsActive(a, now))).Select(p => p.Name).ToArray();
                if (!member && seats.Length == 0) continue;
                var roleCount = grants.Where(g => g.TenantId == ctx.Tenant.Id).Select(g => g.RoleKey).Distinct(StringComparer.Ordinal).Count();
                orgs.Add(new IgaIdentityOrgView(ctx.Tenant.Id, ctx.Tenant.DisplayName, member, seats, roleCount));
            }
            var seatCount = contexts.Sum(ctx => ctx.State.Appointments.Count(a => a.Subject == identity.Subject && IsActive(a, now)));
            var directs = directVisible.Where(x => x.Subject == identity.Subject).ToArray();
            return new IgaIdentityView(identity.Subject, identity.Username, identity.DisplayName, identity.Email, identity.Status, identity.Directory, identity.Mfa, identity.CreatedAt, [.. orgs], grants, directs, seatCount, orgs.Count, identity.Source);
        }).ToArray();
        var activeGrants = identityViews.SelectMany(x => x.EffectiveGrants).ToArray();
        var audit = db.All<IgaAuditEvent>("iga.audit")
            .Where(x => isAdmin || x.TenantId.HasValue && visibleTenantIds.Contains(x.TenantId.Value))
            .OrderByDescending(x => x.At).Take(200).ToArray();
        var logins = db.All<IgaLoginEvent>("iga.login")
            .Where(x => isAdmin || visibleTenantIds.Contains(x.TenantId))
            .OrderByDescending(x => x.At).Take(80).ToArray();
        var stats = new IgaStats(
            appRecords.Length, appRecords.Count(x => x.SsoStatus == "enforced"), appRecords.Count(x => x.SsoStatus != "enforced"),
            roleRecords.Length, roleRecords.Count(x => x.Status == RoleActive),
            identityRecords.Length, identityRecords.Count(x => x.Status == "active"),
            contexts.Count, contexts.Sum(x => x.State.Positions.Length), contexts.Sum(x => x.State.Appointments.Count(a => IsActive(a, now))),
            bindingRecords.Count(x => x.Status == RoleActive && visibleTenantIds.Contains(x.TenantId)), directVisible.Count(x => x.Status == RoleActive),
            activeGrants.Count(x => x.Source == "seat"), activeGrants.Count(x => x.Source == "direct"),
            identityViews.Count(x => x.OrganizationCount > 1), identityViews.Count(x => x.SeatCount > 1),
            audit.Length, logins.Length, activeGrants.Count(x => x.Source == SourceRbac));
        var visible = contexts.Select(x => x.Tenant.Id).ToArray();
        var resolvedAccess = callerAccess ?? new IgaCallerAccess(isAdmin, isAdmin, isAdmin, isAdmin, isAdmin, visible, visible, visible);
        var subjectCandidates = new Dictionary<string, (string DisplayName, string? Username, string? Email, string Status, string Directory, bool HasIdentity, HashSet<Guid> Tenants)>(StringComparer.Ordinal);
        foreach (var identity in identityRecords)
            subjectCandidates[identity.Subject] = (identity.DisplayName, identity.Username, identity.Email, identity.Status,
                identity.Directory, true, new HashSet<Guid>());
        foreach (var ctx in contexts)
        {
            foreach (var member in access.GetUsers(ctx.Tenant.Id).Where(x => x.IsActive))
            {
                if (!subjectCandidates.TryGetValue(member.KeycloakSubject, out var candidate))
                {
                    candidate = (member.DisplayName ?? member.KeycloakSubject, null, null, "active", "tenant-membership", false, new HashSet<Guid>());
                    subjectCandidates[member.KeycloakSubject] = candidate;
                }
                candidate.Tenants.Add(ctx.Tenant.Id);
            }
        }
        var subjects = subjectCandidates.OrderBy(x => x.Value.DisplayName).Select(x => new IgaSubjectView(x.Key,
            x.Value.Username ?? x.Key, x.Value.DisplayName, x.Value.Email ?? "", x.Value.Status, x.Value.Directory,
            x.Value.HasIdentity ? "iga-identity" : "tenant-membership", [.. x.Value.Tenants.OrderBy(id => id)], x.Value.HasIdentity)).ToArray();
        return new IgaOverview(now.ToString("O"), directory.Info, IgaRoleNaming.Pattern, visible, organizationViews, identityViews, appViews, roleViews, bindingViews, directVisible, audit, logins, stats, [.. IdentityFabricSeed.EvidenceSources], db.Read<IgaSeedMarker>("iga.meta", "seed") is not null, resolvedAccess, subjects);
    }

    public IgaDecisionResult Decide(IgaDecisionRequest request, Guid[]? allowedTenants = null, bool isAdmin = true)
    {
        var now = clock.GetUtcNow();
        var subject = (request.Subject ?? "").Trim();
        var appKey = NormalizeAppKey(request.AppKey);
        var permission = string.IsNullOrWhiteSpace(request.Permission) ? null : request.Permission.Trim();
        IgaDecisionResult Deny(string reason, string explanation) => new("Deny", reason, explanation, now, true, [], []);
        var identity = db.Read<IgaIdentity>("iga.identity", subject);
        var contexts = BuildContexts(allowedTenants, isAdmin, now);
        if (identity is null && !contexts.Any(x => x.ActiveMembers.Contains(subject)))
            return Deny("identity-not-found", "هویت با این شناسه در فابریک هویت تعریف نشده و عضو فعالی از سازمان‌های مجاز نیست.");
        if (identity is not null && identity.Status != "active") return Deny("identity-inactive", "هویت غیرفعال است و هیچ دسترسی‌ای دریافت نمی‌کند.");
        var app = db.Read<IgaApplication>("iga.application", appKey);
        if (app is null) return Deny("application-not-found", "برنامه در کاتالوگ IGA ثبت نشده است.");
        if (!app.Active) return Deny("application-inactive", "برنامه غیرفعال است.");
        if (app.SsoMode != "oidc-pkce" || app.SsoStatus != "enforced") return Deny("sso-migration-required", "این برنامه هنوز به SSO مرکزی متصل نشده است؛ طبق الزام IGA ورود و صدور دسترسی فقط از طریق SSO مجاز است و تا تکمیل مهاجرت، تصمیم منع است.");
        if (request.TenantId.HasValue)
        {
            if (!contexts.Any(x => x.Tenant.Id == request.TenantId.Value)) return Deny("organization-not-allowed", "سازمان انتخاب‌شده در دسترس این ارزیابی نیست.");
            contexts = contexts.Where(x => x.Tenant.Id == request.TenantId.Value).ToList();
        }
        if (!contexts.Any(x => x.ActiveMembers.Contains(subject))) return Deny("no-active-organization", "عضویت فعالی برای این هویت در سازمان‌های مرتبط پیدا نشد.");
        var apps = db.All<IgaApplication>("iga.application").ToDictionary(x => x.Key, StringComparer.OrdinalIgnoreCase);
        var roles = db.All<IgaRole>("iga.role").ToDictionary(x => x.RoleKey, StringComparer.Ordinal);
        var grantsForApp = EffectiveFor(subject, contexts, apps, roles, now).Where(x => x.AppKey == appKey).ToArray();
        if (grantsForApp.Length == 0) return Deny("no-role-assignment", "هیچ نقش فعالی از سیت سازمانی یا تخصیص مستقیم برای این برنامه یافت نشد.");
        var matched = permission is null ? grantsForApp : grantsForApp.Where(x => x.Permissions.Contains(permission, StringComparer.OrdinalIgnoreCase)).ToArray();
        if (matched.Length == 0) return Deny("permission-not-granted", $"نقش‌های فعال این کاربر مجوز «{permission}» را در برنامهٔ «{app.DisplayName}» پوشش نمی‌دهند.");
        var orgs = string.Join("، ", matched.Select(x => x.TenantName).Distinct());
        return new IgaDecisionResult("Permit", "permitted", $"یک یا چند نقش فعال از سیت یا تخصیص مستقیم این درخواست را پوشش می‌دهد ({matched.Length} منبع در {orgs}). این پاسخ شبیه‌سازی PDP است و مجوز را در محصول مقصد اجرا نمی‌کند.", now, true, matched, ["audit"]);
    }

    private List<IgaContext> BuildContexts(Guid[]? allowedTenants, bool isAdmin, DateTimeOffset now)
    {
        var result = new List<IgaContext>();
        foreach (var tenant in access.GetTenants().Where(x => x.IsActive).OrderBy(x => x.DisplayName))
        {
            if (!isAdmin && (allowedTenants is null || !allowedTenants.Contains(tenant.Id))) continue;
            OrgState state;
            try { state = organization.Read(tenant.Id); }
            catch (UnauthorizedAccessException) { state = new OrgState(tenant.Id, 0, [], [], [], []); }
            var members = access.GetUsers(tenant.Id);
            var activeMembers = members.Where(x => x.IsActive).Select(x => x.KeycloakSubject).ToHashSet(StringComparer.Ordinal);
            var allMembers = members.Select(x => x.KeycloakSubject).ToHashSet(StringComparer.Ordinal);
            result.Add(new IgaContext(tenant, state, activeMembers, allMembers));
        }
        return result;
    }

    private IgaEffectiveGrant[] EffectiveFor(string subject, IReadOnlyList<IgaContext> contexts, Dictionary<string, IgaApplication> apps, Dictionary<string, IgaRole> roles, DateTimeOffset now)
    {
        var result = new List<IgaEffectiveGrant>();
        var directRecords = db.All<IgaDirectAssignment>("iga.direct").Where(x => x.Subject == subject && x.Status == RoleActive && InWindow(x.ValidFrom, x.ValidTo, now)).ToArray();
        var bindingRecords = db.All<IgaSeatBinding>("iga.seat-binding").Where(x => x.Status == RoleActive && InWindow(x.ValidFrom, x.ValidTo, now)).ToArray();
        var studioRecords = db.All<RbacAssignment>(RbacEntitlements.AssignmentKind).Where(x => x.Subject == subject
            && x.Status == RbacRules.Active && InWindow(x.ValidFrom, x.ValidTo, now)).ToArray();
        RbacRole[] studioRoles = studioRecords.Length == 0 ? [] : db.All<RbacRole>(RbacEntitlements.RoleKind);
        foreach (var ctx in contexts)
        {
            if (!ctx.ActiveMembers.Contains(subject)) continue;
            var positions = ctx.State.Positions.ToDictionary(x => x.Id);
            var units = ctx.State.Units.ToDictionary(x => x.Id);
            foreach (var direct in directRecords.Where(x => x.TenantId == ctx.Tenant.Id))
            {
                if (!roles.TryGetValue(direct.RoleKey, out var role) || role.Status != RoleActive || !apps.TryGetValue(role.AppKey, out var app) || !app.Active) continue;
                result.Add(Grant(ctx.Tenant, app, role, "direct", direct.Id, null, null, null, direct.Scope, direct.ValidFrom, direct.ValidTo));
            }
            // Seat-derived grants are computed live: active appointment + active seat + active binding + active role/app.
            foreach (var appointment in ctx.State.Appointments.Where(x => x.Subject == subject && IsActive(x, now)))
            {
                if (!positions.TryGetValue(appointment.PositionId, out var position) || !position.Active) continue;
                foreach (var binding in bindingRecords.Where(x => x.TenantId == ctx.Tenant.Id && x.PositionId == position.Id))
                {
                    if (!roles.TryGetValue(binding.RoleKey, out var role) || role.Status != RoleActive || !apps.TryGetValue(role.AppKey, out var app) || !app.Active) continue;
                    var from = binding.ValidFrom.HasValue && binding.ValidFrom > appointment.From ? binding.ValidFrom.Value : appointment.From;
                    DateTimeOffset? to = appointment.To;
                    if (binding.ValidTo.HasValue && (!to.HasValue || binding.ValidTo < to)) to = binding.ValidTo;
                    result.Add(Grant(ctx.Tenant, app, role, "seat", binding.Id, position.Id, position.Name, units.GetValueOrDefault(position.UnitId)?.Name, binding.Scope, from, to));
                }
            }
            // RBAC studio assignments are projected into the same effective access used by the data plane.
            foreach (var assignment in studioRecords.Where(x => x.TenantId == ctx.Tenant.Id))
            {
                if (!apps.TryGetValue(assignment.AppKey, out var app) || !app.Active) continue;
                if (!RbacEntitlements.Resolve(db, access, ctx.Tenant.Id, app, now).Entitled) continue;
                IgaRole? role = roles.TryGetValue(assignment.RoleKey, out var catalogRole)
                    && catalogRole.AppKey == app.Key && catalogRole.Status == RoleActive ? catalogRole : null;
                if (role is null)
                {
                    var custom = studioRoles.FirstOrDefault(x => x.TenantId == ctx.Tenant.Id && x.RoleKey == assignment.RoleKey
                        && x.AppKey == app.Key && x.Status == RbacRules.Active);
                    if (custom is null) continue;
                    role = new IgaRole(custom.RoleKey, custom.AppKey, custom.Slug, custom.BasedOn ?? "", custom.DisplayName,
                        custom.Description, custom.Permissions, ScopeOrganization, RoleActive, custom.Version, "استودیوی RBAC", custom.UpdatedAt);
                }
                result.Add(Grant(ctx.Tenant, app, role, SourceRbac, assignment.Id, null, null, null,
                    ScopeOrganization, assignment.ValidFrom, assignment.ValidTo));
            }
        }
        return [.. result.OrderBy(x => x.AppName).ThenBy(x => x.RoleName).ThenBy(x => x.TenantName)];
    }

    private static IgaEffectiveGrant Grant(Tenant tenant, IgaApplication app, IgaRole role, string source, string sourceId, Guid? seatId, string? seatName, string? unitName, string scope, DateTimeOffset validFrom, DateTimeOffset? validTo)
        => new(tenant.Id, tenant.DisplayName, app.Key, app.DisplayName, role.RoleKey, role.DisplayName, source, sourceId, seatId, seatName, unitName, scope, role.Permissions,
            validFrom, validTo, app.SsoStatus, app.SsoMode == "oidc-pkce" && app.SsoStatus == "enforced");

    private IgaOrganizationView BuildOrganizationView(IgaContext ctx, IgaSeatBinding[] bindings, IgaApplication[] apps, IgaRole[] roles, DateTimeOffset now)
    {
        var activeUnits = ctx.State.Units.Where(x => x.Active).ToArray();
        var activeUnitIds = activeUnits.Select(x => x.Id).ToHashSet();
        IgaUnitView Build(Guid unitId)
        {
            var unit = activeUnits.Single(x => x.Id == unitId);
            var seats = ctx.State.Positions.Where(x => x.Active && x.UnitId == unit.Id).OrderBy(x => x.Code).Select(position =>
            {
                var positionBindings = bindings.Where(x => x.TenantId == ctx.Tenant.Id && x.PositionId == position.Id && x.Status == RoleActive)
                    .Select(x => ToView(x, apps, roles)).ToArray();
                var occupants = ctx.State.Appointments.Where(x => x.PositionId == position.Id && (!x.To.HasValue || x.To > now)).OrderByDescending(x => IsActive(x, now)).ThenBy(x => x.From)
                    .Select(x => new IgaSeatOccupant(x.Id, x.Subject, db.Read<IgaIdentity>("iga.identity", x.Subject)?.DisplayName ?? x.Subject, x.From, x.To, IsActive(x, now))).ToArray();
                return new IgaSeatView(position.Id, position.UnitId, unit.Name, position.Name, position.Code, position.Capacity, position.Active, positionBindings, occupants);
            }).ToArray();
            var children = activeUnits.Where(x => x.ParentId == unit.Id).OrderBy(x => x.Code).Select(x => Build(x.Id)).ToArray();
            return new IgaUnitView(unit.Id, unit.Name, unit.Code, unit.ParentId, unit.Kind, unit.Active, seats, children);
        }
        var roots = activeUnits.Where(x => !x.ParentId.HasValue || !activeUnitIds.Contains(x.ParentId.Value)).OrderBy(x => x.Code).Select(x => Build(x.Id)).ToArray();
        return new IgaOrganizationView(ctx.Tenant.Id, ctx.Tenant.Key, ctx.Tenant.DisplayName, ctx.State.Revision, roots, ctx.State.Positions.Count(x => x.Active), ctx.State.Appointments.Count(x => IsActive(x, now)), IdentityFabricSeed.ChartSourceNote);
    }

    private static IgaSeatBindingView ToView(IgaSeatBinding binding, IgaApplication[] apps, IgaRole[] roles)
        => new(binding.Id, binding.TenantId, binding.PositionId, binding.AppKey, apps.FirstOrDefault(x => x.Key == binding.AppKey)?.DisplayName ?? binding.AppKey,
            binding.RoleKey, roles.FirstOrDefault(x => x.RoleKey == binding.RoleKey)?.DisplayName ?? binding.RoleKey, binding.Scope, binding.Status,
            binding.ValidFrom, binding.ValidTo, binding.Reason, binding.CreatedAt);

    private static bool InWindow(DateTimeOffset? from, DateTimeOffset? to, DateTimeOffset now) => (!from.HasValue || from <= now) && (!to.HasValue || to > now);

    private static bool IsActive(OrgAppointment appointment, DateTimeOffset now) => appointment.From <= now && (!appointment.To.HasValue || now < appointment.To.Value);

    private static string NormalizeAppKey(string? appKey)
    {
        var value = (appKey ?? "").Trim().ToLowerInvariant();
        if (!IgaRoleNaming.IsValidSegment(value)) throw new ArgumentException("کلید برنامه معتبر نیست.");
        return value;
    }

    private static string NormalizeScope(string? scope)
    {
        var value = string.IsNullOrWhiteSpace(scope) ? ScopeOrganization : scope.Trim().ToLowerInvariant();
        if (value is not (ScopeOrganization or ScopeUnit)) throw new ArgumentException("دامنهٔ اتصال سیت باید organization یا unit باشد.");
        return value;
    }

    private static void ValidateWindow(DateTimeOffset? from, DateTimeOffset? to, DateTimeOffset now)
    {
        if (to.HasValue && from.HasValue && to <= from) throw new ArgumentException("پایان بازه باید بعد از شروع آن باشد.");
        if (to.HasValue && to <= now) throw new ArgumentException("پایان بازه باید در آینده باشد.");
    }

    private static void RequireLabel(string? value, int max, string label)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Trim().Length > max) throw new ArgumentException($"{label} الزامی است و نباید بیش از {max} نویسه باشد.");
    }

    private Tenant RequireTenant(Guid tenantId) => access.GetTenants().SingleOrDefault(x => x.Id == tenantId && x.IsActive) ?? throw new KeyNotFoundException("سازمان پیدا نشد یا فعال نیست.");

    private IgaIdentity RequireActiveIdentity(string? subject)
    {
        var identity = string.IsNullOrWhiteSpace(subject) ? null : db.Read<IgaIdentity>("iga.identity", subject.Trim());
        if (identity is null) throw new KeyNotFoundException("کاربر در فابریک هویت تعریف نشده است.");
        if (identity.Status != "active") throw new InvalidOperationException("کاربر غیرفعال است.");
        return identity;
    }

    private IgaApplication RequireApp(string appKey)
    {
        var app = db.Read<IgaApplication>("iga.application", appKey) ?? throw new KeyNotFoundException("برنامه پیدا نشد.");
        if (!app.Active) throw new InvalidOperationException("برنامه غیرفعال است.");
        return app;
    }

    private IgaRole RequireRole(string roleKey, string appKey)
    {
        var role = db.Read<IgaRole>("iga.role", roleKey) ?? throw new KeyNotFoundException("نقش پیدا نشد.");
        if (!role.AppKey.Equals(appKey, StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("نقش انتخاب‌شده متعلق به این برنامه نیست.");
        return role;
    }

    private void EnsureMembership(Tenant tenant, IgaIdentity identity, string actor, string reason)
    {
        var existing = access.GetUsers(tenant.Id).SingleOrDefault(x => x.KeycloakSubject == identity.Subject);
        if (existing is { IsActive: true }) return;
        if (existing is null)
        {
            access.AddUser(new AddTenantUserRequest(tenant.Id, identity.Subject, identity.DisplayName));
            return;
        }
        if (access is PersistentAccessManagement persistent)
        {
            persistent.SetMembership(tenant.Id, existing.Id, true, actor, reason);
            return;
        }
        throw new InvalidOperationException("عضویت کاربر در سازمان غیرفعال است و فعال‌سازی خودکار ممکن نیست.");
    }

    private void Audit(string actor, string kind, string summary, string? subject, Guid? tenantId, string evidence, string source, DateTimeOffset at)
    {
        var id = Guid.NewGuid().ToString("N");
        db.Put("iga.audit", id, new IgaAuditEvent(id, at, actor, kind, summary, subject, tenantId, string.IsNullOrWhiteSpace(evidence) ? "—" : evidence, source));
    }

    private sealed record IgaContext(Tenant Tenant, OrgState State, HashSet<string> ActiveMembers, HashSet<string> AllMembers);
}
