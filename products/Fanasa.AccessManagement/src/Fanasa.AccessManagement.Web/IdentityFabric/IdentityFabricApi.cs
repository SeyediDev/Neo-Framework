using Fanasa.AccessManagement.Web.Application.Access;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Fanasa.AccessManagement.Web.IdentityFabric;

public sealed record SsoUpdateRequest(string SsoClientId, string Evidence, string Reason);
public sealed record ReasonRequest(string Reason);
public sealed record AssignSeatRequest(string Subject, DateTimeOffset? From, DateTimeOffset? To, string Reason);
public sealed record EndSeatRequest(DateTimeOffset? To, string Reason);

[ApiController, Authorize, Route("api/iga")]
public sealed class IgaApi(IgaFabricStore store) : ControllerBase
{
    private IgaCallerAccess? caller;
    private IgaCallerAccess Caller => caller ??= store.GetCallerAccess(User);
    private string Actor => IgaAuthorization.Subject(User);

    private IActionResult Run(Func<IActionResult> action)
    {
        try { return action(); }
        catch (KeyNotFoundException ex) { return NotFound(new { error = ex.Message }); }
        catch (UnauthorizedAccessException ex) { return StatusCode(403, new { error = ex.Message }); }
        catch (ArgumentException ex) { return BadRequest(new { error = ex.Message }); }
        catch (InvalidOperationException ex) { return Conflict(new { error = ex.Message }); }
    }

    private IActionResult? RequireReader()
        => Caller.CanRead ? null : StatusCode(403, new { error = "برای مشاهدهٔ فابریک هویت به نقش مؤثر IGA در یک سازمان یا مجوز مدیریت سازمان نیاز دارید." });

    private IActionResult? RequireRoleAdmin()
        => Caller.CanManageRoles ? null : StatusCode(403, new { error = "این عملیات به نقش مؤثر access.role-admin (یا مدیر پلتفرم) نیاز دارد." });

    private IActionResult? RequireIdentityAdmin()
        => Caller.CanManageIdentities ? null : StatusCode(403, new { error = "این عملیات به نقش مؤثر access.identity-admin (یا مدیر پلتفرم) نیاز دارد." });

    private IActionResult? RequireSsoAdmin()
        => Caller.CanManageApps || Caller.CanManageIdentities ? null : StatusCode(403, new { error = "ثبت اتصال SSO به نقش مؤثر access.identity-admin یا access.platform-admin نیاز دارد." });

    private IActionResult? RequireAssignmentAdmin(Guid tenantId)
        => Caller.CanManageAssignments(tenantId) ? null : StatusCode(403, new { error = "اجازهٔ مدیریت تخصیص یا چارت این سازمان را ندارید." });

    private Guid[]? AssignmentScope => Caller.IsPlatformAdmin ? null : Caller.AssignmentTenantIds;

    [HttpGet("overview")]
    public IActionResult Overview()
    {
        if (RequireReader() is { } denied) return denied;
        return Ok(store.Overview(Caller.VisibleTenantIds, Caller.IsPlatformAdmin, Caller));
    }

