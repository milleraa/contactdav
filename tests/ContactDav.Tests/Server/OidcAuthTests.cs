using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ContactDav.Tests.Server;
using Xunit;

namespace ContactDav.Tests.Dav;

public class OidcAuthTests : IDisposable
{
    readonly ServerFixture fixture = new(enableOidc: true);

    public OidcAuthTests()
    {
        fixture.CreateClient(); // warm up the host
        Assert.NotNull(fixture.Oidc);
    }

    public void Dispose()
    {
        fixture.Oidc?.Dispose();
        fixture.Dispose();
    }

    static async Task<JsonElement> StatusAsync(OidcFlowClient flow)
    {
        var response = await flow.FollowGetAsync("/auth/status");
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
    }

    [Fact]
    public async Task Login_FullOidcFlow_SetsSession()
    {
        using var flow = new OidcFlowClient(fixture, fixture.Oidc!);

        // login → IdP authorize → callback → cookie → redirect to "/"
        var final = await flow.FollowGetAsync("/auth/login");
        var body = await final.Content.ReadAsStringAsync();
        Assert.True(HttpStatusCode.OK == final.StatusCode,
            $"status={final.StatusCode}; body={body[..Math.Min(1200, body.Length)]}");
        Assert.True(flow.Cookies.ContainsKey(".AspNetCore.Cookies"),
            $"auth cookie отсутствует; cookies=[{string.Join(",", flow.Cookies.Keys)}]");

        var status = await StatusAsync(flow);
        Assert.True(status.GetProperty("authenticated").GetBoolean());
        Assert.Equal("Тестовый Юзер", status.GetProperty("name").GetString());
    }

    [Fact]
    public async Task WithSession_ApiAllowed_WithoutSession_401()
    {
        using var flow = new OidcFlowClient(fixture, fixture.Oidc!);
        await flow.FollowGetAsync("/auth/login");

        using var authed = new HttpClient(new InlineDispatch(fixture, flow)) { BaseAddress = new Uri("http://localhost/") };
        var api = await authed.GetAsync("/api/contacts");
        Assert.Equal(HttpStatusCode.OK, api.StatusCode);

        // without a session — 401
        using var anonymous = new OidcFlowClient(fixture, fixture.Oidc!);
        using var anon = new HttpClient(new InlineDispatch(fixture, anonymous)) { BaseAddress = new Uri("http://localhost/") };
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/contacts")).StatusCode);
    }

    [Fact]
    public async Task WithSession_CanCreateDavToken_ThenDavWorks_WithTokenNotWithCookie()
    {
        using var flow = new OidcFlowClient(fixture, fixture.Oidc!);
        await flow.FollowGetAsync("/auth/login");

        // create a token the UI way: with the session
        using var authed = new HttpClient(new InlineDispatch(fixture, flow)) { BaseAddress = new Uri("http://localhost/") };
        var created = await authed.PostAsJsonAsync("/api/tokens", new { name = "davx5" });
        var createdBody = await created.Content.ReadAsStringAsync();
        Assert.True(HttpStatusCode.Created == created.StatusCode,
            $"status={created.StatusCode}; body={createdBody[..Math.Min(1000, createdBody.Length)]}");
        var token = JsonDocument.Parse(await created.Content.ReadAsStringAsync()).RootElement;
        var secret = token.GetProperty("secret").GetString()!;

        // DAV does not accept an OIDC cookie: 401
        var cookiePropfind = await authed.SendAsync(
            new HttpRequestMessage(new HttpMethod("PROPFIND"), "/dav/") { Headers = { { "Depth", "0" } } });
        Assert.Equal(HttpStatusCode.Unauthorized, cookiePropfind.StatusCode);

        // DAV does accept an app token: 207
        var davClient = fixture.CreateClient();
        davClient.DefaultRequestHeaders.Authorization = new(
            "Basic", Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes($"davx5:{secret}")));
        var propfind = await davClient.SendAsync(
            new HttpRequestMessage(new HttpMethod("PROPFIND"), "/dav/") { Headers = { { "Depth", "0" } } });
        Assert.Equal(HttpStatusCode.MultiStatus, propfind.StatusCode);

