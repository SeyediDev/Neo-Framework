using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Fanasa.AccessManagement.Web.IdentityFabric;

public sealed record SsoUserRequest(string Username, string Email, string DisplayName, string TemporaryPassword, bool RequirePasswordChange);

public sealed record SsoUserResult(string Subject, string Mode, bool CreatedInKeycloak, bool PasswordReset, string Detail);

public interface ISsoDirectory
{
    IgaDirectoryInfo Info { get; }
    Task<SsoUserResult> CreateUserAsync(SsoUserRequest request, CancellationToken cancellationToken = default);
}

/// <summary>
/// Creates the identity in Keycloak Admin API when Sso:Mode=keycloak-admin is explicitly configured.
/// Otherwise it runs a clearly-labelled disposable local directory for previews/tests; it never stores passwords.
/// </summary>
public sealed class SsoDirectory(HttpClient http, IConfiguration configuration, bool allowMock = true) : ISsoDirectory
{
    private readonly string mode = string.Equals(configuration["Sso:Mode"], "keycloak-admin", StringComparison.OrdinalIgnoreCase) ? "keycloak-admin" : allowMock ? "mock" : "unconfigured";
    private readonly string realm = string.IsNullOrWhiteSpace(configuration["Sso:Realm"]) ? "fanasa" : configuration["Sso:Realm"]!.Trim();
    private readonly string? authority = configuration["Sso:Authority"] ?? configuration["Authentication:Authority"];

    public IgaDirectoryInfo Info => mode switch
    {
        "keycloak-admin" => new("keycloak-admin", realm, authority ?? "—", !string.IsNullOrWhiteSpace(authority) && (!string.IsNullOrWhiteSpace(configuration["Sso:ClientSecret"]) || !string.IsNullOrWhiteSpace(configuration["Authentication:ClientSecret"])),
            "ایجاد کاربر از Keycloak Admin API انجام می‌شود؛ رمز موقت فقط به Keycloak ارسال و در این سامانه ذخیره نمی‌شود."),
        "mock" => new("mock", realm, "دایرکتوری شبیه‌سازی‌شده (فقط محیط نمونه/آزمون)", true,
            "برای ایجاد واقعی کاربر در Keycloak، Sso:Mode=keycloak-admin و credential سرویس مدیریتی را تنظیم کنید. در این حالت هیچ رمزی در Fabric ذخیره نمی‌شود."),
        _ => new("unconfigured", realm, "—", false, "دایرکتوری SSO برای این محیط پیکربندی نشده است؛ Sso:Mode=keycloak-admin و credential سرویس مدیریتی لازم است.")
    };

