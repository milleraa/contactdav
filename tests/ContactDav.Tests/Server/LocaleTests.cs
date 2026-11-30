using System.Text.RegularExpressions;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using ContactDav.Tests.Server;
using Xunit;

namespace ContactDav.Tests.Dav;

/// <summary>
/// Ui:DefaultLocale = "en" switches server-generated strings:
/// DAV display names, ICS event summaries and /auth/status.locale.
/// AppStrings is process-wide static state — this fixture restores the
/// default on dispose (test collections run sequentially, see xunit.runner.json).
/// </summary>
public class LocaleTests : IDisposable
{
    readonly ServerFixture fixture = new(locale: "en");

    public LocaleTests() => fixture.CreateClient();

    public void Dispose()
    {
        ContactDav.Server.Localization.AppStrings.Configure(null); // back to ru
        fixture.Dispose();
    }

    [Fact]
    public async Task Status_ExposesServerLocale()
    {
        var response = await fixture.CreateClient().GetAsync("/auth/status");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("\"locale\":\"en\"", body);
    }

    [Fact]
    public async Task DavCollections_HaveEnglishDisplayNames()
    {
        var client = fixture.CreateClient();

        var addressbook = DavTestXml.Multistatus(await client.PropfindAsync("/dav/contacts/"));
        Assert.Equal("Contacts", Assert.Single(addressbook, r => r.Href == "/dav/contacts/").Prop("displayname"));

        var calendar = DavTestXml.Multistatus(await client.PropfindAsync("/dav/events/"));
        Assert.Equal("Contact dates", Assert.Single(calendar, r => r.Href == "/dav/events/").Prop("displayname"));
    }

    [Fact]
    public async Task IcsSummaries_AreEnglish()
    {
        var client = fixture.CreateClient();
        var card =
            "BEGIN:VCARD\r\nVERSION:4.0\r\nUID:uid-loc\r\nFN:John Doe\r\nBDAY:1990-05-20\r\n" +
            "item1.X-ABDATE:2014-06-01\r\nitem1.X-ABLABEL:Wedding\r\nEND:VCARD\r\n";
        var put = await client.PutAsync("/dav/contacts/a.vcf",
            new StringContent(card, Encoding.UTF8, "text/vcard"));
        Assert.Equal(HttpStatusCode.Created, put.StatusCode);

        var birthday = await client.GetAsync("/dav/events/bday-a.vcf.ics");
        Assert.Contains("SUMMARY:Birthday: John Doe", await birthday.Content.ReadAsStringAsync());

        // key-based hrefs: custom-<eventkey>-a.vcf.ics
        var listing = DavTestXml.Multistatus(await client.PropfindAsync("/dav/events/", depth: "1"));
        var customHref = listing.Single(r =>
            Regex.IsMatch(r.Href, @"^/dav/events/custom-cd.{10}-a\.vcf\.ics$")).Href;
        var custom = await client.GetAsync(customHref);
        Assert.Contains("SUMMARY:Wedding: John Doe", await custom.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task CustomDateWithoutLabel_UsesServerLocale()
    {
        var client = fixture.CreateClient();
        using var response = await client.PostAsJsonAsync("/api/contacts", new
        {
            displayName = "John Doe",
            dates = new[] { new { kind = "custom", date = new { month = 5, day = 20 } } },
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var contact = await response.Content.ReadFromJsonAsync<ContactDav.Server.Api.ContactSummaryDto>();
        Assert.Equal("Other", Assert.Single(contact!.Dates).Label);
    }

    [Fact]
    public async Task ApiValidationErrors_AreEnglish()
    {
        var response = await fixture.CreateClient().PostAsync("/api/contacts",
            new StringContent("{\"displayName\":\"\"}", Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("displayName is required", await response.Content.ReadAsStringAsync());
    }
}
