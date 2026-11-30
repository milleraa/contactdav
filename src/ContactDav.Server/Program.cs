using System.Text.Json;
using ContactDav.Server.Api;
using ContactDav.Server.Auth;
using ContactDav.Server.Dav;
using ContactDav.Server.Localization;
using ContactDav.Server.Storage;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Authentication;

var builder = WebApplication.CreateBuilder(args);

AppStrings.Configure(builder.Configuration["Ui:DefaultLocale"]); // env: Ui__DefaultLocale (ru|en)

var databasePath = builder.Configuration["Database:Path"] ?? "data/contactdav.db";
builder.Services.AddScoped<AccountScope>();
builder.Services.AddScoped<IContactStore>(sp => new SqliteContactStore(
    sp.GetRequiredService<AccountScope>().ContactsPath(databasePath)));
builder.Services.AddSingleton<IAppTokenStore>(new SqliteAppTokenStore(databasePath));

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

app.MapGet("/auth/login", async (HttpContext ctx) =>
{
    if (ctx.User.Identity?.IsAuthenticated == true)
    {
        ctx.Response.Redirect("/");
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
