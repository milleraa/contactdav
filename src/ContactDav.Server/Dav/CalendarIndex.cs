using System.Security.Cryptography;
using System.Text;
using ContactDav.Server.Dates;
using ContactDav.Server.Storage;

namespace ContactDav.Server.Dav;

public static class ETags
{
    public static string Of(string content) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(content)));

    public static string Quoted(string etag) => $"\"{etag}\"";

    public static string Unquoted(string headerValue) => headerValue.Trim().Trim('"');
}

public sealed record DerivedEvent(StoredContact Contact, CalendarEvent Event, string Ics, string ETag);

/// <summary>Read-only calendar derived from all stored contacts. Rebuilt per request; personal-scale.</summary>
public static class CalendarIndex
{
    public static IReadOnlyList<DerivedEvent> BuildAll(IContactStore store)
    {
        var result = new List<DerivedEvent>();
        foreach (var contact in store.List())
        {
            var card = contact.VCard;
            var displayName = card.TextOf("FN") ?? "";
            var uid = contact.Uid ?? contact.Id;
            foreach (var e in BirthdayCalendar.EventsFor(contact.Id, uid, displayName, ContactDates.Extract(card)))
            {
                var ics = BirthdayCalendar.ComposeIcs(e, contact.UpdatedAt);
                result.Add(new DerivedEvent(contact, e, ics, ETags.Of(ics)));
            }
        }
        return result;
    }

    public static DerivedEvent? Find(IContactStore store, string fileName) =>
        BuildAll(store).FirstOrDefault(d => d.Event.FileName == fileName);
}
