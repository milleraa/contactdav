using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ContactDav.Tests.Server;
using Xunit;

namespace ContactDav.Tests.Api;

/// <summary>
/// App tokens carry DATA access only. Management (create/revoke) is for the owner:
/// the configured Basic admin, an OIDC session, or an open Development install.
/// </summary>
public class AppTokenTests : IDisposable
{
    readonly ServerFixture fixture = new();

    public AppTokenTests() => fixture.CreateClient();

    public void Dispose() => fixture.Dispose();

    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    static async Task<(string Id, string Name, string Secret)> CreateTokenAsync(HttpClient client, string name)
    {
        var response = await client.PostAsJsonAsync("/api/tokens", new { name });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var root = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        return (root.GetProperty("id").GetString()!,
               root.GetProperty("name").GetString()!,
               root.GetProperty("secret").GetString()!);
    }

    static HttpClient Authed(ServerFixture fixture, string username, string password)
    {
        var client = fixture.CreateClient();
        client.DefaultRequestHeaders.Authorization = new(
            "Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{username}:{password}")));
        return client;
    }

    [Fact]
    public async Task Lifecycle_SecretShownOnlyOnCreate()
    {
        using var adminFixture = new ServerFixture(enableAuth: true);
        var admin = Authed(adminFixture, "alex", "secret-пароль");

        var (id, name, secret) = await CreateTokenAsync(admin, "davx5-телефон");
        Assert.Equal("davx5-телефон", name);
        Assert.StartsWith("ct_", secret);
        Assert.True(secret.Length >= 40, "secret must be a long random string");

        await CreateTokenAsync(admin, "web");

        // the list carries no secret, only the prefix
        var list = await admin.GetFromJsonAsync<JsonElement[]>("/api/tokens", Json);
        Assert.Equal(2, list!.Length);
        var token = Assert.Single(list, t => t.GetProperty("name").GetString() == "davx5-телефон");
        Assert.StartsWith("ct_", token.GetProperty("prefix").GetString());
        Assert.False(token.TryGetProperty("secret", out _));

        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/tokens/{id}")).StatusCode);
        var after = await admin.GetFromJsonAsync<JsonElement[]>("/api/tokens", Json);
        Assert.Single(after!, t => t.GetProperty("name").GetString() == "web");
    }

    [Fact]
    public async Task Token_CannotManageOtherTokens()
    {
        using var adminFixture = new ServerFixture(enableAuth: true);
        var admin = Authed(adminFixture, "alex", "secret-пароль");
        var (id, name, secret) = await CreateTokenAsync(admin, "phone");
        var authed = Authed(adminFixture, name, secret);

        // data access works
        Assert.Equal(HttpStatusCode.OK, (await authed.GetAsync("/api/contacts")).StatusCode);

        Assert.Equal(HttpStatusCode.Forbidden, (await authed.GetAsync("/api/tokens")).StatusCode);

        // A leaked token must not be able to mint or revoke tokens.
        var create = await authed.PostAsJsonAsync("/api/tokens", new { name = "minted" });
        Assert.Equal(HttpStatusCode.Forbidden, create.StatusCode);

        var delete = await authed.DeleteAsync($"/api/tokens/{id}");
        Assert.Equal(HttpStatusCode.Forbidden, delete.StatusCode);
    }

    [Fact]
    public async Task BootstrapInDevelopment_FirstTokenIsOpen_ThenAccessCloses()
    {
        // fresh Development install: anonymous bootstrap is allowed by design
        var bootstrap = fixture.CreateClient();
        var (_, name, secret) = await CreateTokenAsync(bootstrap, "korganizer");

        // once a token exists the install is closed for anonymous access
        Assert.Equal(HttpStatusCode.Unauthorized, (await bootstrap.GetAsync("/api/contacts")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await bootstrap.SendAsync(new HttpRequestMessage(new HttpMethod("PROPFIND"), "/dav/") { Headers = { { "Depth", "0" } } })).StatusCode);

        // the token itself: DAV and data API
        var authed = Authed(fixture, name, secret);
        Assert.Equal(HttpStatusCode.MultiStatus,
            (await authed.SendAsync(new HttpRequestMessage(new HttpMethod("PROPFIND"), "/dav/") { Headers = { { "Depth", "0" } } })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await authed.GetAsync("/api/contacts")).StatusCode);

        // wrong secret
        Assert.Equal(HttpStatusCode.Unauthorized, (await Authed(fixture, name, "ct_wrong").GetAsync("/api/contacts")).StatusCode);
    }

    [Fact]
    public async Task Token_LastUsedIsTracked()
    {
        using var adminFixture = new ServerFixture(enableAuth: true);
        var admin = Authed(adminFixture, "alex", "secret-пароль");
        var (_, name, secret) = await CreateTokenAsync(admin, "phone");

        await Authed(adminFixture, name, secret).GetAsync("/api/contacts");

        var list = await admin.GetFromJsonAsync<JsonElement[]>("/api/tokens", Json);
        var token = Assert.Single(list!);
        Assert.True(token.GetProperty("lastUsedAt").ValueKind != JsonValueKind.Null,
            "lastUsedAt must be set after an authenticated request");
    }

    [Fact]
    public async Task Token_CanBeRevoked_ThenStopsWorking_LastTokenDeletableByAdmin()
    {
        using var adminFixture = new ServerFixture(enableAuth: true);
        var admin = Authed(adminFixture, "alex", "secret-пароль");
        var (idA, nameA, secretA) = await CreateTokenAsync(admin, "old-phone");
        var (_, nameB, secretB) = await CreateTokenAsync(admin, "new-phone");

        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/tokens/{idA}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Authed(adminFixture, nameA, secretA).GetAsync("/api/contacts")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Authed(adminFixture, nameB, secretB).GetAsync("/api/contacts")).StatusCode);

        // deleting the very last token is fine for the config admin — the admin still authenticates
        var list = await admin.GetFromJsonAsync<JsonElement[]>("/api/tokens", Json);
        var lastId = Assert.Single(list!).GetProperty("id").GetString()!;
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/tokens/{lastId}")).StatusCode);
        Assert.Empty((await admin.GetFromJsonAsync<JsonElement[]>("/api/tokens", Json))!);
    }
}
