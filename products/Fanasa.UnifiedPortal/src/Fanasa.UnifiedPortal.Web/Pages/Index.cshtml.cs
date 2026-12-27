using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Fanasa.UnifiedPortal.Web.Pages;

public sealed class IndexModel(IPlatformCatalogClient catalog, IServiceDiscoveryClient? discovery = null) : PageModel
{
    public IReadOnlyCollection<PlatformOrganizationView> Organizations { get; private set; } = [];
    public IReadOnlyCollection<PlatformProductView> Products { get; private set; } = [];
    public Guid? ActiveOrganizationId { get; private set; }
    public string? ActiveOrganizationName => Organizations.FirstOrDefault(x => x.Id == ActiveOrganizationId)?.Name;
    public CatalogStatus Status { get; private set; }
    public string Message { get; private set; } = "";
    public WorkspacePresentation Presentation => WorkspacePresentation.Create(Status, Organizations.Count, ActiveOrganizationId.HasValue, Products.Count);
    public ServiceCatalogPresentation ServiceCatalog { get; private set; } = ServiceCatalogPresentation.Create(new(CatalogStatus.NotConfigured, []), CatalogStatus.SignInRequired, null, []);

    public async Task OnGetAsync(Guid? tenantId, CancellationToken cancellationToken) => await LoadPageAsync(tenantId, cancellationToken);

    public async Task<IActionResult> OnGetWorkspaceAsync(Guid? tenantId, CancellationToken cancellationToken)
    {
        await LoadPageAsync(tenantId, cancellationToken);
        return new JsonResult(new { status = Status.ToString(), organizations = Organizations,
            activeOrganizationId = ActiveOrganizationId, activeOrganizationName = ActiveOrganizationName,
            products = Products.Select(x => new WorkspaceProductCard(x.Id, x.Key, x.DisplayName, x.Center, SafeProductUrl(x.Url), ProductDomain(x), UatUrl(x), IsStage(x))).ToArray(),
            message = Message, presentation = Presentation,
            serviceCatalog = ServiceCatalog });
    }

    private async Task LoadPageAsync(Guid? tenantId, CancellationToken cancellationToken)
    {
        // Public metadata and personal grants are independent; fetch concurrently, never
        // use a registry-wide product response as proof of permission to launch.
        var discover = discovery?.GetAsync(cancellationToken) ?? Task.FromResult(new ServiceDiscovery(CatalogStatus.NotConfigured, []));
        await Task.WhenAll(LoadAsync(tenantId, cancellationToken), discover);
        ServiceCatalog = ServiceCatalogPresentation.Create(await discover, Status, ActiveOrganizationId, Products);
    }

