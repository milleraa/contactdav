using System.Net;
using ContactDav.Tests.Server;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace ContactDav.Tests.Dav;

/// <summary>
/// Behind TLS-terminating proxies (Traefik + Let's Encrypt) the app sees plain HTTP.
/// With ASPNETCORE_FORWARDEDHEADERS_ENABLED=true the OIDC redirect_uri must follow
/// X-Forwarded-Proto, otherwise PocketId/Authelia reject the http:// callback.
/// </summary>
public class ForwardedHeadersTests : IDisposable
{
    readonly ServerFixture fixture;

    public ForwardedHeadersTests()
    {
        Environment.SetEnvironmentVariable("ASPNETCORE_FORWARDEDHEADERS_ENABLED", "true");
        fixture = new ServerFixture(enableOidc: true);
        fixture.CreateClient();
    }

    public void Dispose()
    {
        fixture.Oidc?.Dispose();
        fixture.Dispose();
        Environment.SetEnvironmentVariable("ASPNETCORE_FORWARDEDHEADERS_ENABLED", null);
    }

    [Fact]
    public async Task LoginRedirectUri_FollowsForwardedProto()
    {
        var client = fixture.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
        });

        var request = new HttpRequestMessage(HttpMethod.Get, "http://localhost/auth/login");
        request.Headers.Add("X-Forwarded-Proto", "https");
        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        var location = response.Headers.Location!.ToString();
        Assert.Contains("https://id.test/authorize", location);

        var redirectUri = System.Web.HttpUtility.ParseQueryString(location[(location.IndexOf('?') + 1)..])["redirect_uri"];
        Assert.Equal("https://localhost/signin-oidc", redirectUri);
    }
}
