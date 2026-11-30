using ContactDav.Server.Api;
using ContactDav.Server.Dates;
using ContactDav.Server.VCards;
using Xunit;

namespace ContactDav.Tests.Api;

public class ContactMapperTests
{
    static VCard Card(params string[] lines) =>
        VCard.Parse("BEGIN:VCARD\r\nVERSION:4.0\r\nUID:u-n\r\n" + string.Join("\r\n", lines) + "\r\nEND:VCARD\r\n");

    [Fact]
    public void Apply_PreservesAdditionalNComponents()
    {
        // N:Fam;Given;Additional;Prefix;Suffix — UI edits only family/given
        var card = Card("N:Иванов;Иван;Иванович;доктор;младший", "FN:Иван Иванов");
        ContactMapper.Apply(card, new ContactUpsertDto(
            DisplayName: "Иван Иванов",
            GivenName: "Ваня",
            FamilyName: null, Organization: null, Phones: null, Emails: null, Dates: null));

        var n = card.GetFirst("N")!.RawValue;
        Assert.StartsWith("Иванов;Ваня;", n);
        Assert.EndsWith(";Иванович;доктор;младший", n);
    }

    [Fact]
    public void Apply_NullNames_DoNotTouchN()
    {
        var card = Card("N:Иванов;Иван;Иванович;;", "FN:Иван Иванов");
        ContactMapper.Apply(card, new ContactUpsertDto(
            DisplayName: "И. Иванов", GivenName: null, FamilyName: null,
            Organization: null, Phones: null, Emails: null, Dates: null));
        Assert.Equal("Иванов;Иван;Иванович;;", card.GetFirst("N")!.RawValue);
    }
}

public class ContactDatesWriteTests
{
    static VCard Card(params string[] lines) =>
        VCard.Parse("BEGIN:VCARD\r\nVERSION:4.0\r\nUID:u-d\r\n" + string.Join("\r\n", lines) + "\r\nEND:VCARD\r\n");

    [Fact]
    public void Write_KeepsNonDateAbLabels()
    {
        // Apple labels phones (and addresses) with grouped X-ABLABEL too —
        // rewriting dates must not remove them
        var card = Card(
            "FN:Иван",
            "item1.X-ABDATE:2020-03-08",
            "item1.X-ABLABEL:Годовщина",
            "item2.TEL:+79990000001",
            "item2.X-ABLABEL:Работа");

        ContactDates.Write(card, []);

        Assert.Empty(card.Get("X-ABDATE"));
        Assert.DoesNotContain(card.Get("X-ABLABEL"), p => p.Group == "item1");
        var phoneLabel = Assert.Single(card.Get("X-ABLABEL"));
        Assert.Equal("item2", phoneLabel.Group);
        Assert.Equal("Работа", phoneLabel.RawValue);
        Assert.Single(card.Get("TEL"));
    }

    [Fact]
    public void Write_ReusesEventKeyByLabel_AndAssignsNewKeys()
    {
        var card = Card(
            "FN:Иван",
            "item1.X-ABDATE:2020-03-08",
            "item1.X-ABLABEL:Годовщина",
            "item1.X-CONTACTDAV-EVENTKEY:cdabc12345");

        // same label — the key is reused; a new label gets a new key
        ContactDates.Write(card,
        [
            new(ContactDateKind.Custom, "Годовщина", new(2021, 3, 9)),
            new(ContactDateKind.Custom, "Новая дата", new(2022, 4, 10)),
        ]);

        var keys = card.Get("X-CONTACTDAV-EVENTKEY").ToList();
        Assert.Equal(2, keys.Count);
        Assert.Contains(keys, k => k.RawValue == "cdabc12345");

        var newKey = keys.Single(k => k.RawValue != "cdabc12345").RawValue;
        Assert.StartsWith("cd", newKey);
        Assert.True(newKey.Length >= 8, "event key must be an opaque random string");
    }

    [Fact]
    public void Extract_ReadsEventKey()
    {
        var card = Card(
            "FN:Иван",
            "item1.X-ABDATE:2020-03-08",
            "item1.X-ABLABEL:Свадьба",
            "item1.X-CONTACTDAV-EVENTKEY:cdabc12345");

        var date = ContactDates.Extract(card).Single();
        Assert.Equal("cdabc12345", date.EventKey);
    }

    [Fact]
    public void AssignMissingEventKeys_OnlyTouchesKeylessCustomDates()
    {
        var card = Card(
            "FN:Иван",
            "item1.X-ABDATE:2020-03-08",
            "item1.X-ABLABEL:Свадьба",
            "item2.X-ABDATE:2014-05-01",
            "item2.X-ABLABEL:_$!<Anniversary>!$_"); // Apple anniversary: fixed annv- prefix, no key needed

        ContactDates.AssignMissingEventKeys(card);

        var key = Assert.Single(card.Get("X-CONTACTDAV-EVENTKEY"));
        Assert.Equal("item1", key.Group);
        Assert.StartsWith("cd", key.RawValue);
    }
}
