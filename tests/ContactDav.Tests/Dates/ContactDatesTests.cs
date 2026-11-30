using ContactDav.Server.Dates;
using ContactDav.Server.VCards;
using Xunit;

namespace ContactDav.Tests.Dates;

public class ContactDatesTests
{
    static VCard CardOf(params string[] lines)
    {
        var text = "BEGIN:VCARD\r\nVERSION:4.0\r\nUID:u-1\r\n" + string.Join("\r\n", lines) + "\r\nEND:VCARD\r\n";
        return VCard.Parse(text);
    }

    [Fact]
    public void Extract_BirthdayAndAnniversaryFromV4()
    {
        var dates = ContactDates.Extract(CardOf("FN:Иван", "BDAY:1990-05-20", "ANNIVERSARY:2014-08-12"));
        Assert.Equal(
        [
            new ContactDate(ContactDateKind.Birthday, null, new DateValue(1990, 5, 20)),
            new ContactDate(ContactDateKind.Anniversary, null, new DateValue(2014, 8, 12)),
        ], dates);
    }

    [Fact]
    public void Extract_AppleAnniversaryLabel()
    {
        var dates = ContactDates.Extract(CardOf(
            "item1.X-ABDATE;VALUE=DATE:2021-07-29",
            "item1.X-ABLABEL:_$!<Anniversary>!$_"));
        Assert.Equal(new ContactDate(ContactDateKind.Anniversary, null, new DateValue(2021, 7, 29)), dates.Single());
    }

    [Fact]
    public void Extract_CustomLabel()
    {
        var dates = ContactDates.Extract(CardOf(
            "item2.X-ABDATE:2020-03-08",
            "item2.X-ABLABEL:Знакомство"));
        Assert.Equal(new ContactDate(ContactDateKind.Custom, "Знакомство", new DateValue(2020, 3, 8)), dates.Single());
    }

    [Fact]
    public void Extract_XAbDateWithoutLabel_IsCustomWithoutLabel()
    {
        var dates = ContactDates.Extract(CardOf("item3.X-ABDATE:2020-03-08"));
        Assert.Equal(new ContactDate(ContactDateKind.Custom, null, new DateValue(2020, 3, 8)), dates.Single());
    }

    [Fact]
    public void Extract_PartialDateWithoutYear()
    {
        Assert.Equal(new DateValue(null, 5, 2), ContactDates.Extract(CardOf("BDAY:--0502")).Single().Date);
        Assert.Equal(new DateValue(null, 5, 2), ContactDates.Extract(CardOf("BDAY:0502")).Single().Date);
    }

    [Fact]
    public void Extract_IgnoresTimePart()
    {
        var dates = ContactDates.Extract(CardOf("BDAY;VALUE=DATE-AND-OR-TIME:1990-05-20T00:00:00Z"));
        Assert.Equal(new DateValue(1990, 5, 20), dates.Single().Date);
    }

    [Fact]
    public void Extract_VCard3CompactForm()
    {
        Assert.Equal(new DateValue(1990, 5, 20), ContactDates.Extract(CardOf("BDAY:19900520")).Single().Date);
    }

    [Fact]
    public void Extract_UsesOneStandardDatePerKind()
    {
        var dates = ContactDates.Extract(CardOf(
            "BDAY:1990-05-20", "BDAY:1990-05-21",
            "item1.X-ABDATE:2001-01-01", $"item1.X-ABLABEL:{ContactDates.AppleAnniversaryLabel}",
            "ANNIVERSARY:2020-02-02"));
        Assert.Equal(new DateValue(1990, 5, 20), Assert.Single(dates, d => d.Kind == ContactDateKind.Birthday).Date);
        Assert.Equal(new DateValue(2020, 2, 2), Assert.Single(dates, d => d.Kind == ContactDateKind.Anniversary).Date);
    }

    [Fact]
    public void Write_ReplacesAllDatePropertiesAndKeepsOthers()
    {
        var card = CardOf(
            "FN:Иван",
            "BDAY:1990-05-20",
            "X-ABDATE:2002-01-01",
            "item1.X-ABDATE:2001-01-01",
            "item1.X-ABLABEL:Старая дата",
            "PHOTO:data:image/png;base64,iVBORw0KGgo=");

        ContactDates.Write(card,
        [
            new ContactDate(ContactDateKind.Birthday, null, new DateValue(1991, 1, 2)),
            new ContactDate(ContactDateKind.Custom, "Работа", new DateValue(2020, 3, 8)),
        ]);

        Assert.Equal("1991-01-02", card.TextOf("BDAY"));
        Assert.Null(card.GetFirst("ANNIVERSARY"));
        Assert.Equal("data:image/png;base64,iVBORw0KGgo=", card.GetFirst("PHOTO")!.RawValue);

        var customs = card.Get("X-ABDATE").ToList();
        Assert.Single(customs);
        var group = customs[0].Group;
        Assert.NotNull(group);
        Assert.Equal("2020-03-08", customs[0].RawValue);
        Assert.Equal("Работа", card.Get("X-ABLABEL").Single(p => p.Group == group).RawValue);
    }

    [Fact]
    public void Write_PartialDateWithoutYear()
    {
        var card = CardOf("FN:Иван");
        ContactDates.Write(card, [new(ContactDateKind.Birthday, null, new(null, 5, 2))]);
        Assert.Equal("--0502", card.TextOf("BDAY"));
    }

    [Fact]
    public void Write_ThenExtract_RoundTrips()
    {
        var card = CardOf("FN:Иван");
        var original = new List<ContactDate>
        {
            new(ContactDateKind.Birthday, null, new(1991, 1, 2)),
            new(ContactDateKind.Anniversary, null, new(2001, 12, 31)),
            new(ContactDateKind.Custom, "Свадьба", new(null, 6, 1)),
        };
        ContactDates.Write(card, original);
        var extracted = ContactDates.Extract(card);

        // kind/label/date round-trip; custom dates get a stable event key on first write
        Assert.Equal(original.Take(2), extracted.Take(2));
        var custom = extracted[2];
        Assert.Equal(ContactDateKind.Custom, custom.Kind);
        Assert.Equal("Свадьба", custom.Label);
        Assert.Equal(new DateValue(null, 6, 1), custom.Date);
        Assert.NotNull(custom.EventKey);
        Assert.StartsWith("cd", custom.EventKey);
    }

    [Fact]
    public void Write_AnniversaryWithoutYear_UsesXAbDatePair()
    {
        // ANNIVERSARY (vCard4) has no partial form in vCard3 clients; mirror DAVx5 and write X-ABDATE+X-ABLABEL pair
        var card = CardOf("FN:Иван", "VERSION:3.0");
        ContactDates.Write(card, [new(ContactDateKind.Anniversary, null, new(null, 6, 1))]);
        Assert.Null(card.GetFirst("ANNIVERSARY"));
        var date = card.Get("X-ABDATE").Single();
        Assert.Equal("--0601", date.RawValue);
        var label = card.Get("X-ABLABEL").Single();
        Assert.Equal("_$!<Anniversary>!$_", label.RawValue);
    }
}
