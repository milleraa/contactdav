using System.Net;
using System.Text;
using ContactDav.Tests.Server;
using Xunit;

namespace ContactDav.Tests.Dav;

public class AuthTests : IDisposable
{
    readonly ServerFixture fixture = new(enableAuth: true);

    public AuthTests() => fixture.CreateClient();

    public void Dispose() => fixture.Dispose();

    static HttpClient AuthedClient(ServerFixture fixture)
    {
        var client = fixture.CreateClient();
        var token = Convert.ToBase64String(Encoding.UTF8.GetBytes("alex:secret-пароль"));
        client.DefaultRequestHeaders.Authorization = new("Basic", token);
        return client;
    }

    [Fact]
    public async Task Dav_WithoutCredentials_401WithBasicChallenge()
    {
        var response = await fixture.CreateClient().PropfindAsync("/dav/");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Contains("Basic", response.Headers.WwwAuthenticate.Single().Scheme);
    }

    [Fact]
    public async Task Dav_WithCredentials_207()
    {
        var response = await AuthedClient(fixture).PropfindAsync("/dav/");
        Assert.Equal(HttpStatusCode.MultiStatus, response.StatusCode);
    }

    [Fact]
    public async Task Dav_WrongPassword_401()
    {
        var client = fixture.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes("alex:wrong")));
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PropfindAsync("/dav/")).StatusCode);
    }

    [Fact]
    public async Task BasicLogin_WithValidCredentials_RedirectsToUi()
    {
        using var client = fixture.CreateClient(new() { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Authorization = new("Basic",
            Convert.ToBase64String(Encoding.UTF8.GetBytes("alex:secret-пароль")));
        using var response = await client.GetAsync("/auth/login");
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/", response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task Healthz_IsPublic()
    {
        Assert.Equal(HttpStatusCode.OK, (await fixture.CreateClient().GetAsync("/healthz")).StatusCode);
    }

    [Fact]
    public async Task Api_WithoutCredentials_401()
    {
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await fixture.CreateClient().GetAsync("/api/contacts")).StatusCode);
    }
}
