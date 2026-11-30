using System.Text.Json;
using ContactDav.Server.Api;
using ContactDav.Server.Auth;
using ContactDav.Server.Dav;
using ContactDav.Server.Localization;
using ContactDav.Server.Storage;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Http; // ChallengeAsync/SignInAsync extensions via HttpExtensions? no: they live in AuthenticationHttpContextExtensions (namespace Microsoft.AspNetCore.Authentication)
using Microsoft.AspNetCore.Authentication;

var builder = WebApplication.CreateBuilder(args);

AppStrings.Configure(builder.Configuration["Ui:DefaultLocale"]); // env: Ui__DefaultLocale (ru|en)

var databasePath = builder.Configuration["Database:Path"] ?? "data/contactdav.db";
builder.Services.AddSingleton<IContactStore>(sp => new SqliteContactStore(databasePath));
builder.Services.AddSingleton<IAppTokenStore>(sp => new SqliteAppTokenStore(databasePath));

// OIDC (PocketId, Authelia, …) — for the browser UI; DAV clients use app tokens (Basic).
var oidcAuthority = builder.Configuration["Oidc:Authority"];
if (!string.IsNullOrEmpty(oidcAuthority))
{
    builder.Services
        .AddAuthentication(options =>
        {
            options.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
            options.DefaultChallengeScheme = OpenIdConnectDefaults.AuthenticationScheme;
        })
        .AddCookie()
        .AddOpenIdConnect(options =>
        {
            options.Authority = oidcAuthority;
            options.ClientId = builder.Configuration["Oidc:ClientId"];
            options.ClientSecret = builder.Configuration["Oidc:ClientSecret"];
            options.ResponseType = "code"; // authorization code + PKCE
            options.SaveTokens = false;
            options.CallbackPath = "/signin-oidc";
            options.Scope.Clear();
            options.Scope.Add("openid");
            options.Scope.Add("profile");
        });
}

var app = builder.Build();

var traceFile = app.Configuration["Debug:TraceFile"];
if (!string.IsNullOrEmpty(traceFile))
    app.Use(async (ctx, next) =>
    {
        await next();
        File.AppendAllText(traceFile,
            $"{ctx.Request.Method} {ctx.Request.Path} ep={ctx.GetEndpoint()?.DisplayName ?? "(none)"} -> {ctx.Response.StatusCode}\n");
    });

if (!string.IsNullOrEmpty(oidcAuthority))
    app.UseAuthentication();

app.UseMiddleware<BasicAuthMiddleware>();
app.UseStaticFiles();

DavDispatcher.Map(app);
ApiEndpoints.Map(app);

app.MapGet("/healthz", () => "ok");

// --- SPA session endpoints ---

app.MapGet("/auth/status", (HttpContext ctx) => Results.Json(new
{
    authenticated = ctx.User.Identity?.IsAuthenticated == true,
    name = ctx.User.FindFirst("name")?.Value ?? ctx.User.FindFirst("sub")?.Value,
    locale = AppStrings.LocaleCode,
}));

app.MapGet("/auth/login", async (HttpContext ctx, IConfiguration config) =>
{
    if (ctx.User.Identity?.IsAuthenticated == true)
    {
        ctx.Response.Redirect("/");
        return;
    }

    if (string.IsNullOrEmpty(config["Oidc:Authority"]))
    {
        // without OIDC the browser falls back to a Basic dialog
        ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
        ctx.Response.Headers.WWWAuthenticate = "Basic realm=\"ContactDav\", charset=\"UTF-8\"";
        return;
    }

    await ctx.ChallengeAsync(OpenIdConnectDefaults.AuthenticationScheme,
        new AuthenticationProperties { RedirectUri = "/" });
});

app.MapGet("/auth/logout", async (HttpContext ctx) =>
{
    if (ctx.User.Identity?.IsAuthenticated == true)
        await ctx.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    ctx.Response.Redirect("/");
});

app.Map("/api/{**path}", () => Results.NotFound());

app.MapFallbackToFile("index.html");

app.Run();

public partial class Program { }
