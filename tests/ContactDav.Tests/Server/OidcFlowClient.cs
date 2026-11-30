using System.Net;

namespace ContactDav.Tests.Server;

/// <summary>
/// Follows the login → IdP → callback → app redirect chain, dispatching
/// requests between TestServers by host and managing cookies by hand.
/// </summary>
public sealed class OidcFlowClient(ServerFixture fixture, FakeOidcServer idp) : IDisposable
{
    readonly Dictionary<string, string> cookies = new(StringComparer.OrdinalIgnoreCase);
    readonly HttpClient idpClient = new(idp.CreateHandler(), disposeHandler: false);
    readonly HttpClient appClient = new(fixture.Server.CreateHandler(), disposeHandler: false);

    public IReadOnlyDictionary<string, string> Cookies => cookies;

    public async Task<HttpResponseMessage> FollowGetAsync(string path, int maxHops = 10)
    {
        var response = await SendAsync(new HttpRequestMessage(HttpMethod.Get, Resolve(path)));
        for (var hop = 0; hop < maxHops; hop++)
        {
            if (response.StatusCode is not (HttpStatusCode.Found or HttpStatusCode.MovedPermanently or HttpStatusCode.TemporaryRedirect))
                return response;
            var location = response.Headers.Location;
            if (location is null)
                return response;
            response = await SendAsync(new HttpRequestMessage(HttpMethod.Get, Resolve(location)));
        }
        throw new InvalidOperationException("слишком много редиректов");
    }

    static Uri Resolve(string path) => new($"http://localhost{path}");

    static Uri Resolve(Uri location) =>
        location.IsAbsoluteUri ? location : new Uri(new Uri("http://localhost/"), location);

    async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request)
    {
        if (cookies.Count > 0)
            request.Headers.Add("Cookie", string.Join("; ", cookies.Select(c => $"{c.Key}={c.Value}")));

        var client = request.RequestUri!.Host == "id.test" ? idpClient : appClient;
        var response = await client.SendAsync(request);

        if (response.Headers.TryGetValues("Set-Cookie", out var setCookies))
            foreach (var setCookie in setCookies)
            {
            var parts = setCookie.Split(';');
            var nameValue = parts[0].Split('=', 2);
            if (nameValue.Length != 2)
                continue;
            // cookie removal (expires in the past) — drop it from the jar
            if (setCookie.Contains("expires=Thu, 01 Jan 1970", StringComparison.OrdinalIgnoreCase))
                cookies.Remove(nameValue[0].Trim());
            else
                cookies[nameValue[0].Trim()] = nameValue[1].Trim();
        }
        return response;
    }

    public void Dispose()
    {
        idpClient.Dispose();
        appClient.Dispose();
    }
}
