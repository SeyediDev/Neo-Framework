using System.Security.Claims;
using System.Text.RegularExpressions;
using Fanasa.AccessManagement.Web.Application.Access;
using Fanasa.AccessManagement.Web.Security;

namespace Fanasa.AccessManagement.Web.IdentityFabric;

public sealed record IgaIdentity(string Subject, string Username, string DisplayName, string Email, string Status, string Directory, bool Mfa, DateTimeOffset CreatedAt, string Source);

public sealed record IgaApplication(string Key, string DisplayName, string Category, string ProductKey, string SsoClientId, string? CanonicalUrl, string SsoMode, string SsoStatus, string SsoEvidence, string Color, string Center, bool Active, string Source);

public sealed record IgaRole(string RoleKey, string AppKey, string Slug, string SourceRoleKey, string DisplayName, string Description, string[] Permissions, string Scope, string Status, int Version, string Evidence, DateTimeOffset UpdatedAt);

public sealed record IgaSeatBinding(string Id, Guid TenantId, Guid PositionId, string AppKey, string RoleKey, string Scope, string Status, DateTimeOffset? ValidFrom, DateTimeOffset? ValidTo, string CreatedBy, string Reason, DateTimeOffset CreatedAt);

public sealed record IgaDirectAssignment(string Id, Guid TenantId, string Subject, string AppKey, string RoleKey, string Scope, string Status, DateTimeOffset ValidFrom, DateTimeOffset? ValidTo, string CreatedBy, string Reason, DateTimeOffset CreatedAt);

public sealed record IgaAuditEvent(string Id, DateTimeOffset At, string Actor, string Kind, string Summary, string? Subject, Guid? TenantId, string Evidence, string Source);

public sealed record IgaLoginEvent(string Id, DateTimeOffset At, string Subject, string DisplayName, string AppKey, string AppName, Guid TenantId, string TenantName, string Result, string Reason, string Method, string ClientId, string Source);

public sealed record IgaSeedMarker(string Version, DateTimeOffset SeededAt, string Actor);

public sealed record CreateIgaIdentity(string Username, string DisplayName, string Email, string TemporaryPassword, Guid[] TenantIds, bool RequirePasswordChange = true);

public sealed record SaveIgaRole(string AppKey, string Slug, string SourceRoleKey, string DisplayName, string Description, string[] Permissions, string Evidence, string Status, string Reason);

public sealed record MarkSsoEnforced(string AppKey, string SsoClientId, string Evidence, string Reason);

public sealed record CreateIgaSeat(Guid UnitId, string Name, string Code, int Capacity, string Reason);

public sealed record BindSeatRole(string AppKey, string RoleKey, string Scope, DateTimeOffset? ValidFrom, DateTimeOffset? ValidTo, string Reason);

public sealed record DirectAssignCommand(Guid TenantId, string Subject, string AppKey, string[] RoleKeys, DateTimeOffset? ValidFrom, DateTimeOffset? ValidTo, string Reason);

public sealed record IgaDecisionRequest(string Subject, string AppKey, Guid? TenantId, string? Permission);

public sealed record IgaDirectoryInfo(string Mode, string Realm, string Authority, bool Ready, string Note);

public sealed record IgaEffectiveGrant(Guid TenantId, string TenantName, string AppKey, string AppName, string RoleKey, string RoleName, string Source, string SourceId, Guid? SeatId, string? SeatName, string? UnitName, string Scope, string[] Permissions, DateTimeOffset ValidFrom, DateTimeOffset? ValidTo, string SsoStatus, bool AllowedBySso);

public sealed record IgaSeatOccupant(Guid AppointmentId, string Subject, string DisplayName, DateTimeOffset From, DateTimeOffset? To, bool Active);

public sealed record IgaSeatBindingView(string Id, Guid TenantId, Guid PositionId, string AppKey, string AppName, string RoleKey, string RoleName, string Scope, string Status, DateTimeOffset? ValidFrom, DateTimeOffset? ValidTo, string Reason, DateTimeOffset CreatedAt);

public sealed record IgaSeatView(Guid PositionId, Guid UnitId, string UnitName, string Name, string Code, int Capacity, bool Active, IgaSeatBindingView[] Bindings, IgaSeatOccupant[] Occupants);

public sealed record IgaUnitView(Guid Id, string Name, string Code, Guid? ParentId, string Kind, bool Active, IgaSeatView[] Seats, IgaUnitView[] Children);

public sealed record IgaOrganizationView(Guid TenantId, string TenantKey, string TenantName, long Revision, IgaUnitView[] Units, int SeatCount, int ActiveAppointments, string ChartSource);

public sealed record IgaIdentityOrgView(Guid TenantId, string TenantName, bool MembershipActive, string[] SeatNames, int EffectiveRoleCount);

public sealed record IgaIdentityView(string Subject, string Username, string DisplayName, string Email, string Status, string Directory, bool Mfa, DateTimeOffset CreatedAt, IgaIdentityOrgView[] Organizations, IgaEffectiveGrant[] EffectiveGrants, IgaDirectAssignment[] DirectAssignments, int SeatCount, int OrganizationCount, string Source);

