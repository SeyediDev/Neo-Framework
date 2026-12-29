using System.Security.Claims;
using Fanasa.AccessManagement.Web.Application.Access;
using Fanasa.AccessManagement.Web.Application.Tenancy;
using Fanasa.AccessManagement.Web.IdentityFabric;
using Fanasa.AccessManagement.Web.Organization;
using Fanasa.AccessManagement.Web.Persistence;
using Fanasa.AccessManagement.Web.Platform;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;

static class IdentityFabricTests
{
    public static void Run(string directory, Action<bool, string> check)
    {
        void Reject<T>(Action action, string label) where T : Exception { try { action(); } catch (T) { check(true, label); return; } throw new Exception("Expected rejection: " + label); }
        var root = Path.Combine(directory, "iga"); Directory.CreateDirectory(root);
        var settings = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Platform:RegistryPath"] = Path.Combine(root, "registry.db") }).Build();
        var productionSso = new SsoDirectory(new HttpClient(), settings, allowMock: false);
        check(productionSso.Info.Mode == "unconfigured" && !productionSso.Info.Ready, "production SSO directory fails closed when Keycloak admin is not configured");
        Reject<InvalidOperationException>(() => productionSso.CreateUserAsync(new("sso.user", "sso.user@example.test", "SSO User", "TempPass!234", true)).GetAwaiter().GetResult(), "unconfigured production SSO refuses local mock user creation");
        var catalog = new InMemoryAccessManagement(new PlatformRegistry(settings));
        using var db = new FabricDatabase(Path.Combine(root, "fabric.db"));
        var access = new PersistentAccessManagement(db, catalog);
        var organization = new OrganizationStore(root, access, false, db);
        var now = new DateTimeOffset(2026, 12, 28, 10, 0, 0, TimeSpan.Zero);
        var clock = new IgaClock(now);
        var sso = new SsoDirectory(new HttpClient(), settings);
        var iga = new IgaFabricStore(db, access, organization, clock, sso);

        check(iga.EnsureCatalog("tester") && !iga.EnsureCatalog("tester"), "IGA catalog bootstrap is idempotent");
        var catalogOnly = iga.Overview();
        check(catalogOnly.Applications.Length == 9 && catalogOnly.Roles.Length >= 54 && catalogOnly.Identities.Length == 0 && catalogOnly.Organizations.All(o => o.SeatCount == 0) && !catalogOnly.SeedData, "catalog bootstrap registers apps and roles without demo organizations, people, charts or mock logs");
        var seeded = iga.EnsureSeed("tester");
        check(seeded && !iga.EnsureSeed("tester"), "IGA demo seed is explicit and idempotent after catalog bootstrap");
        var initial = iga.Overview();
        check(initial.Applications.Length == 9, "all nine Fanasa applications are registered in IGA");
        check(initial.Stats.SsoEnforcedApplications == 6 && initial.Stats.MigrationRequiredApplications == 3, "SSO compliance distinguishes connected and migration-required apps");
        check(initial.Applications.Where(a => a.SsoStatus == "migration-required").Select(a => a.Key).OrderBy(x => x).SequenceEqual(new[] { "ats", "eyvaneman", "simorgh" }), "legacy-login apps are explicitly marked migration-required");
        check(initial.Roles.Length >= 54 && initial.Applications.All(a => initial.Roles.Any(r => r.AppKey == a.Key)), "every registered app has a role catalogue");
        check(initial.Roles.All(r => IgaRoleNaming.IsStandard(r.RoleKey, r.AppKey) && r.RoleKey == r.AppKey + "." + r.Slug), "every role uses the app.role naming standard");
        check(new[] { IdentityFabricSeed.HoldingTenantKey, IdentityFabricSeed.SnowaTenantKey, IdentityFabricSeed.BasalamTenantKey }.All(key => initial.Organizations.Any(o => o.TenantKey == key)), "seed contains the holding and two subsidiary organizations");
        check(initial.Identities.Length >= 19, "seed contains SSO identities");

        var holding = initial.Organizations.Single(x => x.TenantKey == IdentityFabricSeed.HoldingTenantKey).TenantId;
        var snowa = initial.Organizations.Single(x => x.TenantKey == IdentityFabricSeed.SnowaTenantKey).TenantId;
        var basalam = initial.Organizations.Single(x => x.TenantKey == IdentityFabricSeed.BasalamTenantKey).TenantId;
        var ali = initial.Identities.Single(x => x.Subject == "a.hosseini");
        check(ali.OrganizationCount == 2 && ali.SeatCount == 2, "a person can hold seats in multiple organizations");
        check(ali.EffectiveGrants.Any(g => g.RoleKey == "dabir.tenant-admin" && g.Source == "seat" && g.TenantId == basalam), "seat binding derives an app role in the Basalam organization");
        check(ali.EffectiveGrants.Any(g => g.RoleKey == "simorgh.cio" && g.Source == "seat" && !g.AllowedBySso), "seat role in a migration-required app is derived but blocked by SSO enforcement");
        var scoped = iga.Overview([snowa], false);
        check(scoped.Organizations.Length == 1 && scoped.Organizations[0].TenantId == snowa, "non-admin overview exposes only permitted organizations");
        check(scoped.Identities.All(x => x.Subject != "a.hosseini") && scoped.Identities.Any(x => x.Subject == "b.sadeghi"), "non-admin overview hides identities outside permitted organizations");
        check(scoped.Audit.All(x => x.TenantId == snowa) && scoped.LoginEvents.All(x => x.TenantId == snowa), "non-admin overview scopes audit and login evidence to permitted organizations");
        check(scoped.EvidenceSources.Length > 0 && scoped.Roles.Length == initial.Roles.Length, "global role catalogue stays visible while tenant evidence is scoped");

        var basalamTenantAdmin = iga.Decide(new("a.hosseini", "dabir", basalam, "dabir.workspace.manage"));
        check(basalamTenantAdmin.Decision == "Permit" && basalamTenantAdmin.MatchedGrants.Any(g => g.Source == "seat" && g.SeatName == "مدیر فناوری و محصول باسلام"), "data plane permits a permission derived from an active seat appointment");
        var holdingRead = iga.Decide(new("a.hosseini", "dabir", holding, "dabir.reports.view"));
        check(holdingRead.Decision == "Permit" && holdingRead.MatchedGrants.Any(g => g.RoleKey == "dabir.executive-viewer"), "same person receives the holding seat roles in another organization");
        var nonMember = iga.Decide(new("a.hosseini", "dabir", snowa, null));
        check(nonMember.Decision == "Deny" && nonMember.Reason == "no-active-organization", "access is not inherited into an organization without active membership");
        var ssoBlocked = iga.Decide(new("a.hosseini", "simorgh", holding, null));
        check(ssoBlocked.Decision == "Deny" && ssoBlocked.Reason == "sso-migration-required", "migration-required app is denied even when a seat binds its role");
        var anonymous = iga.Decide(new("missing-user", "dabir", null, null));
        check(anonymous.Decision == "Deny" && anonymous.Reason == "identity-not-found", "unknown subject is denied");

        var aliAccess = iga.GetCallerAccess(new ClaimsPrincipal(new ClaimsIdentity([new("sub", "a.hosseini")], "test")));
        check(aliAccess.CanRead && aliAccess.CanManageRoles && !aliAccess.IsPlatformAdmin, "seat-derived access.role-admin grants IGA role management without legacy admin claims");
        check(aliAccess.CanManageAssignments(holding) && !aliAccess.CanManageAssignments(snowa), "IGA assignment authority stays scoped to organizations where the role is effective");
        check(aliAccess.IdentityTenantIds.SequenceEqual([basalam]) && aliAccess.VisibleTenantIds.Contains(holding) && aliAccess.VisibleTenantIds.Contains(basalam), "seat-derived identity admin can define SSO users only for its permitted organizations");
        var demoAccess = iga.GetCallerAccess(new ClaimsPrincipal(new ClaimsIdentity([new("sub", "demo")], "test")));
        check(demoAccess.IsPlatformAdmin && demoAccess.CanManageRoles && demoAccess.CanManageIdentities && demoAccess.VisibleTenantIds.Length >= 4, "effective access.platform-admin role unlocks platform-wide IGA administration");
        var observerAccess = iga.GetCallerAccess(new ClaimsPrincipal(new ClaimsIdentity([new("sub", "r.taheri")], "test")));
        check(observerAccess.CanRead && !observerAccess.CanManageRoles && !observerAccess.CanManageIdentities && !observerAccess.CanManageAssignments(holding), "access.auditor provides read-only IGA access");
        IgaApi ApiFor(string subject) => new(iga) { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new("sub", subject)], "test")) } } };
        var auditorApi = ApiFor("r.taheri");
        check(auditorApi.Overview() is OkObjectResult, "auditor can read the scoped IGA overview through the API");
        check(auditorApi.SaveRole(new("dabir", "auditor-denied", "x", "x", "x", [], "evidence", "active", "reason")) is ObjectResult { StatusCode: 403 }, "auditor cannot save roles through the API");
        var roleAdminApi = ApiFor("a.hosseini");
        check(roleAdminApi.SaveRole(new("dabir", "api-role-check", "x", "نقش آزمون API", "توضیح", ["dabir.reports.view"], "evidence", "draft", "reason")) is OkObjectResult, "seat-derived role admin can save a role through the API");
        var securityApi = ApiFor("m.sarlak");
        check(securityApi.UpdateSso("simorgh", new("fanasa-simorgh-web", "audit", "reason")) is ObjectResult { StatusCode: 403 }, "security admin without identity admin cannot register SSO connection evidence");
        check(!iga.GetCallerAccess(new ClaimsPrincipal(new ClaimsIdentity([new("sub", "b.sadeghi")], "test"))).CanRead, "regular business role without IGA role cannot open the IGA workspace");
        check(iga.GetCallerAccess(new ClaimsPrincipal(new ClaimsIdentity([new("sub", "nobody"), new("permission", "platform.admin")], "test"))).IsPlatformAdmin, "explicit platform.admin claim remains a platform administration path");

        var created = iga.CreateIdentityAsync(new("new.user", "کاربر تازه", "new.user@example.test", "TempPass!234", [holding, basalam], true), "tester").GetAwaiter().GetResult();
        check(created.Directory == "mock" && created.Subject.Length > 0, "mock SSO directory creates an opaque subject without storing a password");
        check(access.GetUsers(holding).Any(x => x.KeycloakSubject == created.Subject && x.IsActive) && access.GetUsers(basalam).Any(x => x.KeycloakSubject == created.Subject && x.IsActive), "new SSO identity gets active memberships in every selected organization");
        check(db.All<IgaIdentity>("iga.identity").All(x => !System.Text.Json.JsonSerializer.Serialize(x).Contains("TempPass!234", StringComparison.Ordinal)), "temporary password is never persisted in IGA identity records");
        var noRole = iga.Decide(new(created.Subject, "dabir", null, null));
        check(noRole.Decision == "Deny" && noRole.Reason == "no-role-assignment", "new user without direct or seat role has no app access");

        Reject<ArgumentException>(() => iga.AssignDirect(new(basalam, created.Subject, "dabir", ["kharid.manager"], null, null, "wrong app role"), "tester"), "a role from another app cannot be assigned to the selected app");
        var assigned = iga.AssignDirect(new(holding, created.Subject, "dabir", ["dabir.observer"], null, null, "need observer for reporting"), "tester");
        check(assigned.Length == 1 && assigned[0].RoleKey == "dabir.observer", "direct role assignment selects roles only from the chosen application");
        var directPermit = iga.Decide(new(created.Subject, "dabir", holding, "dabir.reports.view"));
        check(directPermit.Decision == "Permit" && directPermit.MatchedGrants.Single().Source == "direct", "direct assignment grants the selected app permission");
        var missingPermit = iga.Decide(new(created.Subject, "dabir", holding, "dabir.workspace.manage"));
        check(missingPermit.Decision == "Deny" && missingPermit.Reason == "permission-not-granted", "a permission outside the assigned role is denied");
        Reject<InvalidOperationException>(() => iga.AssignDirect(new(holding, created.Subject, "dabir", ["dabir.observer"], null, null, "duplicate"), "tester"), "duplicate direct assignment is rejected");
        Reject<ArgumentException>(() => iga.AssignDirect(new(holding, created.Subject, "dabir", ["dabir.observer"], null, null, " "), "tester"), "reason is required for direct assignment");

        Reject<ArgumentException>(() => iga.SaveRole(new("dabir", "Bad Slug", "bad", "نقش نامعتبر", "توضیح", ["dabir.x"], "evidence", "active", "reason"), "tester"), "non-standard role slug is rejected");
        var saved = iga.SaveRole(new("dabir", "report-auditor", "report_auditor", "حسابرس گزارش", "مشاهده و ممیزی گزارش‌های دبیر.", ["dabir.reports.view", "dabir.audit.read"], "test evidence", "active", "need report auditor"), "tester");
        check(saved.RoleKey == "dabir.report-auditor" && saved.Version == 1, "new app role is saved with standard naming");
        var savedV2 = iga.SaveRole(new("dabir", "report-auditor", "report_auditor", "حسابرس ارشد گزارش", "مشاهده و ممیزی گزارش‌های دبیر.", ["dabir.reports.view", "dabir.audit.read", "dabir.reports.export"], "test evidence v2", "active", "add export permission"), "tester");
        check(savedV2.Version == 2 && savedV2.Permissions.Length == 3, "role edits create a new version without changing the role key");

        var basalamOrg = iga.Overview().Organizations.Single(o => o.TenantId == basalam);
        var techUnit = FlattenUnits(basalamOrg.Units).Single(u => u.Code == "BSL-TECH");
        var newSeat = iga.CreateSeat(basalam, new(techUnit.Id, "سیت آزمایشی نقش‌پذیر", "IGA-ROLE-TEST", 1, "dynamic role test"), "tester");
        check(newSeat.PositionId != Guid.Empty && newSeat.Code == "IGA-ROLE-TEST", "an organization seat can be created dynamically");
        var bound = iga.BindSeatRole(basalam, newSeat.PositionId, new("dabir", "dabir.tenant-admin", "organization", null, null, "seat test"), "tester");
        check(bound.Status == "active" && bound.RoleKey == "dabir.tenant-admin", "app role is bound to the seat");
        Reject<InvalidOperationException>(() => iga.BindSeatRole(basalam, newSeat.PositionId, new("dabir", "dabir.tenant-admin", "organization", null, null, "dup"), "tester"), "duplicate seat role binding is rejected");
        var appointmentId = iga.AssignSeat(basalam, newSeat.PositionId, created.Subject, now.AddMinutes(-1), null, "assign to dynamic seat", "tester");
        var seatPermit = iga.Decide(new(created.Subject, "dabir", basalam, "dabir.workspace.manage"));
        check(seatPermit.Decision == "Permit" && seatPermit.MatchedGrants.Any(g => g.Source == "seat" && g.SeatId == newSeat.PositionId), "appointment to a seat automatically derives the bound app role");
        iga.EndSeat(basalam, appointmentId, now, "end seat test", "tester");
        var afterEnd = iga.Decide(new(created.Subject, "dabir", basalam, "dabir.workspace.manage"));
        check(afterEnd.Decision == "Deny", "ending the seat appointment removes the derived permission immediately");
        var holdingStillDirect = iga.Decide(new(created.Subject, "dabir", holding, "dabir.reports.view"));
        check(holdingStillDirect.Decision == "Permit", "ending one organization seat leaves direct access in another organization intact");

        iga.MarkSsoEnforced(new("simorgh", "fanasa-simorgh-web", "OIDC client and login test verified", "migration completed in test"), "tester");
        var simorghNow = iga.Decide(new("a.hosseini", "simorgh", holding, null));
        check(simorghNow.Decision == "Permit" && simorghNow.MatchedGrants.Any(g => g.RoleKey == "simorgh.cio" && g.AllowedBySso), "after SSO evidence is registered, migration-required app permits its seat-derived role");

        var direct = iga.Overview().DirectAssignments.Single(x => x.Subject == created.Subject && x.Status == "active");
        iga.RevokeDirect(direct.Id, "tester", "no longer needed");
        check(iga.Decide(new(created.Subject, "dabir", holding, "dabir.reports.view")).Decision == "Deny", "revoking direct assignment removes access in the next decision");

        var restartOrg = new OrganizationStore(root, access, false, db);
        var restart = new IgaFabricStore(db, access, restartOrg, clock, sso);
        var afterRestart = restart.Overview();
        check(afterRestart.Identities.Any(x => x.Username == "new.user" && x.Organizations.Length == 2), "SSO identity and multi-org memberships survive restart");
        check(afterRestart.Roles.Single(x => x.RoleKey == "dabir.report-auditor").Version == 2, "role version history survives restart");
        check(afterRestart.Applications.Single(x => x.Key == "simorgh").SsoStatus == "enforced", "SSO evidence update survives restart");
        check(FlattenUnits(afterRestart.Organizations.Single(x => x.TenantId == basalam).Units).Any(u => u.Seats.Any(s => s.Code == "IGA-ROLE-TEST")), "dynamically created seat survives restart");
        check(afterRestart.Audit.Any(x => x.Kind == "seat.assignment.ended" && x.Subject == created.Subject) && afterRestart.Audit.Any(x => x.Kind == "role.saved" && x.Actor == "tester"), "IGA audit records actor, subject and event kind");

        var clockNow = clock.GetUtcNow();
        check(now == clockNow, "test clock is stable");
    }

    private static IEnumerable<IgaUnitView> FlattenUnits(IEnumerable<IgaUnitView> units)
    {
        foreach (var unit in units)
        {
            yield return unit;
            foreach (var child in FlattenUnits(unit.Children)) yield return child;
        }
    }

    private sealed class IgaClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
