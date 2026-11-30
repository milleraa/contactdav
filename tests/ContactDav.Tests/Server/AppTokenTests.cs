using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ContactDav.Server.Api;
using ContactDav.Tests.Server;
using Xunit;

namespace ContactDav.Tests.Api;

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
        var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;
        return (root.GetProperty("id").GetString()!,
               root.GetProperty("name").GetString()!,
               root.GetProperty("secret").GetString()!);
    }

    static HttpClient WithToken(ServerFixture fixture, string name, string secret)
    {
        var client = fixture.CreateClient();
        client.DefaultRequestHeaders.Authorization = new(
            "Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{name}:{secret}")));
        return client;
    }

    [Fact]
    public async Task Token_Lifecycle_SecretShownOnlyOnCreate()
    {
        // Before any token exists access is open (bootstrap); create the first token
        var bootstrap = fixture.CreateClient();
        var (id, name, secret) = await CreateTokenAsync(bootstrap, "davx5-телефон");

        Assert.Equal("davx5-телефон", name);
        Assert.StartsWith("ct_", secret);
        Assert.True(secret.Length >= 40, "secret must be a long random string");

        // Once a token exists, management requires auth — use the token itself
        var authed = WithToken(fixture, name, secret);
        // a second token: we will delete the first one, so we need another for further requests
        var (_, nameWeb, secretWeb) = await CreateTokenAsync(authed, "web");
        var authedWeb = WithToken(fixture, nameWeb, secretWeb);

        // The list contains no secret, only the prefix
        var list = await authed.GetFromJsonAsync<JsonElement[]>("/api/tokens", Json);
        Assert.Equal(2, list!.Length);
        var token = Assert.Single(list, t => t.GetProperty("name").GetString() == "davx5-телефон");
        Assert.StartsWith("ct_", token.GetProperty("prefix").GetString());
        Assert.False(token.TryGetProperty("secret", out _));

        Assert.Equal(HttpStatusCode.NoContent, (await authed.DeleteAsync($"/api/tokens/{id}")).StatusCode);
        var after = await authedWeb.GetFromJsonAsync<JsonElement[]>("/api/tokens", Json);
        Assert.Single(after!, t => t.GetProperty("name").GetString() == "web");
    }

    [Fact]
    public async Task Token_GrantsAccessToDavAndApi()
    {
        // Before any token exists access is open (bootstrap); create a token
        var open = fixture.CreateClient();
        var (_, name, secret) = await CreateTokenAsync(open, "korganizer");

        // Now access is closed: without a token — 401
        Assert.Equal(HttpStatusCode.Unauthorized, (await open.GetAsync("/api/contacts")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await open.SendAsync(new HttpRequestMessage(new HttpMethod("PROPFIND"), "/dav/") { Headers = { { "Depth", "0" } } })).StatusCode);

        // With the token both DAV and the API work
        var authed = WithToken(fixture, name, secret);
        Assert.Equal(HttpStatusCode.MultiStatus,
            (await authed.SendAsync(new HttpRequestMessage(new HttpMethod("PROPFIND"), "/dav/") { Headers = { { "Depth", "0" } } })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await authed.GetAsync("/api/contacts")).StatusCode);

        // Wrong secret — 401
        var badSecret = WithToken(fixture, name, "ct_wrong");
        Assert.Equal(HttpStatusCode.Unauthorized, (await badSecret.GetAsync("/api/contacts")).StatusCode);
    }

    [Fact]
    public async Task Token_LastUsedIsTracked()
    {
        var bootstrap = fixture.CreateClient();
        var (_, name, secret) = await CreateTokenAsync(bootstrap, "phone");

        var authed = WithToken(fixture, name, secret);
        await authed.GetAsync("/api/contacts");

        var list = await authed.GetFromJsonAsync<JsonElement[]>("/api/tokens", Json);
        var token = Assert.Single(list!);
        Assert.True(token.GetProperty("lastUsedAt").ValueKind != JsonValueKind.Null,
            "lastUsedAt must be set after an authenticated request");
    }

    [Fact]
    public async Task Token_CanBeRevoked_ThenStopsWorking()
    {
        var bootstrap = fixture.CreateClient();
        var (idA, nameA, secretA) = await CreateTokenAsync(bootstrap, "old-phone");
        var (_, nameB, secretB) = await CreateTokenAsync(WithToken(fixture, nameA, secretA), "new-phone");

        // The last remaining token cannot be revoked — the server must not reopen
        var authedB = WithToken(fixture, nameB, secretB);
        Assert.Equal(HttpStatusCode.NoContent, (await authedB.DeleteAsync($"/api/tokens/{idA}")).StatusCode);

        var authedA = WithToken(fixture, nameA, secretA);
        Assert.Equal(HttpStatusCode.Unauthorized, (await authedA.GetAsync("/api/contacts")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await authedB.GetAsync("/api/contacts")).StatusCode);

        // Deleting the very last one → 409
        var list = await authedB.GetFromJsonAsync<JsonElement[]>("/api/tokens", Json);
        var lastId = Assert.Single(list!).GetProperty("id").GetString()!;
        Assert.Equal(HttpStatusCode.Conflict, (await authedB.DeleteAsync($"/api/tokens/{lastId}")).StatusCode);
    }
}
