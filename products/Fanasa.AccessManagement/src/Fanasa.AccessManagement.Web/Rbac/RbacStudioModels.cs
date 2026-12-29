using System.Security.Claims;
using Fanasa.AccessManagement.Web.IdentityFabric;

namespace Fanasa.AccessManagement.Web.Rbac;

public sealed record RbacTenantProduct(Guid TenantId, string AppKey, string Status, string Source, string Actor, DateTimeOffset At, string Reason);

public sealed record RbacRole(string Id, Guid TenantId, string AppKey, string Slug, string RoleKey,
    string DisplayName, string Description, string[] Permissions, string Status, int Version,
    string? BasedOn, string UpdatedBy, DateTimeOffset UpdatedAt, string Reason);

public sealed record RbacAssignment(string Id, Guid TenantId, string AppKey, string RoleKey, string Subject,
    DateTimeOffset ValidFrom, DateTimeOffset? ValidTo, string Status, string CreatedBy, string Reason,
    DateTimeOffset CreatedAt, string? RevokedBy, DateTimeOffset? RevokedAt);

public sealed record RbacAuditEvent(string Id, DateTimeOffset At, string Actor, Guid TenantId, string? AppKey, string Kind, string Summary, string Reason);

public sealed record RbacTenantView(Guid Id, string Key, string Name, bool Manageable, bool Selected);
public sealed record RbacProductView(string AppKey, string Name, string Category, string ProductKey, string SsoStatus, string Center,
    bool Active, string Entitlement, string EntitlementSource, bool Entitled, bool SsoReady,
    int CatalogRoles, int CustomRoles, int Assignments, string[] Permissions);
public sealed record RbacRoleView(string Id, string AppKey, string Slug, string RoleKey, string DisplayName, string Description,
    string[] Permissions, string Status, int Version, string? BasedOn, string Origin, DateTimeOffset UpdatedAt, int AssignmentCount);
public sealed record RbacMemberView(string Subject, string DisplayName, bool Active, int RoleCount, string[] Permissions);
public sealed record RbacAssignmentView(string Id, string AppKey, string RoleKey, string RoleName, string Subject, string MemberName,
    DateTimeOffset ValidFrom, DateTimeOffset? ValidTo, string Status, string CreatedBy, string Reason, DateTimeOffset CreatedAt, bool Effective);
public sealed record RbacCapabilities(bool CanRead, bool CanEdit, bool IsPlatformAdmin);
public sealed record RbacStats(int Products, int EntitledProducts, int CatalogRoles, int CustomRoles, int ActiveRoles, int Members, int Assignments, int EffectiveAssignments, int Permissions, int AuditEvents);
public sealed record RbacStudioView(DateTimeOffset GeneratedAt, Guid TenantId, string TenantName, RbacTenantView[] Tenants,
    RbacProductView[] Products, RbacRoleView[] Roles, RbacMemberView[] Members, RbacAssignmentView[] Assignments,
    string[] Permissions, RbacAuditEvent[] Audit, RbacCapabilities Capabilities, RbacStats Stats);

public sealed record RbacProductCommand(string AppKey, bool Active, string Reason);
public sealed record RbacRoleCommand(string? Id, string AppKey, string Slug, string DisplayName, string Description,
    string[] Permissions, string Status, string? BasedOn, string Reason);
public sealed record RbacAssignmentCommand(string AppKey, string RoleKey, string Subject, DateTimeOffset? ValidFrom, DateTimeOffset? ValidTo, string Reason, string[]? Subjects = null);
public sealed record RbacReasonCommand(string Reason);
public sealed record RbacDecisionCommand(string Subject, string AppKey, string? Permission);
public sealed record RbacEffectiveRole(string RoleKey, string RoleName, string Origin, string[] Permissions);
public sealed record RbacDecisionResult(string Decision, string Reason, string Explanation, DateTimeOffset At,
    bool Simulation, string[] Permissions, RbacEffectiveRole[] Roles);

public static class RbacRules
{
    public const string Active = "active";
    public const string Suspended = "suspended";
    public const string Draft = "draft";
    public const string Retired = "retired";
    public const string Revoked = "revoked";
    public const string SourceManual = "manual";
    public const string SourceContract = "subscription";
    public const string OriginCatalog = "catalog";
    public const string OriginCustom = "custom";
    public const string EntitledInherited = "inherited";
    public const string EntitledNone = "none";

    public static string Reason(string? value)
    {
        var text = (value ?? "").Trim();
        if (text.Length is < 3 or > 500) throw new ArgumentException("دلیل تغییر باید بین ۳ تا ۵۰۰ نویسه باشد.");
        return text;
    }

    public static string AppKey(string? value)
    {
        var text = (value ?? "").Trim().ToLowerInvariant();
        if (!IgaRoleNaming.IsValidSegment(text)) throw new ArgumentException("کلید برنامه معتبر نیست.");
        return text;
    }

    public static string[] Permissions(IEnumerable<string>? values)
    {
        var result = IgaRoleNaming.NormalizePermissions(values);
        if (result.Length == 0) throw new ArgumentException("هر نقش دستکم به یک مجوز نیاز دارد.");
        if (result.Length > 40) throw new ArgumentException("یک نقش سازمانی حداکثر ۴۰ مجوز میپذیرد.");
        return result;
    }

    public static bool InWindow(DateTimeOffset from, DateTimeOffset? to, DateTimeOffset now)
        => from <= now && (to is null || to > now);

    public static bool CanEditTenant(IgaCallerAccess caller, Guid tenantId)
        => caller.IsPlatformAdmin || caller.CanManageAssignments(tenantId);

    public static bool Visible(IgaCallerAccess caller, Guid tenantId)
        => caller.IsPlatformAdmin || caller.VisibleTenantIds.Contains(tenantId);

    public static string Actor(ClaimsPrincipal user)
        => IgaAuthorization.Subject(user);
}
