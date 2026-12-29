using System.Security.Claims;
using Fanasa.AccessManagement.Web.Application.Access;
using Fanasa.AccessManagement.Web.Application.Tenancy;
using Fanasa.AccessManagement.Web.Domain.Access;
using Fanasa.AccessManagement.Web.IdentityFabric;
using Fanasa.AccessManagement.Web.Organization;
using Fanasa.AccessManagement.Web.Persistence;
using Fanasa.AccessManagement.Web.Platform;
using Fanasa.AccessManagement.Web.Rbac;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;

static class RbacStudioTests
{
    public static void Run(string directory, Action<bool, string> check)
    {
        void Reject<T>(Action action, string label) where T : Exception
        {
            try { action(); }
            catch (T) { check(true, label); return; }
            throw new Exception("Expected rejection: " + label);
        }
        var root = Path.Combine(directory, "rbac-studio"); Directory.CreateDirectory(root);
        var settings = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        { ["Platform:RegistryPath"] = Path.Combine(root, "registry.db") }).Build();
        var catalog = new InMemoryAccessManagement(new PlatformRegistry(settings));
        using var db = new FabricDatabase(Path.Combine(root, "fabric.db"));
        var access = new PersistentAccessManagement(db, catalog);
        var organization = new OrganizationStore(root, access, false, db);
        var now = new DateTimeOffset(2026, 12, 29, 10, 0, 0, TimeSpan.Zero);
        var clock = new RbacClock(now);
        var sso = new SsoDirectory(new HttpClient(), settings);
        var iga = new IgaFabricStore(db, access, organization, clock, sso);
        iga.EnsureCatalog("tester");
        var store = new RbacStudioStore(db, access, iga, clock);
        var tenant = access.CreateTenant("entekhab-group", "گروه انتخاب").Id;
        var other = access.CreateTenant("entekhab-snowa", "اسنوا").Id;
        access.AddUser(new AddTenantUserRequest(tenant, "alice", "علی حسینی"));
        access.AddUser(new AddTenantUserRequest(tenant, "bob", "بابک کریمی"));
        access.AddUser(new AddTenantUserRequest(other, "carol", "کارول"));
        var admin = new ClaimsPrincipal(new ClaimsIdentity([
            new("sub", "platform-admin"), new("permission", "platform.admin")], "test"));
        var manager = new ClaimsPrincipal(new ClaimsIdentity([
            new("sub", "alice"), new("tenant_id", tenant.ToString()), new("permission", "tenancy.manage")], "test"));
        var observer = new ClaimsPrincipal(new ClaimsIdentity([new("sub", "nobody")], "test"));

        var initial = store.View(admin, tenant);
        check(initial.Products.Length == 9 && initial.Products.All(x => x.Entitlement == RbacRules.EntitledNone), "RBAC studio exposes the nine-app catalogue without implicit tenant entitlements");
        check(initial.Roles.Length >= 54 && initial.Roles.All(x => x.Origin == RbacRules.OriginCatalog), "global IGA role catalogue is visible read-only inside a tenant");
        check(initial.Capabilities.CanEdit && initial.Tenants.Any(x => x.Id == tenant && x.Selected), "platform admin can author RBAC for the selected tenant");
        check(initial.Assignments.Length == 0 && initial.Stats.CustomRoles == 0, "a fresh tenant has no organization roles or assignments");
        Reject<UnauthorizedAccessException>(() => store.View(observer, tenant), "a caller without an effective IGA role cannot read the studio");        Reject<UnauthorizedAccessException>(() => store.View(manager, other), "tenant-scoped caller cannot read another organization");
        check(store.View(manager, tenant).Capabilities.CanEdit && store.View(manager, tenant).Tenants.Single(x => x.Selected).Id == tenant, "legacy tenancy.manage unlocks editing for its own tenant only");

        // A catalog-only deployment has no iga.identity records; decision candidates come from authoritative memberships.
        var candidates = iga.Overview().Subjects ?? [];
        check(candidates.Any(x => x.Subject == "alice" && !x.HasIgaIdentity && x.TenantIds.Contains(tenant)), "catalog-only overview offers tenant members as decision subjects");
        check(candidates.Any(x => x.Subject == "carol" && x.TenantIds.Contains(other)), "decision candidates stay scoped to visible tenants");
        check(iga.Decide(new("bob", "dabir", tenant, null)).Reason == "no-role-assignment", "decision evaluates a membership-only subject instead of identity-not-found");
        check(iga.Decide(new("missing-user", "dabir", tenant, null)).Reason == "identity-not-found", "unknown subject is still denied");

