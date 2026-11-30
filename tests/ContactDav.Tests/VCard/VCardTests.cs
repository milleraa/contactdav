using ContactDav.Server.VCards;
using Xunit;

namespace ContactDav.Tests.VCardCore;

public class VCardParseTests
{
    const string Sample =
        """
        BEGIN:VCARD
        VERSION:4.0
        PRODID:-//Test//EN
        UID:urn:uuid:4fbe897f-9483-4bbf-a6d2-3911a1a1a1a1
        FN:Иван Петров
        N:Петров;Иван;;;
        BDAY:19900520
        TEL;TYPE="cell,voice";VALUE=uri:tel:+79001234567
        item1.X-ABDATE;VALUE=DATE:2021-07-29
        item1.X-ABLABEL:_$!<Anniversary>!$_
        ANNIVERSARY:2014-08-12
        PHOTO:data:image/jpeg;base64,/9j/4AAQSkZJRgABAQAAAQABAAD/2wBDAAgGBgcGBQgHBwcJCQgKDBQ
          NDAsLDBkSEw8UHRofHh0aHBwgJC4nICIsIxwcKDcpLDAxNDQ0Hyc5PTgyPC4zNDL/2wBDAQkJCQwLDBgNDRgyI
         RJQ0NRUZKPj5GVE9QT09PXFdXV1dXV1dXV1dXV1dXVwA
        END:VCARD
        """;

    [Fact]
    public void Parse_UnfoldsFoldedLines()
    {
        var vcard = VCard.Parse(Sample);
        var photo = vcard.GetFirst("PHOTO");
        Assert.NotNull(photo);
        Assert.StartsWith("data:image/jpeg;base64,/9j/4AAQ", photo!.RawValue);
        Assert.EndsWith("V1dXVwA", photo.RawValue);
        Assert.DoesNotContain("\r", photo.RawValue);
        Assert.DoesNotContain("\n", photo.RawValue);
        // Continuation-line leading spaces must be stripped, inner spaces kept
        Assert.Contains("KDBQ NDAsLDBk", photo.RawValue);
    }

    [Fact]
    public void Parse_GroupsAndParams()
    {
        var vcard = VCard.Parse(Sample);
        var date = vcard.GetFirst("X-ABDATE");
        Assert.NotNull(date);
        Assert.Equal("item1", date!.Group);
        Assert.Equal("X-ABDATE", date.Name);
        Assert.Equal("2021-07-29", date.RawValue);

        var label = vcard.GetFirst("X-ABLABEL");
        Assert.NotNull(label);
        Assert.Equal("item1", label!.Group);
        Assert.Equal("_$!<Anniversary>!$_", label.RawValue);

        var tel = vcard.GetFirst("TEL");
        Assert.NotNull(tel);
        Assert.Equal("cell,voice", tel!.GetParam("TYPE"));
        Assert.Equal("uri", tel.GetParam("VALUE"));

        Assert.Equal("urn:uuid:4fbe897f-9483-4bbf-a6d2-3911a1a1a1a1", vcard.TextOf("UID"));
        Assert.Equal("Иван Петров", vcard.TextOf("FN"));
        Assert.Equal("Петров;Иван;;;", vcard.GetFirst("N")!.RawValue);
    }

    [Fact]
    public void Parse_IsCaseInsensitiveForNames()
    {
        var vcard = VCard.Parse(Sample.Replace("BDAY:19900520", "bday:19900520"));
        Assert.Equal("19900520", vcard.TextOf("BDAY"));
    }

    [Fact]
    public void Parse_UnescapesTextValues()
    {
        var vcard = VCard.Parse(
            """
            BEGIN:VCARD
            VERSION:4.0
            UID:u1
            NOTE:Первая строка\nВторая\;с запятой\,и слэшем\\конец
            END:VCARD
            """);
        Assert.Equal("Первая строка\nВторая;с запятой,и слэшем\\конец", vcard.TextOf("NOTE"));
    }

    [Fact]
    public void Serialize_RoundTripPreservesAllProperties()
    {
        var original = VCard.Parse(Sample);
        var reparsed = VCard.Parse(original.Serialize());

        Assert.Equal(
            original.Properties.Select(p => (p.Group, p.Name, p.RawValue)),
            reparsed.Properties.Select(p => (p.Group, p.Name, p.RawValue)));

        Assert.Equal("Иван Петров", reparsed.TextOf("FN"));
        Assert.Equal("cell,voice", reparsed.GetFirst("TEL")!.GetParam("TYPE"));
        var photo = reparsed.GetFirst("PHOTO")!;
        Assert.Equal(original.GetFirst("PHOTO")!.RawValue, photo.RawValue);
    }

    [Fact]
    public void Serialize_FoldsLinesToMax75Utf8Octets()
    {
        var longName = "Иван" + new string('а', 100); // Cyrillic = 2 octets per char
        var vcard = VCard.Parse(
            """
            BEGIN:VCARD
            VERSION:4.0
            UID:u2
            END:VCARD
            """);
        vcard.Set("FN", longName);
        var serialized = vcard.Serialize();

        foreach (var line in serialized.Split("\r\n"))
        {
            var octets = System.Text.Encoding.UTF8.GetByteCount(line);
            Assert.True(octets <= 75, $"line of {octets} octets exceeds 75: {line[..Math.Min(40, line.Length)]}…");
        }

        var reparsed = VCard.Parse(serialized);
        Assert.Equal(longName, reparsed.TextOf("FN"));
    }

