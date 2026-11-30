using System.Net;
using System.Net.Http.Json;
using ContactDav.Tests.Server;
using Xunit;

namespace ContactDav.Tests.Dav;

/// <summary>
/// A fresh Production install without any auth source must be closed:
/// the "open" convenience mode exists only in Development (or Auth:AllowAnonymous=true).
/// The UI shell and /auth/status stay public so the SPA can render its login state.
/// </summary>
public class ProductionAuthTests : IDisposable
{
    readonly ServerFixture fixture = new(environment: "Production");

    public ProductionAuthTests() => fixture.CreateClient();

    public void Dispose() => fixture.Dispose();

    [Fact]
    public async Task FreshProductionInstall_Closed()
    {
        var client = fixture.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/contacts")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.SendAsync(new HttpRequestMessage(new HttpMethod("PROPFIND"), "/dav/") { Headers = { { "Depth", "0" } } })).StatusCode);

        // UI shell and status stay public (no data without auth)
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/auth/status")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/healthz")).StatusCode);

        // token creation is closed too — nobody can "capture" the server
        var created = await client.PostAsJsonAsync("/api/tokens", new { name = "hijack" });
        Assert.Equal(HttpStatusCode.Unauthorized, created.StatusCode);
    }

    [Fact]
    public async Task Production_WithConfigBasic_Works()
    {
        using var configured = new ServerFixture(enableAuth: true, environment: "Production");
        var client = configured.CreateClient();
        client.DefaultRequestHeaders.Authorization = new(
            "Basic", Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("alex:secret-пароль")));

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/contacts")).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("/api/tokens", new { name = "prod-token" })).StatusCode);
    }
}