        // Product entitlements are explicit, audited and gated by reason.
        Reject<ArgumentException>(() => store.SetProduct(admin, tenant, new("dabir", true, "x")), "short reason is rejected");
        Reject<KeyNotFoundException>(() => store.SetProduct(admin, tenant, new("unknown-app", true, "دلیل معتبر")), "unknown application is rejected");
        check(store.SetProduct(admin, tenant, new("dabir", true, "قرارداد فعال محصول دبیر")).Status == RbacRules.Active, "product activation is persisted");
        Reject<InvalidOperationException>(() => store.SetProduct(admin, tenant, new("dabir", true, "تکرار وضعیت")), "duplicate activation is rejected");
        check(store.View(admin, tenant).Products.Single(x => x.AppKey == "dabir").Entitled, "activated product is entitled in the tenant view");
        check(store.View(admin, other).Products.All(x => !x.Entitled), "product entitlement is isolated per tenant");
        Reject<UnauthorizedAccessException>(() => store.SetProduct(manager, other, new("dabir", true, "تلاش بین سازمانی")), "tenant manager cannot entitle another organization");

        // Organization roles are versioned, cannot shadow the standard catalogue and need an entitled product.
        Reject<ArgumentException>(() => store.SaveRole(admin, tenant, new(null, "dabir", "Bad_Slug", "نام", "", ["dabir.reports.view"], "active", null, "دلیل معتبر")), "invalid role slug is rejected");
        Reject<ArgumentException>(() => store.SaveRole(admin, tenant, new(null, "dabir", "finance-viewer", "ن", "", [], "active", null, "دلیل معتبر")), "a role without permissions is rejected");
        Reject<InvalidOperationException>(() => store.SaveRole(admin, tenant, new(null, "dabir", "tenant-admin", "بازنویسی", "", ["dabir.workspace.manage"], "active", null, "دلیل معتبر")), "standard catalogue role cannot be shadowed by a tenant role");
        Reject<InvalidOperationException>(() => store.SaveRole(admin, tenant, new(null, "portal", "portal-viewer", "نمای پنجره", "", ["portal.view"], "active", null, "دلیل معتبر")), "role definition requires an entitled product");
        var role = store.SaveRole(admin, tenant, new(null, "dabir", "finance-viewer", "بینندهٔ مالی", "دسترسی خواندنی", ["dabir.reports.view", "dabir.reports.export"], "active", "dabir.tenant-admin", "تعریف نقش مالی سازمان"));
        check(role.RoleKey == "dabir.finance-viewer" && role.Version == 1 && role.BasedOn == "dabir.tenant-admin", "custom role uses app.slug naming, version 1 and records its catalogue template");
        var versioned = store.SaveRole(admin, tenant, new(role.Id, "dabir", "finance-viewer", "بینندهٔ مالی", "دسترسی خواندنی", ["dabir.reports.view"], "draft", null, "کاهش مجوزها"));
        check(versioned.Version == 2 && versioned.Status == RbacRules.Draft && versioned.Permissions.Length == 1, "role edit creates a new version and can move the role to draft");
        Reject<InvalidOperationException>(() => store.SaveRole(admin, tenant, new(role.Id, "portal", "finance-viewer", "جابهجایی", "", ["portal.view"], "active", null, "تلاش تغییر برنامه")), "role tenant/app/slug identity is immutable");
        check(store.View(admin, other).Roles.All(x => x.Origin == RbacRules.OriginCatalog), "custom roles are not visible in another organization");