    public async Task<SsoUserResult> CreateUserAsync(SsoUserRequest request, CancellationToken cancellationToken = default)
    {
        if (mode == "unconfigured") throw new InvalidOperationException("دایرکتوری SSO برای این محیط پیکربندی نشده است؛ Sso:Mode=keycloak-admin را تنظیم کنید.");
        if (mode == "mock")
        {
            // Synthetic subject matches OIDC's opaque "sub" shape. Credential is intentionally discarded.
            return new SsoUserResult(Guid.NewGuid().ToString("N"), "mock", false, false, "کاربر در دایرکتوری شبیه‌سازی‌شده ثبت شد؛ رمز موقت ذخیره یا نمایش داده نشد.");
        }
        var info = Info;
        if (!info.Ready || string.IsNullOrWhiteSpace(authority)) throw new InvalidOperationException("تنظیمات اتصال مدیریتی Keycloak کامل نیست.");
        if (!Uri.TryCreate(authority.TrimEnd('/'), UriKind.Absolute, out var authorityUri)
            || (authorityUri.Scheme != Uri.UriSchemeHttps && !(authorityUri.Scheme == Uri.UriSchemeHttp && authorityUri.IsLoopback)))
            throw new InvalidOperationException("نشانی Keycloak باید HTTPS باشد؛ HTTP فقط برای loopback مجاز است.");
        var baseUri = authorityUri.GetLeftPart(UriPartial.Authority);
        var clientId = configuration["Sso:ClientId"] ?? configuration["Authentication:ClientId"] ?? throw new InvalidOperationException("Sso:ClientId برای مدیریت Keycloak لازم است.");
        var clientSecret = configuration["Sso:ClientSecret"] ?? configuration["Authentication:ClientSecret"] ?? throw new InvalidOperationException("Sso:ClientSecret برای مدیریت Keycloak لازم است.");

        using var tokenRequest = new HttpRequestMessage(HttpMethod.Post, $"{authorityUri.ToString().TrimEnd('/')}/protocol/openid-connect/token")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "client_credentials",
                ["client_id"] = clientId,
                ["client_secret"] = clientSecret
            })
        };
        using var tokenResponse = await http.SendAsync(tokenRequest, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (!tokenResponse.IsSuccessStatusCode) throw new InvalidOperationException($"دریافت توکن مدیریتی Keycloak ناموفق بود (کد {(int)tokenResponse.StatusCode}).");
        await using var tokenBody = await tokenResponse.Content.ReadAsStreamAsync(cancellationToken);
        using var tokenJson = await JsonDocument.ParseAsync(tokenBody, cancellationToken: cancellationToken);
        var token = tokenJson.RootElement.TryGetProperty("access_token", out var tokenValue) ? tokenValue.GetString() : null;
        if (string.IsNullOrWhiteSpace(token)) throw new InvalidOperationException("پاسخ Keycloak توکن مدیریتی معتبر نداشت.");

        var parts = request.DisplayName.Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        var payload = JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["username"] = request.Username,
            ["email"] = request.Email,
            ["firstName"] = parts.ElementAtOrDefault(0) ?? request.DisplayName,
            ["lastName"] = parts.ElementAtOrDefault(1) ?? "-",
            ["enabled"] = true,
            ["emailVerified"] = false,
            ["requiredActions"] = request.RequirePasswordChange ? new[] { "UPDATE_PASSWORD" } : []
        });
        using var create = new HttpRequestMessage(HttpMethod.Post, $"{baseUri}/admin/realms/{Uri.EscapeDataString(realm)}/users")
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json")
        };
        create.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var createResponse = await http.SendAsync(create, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (createResponse.StatusCode == HttpStatusCode.Conflict) throw new InvalidOperationException("کاربری با این نام کاربری از قبل در SSO وجود دارد.");
        if (!createResponse.IsSuccessStatusCode) throw new InvalidOperationException($"ایجاد کاربر در Keycloak ناموفق بود (کد {(int)createResponse.StatusCode}).");
        var location = createResponse.Headers.Location?.ToString();
        var subject = location?.Split('/', StringSplitOptions.RemoveEmptyEntries).LastOrDefault();
        if (string.IsNullOrWhiteSpace(subject)) throw new InvalidOperationException("شناسه کاربر ساخته‌شده در پاسخ Keycloak یافت نشد.");

        var passwordPayload = JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["type"] = "password",
            ["value"] = request.TemporaryPassword,
            ["temporary"] = request.RequirePasswordChange
        });
        using var reset = new HttpRequestMessage(HttpMethod.Put, $"{baseUri}/admin/realms/{Uri.EscapeDataString(realm)}/users/{Uri.EscapeDataString(subject)}/reset-password")
        {
            Content = new StringContent(passwordPayload, Encoding.UTF8, "application/json")
        };
        reset.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var resetResponse = await http.SendAsync(reset, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (!resetResponse.IsSuccessStatusCode) throw new InvalidOperationException($"کاربر در Keycloak ساخته شد اما ثبت رمز موقت ناموفق بود (کد {(int)resetResponse.StatusCode}).");
        return new SsoUserResult(subject, "keycloak-admin", true, true, "کاربر در Keycloak ساخته شد و رمز موقت با الزام تغییر در ورود اول ثبت شد.");
    }
}
