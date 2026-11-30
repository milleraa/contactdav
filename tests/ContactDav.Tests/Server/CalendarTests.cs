using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using ContactDav.Tests.Server;
using Xunit;

namespace ContactDav.Tests.Dav;

public class CalendarTests : IDisposable
{
    readonly ServerFixture fixture = new();

    public CalendarTests() => fixture.CreateClient();

    public void Dispose() => fixture.Dispose();

    /// <summary>Contact with a birthday on 1990-05-20 and a custom date on 2020-12-01.</summary>
    static string Card(string uid, string fn, string? bday = "1990-05-20") =>
        "BEGIN:VCARD\r\nVERSION:4.0\r\n" +
        $"UID:{uid}\r\nFN:{fn}\r\n" +
        (bday is null ? "" : $"BDAY:{bday}\r\n") +
        "item1.X-ABDATE:2020-12-01\r\nitem1.X-ABLABEL:Знакомство\r\n" +
        "END:VCARD\r\n";

    static async Task<HttpResponseMessage> PutCardAsync(HttpClient client, string bday = "1990-05-20") =>
        await client.SendAsync(new HttpRequestMessage(HttpMethod.Put, "/dav/contacts/a.vcf")
        {
            Content = new StringContent(Card("uid-a", "Анна", bday), Encoding.UTF8, "text/vcard"),
        });

    [Fact]
    public async Task Propfind_Depth1_ListsDerivedEvents()
    {
        var client = fixture.CreateClient();
        await PutCardAsync(client);

        var response = await client.PropfindAsync("/dav/events/", depth: "1");
        Assert.Equal(HttpStatusCode.MultiStatus, response.StatusCode);

        var resources = DavTestXml.Multistatus(response);
        var collection = Assert.Single(resources, r => r.Href == "/dav/events/");
        Assert.True(collection.HasProp("calendar"), "resourcetype must contain calendar");
        var comp = collection.Response.Descendants().Single(e => e.Name.LocalName == "comp");
        Assert.Equal("VEVENT", (string?)comp.Attribute("name"));
        Assert.Single(collection.Response.Descendants(System.Xml.Linq.XName.Get("getctag", "http://calendarserver.org/ns/")));

        var bday = Assert.Single(resources, r => r.Href == "/dav/events/bday-a.vcf.ics");
        Assert.NotNull(bday.Prop("getetag"));
        Assert.Contains("calendar", bday.Prop("getcontenttype"));

        // custom events get key-based hrefs: custom-<eventkey>-<id>.ics
        Assert.Contains(resources, r =>
            System.Text.RegularExpressions.Regex.IsMatch(r.Href, @"^/dav/events/custom-cd.{10}-a\.vcf\.ics$"));
    }

    [Fact]
    public async Task Get_Event_ReturnsYearlyAllDayIcs()
    {
        var client = fixture.CreateClient();
        await PutCardAsync(client);

        var response = await client.GetAsync("/dav/events/bday-a.vcf.ics");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/calendar", response.Content.Headers.ContentType?.MediaType);

        var ics = await response.Content.ReadAsStringAsync();
        Assert.Contains("UID:bday-uid-a@contactdav", ics);
        Assert.Contains("DTSTART;VALUE=DATE:19900520", ics);
        Assert.Contains("RRULE:FREQ=YEARLY", ics);
        Assert.Contains("SUMMARY:День рождения: Анна", ics);
    }

    [Fact]
    public async Task Get_MissingEvent_404()
    {
        var client = fixture.CreateClient();
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/dav/events/bday-nope.vcf.ics")).StatusCode);
    }

    [Fact]
    public async Task Report_CalendarQuery_TimeRangeFilters()
    {
        var client = fixture.CreateClient();
        await PutCardAsync(client);

        var body =
            """
            <C:calendar-query xmlns:D="DAV:" xmlns:C="urn:ietf:params:xml:ns:caldav">
             <D:prop><D:getetag/><C:calendar-data/></D:prop>
             <C:filter>
              <C:comp-filter name="VCALENDAR">
               <C:comp-filter name="VEVENT">
                <C:time-range start="20260501T000000Z" end="20260630T235959Z"/>
               </C:comp-filter>
              </C:comp-filter>
             </C:filter>
            </C:calendar-query>
            """;
        var response = await client.ReportAsync("/dav/events/", body);
        Assert.Equal(HttpStatusCode.MultiStatus, response.StatusCode);

        // The 05-20 birthday falls into the window; the 12-01 custom date does not
        var resources = DavTestXml.Multistatus(response);
        // only the 05-20 birthday falls into the window; the custom 12-01 date does not
        var bday = Assert.Single(resources);
        Assert.Equal("/dav/events/bday-a.vcf.ics", bday.Href);
        Assert.Contains("RRULE:FREQ=YEARLY", bday.Prop("calendar-data"));
    }

    [Theory]
    [InlineData("/dav/events/bday-a.vcf.ics")]
    [InlineData("http://localhost/dav/events/bday-a.vcf.ics")]
    public async Task Report_CalendarMultiget_ReturnsData(string href)
    {
        var client = fixture.CreateClient();
        await PutCardAsync(client);

        var body =
            $"""
            <C:calendar-multiget xmlns:D="DAV:" xmlns:C="urn:ietf:params:xml:ns:caldav">
             <D:prop><D:getetag/><C:calendar-data/></D:prop>
             <D:href>{href}</D:href>
            </C:calendar-multiget>
            """;
        var response = await client.ReportAsync("/dav/events/", body);
        Assert.Equal(HttpStatusCode.MultiStatus, response.StatusCode);
        var bday = Assert.Single(DavTestXml.Multistatus(response));
        Assert.Equal(href, bday.Href);
        Assert.Contains("UID:bday-uid-a@contactdav", bday.Prop("calendar-data"));
    }