        // Assignments fail closed: entitled product, active member, active role, no overlapping duplicates.
        Reject<KeyNotFoundException>(() => store.Assign(admin, tenant, new("dabir", "dabir.finance-viewer", "carol", null, null, "عضو سازمان دیگر")), "cross-tenant member cannot receive a role");
        Reject<KeyNotFoundException>(() => store.Assign(admin, tenant, new("dabir", "dabir.unknown-role", "alice", null, null, "نقش ناموجود")), "unknown role cannot be assigned");
        Reject<InvalidOperationException>(() => store.Assign(admin, tenant, new("portal", "portal.tenant-admin", "alice", null, null, "محصول غیرفعال")), "assignment requires an entitled product");
        Reject<ArgumentException>(() => store.Assign(admin, tenant, new("dabir", "dabir.tenant-admin", "alice", now.AddDays(2), now.AddDays(1), "بازهٔ معکوس")), "invalid validity window is rejected");
        Reject<InvalidOperationException>(() => store.Assign(admin, tenant, new("dabir", role.RoleKey, "alice", null, null, "نقش پیشنویس")), "draft role cannot be assigned");
        var activeRole = store.SaveRole(admin, tenant, new(role.Id, "dabir", "finance-viewer", "بینندهٔ مالی", "", ["dabir.reports.view"], "active", null, "فعالسازی دوباره"));
        check(activeRole.Version == 3, "role can be activated again as the next version");
        var assignment = store.Assign(admin, tenant, new("dabir", role.RoleKey, "alice", null, now.AddDays(30), "تخصیص مالی"));
        Reject<InvalidOperationException>(() => store.Assign(admin, tenant, new("dabir", role.RoleKey, "alice", null, now.AddDays(60), "تخصیص تکراری")), "overlapping duplicate assignment is rejected");
        check(store.Assign(admin, tenant, new("dabir", "dabir.tenant-admin", "alice", null, null, "نقش استاندارد")).RoleKey == "dabir.tenant-admin", "standard catalogue role can be assigned inside the entitled tenant");
        var scopedAssignments = store.View(admin, tenant).Assignments;
        check(scopedAssignments.Length == 2 && scopedAssignments.All(x => x.Effective), "active assignments with entitled products and active roles are effective");
        check(store.View(admin, tenant).Members.Single(x => x.Subject == "alice").RoleCount == 2, "member effective-role count is derived from assignments");

        // Studio definitions are projected into the authoritative IGA access engine, without capability escalation.
        db.Transaction(() => { db.Put("iga.identity", "alice", new IgaIdentity("alice", "alice", "علی حسینی", "alice@example.test", "active", "mock", true, now, "test")); return true; });
        var projected = iga.Overview().Identities.Single(x => x.Subject == "alice");
        check(projected.EffectiveGrants.Any(x => x.Source == "rbac" && x.RoleKey == role.RoleKey && x.TenantId == tenant), "studio assignments are projected into IGA effective grants");
        check(iga.Overview().Stats.EffectiveRbacAssignments == 2, "IGA overview counts studio-derived effective grants");
        check(iga.Decide(new("alice", "dabir", tenant, "dabir.reports.view")).MatchedGrants.Any(x => x.Source == "rbac"), "IGA data-plane decision consumes studio RBAC roles");
        store.SetProduct(admin, tenant, new("access", true, "فعالسازی محصول فابریک هویت"));
        Reject<UnauthorizedAccessException>(() => store.SaveRole(manager, tenant,
            new(null, "access", "super", "مدیر کل", "", ["access.apps.manage"], "active", null, "تلاش ارتقای سطح دسترسی")), "tenant manager cannot define a role carrying platform-admin permission");
        Reject<UnauthorizedAccessException>(() => store.Assign(manager, tenant,
            new("access", "access.platform-admin", "alice", null, null, "تلاش ارتقای سطح دسترسی")), "tenant manager cannot grant the platform-admin catalogue role");
        var aliceUser = new ClaimsPrincipal(new ClaimsIdentity([new("sub", "alice")], "test"));
        check(!iga.GetCallerAccess(aliceUser).IsPlatformAdmin, "studio assignments never escalate IGA caller capabilities");

        // Decision preview is read-only, fail-closed and consistent with suspension/revocation.
        check(store.Decide(admin, tenant, new("alice", "dabir", null)).Decision == "Permit", "decision permits a member with effective roles");
        check(store.Decide(admin, tenant, new("alice", "dabir", "dabir.reports.view")).Reason == "permitted", "decision permits a covered permission");
        check(store.Decide(admin, tenant, new("alice", "dabir", "dabir.admin.super")).Reason == "permission-not-granted", "decision denies an uncovered permission");
        check(store.Decide(admin, tenant, new("carol", "dabir", null)).Reason == "subject-not-found", "decision denies a subject outside the tenant");
        check(store.Decide(admin, tenant, new("bob", "dabir", null)).Reason == "no-role-assignment", "decision denies a member without assignments");
        check(store.Decide(admin, tenant, new("alice", "portal", null)).Reason == "product-not-entitled", "decision denies a non-entitled product");
        store.SetProduct(admin, tenant, new("simorgh", true, "بررسی محدودیت SSO"));
        check(store.Decide(admin, tenant, new("alice", "simorgh", null)).Reason == "sso-migration-required", "SSO migration requirement stays fail-closed in the studio decision");
        check(store.Decide(admin, tenant, new("alice", "dabir", null)).Roles.Length == 2, "decision reports the effective role sources");

