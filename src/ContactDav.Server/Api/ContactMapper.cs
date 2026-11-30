using ContactDav.Server.Dav;
using ContactDav.Server.Dates;
using ContactDav.Server.Localization;
using ContactDav.Server.Storage;
using ContactDav.Server.VCards;

namespace ContactDav.Server.Api;

/// <summary>
/// vCard ↔ DTO. Update semantics are surgical: only sections present in the
/// upsert payload are rewritten; everything else round-trips untouched.
/// </summary>
public static class ContactMapper
{
    public static ContactSummaryDto ToSummary(StoredContact contact)
    {
        var card = contact.VCard;
        var n = ParseN(card.GetFirst("N"));
        return new ContactSummaryDto(
            contact.Id,
            contact.Uid,
            ETags.Quoted(contact.ETag),
            card.TextOf("FN") ?? "",
            n.given,
            n.family,
            OrgOf(card),
            [.. PhonesOf(card)],
            [.. EmailsOf(card)],
            [.. DatesOf(card)],
            card.GetFirst("PHOTO") is not null);
    }

    public static VCard Build(ContactUpsertDto upsert)
    {
        if (string.IsNullOrWhiteSpace(upsert.DisplayName))
            throw new ValidationException(AppStrings.DisplayNameRequired);

        var card = new VCard();
        card.AddText("VERSION", null, "4.0");
        card.AddText("PRODID", null, "-//ContactDav//RU");
        card.AddText("UID", null, $"{Guid.NewGuid():N}@contactdav");
        card.AddText("FN", null, upsert.DisplayName);
        Apply(card, upsert);
        return card;
    }