    [Fact]
    public async Task DerivedCalendar_IsReadOnly()
    {
        var client = fixture.CreateClient();
        await PutCardAsync(client);

        var put = await client.SendAsync(new HttpRequestMessage(HttpMethod.Put, "/dav/events/bday-a.vcf.ics")
        {
            Content = new StringContent("BEGIN:VCALENDAR\r\nEND:VCALENDAR\r\n", Encoding.UTF8, "text/calendar"),
        });
        Assert.Equal(HttpStatusCode.Forbidden, put.StatusCode);

        var delete = await client.DeleteAsync("/dav/events/bday-a.vcf.ics");
        Assert.Equal(HttpStatusCode.Forbidden, delete.StatusCode);
    }

    [Fact]
    public async Task ContactUpdate_PropagatesToEvent()
    {
        var client = fixture.CreateClient();
        var put1 = await PutCardAsync(client);
        var etag = put1.Headers.ETag!.ToString();

        // Moving the birthday
        var put2 = await client.SendAsync(new HttpRequestMessage(HttpMethod.Put, "/dav/contacts/a.vcf")
        {
            Headers = { { "If-Match", etag } },
            Content = new StringContent(Card("uid-a", "Анна", "1991-06-15"), Encoding.UTF8, "text/vcard"),
        });
        Assert.True(put2.IsSuccessStatusCode);

        var ics = await (await client.GetAsync("/dav/events/bday-a.vcf.ics")).Content.ReadAsStringAsync();
        Assert.Contains("DTSTART;VALUE=DATE:19910615", ics);
        // The UID is stable — clients update the same event instead of creating a new one
        Assert.Contains("UID:bday-uid-a@contactdav", ics);
    }

    [Fact]
    public async Task CustomEventUid_StableWhenSiblingDateDeleted()
    {
        var client = fixture.CreateClient();
        // a phone creates the card without keys — the server assigns them on PUT
        var put1 = await client.PutAsync("/dav/contacts/a.vcf", new StringContent(
            "BEGIN:VCARD\r\nVERSION:4.0\r\nUID:uid-a\r\nFN:Анна\r\n" +
            "item1.X-ABDATE:2020-01-05\r\nitem1.X-ABLABEL:Знакомство\r\n" +
            "item2.X-ABDATE:2020-02-10\r\nitem2.X-ABLABEL:Свадьба\r\n" +
            "END:VCARD\r\n", Encoding.UTF8, "text/vcard"));
        Assert.Equal(HttpStatusCode.Created, put1.StatusCode);

        // all events with payloads via calendar-query
        var all = DavTestXml.Multistatus(await client.ReportAsync("/dav/events/",
            """
            <C:calendar-query xmlns:D="DAV:" xmlns:C="urn:ietf:params:xml:ns:caldav">
             <D:prop><D:getetag/><C:calendar-data/></D:prop>
             <C:filter><C:comp-filter name="VCALENDAR"><C:comp-filter name="VEVENT"/></C:comp-filter></C:filter>
            </C:calendar-query>
            """));
        var wedding = all.Single(r => r.Prop("calendar-data")!.Contains("Свадьба"));
        var weddingHref = wedding.Href;
        var weddingUid = Regex.Match(wedding.Prop("calendar-data")!, @"UID:(\S+)").Groups[1].Value;

        // Delete the first date; the remaining date must keep its href and UID.
        var etag = put1.Headers.ETag!.ToString();
        var put2 = await client.SendAsync(new HttpRequestMessage(HttpMethod.Put, "/dav/contacts/a.vcf")
        {
            Headers = { { "If-Match", etag } },
            Content = new StringContent(
                "BEGIN:VCARD\r\nVERSION:4.0\r\nUID:uid-a\r\nFN:Анна\r\n" +
                "item2.X-ABDATE:2020-02-10\r\nitem2.X-ABLABEL:Свадьба\r\n" +
                "END:VCARD\r\n", Encoding.UTF8, "text/vcard"),
        });
        Assert.True(put2.IsSuccessStatusCode, $"update failed: {put2.StatusCode}");

        var weddingGet = await client.GetAsync(weddingHref);
        Assert.Equal(HttpStatusCode.OK, weddingGet.StatusCode);
        var ics = await weddingGet.Content.ReadAsStringAsync();
        Assert.Contains($"UID:{weddingUid}", ics);
        Assert.Contains("SUMMARY:Свадьба: Анна", ics);
    }

    [Fact]
    public async Task ContactDelete_RemovesDerivedEvents()
    {
        var client = fixture.CreateClient();
        await PutCardAsync(client);

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync("/dav/contacts/a.vcf")).StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/dav/events/bday-a.vcf.ics")).StatusCode);
        var listing = DavTestXml.Multistatus(await client.PropfindAsync("/dav/events/", depth: "1"));
        Assert.DoesNotContain(listing, r => r.Href.EndsWith("a.vcf.ics"));
    }
}
