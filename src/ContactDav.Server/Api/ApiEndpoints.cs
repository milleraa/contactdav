using ContactDav.Server.Auth;
using ContactDav.Server.Dates;
using ContactDav.Server.Dav;
using ContactDav.Server.Localization;
using ContactDav.Server.Storage;
using ContactDav.Server.VCards;

namespace ContactDav.Server.Api;

public static class ApiEndpoints
{
    public static void Map(WebApplication app)
    {
        // --- contacts ---

        app.MapGet("/api/contacts", (string? q, IContactStore store) =>
        {
            IEnumerable<ContactSummaryDto> summaries = store.List().Select(ContactMapper.ToSummary);
            if (!string.IsNullOrWhiteSpace(q))
                summaries = summaries.Where(s => MatchesQ(s, q));
            return Results.Ok(summaries
                .OrderBy(s => s.DisplayName, StringComparer.CurrentCulture)
                .ToArray());
        });

        app.MapGet("/api/contacts/{id}", (string id, IContactStore store) =>
            store.Get(id) is { } contact
                ? Results.Ok(ContactMapper.ToSummary(contact))
                : Results.NotFound());

        app.MapPost("/api/contacts", async (HttpRequest req, IContactStore store) =>
        {
            var upsert = await ReadUpsertAsync(req);
            if (upsert is null || string.IsNullOrWhiteSpace(upsert.DisplayName))
                return Results.BadRequest(new { error = AppStrings.DisplayNameRequired });

            VCard card;
            try
            {
                card = ContactMapper.Build(upsert);
                ApplyPhoto(card, upsert.Photo);
            }
            catch (ValidationException e)
            {
                return Results.BadRequest(new { error = e.Message });
            }

            var id = $"{card.TextOf("UID")}.vcf";
            var stored = store.Upsert(id, card.Serialize());
            return Results.Created($"/api/contacts/{id}", ContactMapper.ToSummary(stored));
        });

        app.MapPut("/api/contacts/{id}", async (string id, HttpRequest req, IContactStore store) =>
        {
            var existing = store.Get(id);
            if (existing is null)
                return Results.NotFound();
            if (!MatchesVersion(req, existing))
                return Results.StatusCode(412);

            var upsert = await ReadUpsertAsync(req);
            if (upsert is null)
                return Results.BadRequest(new { error = AppStrings.InvalidRequestBody });
            if (upsert.DisplayName is not null && string.IsNullOrWhiteSpace(upsert.DisplayName))
                return Results.BadRequest(new { error = AppStrings.DisplayNameEmpty });

            var card = existing.VCard;
            try
            {
                ContactMapper.Apply(card, upsert);
                ApplyPhoto(card, upsert.Photo);
            }
            catch (ValidationException e)
            {
                return Results.BadRequest(new { error = e.Message });
            }

            var stored = store.CompareAndSwap(id, card.Serialize(), existing.ETag);
            return stored is null ? Results.StatusCode(412) : Results.Ok(ContactMapper.ToSummary(stored));
        });

        app.MapDelete("/api/contacts/{id}", (string id, HttpRequest req, IContactStore store) =>
        {
            if (req.Headers.IfMatch.Count == 0)
                return store.Delete(id) ? Results.NoContent() : Results.NotFound();

            var existing = store.Get(id);
            return existing is not null && MatchesVersion(req, existing) && store.DeleteIfMatch(id, existing.ETag)
                ? Results.NoContent() : Results.StatusCode(412);
        });

        // --- photo ---

        app.MapGet("/api/contacts/{id}/photo", (string id, HttpContext ctx, IContactStore store) =>
        {
            var photo = store.Get(id)?.VCard.GetFirst("PHOTO");
            var data = ParseDataUrl(photo?.RawValue);
            if (data is null)
                return Results.NotFound();

            ctx.Response.Headers.XContentTypeOptions = "nosniff";
            return Results.File(data.Value.bytes, data.Value.mediaType);
        });

        app.MapPut("/api/contacts/{id}/photo", async (string id, HttpRequest req, IContactStore store) =>
        {
            var existing = store.Get(id);
            if (existing is null)
                return Results.NotFound();
            if (!MatchesVersion(req, existing))
                return Results.StatusCode(412);

            var body = await ReadBodyAsync<PhotoDto>(req);
            if (body?.Photo is null || ParseDataUrl(body.Photo) is null)
                return Results.BadRequest(new { error = AppStrings.PhotoDataUrlExpected });

            var card = existing.VCard;
            card.Set("PHOTO", body.Photo);
            BumpRev(card);
            return store.CompareAndSwap(id, card.Serialize(), existing.ETag) is null
                ? Results.StatusCode(412) : Results.NoContent();
        });

        app.MapDelete("/api/contacts/{id}/photo", (string id, HttpRequest req, IContactStore store) =>
        {
            var existing = store.Get(id);
            if (existing is null)
                return Results.NotFound();
            if (!MatchesVersion(req, existing))
                return Results.StatusCode(412);

            var card = existing.VCard;
            card.Remove("PHOTO");
            BumpRev(card);
            return store.CompareAndSwap(id, card.Serialize(), existing.ETag) is null
                ? Results.StatusCode(412) : Results.NoContent();
        });

        // --- events ---

        app.MapGet("/api/events", (DateOnly? from, DateOnly? to, IContactStore store) =>
        {
            var start = from ?? DateOnly.FromDateTime(DateTime.Today);
            var end = to ?? start.AddDays(90);

            var result = new List<ContactEventDto>();
            foreach (var contact in store.List())
            {
                var card = contact.VCard;
                var displayName = card.TextOf("FN") ?? "";
                var uid = contact.Uid ?? contact.Id;
                foreach (var e in BirthdayCalendar.EventsFor(contact.Id, uid, displayName, ContactDates.Extract(card)))
                    foreach (var occurrence in BirthdayCalendar.OccurrencesInRange(e, start, end))
                        result.Add(new ContactEventDto(
                            occurrence,
                            KindName(e.Kind),
                            e.Label,
                            contact.Id,
                            displayName,
                            e.Kind == ContactDateKind.Birthday ? e.Date.Year : null));
            }

            return Results.Ok(result.OrderBy(e => e.Date).ToArray());
        });

        // --- app tokens ---
        // Management is for the owner: an OIDC session, the configured Basic admin or
        // an open Development install. A leaked app token must not be able to mint
        // or revoke other tokens.

        app.MapGet("/api/tokens", (HttpContext ctx, IAppTokenStore tokens, AccountScope account) => ForbiddenForToken(ctx)
            ? Results.Json(new { error = AppStrings.TokenManagementForbidden }, statusCode: 403)
            : Results.Ok(tokens.List(account.Owner).Select(t => new
            {
                t.Id,
                t.Name,
                t.Prefix,
                t.CreatedAt,
                t.LastUsedAt,
            })));

        app.MapPost("/api/tokens", async (HttpContext ctx, HttpRequest req, IAppTokenStore tokens, AccountScope account) =>
        {
            if (ForbiddenForToken(ctx))
                return Results.Json(new { error = AppStrings.TokenManagementForbidden }, statusCode: 403);

            var body = await ReadBodyAsync<TokenNameDto>(req);
            if (body is null || string.IsNullOrWhiteSpace(body.Name))
                return Results.BadRequest(new { error = AppStrings.TokenNameRequired });
            if (body.Name.Contains(':') || body.Name.Any(char.IsControl))
                return Results.BadRequest(new { error = AppStrings.TokenNameInvalid });

            try
            {
                var (info, secret) = tokens.Create(account.Owner, body.Name);
                return Results.Created($"/api/tokens/{info.Id}", new
                {
                    info.Id,
                    info.Name,
                    info.Prefix,
                    info.CreatedAt,
                    info.LastUsedAt,
                    secret, // shown exactly once
                });
            }
            catch (InvalidOperationException e)
            {
                return Results.Conflict(new { error = e.Message });
            }
        });

        app.MapDelete("/api/tokens/{id}", (HttpContext ctx, string id, IAppTokenStore tokens, AccountScope account) =>
        {
            if (ForbiddenForToken(ctx))
                return Results.Json(new { error = AppStrings.TokenManagementForbidden }, statusCode: 403);

            return tokens.Delete(account.Owner, id) ? Results.NoContent() : Results.NotFound();
        });
    }

