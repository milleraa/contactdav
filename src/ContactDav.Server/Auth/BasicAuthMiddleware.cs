using System.Net;
using System.Security.Cryptography;
using System.Text;
using ContactDav.Server.Storage;
using Microsoft.AspNetCore.Http;

namespace ContactDav.Server.Auth;

/// <summary>
/// Unified access matrix:
///   /dav, /.well-known — Basic only (config password or app token); OIDC cookies are not accepted;
///   /api              — Basic or OIDC session;
///   UI (shell/assets) — always open (static files only; the SPA checks /auth/status itself);
///   /healthz, /auth   — always open.
/// The anonymous "open" mode exists only in Development (or with Auth:AllowAnonymous=true):
/// a fresh Production install without any auth source is closed.
/// On success, the credential source is recorded in HttpContext.Items["AuthSource"]:
/// "config" | "token" | "oidc" | "open" — API endpoints use it for finer-grained rules.
/// </summary>
public sealed class BasicAuthMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(
        HttpContext ctx,
        Microsoft.AspNetCore.Hosting.IWebHostEnvironment env,
        IConfiguration config,
        IAppTokenStore tokens, AccountScope account)
    {
        if ((ctx.Request.Path == "/auth/login" || ctx.Request.Path == "/auth/login/") &&
            string.IsNullOrEmpty(config["Oidc:Authority"]))
        {
            var username = config["Auth:Username"];
            var password = config["Auth:Password"];
            var configured = !string.IsNullOrEmpty(username) && !string.IsNullOrEmpty(password);
            if (ValidBasic(ctx, configured, username, password, tokens, out _, out _))
                ctx.Response.Redirect("/");
            else
                Challenge(ctx);
            return;
        }

        if (ctx.Request.Path.StartsWithSegments("/healthz") || ctx.Request.Path.StartsWithSegments("/auth"))
        {
            await next(ctx);
            return;
        }

        var configUser = config["Auth:Username"];
        var configPassword = config["Auth:Password"];
        var configAuth = !string.IsNullOrEmpty(configUser) && !string.IsNullOrEmpty(configPassword);
        var oidcConfigured = !string.IsNullOrEmpty(config["Oidc:Authority"]);
        var openMode = env.IsDevelopment() ||
                      string.Equals(config["Auth:AllowAnonymous"], "true", StringComparison.OrdinalIgnoreCase);

        var isDav = ctx.Request.Path.StartsWithSegments("/dav") || ctx.Request.Path.StartsWithSegments("/.well-known");
        var isApi = ctx.Request.Path.StartsWithSegments("/api");

        if (ctx.User.Identity?.IsAuthenticated == true && !isDav)
        {
            var sub = ctx.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier);
            if (sub is null || string.IsNullOrEmpty(sub.Value))
            {
                ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }
            account.Bind(AccountScope.Oidc(sub.Issuer, sub.Value));
            ctx.Items["AuthSource"] = "oidc";
            await next(ctx);
            return;
        }

        if (isDav || isApi)
        {
            // open only for a Development-style install: no OIDC, no Basic sources
            if (!configAuth && !oidcConfigured && openMode && !tokens.AnyExist())
            {
                account.Bind(AccountScope.Local);
                ctx.Items["AuthSource"] = "open";
                await next(ctx);
                return;
            }
            if (ValidBasic(ctx, configAuth, configUser, configPassword, tokens, out var source, out var owner))
            {
                account.Bind(owner);
                ctx.Items["AuthSource"] = source;
                await next(ctx);
                return;
            }
            Challenge(ctx);
            return;
        }

        // UI shell: static assets only, no data without an authenticated /api call
        await next(ctx);
    }

    static bool ValidBasic(
        HttpContext ctx, bool configAuth, string? configUser, string? configPassword,
        IAppTokenStore tokens, out string source, out string owner)
    {
        source = "";
        owner = AccountScope.Local;
        if (ParseBasic(ctx.Request.Headers.Authorization.ToString()) is not (var user, var password))
            return false;
        if (configAuth && FixedEquals(user, configUser!) && FixedEquals(password, configPassword!))
        {
            source = "config";
            return true;
        }
        if (tokens.Verify(user, password) is string tokenOwner)
        {
            owner = tokenOwner;
            source = "token";
            return true;
        }
        return false;
    }

    static void Challenge(HttpContext ctx)
    {
        ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
        ctx.Response.Headers.WWWAuthenticate = "Basic realm=\"ContactDav\", charset=\"UTF-8\"";
    }

    static (string user, string password)? ParseBasic(string header)
    {
        if (!header.StartsWith("Basic ", StringComparison.OrdinalIgnoreCase))
            return null;
        try
        {
            var decoded = Encoding.UTF8.GetString(Convert.FromBase64String(header["Basic ".Length..].Trim()));
            var separator = decoded.IndexOf(':');
            return separator < 0 ? null : (decoded[..separator], decoded[(separator + 1)..]);
        }
        catch (FormatException)
        {
            return null;
        }
    }

    static bool FixedEquals(string a, string b) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(a), Encoding.UTF8.GetBytes(b));
}