    public static void Apply(VCard card, ContactUpsertDto upsert)
    {
        if (!string.IsNullOrWhiteSpace(upsert.DisplayName))
            card.Set("FN", upsert.DisplayName);
        else if (upsert.DisplayName is not null)
            throw new ValidationException(AppStrings.DisplayNameEmpty);

        if (upsert.GivenName is not null || upsert.FamilyName is not null)
        {
            var parts = SplitN(card.GetFirst("N")?.RawValue);
            // N:Fam;Given;Additional;Prefix;Suffix — the UI edits family/given,
            // the remaining components round-trip untouched
            var family = upsert.FamilyName ?? parts[0];
            var given = upsert.GivenName ?? parts[1];
            if (family.Length == 0 && given.Length == 0 && parts[2..].All(string.IsNullOrEmpty))
                card.Remove("N");
            else
                card.Set("N", JoinN([family, given, .. parts[2..]]));
        }

        // contract: top-level string fields set to null clear the value
        if (upsert.Organization is not null)
            card.Set("ORG", VCardText.Escape(upsert.Organization));
        else
            card.Remove("ORG");

        if (upsert.Phones is not null)
        {
            card.Remove("TEL");
            foreach (var entry in upsert.Phones)
            {
                var phone = entry ?? throw new ValidationException(AppStrings.InvalidRequestBody);
                if (!string.IsNullOrWhiteSpace(phone.Value))
                    card.AddText("TEL", null, phone.Value, ("TYPE", CanonPhoneLabel(phone.Label)));
            }
        }

        if (upsert.Emails is not null)
        {
            card.Remove("EMAIL");
            foreach (var entry in upsert.Emails)
            {
                var email = entry ?? throw new ValidationException(AppStrings.InvalidRequestBody);
                if (!string.IsNullOrWhiteSpace(email.Value))
                    card.AddText("EMAIL", null, email.Value, ("TYPE", CanonPhoneLabel(email.Label)));
            }
        }

        if (upsert.Dates is not null)
        {
            var dates = upsert.Dates.Select(ToContactDate).ToArray();
            if (dates.Count(d => d.Kind == ContactDateKind.Birthday) > 1 ||
                dates.Count(d => d.Kind == ContactDateKind.Anniversary) > 1)
                throw new ValidationException(AppStrings.DuplicateStandardDates);
            ContactDates.Write(card, dates);
        }

        card.Set("REV", DateTimeOffset.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'"));
    }

    // --- dates ---

    static ContactDate ToContactDate(ContactDateDto? dto)
    {
        if (dto?.Date is null)
            throw new ValidationException(AppStrings.InvalidDate);
        var kind = dto.Kind switch
        {
            "birthday" => ContactDateKind.Birthday,
            "anniversary" => ContactDateKind.Anniversary,
            "custom" => ContactDateKind.Custom,
            _ => throw new ValidationException(AppStrings.UnknownDateKind(dto.Kind)),
        };

        if (dto.Date.Month is < 1 or > 12 || dto.Date.Day is < 1 or > 31)
            throw new ValidationException(AppStrings.InvalidDate);
        if (dto.Date.Year is int y && !DateOnly.TryParse($"{y:0000}-{dto.Date.Month:00}-{dto.Date.Day:00}", out _))
            throw new ValidationException(AppStrings.InvalidDate);
        if (dto.Date.Year is null && !DateOnly.TryParse($"{DateValue.ReferenceYear:0000}-{dto.Date.Month:00}-{dto.Date.Day:00}", out _))
            throw new ValidationException(AppStrings.InvalidDateWithoutYear);

        var label = kind == ContactDateKind.Custom
            ? (string.IsNullOrWhiteSpace(dto.Label) ? AppStrings.DefaultCustomDateLabel : dto.Label)
            : null;
        return new ContactDate(kind, label, new DateValue(dto.Date.Year, dto.Date.Month, dto.Date.Day));
    }

    static ContactDateDto ToDto(ContactDate date) => new(
        date.Kind switch
        {
            ContactDateKind.Birthday => "birthday",
            ContactDateKind.Anniversary => "anniversary",
            _ => "custom",
        },
        date.Label,
        new DatePartDto(date.Date.Year, date.Date.Month, date.Date.Day));

    static IEnumerable<ContactDateDto> DatesOf(VCard card) =>
        ContactDates.Extract(card).Select(ToDto);

    // --- N / ORG ---

    static (string? given, string? family) ParseN(VCardProperty? n)
    {
        if (n is null)
            return (null, null);
        var parts = SplitN(n.RawValue);
        var family = NullIfEmpty(parts[0]);
        var given = NullIfEmpty(parts[1]);
        return (given, family);
    }

    /// <summary>Splits an N value into exactly 5 unescaped components.</summary>
    static string[] SplitN(string? raw)
    {
        var parts = new string[5];
        var split = (raw ?? "").Split(';');
        for (var i = 0; i < 5; i++)
            parts[i] = i < split.Length ? VCardText.Unescape(split[i]) : "";
        return parts;
    }

    static string JoinN(string[] parts) =>
        string.Join(";", parts.Select(VCardText.Escape));

    static string? OrgOf(VCard card)
    {
        var org = card.GetFirst("ORG");
        if (org is null)
            return null;
        var first = org.RawValue.Split(';')[0];
        return NullIfEmpty(VCardText.Unescape(first));
    }

    // --- phones / emails ---

    static IEnumerable<PhoneDto> PhonesOf(VCard card) =>
        card.Get("TEL").Select(tel => new PhoneDto(
            NormalizePhoneLabel(tel.GetParam("TYPE")),
            VCardText.Unescape(tel.RawValue.StartsWith("tel:", StringComparison.OrdinalIgnoreCase)
                ? tel.RawValue[4..]
                : tel.RawValue)));

    static IEnumerable<EmailDto> EmailsOf(VCard card) =>
        card.Get("EMAIL").Select(e => new EmailDto(
            NormalizePhoneLabel(e.GetParam("TYPE")),
            VCardText.Unescape(e.RawValue)));

    static string NormalizePhoneLabel(string? type)
    {
        if (string.IsNullOrEmpty(type))
            return "other";
        foreach (var part in type.Split(','))
        {
            switch (part.Trim().ToUpperInvariant())
            {
                case "CELL" or "IPHONE" or "MOBILE":
                    return "mobile";
                case "HOME":
                    return "home";
                case "WORK":
                    return "work";
            }
        }
        return "other";
    }

    static string CanonPhoneLabel(string? label) => (label ?? "other").Trim().ToUpperInvariant() switch
    {
        "MOBILE" => "CELL",
        var other => other,
    };

    static string? NullIfEmpty(string value) =>
        string.IsNullOrEmpty(value) ? null : value;
}