    private async Task LoadAsync(Guid? tenantId, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        Organizations = [];
        Products = [];
        ActiveOrganizationId = null;
        if (User.Identity?.IsAuthenticated != true)
        {
            Status = CatalogStatus.SignInRequired;
            Message = "برای مشاهده سازمان‌ها و سامانه‌های خود وارد شوید.";
            return;
        }
        var subject = User.FindFirstValue("sub") ?? User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(subject))
        {
            Status = CatalogStatus.SignInRequired;
            Message = "نشست شما نیاز به تازه‌سازی دارد. دوباره وارد شوید.";
            return;
        }
        var workspace = await catalog.GetWorkspaceAsync(subject, cancellationToken, tenantId);
        Organizations = workspace.Organizations;
        Status = workspace.Status;
        ActiveOrganizationId = SelectOrganization(Organizations, tenantId);
        if (Status == CatalogStatus.Ready && ActiveOrganizationId.HasValue && workspace.ProductOrganizationId != ActiveOrganizationId)
            Status = CatalogStatus.Unavailable;
        Products = Status == CatalogStatus.Ready && ActiveOrganizationId.HasValue && workspace.ProductOrganizationId == ActiveOrganizationId
            ? GroupEnvironments(workspace.Products) : [];
        Message = Status switch
        {
            CatalogStatus.SignInRequired => "نشست شما نیاز به تازه‌سازی دارد. دوباره وارد شوید.",
            CatalogStatus.NotConfigured => "اتصال سازمان‌ها هنوز آماده نیست. لطفاً با پشتیبانی تماس بگیرید.",
            CatalogStatus.Forbidden => "دریافت فهرست سازمان‌ها مجاز نشد. لطفاً با پشتیبانی تماس بگیرید.",
            CatalogStatus.Unavailable => "دریافت اطلاعات ممکن نشد. دوباره تلاش کنید.",
            _ when Organizations.Count == 0 => "سازمان قابل‌دسترسی برای حساب شما یافت نشد. دسترسی سازمانی خود را با مدیر سازمان بررسی کنید.",
            _ when tenantId.HasValue && !ActiveOrganizationId.HasValue => "این سازمان در دسترس شما نیست. یک سازمان از فهرست انتخاب کنید.",
            _ when !ActiveOrganizationId.HasValue => "سازمان موردنظر را انتخاب کنید تا سامانه‌های آن نمایش داده شوند.",
            _ when Products.Count == 0 => "هنوز سامانه‌ای برای شما در این سازمان فعال نشده است. با مدیر سازمان در ارتباط باشید.",
            _ => $"سامانه‌های {ActiveOrganizationName} آماده استفاده‌اند."
        };
    }

    public static Guid? SelectOrganization(IReadOnlyCollection<PlatformOrganizationView> organizations, Guid? requested)
        => PlatformWorkspace.SelectOrganization(organizations, requested);

    public static string ProductDomain(PlatformProductView product) => product switch
    {
        { Key: "api" or "agentic" or "app-directory" } => "زیرساخت",
        { Center: "fanasa.bonyan" or "fanasa.cloud" or "fanasa.asman" or "fanasa.kerane"
            or "fanasa.rayan" or "fanasa.dejan" or "fanasa.ayin" or "fanasa.didban" } => "زیرساخت",
        _ => "کسب‌وکار"
    };

    public static bool IsStage(PlatformProductView product) =>
        product.Key.StartsWith("stage-", StringComparison.Ordinal);

    // Only join records returned for this subject and organization. A standalone UAT
    // entitlement is still visible when the primary environment is not granted.
    public static IReadOnlyCollection<PlatformProductView> GroupEnvironments(IReadOnlyCollection<PlatformProductView> products)
    {
        var byKey = products.ToDictionary(product => product.Key, StringComparer.Ordinal);
        var joined = new HashSet<string>(StringComparer.Ordinal);
        var cards = new List<PlatformProductView>();
        foreach (var item in products.Where(p => !p.Key.StartsWith("uat-", StringComparison.Ordinal)))
        {
            var primary = item;
            var key = IsStage(primary) ? primary.Key["stage-".Length..] : primary.Key;
            if (byKey.TryGetValue("uat-" + key, out var uat) && uat.Center == primary.Center &&
                uat.TenantId == primary.TenantId && IsUatPair(primary.Url, uat.Url) && joined.Add(uat.Key))
            {
                primary = primary with { Attributes = new Dictionary<string, string> { ["entrypoint.uat.url"] = uat.Url! } };
            }
            else
            {
                primary = primary with { Attributes = null };
            }
            cards.Add(primary);
        }
        cards.AddRange(products.Where(p => p.Key.StartsWith("uat-", StringComparison.Ordinal) && !joined.Contains(p.Key))
            .Select(p => p with { Attributes = null }));
        return cards;
    }

    private static bool IsUatPair(string? primary, string? acceptance) =>
        Uri.TryCreate(primary, UriKind.Absolute, out var main) && Uri.TryCreate(acceptance, UriKind.Absolute, out var uat) &&
        main.Scheme == Uri.UriSchemeHttps && uat.Scheme == Uri.UriSchemeHttps && main.IsDefaultPort && uat.IsDefaultPort &&
        main.UserInfo.Length == 0 && uat.UserInfo.Length == 0 && uat.Query.Length == 0 && uat.Fragment.Length == 0 &&
        uat.AbsolutePath == "/" && main.IdnHost.EndsWith(".app.fanasacloud.ir", StringComparison.OrdinalIgnoreCase) &&
        uat.IdnHost.Equals("uat." + main.IdnHost, StringComparison.OrdinalIgnoreCase);

    public static string? UatUrl(PlatformProductView product) => product.Attributes?.GetValueOrDefault("entrypoint.uat.url");

    public static string? SafeProductUrl(string? url) => Uri.TryCreate(url, UriKind.Absolute, out var uri)
        && uri.Scheme is "https" or "http" && string.IsNullOrEmpty(uri.UserInfo) ? uri.AbsoluteUri : null;
}

// Browser allow-list: central registry records can contain internal metadata and
// arbitrary attributes. Never serialize the transport entity into an AJAX response.
public sealed record WorkspaceProductCard(Guid Id, string Key, string DisplayName, string Center, string? Url, string Domain, string? UatUrl, bool IsStage);

public sealed record WorkspacePresentation(string CountLabel, string OrganizationPlaceholder, string EmptyTitle, bool NeedsSignIn)
{
    public static WorkspacePresentation Create(CatalogStatus status, int organizations, bool selected, int products)
    {
        var count = string.Concat(products.ToString(System.Globalization.CultureInfo.InvariantCulture).Select(c => "۰۱۲۳۴۵۶۷۸۹"[c - '0']));
        var label = status switch
        {
            CatalogStatus.SignInRequired => "ورود لازم است",
            CatalogStatus.NotConfigured => "اتصال آماده نیست",
            CatalogStatus.Forbidden => "دسترسی برقرار نیست",
            CatalogStatus.Unavailable => "دریافت ناموفق",
            _ when organizations == 0 => "بدون سازمان",
            _ when !selected => "انتخاب سازمان",
            _ => count + " سامانه"
        };
        var placeholder = organizations > 0 ? "سازمان موردنظر را انتخاب کنید" : status switch
        {
            CatalogStatus.Ready => "سازمانی برای این حساب یافت نشد",
            CatalogStatus.SignInRequired => "ابتدا وارد حساب شوید",
            _ => "فهرست سازمان‌ها دریافت نشده است"
        };
        var title = status switch
        {
            CatalogStatus.SignInRequired => "سامانه‌های شما پس از ورود نمایش داده می‌شوند",
            CatalogStatus.NotConfigured => "اتصال فضای کار هنوز آماده نیست",
            CatalogStatus.Forbidden => "دسترسی به فهرست فضای کار برقرار نیست",
            CatalogStatus.Unavailable => "اطلاعات فضای کار دریافت نشد",
            _ when organizations == 0 => "هنوز به سازمانی دسترسی ندارید",
            _ when !selected => "سازمان خود را انتخاب کنید",
            _ => "هنوز سامانه‌ای در این سازمان فعال نشده است"
        };
        return new(label, placeholder, title, status == CatalogStatus.SignInRequired);
    }
}
