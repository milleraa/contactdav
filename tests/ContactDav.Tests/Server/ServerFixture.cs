using ContactDav.Server.Storage;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace ContactDav.Tests.Server;

/// <summary>
/// Application fixture with an isolated temp SQLite database per instance.
/// Create <see cref="CreateClient"/> lazily builds the host, so auth settings
/// must be applied before the first request.
/// </summary>
public sealed class ServerFixture(
    bool enableAuth = false,
    bool enableOidc = false,
    string? locale = null,
    string environment = "Development") : WebApplicationFactory<Program>
{
    public string DbPath { get; } =
        Path.Combine(Path.GetTempPath(), $"contactdav-it-{Guid.NewGuid():N}.db");

    /// <summary>Pipeline trace: method, path, endpoint, status (enabled via Debug:TraceFile).</summary>
    public string TraceFile { get; } = $"contactdav-it-{Guid.NewGuid():N}.txt";

    public FakeOidcServer? Oidc { get; } = enableOidc ? new FakeOidcServer() : null;

    public IReadOnlyList<string> ReadTrace()
    {
        try { return File.ReadAllLines(TraceFile); }
        catch (FileNotFoundException) { return []; }
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(environment);
        builder.UseSetting("Database:Path", DbPath);
        builder.UseSetting("Debug:TraceFile", TraceFile);
        if (locale is not null)
            builder.UseSetting("Ui:DefaultLocale", locale);
        if (enableAuth)
        {
            builder.UseSetting("Auth:Username", "alex");
            builder.UseSetting("Auth:Password", "secret-пароль");
        }
        if (enableOidc)
        {
            builder.UseSetting("Oidc:Authority", FakeOidcServer.Issuer);
            builder.UseSetting("Oidc:ClientId", FakeOidcServer.ClientId);
            builder.UseSetting("Oidc:ClientSecret", FakeOidcServer.ClientSecret);
            builder.ConfigureServices(services => services.AddSingleton<IPostConfigureOptions<OpenIdConnectOptions>>(
                new BackchannelPostConfigure(Oidc!.CreateHandler())));
        }
    }

    /// <summary>
    /// Routes the OIDC handler's HTTP requests to the in-process fake IdP.
    /// AddOpenIdConnect builds a ConfigurationManager with its own HttpClient during Configure,
    /// so PostConfigure rebuilds it entirely.
    /// </summary>
    sealed class BackchannelPostConfigure(HttpMessageHandler handler) : IPostConfigureOptions<OpenIdConnectOptions>
    {
        public void PostConfigure(string? name, OpenIdConnectOptions options)
        {
            options.Backchannel = new HttpClient(handler);
            options.RequireHttpsMetadata = false; // TestServer without TLS
            options.ConfigurationManager = new ConfigurationManager<OpenIdConnectConfiguration>(
                $"{FakeOidcServer.Issuer}/.well-known/openid-configuration",
                new OpenIdConnectConfigurationRetriever(),
                options.Backchannel);
        }
    }

    protected override void Dispose(bool disposing)
    {
        try
        {
            SqliteContactStore.DeleteDatabase(DbPath);
            if (Directory.Exists(DbPath + ".accounts")) Directory.Delete(DbPath + ".accounts", true);
            if (File.Exists(TraceFile))
                File.Delete(TraceFile);
        }
        catch { /* best effort */ }
        base.Dispose(disposing);
    }
}