    [Fact]
    public void Serialize_FoldsWithoutSplittingUnicodeScalarsOrExceedingByteLimit()
    {
        var displayName = new string('a', 66) + "\U0001F600" + new string('b', 70) + "\u0430";
        var card = new VCard();
        card.Set("FN", displayName);
        var utf8 = new System.Text.UTF8Encoding(false, true);
        var wireText = utf8.GetString(utf8.GetBytes(card.Serialize()));
        Assert.All(wireText.Split("\r\n"), line => Assert.InRange(utf8.GetByteCount(line), 0, 75));
        Assert.Equal(displayName, VCard.Parse(wireText).TextOf("FN"));
    }

    [Fact]
    public void Serialize_EscapesSpecialCharacters()
    {
        var vcard = VCard.Parse(
            """
            BEGIN:VCARD
            VERSION:4.0
            UID:u3
            END:VCARD
            """);
        vcard.Set("FN", "Иванов;Иван,мл.\\первый\nвторой");
        var serialized = vcard.Serialize();
        Assert.Contains("FN:Иванов\\;Иван\\,мл.\\\\первый\\nвторой\r\n", serialized);

        Assert.Equal("Иванов;Иван,мл.\\первый\nвторой", VCard.Parse(serialized).TextOf("FN"));
    }

    [Fact]
    public void Serialize_KeepsParamsVerbatim()
    {
        var vcard = VCard.Parse(Sample);
        var serialized = vcard.Serialize();
        Assert.Contains("""TEL;TYPE="cell,voice";VALUE=uri:tel:+79001234567""", serialized);
        Assert.Contains("item1.X-ABDATE;VALUE=DATE:2021-07-29", serialized);
    }
}

public class VCardEditTests
{
    static VCard LoadSample() =>
        VCard.Parse(
            """
            BEGIN:VCARD
            VERSION:4.0
            UID:uid-edit-1
            FN:Старое Имя
            BDAY:19800101
            TEL;TYPE=cell:+79990000001
            TEL;TYPE=home:+79990000002
            PHOTO:data:image/png;base64,iVBORw0KGgoAAAANSUhEUg
             AAABAAAAAQCAYAAAAf8/9hAAAABGdBTUEAALGPC
            END:VCARD
            """);

    [Fact]
    public void Set_ReplacesOnlyTargetProperty()
    {
        var vcard = LoadSample();
        var photoBefore = vcard.GetFirst("PHOTO")!.RawValue;
        var tel2Before = vcard.GetFirst("TEL")!.RawValue;

        vcard.Set("FN", "Новое Имя");

        Assert.Equal("Новое Имя", vcard.TextOf("FN"));
        Assert.Equal("uid-edit-1", vcard.TextOf("UID"));
        Assert.Equal("19800101", vcard.TextOf("BDAY"));
        Assert.Equal(photoBefore, vcard.GetFirst("PHOTO")!.RawValue);
        Assert.Equal(tel2Before, vcard.GetFirst("TEL")!.RawValue);
    }

    [Fact]
    public void Set_ReplacesAllPropertiesOfThatName()
    {
        var vcard = LoadSample();
        vcard.Set("TEL", "+79991112233");
        var tels = vcard.Get("TEL").ToList();
        Assert.Single(tels);
        Assert.Equal("+79991112233", tels[0].RawValue);
    }

    [Fact]
    public void Set_WithParams_WritesParams()
    {
        var vcard = LoadSample();
        vcard.Set("PHOTO", "data:image/jpeg;base64,QUJD", ("TYPE", "jpeg"), ("ENCODING", "b"));
        var photo = vcard.GetFirst("PHOTO")!;
        Assert.Equal("jpeg", photo.GetParam("TYPE"));
        Assert.Equal("b", photo.GetParam("ENCODING"));
    }

    [Fact]
    public void Remove_IsCaseInsensitiveAndRemovesGroupedToo()
    {
        var vcard = LoadSample();
        vcard.Remove("Tel");
        Assert.Empty(vcard.Get("TEL"));
        Assert.Equal("Старое Имя", vcard.TextOf("FN"));
    }

    [Fact]
    public void Add_AppendsGroupedProperty()
    {
        var vcard = LoadSample();
        vcard.Add(new VCardProperty("ITEM2", "X-ABDATE", "2024-06-01"));
        vcard.Add(new VCardProperty("ITEM2", "X-ABLABEL", "Свадьба"));

        var dates = vcard.Get("X-ABDATE").ToList();
        var label = vcard.Get("X-ABLABEL").Single(p => p.Group == "ITEM2");
        Assert.Equal("2024-06-01", dates.Single(p => p.Group == "ITEM2").RawValue);
        Assert.Equal("Свадьба", label.RawValue);
    }
}
