using System.Net;
using System.Text;
using ContactDav.Tests.Server;
using Xunit;

namespace ContactDav.Tests.Dav;

public class AddressbookTests : IDisposable
{
    readonly ServerFixture fixture = new();

    public AddressbookTests() => fixture.CreateClient();

    public void Dispose() => fixture.Dispose();

    static string Card(string uid, string fn, string? bday = null) =>
        "BEGIN:VCARD\r\nVERSION:4.0\r\n" +
        $"UID:{uid}\r\nFN:{fn}\r\n" +
        (bday is null ? "" : $"BDAY:{bday}\r\n") +
        "END:VCARD\r\n";

    static async Task<HttpResponseMessage> PutAsync(HttpClient client, string path, string body, string? ifMatch = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Put, path)
        {
            Content = new StringContent(body, Encoding.UTF8, "text/vcard"),
        };
        if (ifMatch is not null)
            request.Headers.Add("If-Match", ifMatch);
        return await client.SendAsync(request);
    }

    [Fact]
    public async Task Put_CreatesContact_ThenGetReturnsBody()
    {
        var client = fixture.CreateClient();
        var card = Card("uid-a", "Анна");

        var put = await PutAsync(client, "/dav/contacts/a.vcf", card);
        Assert.Equal(HttpStatusCode.Created, put.StatusCode);
        Assert.NotNull(put.Headers.ETag);

        var get = await client.GetAsync("/dav/contacts/a.vcf");
        Assert.Equal(HttpStatusCode.OK, get.StatusCode);
        Assert.Equal("text/vcard", get.Content.Headers.ContentType?.MediaType);
        Assert.Contains("FN:Анна", await get.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Propfind_Depth1_ListsCollectionAndContacts()
    {
        var client = fixture.CreateClient();
        await PutAsync(client, "/dav/contacts/a.vcf", Card("uid-a", "Анна"));
        await PutAsync(client, "/dav/contacts/b.vcf", Card("uid-b", "Борис"));

        var response = await client.PropfindAsync("/dav/contacts/", depth: "1");
        Assert.Equal(HttpStatusCode.MultiStatus, response.StatusCode);

        var resources = DavTestXml.Multistatus(response);
        var collection = Assert.Single(resources, r => r.Href == "/dav/contacts/");
        Assert.True(collection.HasProp("addressbook"), "resourcetype must contain addressbook");
        Assert.NotNull(collection.Prop("displayname"));
        Assert.Single(collection.Response.Descendants(System.Xml.Linq.XName.Get("getctag", "http://calendarserver.org/ns/")));
        Assert.True(collection.HasProp("supported-report-set"));

        var contact = Assert.Single(resources, r => r.Href == "/dav/contacts/a.vcf");
        Assert.NotNull(contact.Prop("getetag"));
        Assert.Contains("vcard", contact.Prop("getcontenttype"));
    }

    [Fact]
    public async Task Propfind_ContactDepth0_EtagMatchesGetHeader()
    {
        var client = fixture.CreateClient();
        await PutAsync(client, "/dav/contacts/a.vcf", Card("uid-a", "Анна"));

        var response = await client.PropfindAsync("/dav/contacts/a.vcf");
        Assert.Equal(HttpStatusCode.MultiStatus, response.StatusCode);
        var propfindEtag = DavTestXml.Multistatus(response).Single().Prop("getetag");

        var get = await client.GetAsync("/dav/contacts/a.vcf");
        Assert.Equal(propfindEtag, get.Headers.ETag?.ToString());
    }

    [Fact]
    public async Task Put_WithCurrentEtag_UpdatesAndChangesEtag()
    {
        var client = fixture.CreateClient();
        var put1 = await PutAsync(client, "/dav/contacts/a.vcf", Card("uid-a", "Анна"));
        var etag = put1.Headers.ETag!.ToString();

        var put2 = await PutAsync(client, "/dav/contacts/a.vcf", Card("uid-a", "Анна Иванова"), ifMatch: etag);
        Assert.True(put2.StatusCode is HttpStatusCode.NoContent or HttpStatusCode.OK, $"got {put2.StatusCode}");
        Assert.NotEqual(etag, put2.Headers.ETag!.ToString());

        Assert.Contains("Анна Иванова", await (await client.GetAsync("/dav/contacts/a.vcf")).Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Put_WithStaleEtag_Fails412()
    {
        var client = fixture.CreateClient();
        await PutAsync(client, "/dav/contacts/a.vcf", Card("uid-a", "Анна"));

        var put = await PutAsync(client, "/dav/contacts/a.vcf", Card("uid-a", "Изменение"), ifMatch: "\"stale-etag\"");
        Assert.Equal(HttpStatusCode.PreconditionFailed, put.StatusCode);
    }

    [Fact]
    public async Task Put_ExistingWithoutIfMatch_Fails412()
    {
        var client = fixture.CreateClient();
        await PutAsync(client, "/dav/contacts/a.vcf", Card("uid-a", "Анна"));

        var put = await PutAsync(client, "/dav/contacts/a.vcf", Card("uid-a", "Перезапись"));
        Assert.Equal(HttpStatusCode.PreconditionFailed, put.StatusCode);
    }

    [Fact]
    public async Task Delete_RemovesContact()
    {
        var client = fixture.CreateClient();
        await PutAsync(client, "/dav/contacts/a.vcf", Card("uid-a", "Анна"));

        var delete = await client.DeleteAsync("/dav/contacts/a.vcf");
        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/dav/contacts/a.vcf")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync("/dav/contacts/a.vcf")).StatusCode);
    }

    [Fact]
    public async Task Put_ConcurrentSameEtag_ExactlyOneSucceeds()
    {
        var client = fixture.CreateClient();
        var put1 = await PutAsync(client, "/dav/contacts/a.vcf", Card("uid-a", "Анна"));
        var etag = put1.Headers.ETag!.ToString();

        // two writers holding the same ETag — only one may win
        var results = await Task.WhenAll(
            client.SendAsync(new HttpRequestMessage(HttpMethod.Put, "/dav/contacts/a.vcf")
            {
                Headers = { { "If-Match", etag } },
                Content = new StringContent(Card("uid-a", "Правка один"), Encoding.UTF8, "text/vcard"),
            }),
            client.SendAsync(new HttpRequestMessage(HttpMethod.Put, "/dav/contacts/a.vcf")
            {
                Headers = { { "If-Match", etag } },
                Content = new StringContent(Card("uid-a", "Правка два"), Encoding.UTF8, "text/vcard"),
            }));

        var statuses = results.Select(r => (int)r.StatusCode).OrderBy(s => s).ToArray();
        Assert.Equal([204, 412], statuses);

        // the winner's version is what's stored — not a blind merge
        var stored = await (await client.GetAsync("/dav/contacts/a.vcf")).Content.ReadAsStringAsync();
        Assert.Matches("Правка (один|два)", stored);
    }

    [Fact]
    public async Task Delete_HonorsIfMatch_StaleIs412()
    {
        var client = fixture.CreateClient();
        var put1 = await PutAsync(client, "/dav/contacts/a.vcf", Card("uid-a", "Анна"));
        var staleEtag = put1.Headers.ETag!.ToString();

        // the card is updated between reading and deleting
        var put2 = await PutAsync(client, "/dav/contacts/a.vcf", Card("uid-a", "Анна Иванова"), ifMatch: staleEtag);
        var freshEtag = put2.Headers.ETag!.ToString();

        var staleDelete = await client.SendAsync(new HttpRequestMessage(HttpMethod.Delete, "/dav/contacts/a.vcf")
        {
            Headers = { { "If-Match", staleEtag } },
        });
        Assert.Equal(HttpStatusCode.PreconditionFailed, staleDelete.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/dav/contacts/a.vcf")).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent,
            (await client.SendAsync(new HttpRequestMessage(HttpMethod.Delete, "/dav/contacts/a.vcf")
            {
                Headers = { { "If-Match", freshEtag } },
            })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/dav/contacts/a.vcf")).StatusCode);
    }

    [Fact]
    public async Task Delete_WithoutIfMatch_DeletesCurrentVersion()
    {
        var client = fixture.CreateClient();
        await PutAsync(client, "/dav/contacts/a.vcf", Card("uid-a", "Анна"));
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync("/dav/contacts/a.vcf")).StatusCode);
    }

    [Fact]
    public async Task Report_AddressbookMultiget_ReturnsVcardData()
    {
        var client = fixture.CreateClient();
        await PutAsync(client, "/dav/contacts/a.vcf", Card("uid-a", "Анна"));
        await PutAsync(client, "/dav/contacts/b.vcf", Card("uid-b", "Борис"));

        var body =
            """
            <C:addressbook-multiget xmlns:D="DAV:" xmlns:C="urn:ietf:params:xml:ns:carddav">
             <D:prop><D:getetag/><C:address-data/></D:prop>
             <D:href>/dav/contacts/a.vcf</D:href>
             <D:href>/dav/contacts/b.vcf</D:href>
            </C:addressbook-multiget>
            """;
        var response = await client.ReportAsync("/dav/contacts/", body);
        Assert.Equal(HttpStatusCode.MultiStatus, response.StatusCode);

        var resources = DavTestXml.Multistatus(response);
        Assert.Equal(2, resources.Count);
        var a = Assert.Single(resources, r => r.Href == "/dav/contacts/a.vcf");
        Assert.Contains("FN:Анна", a.Prop("address-data"));
        Assert.NotNull(a.Prop("getetag"));
    }

    [Fact]
    public async Task Report_AddressbookQuery_ListsAllContactsWithEtags()
    {
        var client = fixture.CreateClient();
        await PutAsync(client, "/dav/contacts/a.vcf", Card("uid-a", "Анна"));
        await PutAsync(client, "/dav/contacts/b.vcf", Card("uid-b", "Борис"));

        var body =
            """
            <C:addressbook-query xmlns:D="DAV:" xmlns:C="urn:ietf:params:xml:ns:carddav">
             <D:prop><D:getetag/><C:address-data/></D:prop>
            </C:addressbook-query>
            """;
        var response = await client.ReportAsync("/dav/contacts/", body);
        Assert.Equal(HttpStatusCode.MultiStatus, response.StatusCode);

        var resources = DavTestXml.Multistatus(response);
        Assert.Equal(2, resources.Count);
        Assert.Contains(resources, r => r.Href == "/dav/contacts/a.vcf" && r.Prop("getetag") is not null);
        Assert.Contains(resources, r => r.Href == "/dav/contacts/b.vcf" && r.Prop("getetag") is not null);
    }

    [Fact]
    public async Task Put_InvalidVcard_Rejected400()
    {
        var client = fixture.CreateClient();
        var put = await PutAsync(client, "/dav/contacts/bad.vcf", "this is not a vcard at all");
        Assert.Equal(HttpStatusCode.BadRequest, put.StatusCode);
    }
}
