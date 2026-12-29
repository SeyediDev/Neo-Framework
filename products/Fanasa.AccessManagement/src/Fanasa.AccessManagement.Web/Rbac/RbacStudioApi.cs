using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Fanasa.AccessManagement.Web.Rbac;

[ApiController, Authorize, Route("api/rbac")]
public sealed class RbacStudioApi(RbacStudioStore store) : ControllerBase
{
    private IActionResult Run(Func<IActionResult> action)
    {
        try { return action(); }
        catch (KeyNotFoundException ex) { return NotFound(new { error = ex.Message }); }
        catch (UnauthorizedAccessException ex) { return StatusCode(403, new { error = ex.Message }); }
        catch (ArgumentException ex) { return BadRequest(new { error = ex.Message }); }
        catch (InvalidOperationException ex) { return Conflict(new { error = ex.Message }); }
    }

    [HttpGet("overview")]
    public IActionResult Overview([FromQuery] Guid? tenantId)
        => Run(() => Ok(store.View(User, tenantId)));

    [HttpPost("tenants/{tenantId:guid}/products"), ValidateAntiForgeryToken]
    public IActionResult SetProduct(Guid tenantId, [FromBody] RbacProductCommand command)
        => Run(() => Ok(store.SetProduct(User, tenantId, command)));

    [HttpPost("tenants/{tenantId:guid}/roles"), ValidateAntiForgeryToken]
    public IActionResult SaveRole(Guid tenantId, [FromBody] RbacRoleCommand command)
        => Run(() => Ok(store.SaveRole(User, tenantId, command)));

    [HttpPost("tenants/{tenantId:guid}/assignments"), ValidateAntiForgeryToken]
    public IActionResult Assign(Guid tenantId, [FromBody] RbacAssignmentCommand command)
        => Run(() => Ok(store.Assign(User, tenantId, command)));

    [HttpPost("tenants/{tenantId:guid}/assignments/bulk"), ValidateAntiForgeryToken]
    public IActionResult AssignBulk(Guid tenantId, [FromBody] RbacAssignmentCommand command)
        => Run(() => Ok(store.AssignMany(User, tenantId, command)));

    [HttpPost("tenants/{tenantId:guid}/assignments/{id}/revoke"), ValidateAntiForgeryToken]
    public IActionResult Revoke(Guid tenantId, string id, [FromBody] RbacReasonCommand command)
        => Run(() => Ok(store.Revoke(User, tenantId, id, command.Reason)));

    [HttpPost("tenants/{tenantId:guid}/decisions"), ValidateAntiForgeryToken]
    public IActionResult Decide(Guid tenantId, [FromBody] RbacDecisionCommand command)
        => Run(() => Ok(store.Decide(User, tenantId, command)));
}
