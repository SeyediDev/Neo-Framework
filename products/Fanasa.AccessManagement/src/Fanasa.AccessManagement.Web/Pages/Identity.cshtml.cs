using Fanasa.AccessManagement.Web.IdentityFabric;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Fanasa.AccessManagement.Web.Pages;

public sealed class IdentityModel(IgaFabricStore store) : PageModel
{
    private static readonly string[] Tabs = ["overview", "people", "apps", "org", "access", "plane", "evidence"];
    public bool CanManage { get; private set; }
    public string InitialTab { get; private set; } = "overview";
    public string DirectoryMode { get; private set; } = "mock";

    public void OnGet(string? tab)
    {
        CanManage = store.GetCallerAccess(User).CanRead;
        InitialTab = tab is not null && Tabs.Contains(tab, StringComparer.Ordinal) ? tab : "overview";
        DirectoryMode = store.Directory.Mode;
    }
}
