using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using ContactDav.Server.Api;
using ContactDav.Tests.Server;
using Xunit;

namespace ContactDav.Tests.Api;

public class ApiTests : IDisposable
{
    readonly ServerFixture fixture = new();

    public ApiTests() => fixture.CreateClient();

    public void Dispose() => fixture.Dispose();

    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    static async Task<ContactSummaryDto> CreateContactAsync(HttpClient client, object payload)
    {
        var response = await client.PostAsJsonAsync("/api/contacts", payload);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ContactSummaryDto>(Json))!;
    }

    static object Payload(
        string? displayName = "Анна Петрова",
        string? givenName = "Анна",
        string? familyName = "Петрова",
        string? organization = null,
        object[]? phones = null,
        object[]? emails = null,
        object[]? dates = null) => new
    {
        displayName,
        givenName,
        familyName,
        organization,
        phones,
        emails,
        dates,
    };

    [Fact]
    public async Task Post_CreatesContact_ThenCarddavSeesIt()
    {
        var client = fixture.CreateClient();
        var summary = await CreateContactAsync(client, Payload(phones:
            [new { label = "mobile", value = "+79990000001" }], dates:
            [new { kind = "birthday", label = (string?)null, date = new { year = 1990, month = 5, day = 20 } }]));

        Assert.Equal("Анна Петрова", summary.DisplayName);
        Assert.Equal("Анна", summary.GivenName);
        Assert.Equal("Петрова", summary.FamilyName);
        Assert.Single(summary.Phones, p => p.Value == "+79990000001");
        Assert.Equal("birthday", summary.Dates.Single().Kind);
        Assert.False(summary.HasPhoto);
        Assert.NotNull(summary.Uid);
        Assert.EndsWith(".vcf", summary.Id);

        // Integration: a contact created via the web API is visible through CardDAV
        var davGet = await client.GetAsync($"/dav/contacts/{summary.Id}");
        Assert.Equal(HttpStatusCode.OK, davGet.StatusCode);
        var vcard = await davGet.Content.ReadAsStringAsync();
        Assert.Contains("FN:Анна Петрова", vcard);
        Assert.Contains("BDAY:1990-05-20", vcard);
    }

    [Fact]
    public async Task Post_WithoutDisplayName_400()
    {
        var response = await fixture.CreateClient().PostAsJsonAsync("/api/contacts", Payload(displayName: ""));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task CreateToken_RejectsNamesThatCannotBeBasicUsernames()
    {
        using var response = await fixture.CreateClient().PostAsJsonAsync("/api/tokens", new { name = "Phone: Pixel" });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("\"phones\":[null]")]
    [InlineData("\"emails\":[null]")]
    [InlineData("\"dates\":[null]")]
    [InlineData("\"dates\":[{\"kind\":\"birthday\",\"date\":null}]")]
    [InlineData("\"dates\":[{\"kind\":\"birthday\",\"date\":{\"month\":1,\"day\":1}},{\"kind\":\"birthday\",\"date\":{\"month\":1,\"day\":2}}]")]
    public async Task Post_InvalidNestedFields_ReturnsBadRequest(string fields)
    {
        using var content = new StringContent($"{{\"displayName\":\"Example\",{fields}}}",
            System.Text.Encoding.UTF8, "application/json");
        using var response = await fixture.CreateClient().PostAsync("/api/contacts", content);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Get_List_WithSearch()
    {
        var client = fixture.CreateClient();
        await CreateContactAsync(client, Payload(displayName: "Анна Петрова", phones: [new { label = "mobile", value = "+79991112233" }]));
        await CreateContactAsync(client, Payload(displayName: "Борис Сидоров"));

        var all = await client.GetFromJsonAsync<ContactSummaryDto[]>("/api/contacts", Json);
        Assert.Equal(2, all!.Length);

        var found = await client.GetFromJsonAsync<ContactSummaryDto[]>("/api/contacts?q=анн", Json);
        Assert.Single(found!, c => c.DisplayName == "Анна Петрова");

        var byPhone = await client.GetFromJsonAsync<ContactSummaryDto[]>("/api/contacts?q=112233", Json);
        Assert.Single(byPhone!, c => c.DisplayName == "Анна Петрова");

        var none = await client.GetFromJsonAsync<ContactSummaryDto[]>("/api/contacts?q=неттакого", Json);
        Assert.Empty(none!);
    }

    [Fact]
    public async Task Put_OnlyProvidedSections_OthersUntouched()
    {
        var client = fixture.CreateClient();
        var created = await CreateContactAsync(client, Payload(phones:
            [new { label = "mobile", value = "+79990000001" }], dates:
            [new { kind = "birthday", label = (string?)null, date = new { year = 1990, month = 5, day = 20 } }]));

        // Only the name changes — phones and dates stay untouched
        var response = await client.PutAsJsonAsync($"/api/contacts/{created.Id}",
            new { displayName = "Анна Иванова", phones = (object[]?)null, emails = (object[]?)null, dates = (object[]?)null });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = await response.Content.ReadFromJsonAsync<ContactSummaryDto>(Json);

        Assert.Equal("Анна Иванова", updated!.DisplayName);
        Assert.Single(updated.Phones, p => p.Value == "+79990000001");
        Assert.Single(updated.Dates, d => d.Kind == "birthday");
    }

    [Fact]
    public async Task Put_ReplacesArraysEntirely_AndClearsOrgWithNull()
    {
        var client = fixture.CreateClient();
        var created = await CreateContactAsync(client, Payload(organization: "Acme",
            phones: [new { label = "mobile", value = "+79990000001" }, new { label = "home", value = "+79990000002" }],
            emails: [new { label = "home", value = "a@example.com" }]));

        var response = await client.PutAsJsonAsync($"/api/contacts/{created.Id}", new
        {
            displayName = "Анна",
            organization = (string?)null,
            phones = new object[] { new { label = "work", value = "+78880000000" } },
            emails = (object[]?)null,
            dates = (object[]?)null,
        });
        var updated = await response.Content.ReadFromJsonAsync<ContactSummaryDto>(Json);

        Assert.Null(updated!.Organization);
        Assert.Single(updated.Phones, p => p.Value == "+78880000000" && p.Label == "work");
        // emails were omitted — they stay as is
        Assert.Single(updated.Emails, e => e.Value == "a@example.com");
    }

    [Fact]
    public async Task Delete_RemovesContact()
    {
        var client = fixture.CreateClient();
        var created = await CreateContactAsync(client, Payload());

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/contacts/{created.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/contacts/{created.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/dav/contacts/{created.Id}")).StatusCode);
    }

    [Fact]
    public async Task StaleContactVersion_CannotSaveOrDeleteContactOrPhoto()
    {
        var client = fixture.CreateClient();
        var created = await CreateContactAsync(client, Payload());
        var path = $"/api/contacts/{created.Id}";
        var photo = "data:image/png;base64,iVBORw0KGgo=";

        using var update = await client.PutAsJsonAsync(path, new { displayName = "Newer name" });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);

        foreach (var (method, target, content) in new (HttpMethod, string, HttpContent?)[]
        {
            (HttpMethod.Put, path, JsonContent.Create(new { displayName = "Stale name" })),
            (HttpMethod.Delete, path, null),
            (HttpMethod.Put, path + "/photo", JsonContent.Create(new { photo })),
            (HttpMethod.Delete, path + "/photo", null),
        })
        {
            using var request = new HttpRequestMessage(method, target) { Content = content };
            request.Headers.IfMatch.ParseAdd(created.ETag);
            using var response = await client.SendAsync(request);
            Assert.Equal(HttpStatusCode.PreconditionFailed, response.StatusCode);
        }

        var current = await client.GetFromJsonAsync<ContactSummaryDto>(path, Json);
        Assert.Equal("Newer name", current!.DisplayName);
        Assert.False(current.HasPhoto);
    }

    [Fact]
    public async Task Photo_PutGetDeleteLifecycle()
    {
        var client = fixture.CreateClient();
        var created = await CreateContactAsync(client, Payload());

        // 1×1 png
        var photo = "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==";
        var put = await client.PutAsJsonAsync($"/api/contacts/{created.Id}/photo", new { photo });
        Assert.Equal(HttpStatusCode.NoContent, put.StatusCode);

        var get = await client.GetAsync($"/api/contacts/{created.Id}/photo");
        Assert.Equal(HttpStatusCode.OK, get.StatusCode);
        Assert.Equal("image/png", get.Content.Headers.ContentType?.MediaType);
        Assert.NotEmpty(await get.Content.ReadAsByteArrayAsync());

        var summary = await client.GetFromJsonAsync<ContactSummaryDto>($"/api/contacts/{created.Id}", Json);
        Assert.True(summary!.HasPhoto);

        // Surgical edits: renaming must not touch the photo
        await client.PutAsJsonAsync($"/api/contacts/{created.Id}", new { displayName = "Анна И." });
        var get2 = await client.GetAsync($"/api/contacts/{created.Id}/photo");
        Assert.Equal(HttpStatusCode.OK, get2.StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/contacts/{created.Id}/photo")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/contacts/{created.Id}/photo")).StatusCode);
        var summary2 = await client.GetFromJsonAsync<ContactSummaryDto>($"/api/contacts/{created.Id}", Json);
        Assert.False(summary2!.HasPhoto);
    }

    [Fact]
    public async Task Photo_RejectsSvgOnUploadAndWhenReadingDavContacts()
    {
        var client = fixture.CreateClient();
        const string photo = "data:image/svg+xml;base64,PHN2Zy8+";
        var created = await CreateContactAsync(client, Payload());
        using var upload = await client.PutAsJsonAsync($"/api/contacts/{created.Id}/photo", new { photo });
        Assert.Equal(HttpStatusCode.BadRequest, upload.StatusCode);

        using var put = await client.PutAsync("/dav/contacts/dav-photo.vcf",
            new StringContent($"BEGIN:VCARD\r\nVERSION:4.0\r\nFN:Photo\r\nPHOTO:{photo}\r\nEND:VCARD\r\n"));
        Assert.Equal(HttpStatusCode.Created, put.StatusCode);
        using var get = await client.GetAsync("/api/contacts/dav-photo.vcf/photo");
        Assert.Equal(HttpStatusCode.NotFound, get.StatusCode);
    }

    [Fact]
    public async Task Photo_InvalidPayload_400()
    {
        var client = fixture.CreateClient();
        var created = await CreateContactAsync(client, Payload());
        var response = await client.PutAsJsonAsync($"/api/contacts/{created.Id}/photo", new { photo = "not-a-data-url" });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Events_ReturnOccurrencesInWindow()
    {
        var client = fixture.CreateClient();
        await CreateContactAsync(client, Payload(displayName: "Анна", dates: new object[]
        {
            new { kind = "birthday", label = (string?)null, date = new { year = 1990, month = 5, day = 20 } },
            new { kind = "custom", label = "Знакомство", date = new { year = 2020, month = 12, day = 1 } },
        }));

        var events = await client.GetFromJsonAsync<ContactEventDto[]>("/api/events?from=2026-05-01&to=2027-01-31", Json);
        Assert.Equal(2, events!.Length);
        Assert.Equal(new DateOnly(2026, 5, 20), events[0].Date);
        Assert.Equal("birthday", events[0].Kind);
        Assert.Equal("Анна", events[0].ContactName);
        Assert.Equal(1990, events[0].BirthYear);
        Assert.Equal(new DateOnly(2026, 12, 1), events[1].Date);
        Assert.Equal("custom", events[1].Kind);
        Assert.Equal("Знакомство", events[1].Label);
        Assert.Null(events[1].BirthYear);

        // Window spanning New Year
        var next = await client.GetFromJsonAsync<ContactEventDto[]>("/api/events?from=2026-12-01&to=2027-06-01", Json);
        Assert.Equal(["2026-12-01", "2027-05-20"], next!.Select(e => e.Date.ToString("yyyy-MM-dd")).ToArray());
    }

    [Fact]
    public async Task Events_EmptyDatabase_EmptyList()
    {
        var events = await fixture.CreateClient().GetFromJsonAsync<ContactEventDto[]>("/api/events?from=2026-01-01&to=2026-12-31", Json);
        Assert.Empty(events!);
    }
}
