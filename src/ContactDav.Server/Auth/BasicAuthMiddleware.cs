using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace ContactDav.Server.Auth;

/// <summary>
/// Unified access matrix:
///   /dav, /.well-known — Basic only (config password or app token); OIDC cookies are not accepted;
///   /api              — Basic or OIDC session;
///   UI (shell/assets) — open when OIDC is configured (the SPA checks /auth/status itself), otherwise Basic;
///   /healthz, /auth   — always open.
/// Access is fully open only on a clean install: no config password, no tokens, no OIDC.
/// </summary>
public sealed class BasicAuthMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext ctx, IConfiguration config, Storage.IAppTokenStore tokens)
    {
        var path = ctx.Request.Path;
        if (path.StartsWithSegments("/healthz") || path.StartsWithSegments("/auth"))
        {
            await next(ctx);
            return;
        }

        var configUser = config["Auth:Username"];
        var configPassword = config["Auth:Password"];
        var configAuth = !string.IsNullOrEmpty(configUser) && !string.IsNullOrEmpty(configPassword);
        var tokenAuth = tokens.AnyExist();
        var hasBasicSources = configAuth || tokenAuth;
        var oidcConfigured = !string.IsNullOrEmpty(config["Oidc:Authority"]);

        var isDav = path.StartsWithSegments("/dav") || path.StartsWithSegments("/.well-known");
        var isApi = path.StartsWithSegments("/api");

        if (isDav)
        {
            // DAV clients only speak Basic; browser sessions have no effect here.
            // Open only on a clean dev install: no OIDC, no Basic sources.
            if (!hasBasicSources && !oidcConfigured)
            {
                await next(ctx);
                return;
            }
            if (ValidBasic(ctx, configAuth, configUser, configPassword, tokens))
            {
                await next(ctx);
                return;
            }
            Challenge(ctx);
            return;
        }

        if (isApi)
        {
            if (ctx.User.Identity?.IsAuthenticated == true) // OIDC session
            {
                await next(ctx);
                return;
            }
            if (ValidBasic(ctx, configAuth, configUser, configPassword, tokens))
            {
                await next(ctx);
                return;
            }
            // open only on a clean dev install: no OIDC, no Basic sources
            if (!hasBasicSources && !oidcConfigured)
            {
                await next(ctx);
                return;
            }
            Challenge(ctx);
            return;
        }

        // UI: with OIDC the shell is open; the SPA checks the session via /auth/status itself
        if (oidcConfigured || !hasBasicSources)
        {
            await next(ctx);
            return;
        }
        if (ValidBasic(ctx, configAuth, configUser, configPassword, tokens))
        {
            await next(ctx);
            return;
        }
        Challenge(ctx);
    }

    static bool ValidBasic(HttpContext ctx, bool configAuth, string? configUser, string? configPassword, Storage.IAppTokenStore tokens)
    {
        if (ParseBasic(ctx.Request.Headers.Authorization.ToString()) is not (var user, var password))
            return false;
        if (configAuth && FixedEquals(user, configUser!) && FixedEquals(password, configPassword!))
            return true;
        if (tokens.Verify(user, password))
            return true;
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
