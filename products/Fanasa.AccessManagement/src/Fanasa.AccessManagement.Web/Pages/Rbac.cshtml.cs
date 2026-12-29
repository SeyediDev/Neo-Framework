using Fanasa.AccessManagement.Web.IdentityFabric;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Fanasa.AccessManagement.Web.Pages;

public sealed class RbacModel(IgaFabricStore iga) : PageModel
{
    private static readonly string[] Tabs = ["products", "roles", "assignments", "simulate"];
    public bool CanManage { get; private set; }
    public string InitialTab { get; private set; } = "products";
    public string InitialTenant { get; private set; } = "";

    public void OnGet(string? tab, Guid? tenantId)
    {
        CanManage = iga.GetCallerAccess(User).CanRead;
        InitialTab = tab is not null && Tabs.Contains(tab, StringComparer.Ordinal) ? tab : "products";
        InitialTenant = tenantId?.ToString() ?? "";
    }
}