        store.Revoke(admin, tenant, assignment.Id, "پایان مأموریت مالی");
        Reject<InvalidOperationException>(() => store.Revoke(admin, tenant, assignment.Id, "لغو تکراری"), "assignment cannot be revoked twice");
        check(store.View(admin, tenant).Assignments.Single(x => x.Id == assignment.Id).Status == RbacRules.Revoked, "revocation remains visible in the audit trail");
        check(store.Decide(admin, tenant, new("alice", "dabir", "dabir.reports.view")).Roles.Length == 1, "revoked assignment no longer contributes effective roles");
        store.SetProduct(admin, tenant, new("dabir", false, "تعلیق موقت قرارداد"));
        check(store.Decide(admin, tenant, new("alice", "dabir", null)).Reason == "product-not-entitled", "suspending a product invalidates its effective assignments immediately");
        check(store.View(admin, tenant).Assignments.All(x => !x.Effective), "suspension marks assignments ineffective without deleting them");
        check(iga.Overview().Stats.EffectiveRbacAssignments == 0 && iga.Decide(new("alice", "dabir", tenant, "dabir.reports.view")).Reason == "no-role-assignment", "suspension and revocation remove studio grants from IGA decisions");
        check(store.View(admin, tenant).Audit.Length >= 7 && store.View(admin, tenant).Audit.All(x => x.Reason.Length >= 3), "every command leaves a tenant-scoped audit record with a reason");

        // Bulk assignment is atomic, capped and scoped to the tenant.
        Reject<ArgumentException>(() => store.AssignMany(admin, tenant,
            new("access", "access.auditor", "alice", null, null, "تعداد زیاد", Enumerable.Range(0, 51).Select(x => "u" + x).ToArray())), "bulk assignment caps at 50 members");
        var bulk = store.AssignMany(admin, tenant, new("access", "access.auditor", "alice", null, null, "تخصیص گروهی حسابرسان", ["alice", "bob"]));
        check(bulk.Length == 2 && bulk.All(x => x.Status == RbacRules.Active && x.TenantId == tenant), "bulk assignment creates one audited record per member");
        Reject<InvalidOperationException>(() => store.AssignMany(admin, tenant,
            new("access", "access.auditor", "alice", null, null, "تخصیص تکراری", ["alice"])), "bulk assignment rejects an overlapping duplicate");
        check(store.View(admin, tenant).Assignments.Count(x => x.Status == RbacRules.Active && x.AppKey == "access") == 2, "bulk assignments appear in the studio view");
        check(iga.Overview().Identities.Single(x => x.Subject == "alice").EffectiveGrants
            .Any(x => x.Source == "rbac" && x.RoleKey == "access.auditor"), "bulk assignments are projected into IGA effective access");

        // API boundary: read is scoped, writes are denied outside the caller's tenant.
        RbacStudioApi ApiFor(ClaimsPrincipal user) => new(store)
        { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = user } } };
        check(ApiFor(manager).Overview(tenant) is OkObjectResult, "tenant manager can read its own tenant through the API");
        check(ApiFor(manager).Overview(other) is ObjectResult { StatusCode: 403 }, "tenant manager cannot read another tenant through the API");
        check(ApiFor(observer).Overview(tenant) is ObjectResult { StatusCode: 403 }, "observer without IGA access is denied by the API");
        check(ApiFor(manager).SetProduct(other, new("dabir", true, "تلاش بین سازمانی")) is ObjectResult { StatusCode: 403 }, "API rejects cross-tenant product writes");
        check(ApiFor(admin).Decide(tenant, new("alice", "dabir", null)) is OkObjectResult, "API exposes the read-only decision preview");
        check(ApiFor(admin).AssignBulk(tenant, new("simorgh", "simorgh.cio", "alice", null, null, "تخصیص گروهی از API", ["bob"])) is OkObjectResult, "API exposes atomic bulk assignment");
    }

    private sealed class RbacClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
