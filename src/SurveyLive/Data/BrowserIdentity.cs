using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;

namespace SurveyLive.Data;

public class BrowserIdentity(IHttpContextAccessor accessor, IDataProtectionProvider protection)
{
    private string? id;
    public string Id => id ??= ReadOrCreate();

    private string ReadOrCreate()
    {
        const string name = "SurveyLive.Browser";
        var context = accessor.HttpContext!;
        var protector = protection.CreateProtector(name);
        if (context.Request.Cookies.TryGetValue(name, out var cookie))
        {
            try { return protector.Unprotect(cookie); }
            catch (CryptographicException) { /* Start a new browser identity. */ }
        }

        var value = Guid.NewGuid().ToString("N");
        context.Response.Cookies.Append(name, protector.Protect(value), new CookieOptions
        {
            HttpOnly = true, IsEssential = true, SameSite = SameSiteMode.Lax,
            Secure = context.Request.IsHttps, MaxAge = TimeSpan.FromDays(365)
        });
        return value;
    }
}
