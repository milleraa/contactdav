using System.Net;
using ContactDav.Tests.Server;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace ContactDav.Tests.Dav;

public class DiscoveryTests : IDisposable
{
    readonly ServerFixture fixture = new();

    public DiscoveryTests() => fixture.CreateClient();

    public void Dispose() => fixture.Dispose();

    [Fact]
    public async Task WellKnown_Carddav_PropfindAnswersDirectlyWithPrincipal()
    {
        // No redirect: HTTP stacks rewrite the method on 301, while DAV clients PROPFIND the well-known URL
        var response = await fixture.CreateClient().PropfindAsync("/.well-known/carddav");
        Assert.Equal(HttpStatusCode.MultiStatus, response.StatusCode);
        var resources = DavTestXml.Multistatus(response);
        Assert.Equal("/dav/", Assert.Single(resources).PropValue("current-user-principal", "href"));
    }

    [Fact]
    public async Task WellKnown_Caldav_PropfindAnswersDirectlyWithPrincipal()
    {
        var response = await fixture.CreateClient().PropfindAsync("/.well-known/caldav");
        Assert.Equal(HttpStatusCode.MultiStatus, response.StatusCode);
        Assert.Equal("/dav/", Assert.Single(DavTestXml.Multistatus(response)).PropValue("current-user-principal", "href"));
    }

    [Fact]
    public async Task WellKnown_Get_RedirectsToDavRoot()
    {
        // WebApplicationFactory's HttpClient follows redirects — disable it, we assert the 301 itself
        var client = fixture.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var response = await client.GetAsync("/.well-known/carddav");
        Assert.Equal(HttpStatusCode.MovedPermanently, response.StatusCode);
        Assert.Equal("/dav/", response.Headers.Location?.ToString());
    }

    [Fact]
    public async Task Propfind_DavRoot_ExposesPrincipalAndHomeSets()
    {
        var response = await fixture.CreateClient().PropfindAsync("/dav/");
        Assert.Equal(HttpStatusCode.MultiStatus, response.StatusCode);

        var resources = DavTestXml.Multistatus(response);
        var principal = Assert.Single(resources);
        Assert.Equal("/dav/", principal.Href);
        Assert.Equal("/dav/", principal.PropValue("current-user-principal", "href"));
        Assert.Equal("/dav/contacts/", principal.PropValue("addressbook-home-set", "href"));
        Assert.Equal("/dav/events/", principal.PropValue("calendar-home-set", "href"));
        Assert.True(principal.PropValue("resourcetype", "principal") is not null);
    }

    [Fact]
    public async Task Options_DavRoot_AdvertisesCarddavAndCaldav()
    {
        var response = await fixture.CreateClient().SendAsync(new HttpRequestMessage(HttpMethod.Options, "/dav/"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        // exact tokens: DAVx5's DavResourceFinder checks "addressbook" / "calendar-access"
        var dav = string.Join(", ", response.Headers.GetValues("DAV"));
        var tokens = dav.Split(',').Select(v => v.Trim()).ToArray();
        Assert.Equal(["1", "3", "addressbook", "calendar-access"], tokens);

        var allow = string.Join(", ", response.Content.Headers.GetValues("Allow"));
        foreach (var method in new[] { "OPTIONS", "PROPFIND", "REPORT", "GET", "PUT", "DELETE" })
            Assert.Contains(method, allow);
    }

    [Fact]
    public async Task Options_Collections_AdvertiseExactServiceCapabilities()
    {
        var client = fixture.CreateClient();

        var contacts = await client.SendAsync(new HttpRequestMessage(HttpMethod.Options, "/dav/contacts/"));
        var contactsTokens = string.Join(",", contacts.Headers.GetValues("DAV")).Split(',').Select(v => v.Trim()).ToArray();
        Assert.Equal(["1", "3", "addressbook"], contactsTokens);

        var events = await client.SendAsync(new HttpRequestMessage(HttpMethod.Options, "/dav/events/"));
        var eventsTokens = string.Join(",", events.Headers.GetValues("DAV")).Split(',').Select(v => v.Trim()).ToArray();
        Assert.Equal(["1", "3", "calendar-access"], eventsTokens);
    }
}