        // an OIDC session may delete even the last token — it can mint a new one itself
        var list = await authed.GetFromJsonAsync<JsonElement[]>("/api/tokens");
        var tokenId = Assert.Single(list!).GetProperty("id").GetString()!;
        Assert.Equal(HttpStatusCode.NoContent, (await authed.DeleteAsync($"/api/tokens/{tokenId}")).StatusCode);
    }

    [Fact]
    public async Task TwoSubjects_HaveIndependentBooksCalendarsAndDevicePasswords()
    {
        using var aliceFlow = new OidcFlowClient(fixture, fixture.Oidc!);
        await aliceFlow.FollowGetAsync("/auth/login");
        fixture.Oidc!.UserId = "another-subject"; // same display name
        using var bobFlow = new OidcFlowClient(fixture, fixture.Oidc);
        await bobFlow.FollowGetAsync("/auth/login");
        using var alice = new HttpClient(new InlineDispatch(fixture, aliceFlow)) { BaseAddress = new("http://localhost/") };
        using var bob = new HttpClient(new InlineDispatch(fixture, bobFlow)) { BaseAddress = alice.BaseAddress };

        async Task<(HttpClient Client, string Id)> Device(HttpClient owner)
        {
            var created = await owner.PostAsJsonAsync("/api/tokens", new { name = "phone" });
            created.EnsureSuccessStatusCode();
            var token = await created.Content.ReadFromJsonAsync<JsonElement>();
            var dav = fixture.CreateClient();
            dav.DefaultRequestHeaders.Authorization = new("Basic", Convert.ToBase64String(
                System.Text.Encoding.UTF8.GetBytes("phone:" + token.GetProperty("secret").GetString())));
            return (dav, token.GetProperty("id").GetString()!);
        }

        var (aliceDav, aliceId) = await Device(alice);
        var (bobDav, _) = await Device(bob);
        Assert.Single((await bob.GetFromJsonAsync<JsonElement[]>("/api/tokens"))!);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.DeleteAsync("/api/tokens/" + aliceId)).StatusCode);
        const string path = "/dav/contacts/shared.vcf";
        static StringContent Card(string name) => new($"BEGIN:VCARD\r\nVERSION:3.0\r\nUID:shared\r\nFN:{name}\r\nBDAY:2000-01-01\r\nEND:VCARD\r\n");
        (await aliceDav.PutAsync(path, Card("Alice"))).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NotFound, (await bobDav.GetAsync(path)).StatusCode);
        Assert.Empty((await bob.GetFromJsonAsync<JsonElement[]>("/api/contacts"))!);
        Assert.Equal(HttpStatusCode.OK, (await aliceDav.GetAsync("/dav/events/bday-shared.vcf.ics")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bobDav.GetAsync("/dav/events/bday-shared.vcf.ics")).StatusCode);
        (await bobDav.PutAsync(path, Card("Bob"))).EnsureSuccessStatusCode();
        Assert.Contains("Alice", await aliceDav.GetStringAsync(path));
        Assert.Contains("Bob", await bobDav.GetStringAsync(path));
        (await alice.DeleteAsync("/api/tokens/" + aliceId)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await aliceDav.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await bobDav.GetAsync(path)).StatusCode);
    }

    [Fact]
    public async Task UiShell_OpenWithoutSession()
    {
        using var anonymous = new OidcFlowClient(fixture, fixture.Oidc!);
        var response = await anonymous.FollowGetAsync("/");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode); // serves index.html; the SPA decides about login itself
        Assert.Contains("<!doctype html>", (await response.Content.ReadAsStringAsync()).ToLowerInvariant());
    }

    [Fact]
    public async Task Logout_ClearsSession()
    {
        using var flow = new OidcFlowClient(fixture, fixture.Oidc!);
        await flow.FollowGetAsync("/auth/login");
        Assert.True(flow.Cookies.ContainsKey(".AspNetCore.Cookies"));

        await flow.FollowGetAsync("/auth/logout");
        Assert.False(flow.Cookies.ContainsKey(".AspNetCore.Cookies"));

        var status = await StatusAsync(flow);
        Assert.False(status.GetProperty("authenticated").GetBoolean());
    }

    [Fact]
    public async Task Login_WithoutOidcConfigured_BasicChallenge()
    {
        using var plain = new ServerFixture();
        var response = await plain.CreateClient().GetAsync("/auth/login");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Contains("Basic", response.Headers.WwwAuthenticate.Single().Scheme);
    }

    /// <summary>Repeats requests with the same cookies by cloning them (a request cannot be sent twice).</summary>
    sealed class InlineDispatch(ServerFixture fixture, OidcFlowClient flow) : HttpMessageHandler
    {
        readonly HttpClient appClient = new(fixture.Server.CreateHandler(), disposeHandler: false);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            // the outer HttpClient already marked the request as sent — clone it
            var clone = new HttpRequestMessage(request.Method, request.RequestUri)
            {
                Content = request.Content, // content is reused as-is, headers included
            };
            foreach (var header in request.Headers)
                clone.Headers.TryAddWithoutValidation(header.Key, header.Value);
            if (flow.Cookies.Count > 0)
                clone.Headers.Add("Cookie", string.Join("; ", flow.Cookies.Select(c => $"{c.Key}={c.Value}")));
            return appClient.SendAsync(clone, cancellationToken);
        }
    }
}