    [HttpPost("identities"), ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateIdentity([FromBody] CreateIgaIdentity command, CancellationToken cancellationToken)
    {
        if (RequireIdentityAdmin() is { } denied) return denied;
        try
        {
            var identity = await store.CreateIdentityAsync(command, Actor, Caller.IsPlatformAdmin ? null : Caller.IdentityTenantIds, cancellationToken);
            return Created($"/api/iga/identities/{identity.Subject}", new { identity });
        }
        catch (KeyNotFoundException ex) { return NotFound(new { error = ex.Message }); }
        catch (UnauthorizedAccessException ex) { return StatusCode(403, new { error = ex.Message }); }
        catch (ArgumentException ex) { return BadRequest(new { error = ex.Message }); }
        catch (InvalidOperationException ex) { return Conflict(new { error = ex.Message }); }
    }

    [HttpPost("apps/{appKey}/sso"), ValidateAntiForgeryToken]
    public IActionResult UpdateSso(string appKey, [FromBody] SsoUpdateRequest request)
    {
        if (RequireSsoAdmin() is { } denied) return denied;
        return Run(() => Ok(store.MarkSsoEnforced(new MarkSsoEnforced(appKey, request.SsoClientId, request.Evidence, request.Reason), Actor)));
    }

    [HttpPost("roles"), ValidateAntiForgeryToken]
    public IActionResult SaveRole([FromBody] SaveIgaRole command)
    {
        if (RequireRoleAdmin() is { } denied) return denied;
        return Run(() => Ok(store.SaveRole(command, Actor)));
    }

    [HttpPost("orgs/{tenantId:guid}/seats"), ValidateAntiForgeryToken]
    public IActionResult CreateSeat(Guid tenantId, [FromBody] CreateIgaSeat command)
    {
        if (RequireAssignmentAdmin(tenantId) is { } denied) return denied;
        return Run(() => Ok(store.CreateSeat(tenantId, command, Actor)));
    }

    [HttpPost("orgs/{tenantId:guid}/seats/{positionId:guid}/bindings"), ValidateAntiForgeryToken]
    public IActionResult BindSeatRole(Guid tenantId, Guid positionId, [FromBody] BindSeatRole command)
    {
        if (RequireAssignmentAdmin(tenantId) is { } denied) return denied;
        return Run(() => Ok(store.BindSeatRole(tenantId, positionId, command, Actor)));
    }

    [HttpPost("orgs/{tenantId:guid}/seat-bindings/{bindingId}/revoke"), ValidateAntiForgeryToken]
    public IActionResult RevokeSeatBinding(Guid tenantId, string bindingId, [FromBody] ReasonRequest request)
    {
        if (RequireAssignmentAdmin(tenantId) is { } denied) return denied;
        return Run(() => Ok(store.RevokeSeatBinding(tenantId, bindingId, Actor, request.Reason)));
    }

    [HttpPost("orgs/{tenantId:guid}/seats/{positionId:guid}/assign"), ValidateAntiForgeryToken]
    public IActionResult AssignSeat(Guid tenantId, Guid positionId, [FromBody] AssignSeatRequest request)
    {
        if (RequireAssignmentAdmin(tenantId) is { } denied) return denied;
        return Run(() => Ok(new { appointmentId = store.AssignSeat(tenantId, positionId, request.Subject, request.From, request.To, request.Reason, Actor) }));
    }

    [HttpPost("orgs/{tenantId:guid}/appointments/{appointmentId:guid}/end"), ValidateAntiForgeryToken]
    public IActionResult EndSeat(Guid tenantId, Guid appointmentId, [FromBody] EndSeatRequest request)
    {
        if (RequireAssignmentAdmin(tenantId) is { } denied) return denied;
        return Run(() => { store.EndSeat(tenantId, appointmentId, request.To, request.Reason, Actor); return Ok(new { ok = true }); });
    }

    [HttpPost("assignments/direct"), ValidateAntiForgeryToken]
    public IActionResult AssignDirect([FromBody] DirectAssignCommand command)
    {
        if (RequireAssignmentAdmin(command.TenantId) is { } denied) return denied;
        return Run(() => Ok(new { assignments = store.AssignDirect(command, Actor, AssignmentScope) }));
    }

    [HttpPost("assignments/direct/{id}/revoke"), ValidateAntiForgeryToken]
    public IActionResult RevokeDirect(string id, [FromBody] ReasonRequest request)
    {
        if (!Caller.CanRead) return StatusCode(403, new { error = "اجازهٔ تغییر تخصیص را ندارید." });
        return Run(() => Ok(store.RevokeDirect(id, Actor, request.Reason, AssignmentScope)));
    }

    [HttpPost("decisions"), ValidateAntiForgeryToken]
    public IActionResult Decide([FromBody] IgaDecisionRequest request)
    {
        if (RequireReader() is { } denied) return denied;
        return Run(() => Ok(store.Decide(request, Caller.VisibleTenantIds, Caller.IsPlatformAdmin)));
    }
}