public sealed record IgaApplicationView(string Key, string DisplayName, string Category, string SsoClientId, string? CanonicalUrl, string SsoMode, string SsoStatus, string SsoEvidence, string Color, string Center, bool Active, string Source, int RoleCount, int ActiveRoleCount, int SeatBindingCount, string SsoBadge);

public sealed record IgaRoleView(string RoleKey, string AppKey, string AppName, string Slug, string SourceRoleKey, string DisplayName, string Description, string[] Permissions, string Scope, string Status, int Version, string Evidence, DateTimeOffset UpdatedAt);

public sealed record IgaEvidenceSource(string Title, string Path, string Note);

/// <summary>A decision candidate from the authoritative tenant membership, enriched by an IGA identity record when present.</summary>
public sealed record IgaSubjectView(string Subject, string Username, string DisplayName, string Email, string Status,
    string Directory, string Source, Guid[] TenantIds, bool HasIgaIdentity);

public sealed record IgaStats(int Applications, int SsoEnforcedApplications, int MigrationRequiredApplications, int Roles, int ActiveRoles, int Identities, int ActiveIdentities, int Organizations, int Seats, int ActiveAppointments, int SeatBindings, int DirectAssignments, int EffectiveSeatAssignments, int EffectiveDirectAssignments, int MultiOrganizationIdentities, int MultiSeatIdentities, int AuditEvents, int LoginEvents, int EffectiveRbacAssignments = 0);

public sealed record IgaOverview(string GeneratedAt, IgaDirectoryInfo Directory, string RoleNamingPattern, Guid[] VisibleTenants, IgaOrganizationView[] Organizations, IgaIdentityView[] Identities, IgaApplicationView[] Applications, IgaRoleView[] Roles, IgaSeatBindingView[] SeatBindings, IgaDirectAssignment[] DirectAssignments, IgaAuditEvent[] Audit, IgaLoginEvent[] LoginEvents, IgaStats Stats, IgaEvidenceSource[] EvidenceSources, bool SeedData, IgaCallerAccess Access, IgaSubjectView[]? Subjects = null);

public sealed record IgaDecisionResult(string Decision, string Reason, string Explanation, DateTimeOffset EvaluatedAt, bool Simulation, IgaEffectiveGrant[] MatchedGrants, string[] Obligations);

public sealed record IgaCallerAccess(bool IsPlatformAdmin, bool CanRead, bool CanManageRoles, bool CanManageIdentities, bool CanManageApps, Guid[] VisibleTenantIds, Guid[] IdentityTenantIds, Guid[] AssignmentTenantIds)
{
    public static IgaCallerAccess None { get; } = new(false, false, false, false, false, [], [], []);
    public bool CanManageAssignments(Guid tenantId) => IsPlatformAdmin || AssignmentTenantIds.Contains(tenantId);
}

public static class IgaRoleNaming
{
    private static readonly Regex Segment = new("^[a-z][a-z0-9]*(?:-[a-z0-9]+)*$", RegexOptions.CultureInvariant | RegexOptions.Compiled);
    public const string Pattern = "{app-key}.{role-slug}";
    public static bool IsValidSegment(string? value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 60 && Segment.IsMatch(value);
    public static string RoleKey(string appKey, string slug) => $"{appKey}.{slug}";
    public static bool IsStandard(string? roleKey, string? appKey = null)
    {
        if (string.IsNullOrWhiteSpace(roleKey)) return false;
        var parts = roleKey.Split('.');
        if (parts.Length != 2 || !IsValidSegment(parts[0]) || !IsValidSegment(parts[1])) return false;
        return appKey is null || parts[0] == appKey;
    }
    public static string[] NormalizePermissions(IEnumerable<string>? permissions)
    {
        if (permissions is null) return [];
        var values = permissions.Select(x => x.Trim()).Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (values.Length > 200) throw new ArgumentException("تعداد مجوزهای یک نقش بیش از حد مجاز است.");
        if (values.Any(x => x.Length > 120 || x.Any(char.IsWhiteSpace))) throw new ArgumentException("کلید هر مجوز باید بدون فاصله و حداکثر ۱۲۰ نویسه باشد.");
        return values;
    }
}

public static class IgaAuthorization
{
    public static bool IsAdmin(ClaimsPrincipal user) => user.Identity?.IsAuthenticated == true && user.HasClaim("permission", "platform.admin");
    public static bool CanManageTenant(ClaimsPrincipal user, Guid tenant) => user.Identity?.IsAuthenticated == true
        && (IsAdmin(user) || TenantAuthorization.Allows(user, tenant, "tenancy.manage") || TenantAuthorization.Allows(user, tenant, "organization.write"));
    public static bool CanManageAny(ClaimsPrincipal user, IAccessManagement access) => IsAdmin(user)
        || access.GetTenants().Any(x => x.IsActive && CanManageTenant(user, x.Id));
    public static string Subject(ClaimsPrincipal user) => user.FindFirst("sub")?.Value ?? user.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? throw new UnauthorizedAccessException();
}