    /// <summary>
    /// Token management requires the owner's credentials (OIDC session / config admin /
    /// open dev install). App tokens carry data access only: no minting, no revoking.
    /// </summary>
    static bool ForbiddenForToken(HttpContext ctx) =>
        string.Equals(ctx.Items["AuthSource"] as string, "token", StringComparison.OrdinalIgnoreCase);

    static bool MatchesVersion(HttpRequest request, StoredContact contact) =>
        request.Headers.IfMatch.Count == 0 || request.GetTypedHeaders().IfMatch.Any(tag =>
            !tag.IsWeak && (tag.Tag == "*" || tag.Tag == ETags.Quoted(contact.ETag)));

    static string KindName(ContactDateKind kind) => kind switch
    {
        ContactDateKind.Birthday => "birthday",
        ContactDateKind.Anniversary => "anniversary",
        _ => "custom",
    };

    static void BumpRev(VCard card) =>
        card.Set("REV", DateTimeOffset.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'"));

    // null leaves the photo intact; an empty string removes it.
    static void ApplyPhoto(VCard card, string? photo)
    {
        if (photo is null)
            return;
        if (photo.Length == 0)
            card.Remove("PHOTO");
        else if (ParseDataUrl(photo) is not null)
            card.Set("PHOTO", photo);
        else
            throw new ValidationException(AppStrings.PhotoDataUrlExpected);
    }

    static Task<ContactUpsertDto?> ReadUpsertAsync(HttpRequest req) => ReadBodyAsync<ContactUpsertDto>(req);

    static async Task<T?> ReadBodyAsync<T>(HttpRequest req) where T : class
    {
        if (!req.HasJsonContentType())
            return null;
        try
        {
            return await req.ReadFromJsonAsync<T>();
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }

    static bool MatchesQ(ContactSummaryDto summary, string q)
    {
        bool Contains(string? value) =>
            value?.Contains(q, StringComparison.OrdinalIgnoreCase) == true;

        return Contains(summary.DisplayName) || Contains(summary.GivenName) ||
               Contains(summary.FamilyName) || Contains(summary.Organization) ||
               summary.Phones.Any(p => Contains(p.Value)) ||
               summary.Emails.Any(e => Contains(e.Value));
    }

    static (byte[] bytes, string mediaType)? ParseDataUrl(string? value)
    {
        if (value is null || !value.StartsWith("data:", StringComparison.Ordinal))
            return null;
        var semicolon = value.IndexOf(';');
        var comma = value.IndexOf(',');
        if (comma < 0 || semicolon < 0 || semicolon > comma)
            return null;
        var mediaType = value["data:".Length..semicolon].ToLowerInvariant();
        if (mediaType is not ("image/jpeg" or "image/png" or "image/gif" or "image/webp" or "image/avif") ||
            !value[(semicolon + 1)..comma].Equals("base64", StringComparison.OrdinalIgnoreCase))
            return null;
        try
        {
            return (Convert.FromBase64String(value[(comma + 1)..]), mediaType);
        }
        catch (FormatException)
        {
            return null;
        }
    }

    sealed record PhotoDto(string? Photo);

    sealed record TokenNameDto(string? Name);
}
