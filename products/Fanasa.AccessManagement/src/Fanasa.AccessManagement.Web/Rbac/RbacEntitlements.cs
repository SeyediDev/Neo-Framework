using Fanasa.AccessManagement.Web.Application.Access;
using Fanasa.AccessManagement.Web.IdentityFabric;
using Fanasa.AccessManagement.Web.Persistence;

namespace Fanasa.AccessManagement.Web.Rbac;

/// <summary>
/// Shared entitlement resolution for RBAC studio documents. Used by the studio and by the IGA
/// effective-access projection so both agree on which products a tenant may actually use.
/// </summary>
public static class RbacEntitlements
{
    public const string ProductKind = "rbac.tenant-product";
    public const string RoleKind = "rbac.role";
    public const string AssignmentKind = "rbac.assignment";
    public const string AuditKind = "rbac.audit";
    public const string GrantSource = "rbac";

    public static string ProductKey(Guid tenantId, string appKey) => tenantId.ToString("N") + ":" + appKey;
    public static string RoleId(Guid tenantId, string appKey, string slug) => tenantId.ToString("N") + ":" + appKey + ":" + slug;

    public static (string Status, string Source, bool Entitled) Resolve(FabricDatabase db, IAccessManagement access,
        Guid tenantId, IgaApplication app, DateTimeOffset now)
    {
        var explicitRecord = db.Read<RbacTenantProduct>(ProductKind, ProductKey(tenantId, app.Key));
        if (explicitRecord is not null)
            return (explicitRecord.Status, explicitRecord.Source, explicitRecord.Status == RbacRules.Active);
        var subscription = access.GetSubscriptions(tenantId).Any(x => x.ProductKey == app.ProductKey
            && x.Status == RbacRules.Active && (!x.RenewsAt.HasValue || x.RenewsAt > now));
        var contract = access.GetEntitlements(tenantId).Any(x => x.ProductKey == app.ProductKey
            && x.Status == RbacRules.Active && (x.EffectiveTo is null || x.EffectiveTo > now));
        return subscription || contract
            ? (RbacRules.EntitledInherited, RbacRules.SourceContract, true)
            : (RbacRules.EntitledNone, RbacRules.EntitledNone, false);
    }
}
