using System.Xml;
using System.Xml.Linq;
using ContactDav.Server.Dates;
using ContactDav.Server.Storage;
using ContactDav.Server.VCards;
using Microsoft.AspNetCore.Http;

namespace ContactDav.Server.Dav;

/// <summary>
/// All CardDAV/CalDAV traffic under /dav/ and /.well-known/.
/// Layout: /dav/ (principal), /dav/contacts/ (address book, writable),
/// /dav/events/ (calendar derived from contact dates, read-only).
/// </summary>
public static class DavDispatcher
{
    const string AllowHeader = "OPTIONS, PROPFIND, REPORT, GET, PUT, DELETE";

    public static void Map(WebApplication app)
    {
        var methods = new[] { "PROPFIND", "REPORT", "OPTIONS", "GET", "PUT", "DELETE" };
        app.MapMethods("/dav/{**path}", methods, (HttpContext ctx) => HandleAsync(ctx));
        app.MapMethods("/.well-known/{service}", methods, (HttpContext ctx) => HandleWellKnownAsync(ctx));
    }

    static async Task HandleWellKnownAsync(HttpContext ctx)
    {
        var service = ctx.GetRouteValue("service")?.ToString();
        if (service is not ("carddav" or "caldav"))
        {
            ctx.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        // PROPFIND answers directly: HTTP stacks may rewrite the method on redirects,
        // while DAV clients always PROPFIND the well-known URL for the principal.
        if (ctx.Request.Method == "PROPFIND")
        {
            await WriteMultistatusAsync(ctx,
                new Multistatus().Add($"/.well-known/{service}", DavXml.PrincipalProps).ToString());
            return;
        }

        if (ctx.Request.Method == "OPTIONS")
        {
            ctx.Response.Headers["DAV"] = "1, 3, addressbook, calendar-access";
            ctx.Response.Headers["Allow"] = AllowHeader;
            ctx.Response.StatusCode = StatusCodes.Status200OK;
            return;
        }

        ctx.Response.StatusCode = StatusCodes.Status301MovedPermanently;
        ctx.Response.Headers.Location = "/dav/";
    }

    static async Task HandleAsync(HttpContext ctx)
    {
        var store = ctx.RequestServices.GetRequiredService<IContactStore>();
        var rest = (ctx.Request.Path.Value?["/dav".Length..] ?? "").TrimEnd('/');

        try
        {
            switch (rest)
            {
                case "":
                    await HandlePrincipalAsync(ctx);
                    return;

                case "/contacts" or "/contacts/":
                    await HandleContactsCollectionAsync(ctx, store);
                    return;

                case var _ when rest.StartsWith("/contacts/"):
                    await HandleContactAsync(ctx, store, rest["/contacts/".Length..]);
                    return;

                case "/events" or "/events/":
                    await HandleEventsCollectionAsync(ctx, store);
                    return;

                case var _ when rest.StartsWith("/events/"):
                    await HandleEventAsync(ctx, store, rest["/events/".Length..]);
                    return;

                default:
                    ctx.Response.StatusCode = StatusCodes.Status404NotFound;
                    return;
            }
        }
        catch (XmlException)
        {
            ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
        }
    }

    // --- principal root ---

    static async Task HandlePrincipalAsync(HttpContext ctx)
    {
        switch (ctx.Request.Method)
        {
            case "PROPFIND":
                await WriteMultistatusAsync(ctx,
                    new Multistatus().Add("/dav/", DavXml.PrincipalProps).ToString());
                return;

            case "OPTIONS":
                ctx.Response.Headers["DAV"] = "1, 3, addressbook, calendar-access";
                ctx.Response.Headers["Allow"] = AllowHeader;
                ctx.Response.StatusCode = StatusCodes.Status200OK;
                return;

            default:
                ctx.Response.StatusCode = StatusCodes.Status405MethodNotAllowed;
                return;
        }
    }

    // --- address book collection ---

    static async Task HandleContactsCollectionAsync(HttpContext ctx, IContactStore store)
    {
        switch (ctx.Request.Method)
        {
            case "PROPFIND":
                var ms = new Multistatus()
                    .Add("/dav/contacts/", DavXml.AddressbookCollectionProps(store.GetCTag()));
                if (!IsDepthZero(ctx))
                    foreach (var contact in store.List())
                        ms.Add($"/dav/contacts/{contact.Id}", DavXml.ContactProps(contact));
                await WriteMultistatusAsync(ctx, ms.ToString());
                return;

            case "REPORT":
                await HandleAddressbookReportAsync(ctx, store);
                return;

            case "OPTIONS":
                ctx.Response.Headers["DAV"] = "1, 3, addressbook";
                ctx.Response.Headers["Allow"] = AllowHeader;
                ctx.Response.StatusCode = StatusCodes.Status200OK;
                return;

            default:
                ctx.Response.StatusCode = StatusCodes.Status405MethodNotAllowed;
                return;
        }
    }

    static async Task HandleAddressbookReportAsync(HttpContext ctx, IContactStore store)
    {
        var root = await XDocument.LoadAsync(ctx.Request.Body, LoadOptions.None, ctx.RequestAborted);
        switch (root.Root?.Name.LocalName)
        {
            case "addressbook-multiget":
            {
                var ms = new Multistatus();
                foreach (var href in HrefsOf(root))
                {
                    var contact = store.Get(ContactIdOf(href, "/dav/contacts/"));
                    if (contact is null)
                        ms.AddMissing(href);
                    else
                        ms.Add(href, DavXml.ContactPropsWithData(contact));
                }
                await WriteMultistatusAsync(ctx, ms.ToString());
                return;
            }

            case "addressbook-query":
            {
                var ms = new Multistatus();
                foreach (var contact in store.List())
                    ms.Add($"/dav/contacts/{contact.Id}", DavXml.ContactPropsWithData(contact));
                await WriteMultistatusAsync(ctx, ms.ToString());
                return;
            }

            default:
                ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
                return;
        }
    }

    // --- single contact ---

    static async Task HandleContactAsync(HttpContext ctx, IContactStore store, string id)
    {
        switch (ctx.Request.Method)
        {
            case "PROPFIND":
            {
                var contact = store.Get(id);
                if (contact is null)
                {
                    ctx.Response.StatusCode = StatusCodes.Status404NotFound;
                    return;
                }
                await WriteMultistatusAsync(ctx,
                    new Multistatus().Add($"/dav/contacts/{contact.Id}", DavXml.ContactProps(contact)).ToString());
                return;
            }

            case "GET":
            {
                var contact = store.Get(id);
                if (contact is null)
                {
                    ctx.Response.StatusCode = StatusCodes.Status404NotFound;
                    return;
                }
                ctx.Response.StatusCode = StatusCodes.Status200OK;
                ctx.Response.ContentType = "text/vcard; charset=utf-8";
                ctx.Response.Headers.ETag = ETags.Quoted(contact.ETag);
                await ctx.Response.WriteAsync(contact.VCardText);
                return;
            }

            case "PUT":
                await PutContactAsync(ctx, store, id);
                return;

            case "DELETE":
            {
                // If-Match, when sent by the client, must be honored (412 on stale version)
                var ifMatch = ctx.Request.Headers.IfMatch.ToString();
                bool deleted;
                if (ifMatch == "*")
                    deleted = store.Delete(id);
                else if (ifMatch.Length > 0)
                    deleted = store.DeleteIfMatch(id, ETags.Unquoted(ifMatch));
                else
                    deleted = store.Delete(id);

                ctx.Response.StatusCode = deleted
                    ? StatusCodes.Status204NoContent
                    : store.Get(id) is null ? StatusCodes.Status404NotFound : StatusCodes.Status412PreconditionFailed;
                return;
            }

            default:
                ctx.Response.StatusCode = StatusCodes.Status405MethodNotAllowed;
                return;
        }
    }

    static async Task PutContactAsync(HttpContext ctx, IContactStore store, string id)
    {
        if (!IsValidId(id))
        {
            ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        var body = await new StreamReader(ctx.Request.Body).ReadToEndAsync(ctx.RequestAborted);
        VCard card;
        try
        {
            card = VCard.Parse(body);
        }
        catch (Exception)
        {
            ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        if (card.Properties.Count == 0 || string.IsNullOrWhiteSpace(card.TextOf("FN")))
        {
            ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        if (card.GetFirst("UID") is null)
            card.AddText("UID", null, $"{Guid.NewGuid():N}@contactdav");
        // phone-created cards have no event keys — adopt them from the previous
        // version (by label) or assign fresh, so derived calendar UIDs stay stable
        var existing = store.Get(id);
        if (existing is not null)
            ContactDates.AdoptEventKeys(card, existing.VCard);
        ContactDates.AssignMissingEventKeys(card);

        var text = card.Serialize();
        var ifMatch = ctx.Request.Headers.IfMatch.ToString();

        if (ifMatch.Length > 0)
        {
            // RFC 6352 §6.3.1: PUT on a contact is conditional; If-Match must match
            if (ifMatch == "*")
            {
                if (existing is null)
                {
                    ctx.Response.StatusCode = StatusCodes.Status412PreconditionFailed;
                    return;
                }
                var updated = store.Upsert(id, text);
                ctx.Response.StatusCode = StatusCodes.Status204NoContent;
                ctx.Response.Headers.ETag = ETags.Quoted(updated.ETag);
                return;
            }

            // atomic: two writers holding the same ETag cannot both succeed
            var swapped = store.CompareAndSwap(id, text, ETags.Unquoted(ifMatch));
            if (swapped is null)
            {
                ctx.Response.StatusCode = StatusCodes.Status412PreconditionFailed;
                return;
            }
            ctx.Response.StatusCode = StatusCodes.Status204NoContent;
            ctx.Response.Headers.ETag = ETags.Quoted(swapped.ETag);
            return;
        }

        if (existing is not null)
        {
            // lost-update protection: updating without If-Match is rejected
            ctx.Response.StatusCode = StatusCodes.Status412PreconditionFailed;
            return;
        }

        var created = store.Upsert(id, text);
        ctx.Response.StatusCode = StatusCodes.Status201Created;
        ctx.Response.Headers.ETag = ETags.Quoted(created.ETag);
    }

    // --- calendar collection ---

    static async Task HandleEventsCollectionAsync(HttpContext ctx, IContactStore store)
    {
        switch (ctx.Request.Method)
        {
            case "PROPFIND":
            {
                var ms = new Multistatus()
                    .Add("/dav/events/", DavXml.CalendarCollectionProps(store.GetCTag()));
                if (!IsDepthZero(ctx))
                    foreach (var e in CalendarIndex.BuildAll(store))
                        ms.Add($"/dav/events/{e.Event.FileName}", DavXml.EventProps(e));
                await WriteMultistatusAsync(ctx, ms.ToString());
                return;
            }

            case "REPORT":
                await HandleCalendarReportAsync(ctx, store);
                return;

            case "OPTIONS":
                ctx.Response.Headers["DAV"] = "1, 3, calendar-access";
                ctx.Response.Headers["Allow"] = AllowHeader;
                ctx.Response.StatusCode = StatusCodes.Status200OK;
                return;

            default:
                ctx.Response.StatusCode = StatusCodes.Status405MethodNotAllowed;
                return;
        }
    }

    static async Task HandleCalendarReportAsync(HttpContext ctx, IContactStore store)
    {
        var root = await XDocument.LoadAsync(ctx.Request.Body, LoadOptions.None, ctx.RequestAborted);
        var events = CalendarIndex.BuildAll(store);

        switch (root.Root?.Name.LocalName)
        {
            case "calendar-multiget":
            {
                var ms = new Multistatus();
                var byPath = events.ToLookup(e => $"/dav/events/{e.Event.FileName}", StringComparer.Ordinal);
                foreach (var href in HrefsOf(root))
                {
                    var path = Uri.TryCreate(href, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https"
                        ? uri.AbsolutePath : href;
                    var e = path.StartsWith('/')
                        ? byPath[PathString.FromUriComponent(path).Value!].FirstOrDefault() : null;
                    if (e is null)
                        ms.AddMissing(href);
                    else
                        ms.Add(href, DavXml.EventPropsWithData(e));
                }
                await WriteMultistatusAsync(ctx, ms.ToString());
                return;
            }

            case "calendar-query":
            {
                var range = TimeRangeOf(root);
                var ms = new Multistatus();
                foreach (var e in events)
                {
                    if (range is null ||
                        BirthdayCalendar.OccursInRange(e.Event, range.Value.from, range.Value.to))
                        ms.Add($"/dav/events/{e.Event.FileName}", DavXml.EventPropsWithData(e));
                }
                await WriteMultistatusAsync(ctx, ms.ToString());
                return;
            }

            default:
                ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
                return;
        }
    }

    // --- single event (read-only) ---

    static async Task HandleEventAsync(HttpContext ctx, IContactStore store, string fileName)
    {
        switch (ctx.Request.Method)
        {
            case "PROPFIND":
            {
                var e = CalendarIndex.Find(store, fileName);
                if (e is null)
                {
                    ctx.Response.StatusCode = StatusCodes.Status404NotFound;
                    return;
                }
                await WriteMultistatusAsync(ctx,
                    new Multistatus().Add($"/dav/events/{e.Event.FileName}", DavXml.EventProps(e)).ToString());
                return;
            }

            case "GET":
            {
                var e = CalendarIndex.Find(store, fileName);
                if (e is null)
                {
                    ctx.Response.StatusCode = StatusCodes.Status404NotFound;
                    return;
                }
                ctx.Response.StatusCode = StatusCodes.Status200OK;
                ctx.Response.ContentType = "text/calendar; charset=utf-8";
                ctx.Response.Headers.ETag = ETags.Quoted(e.ETag);
                await ctx.Response.WriteAsync(e.Ics);
                return;
            }

            // the calendar is derived from contact dates; dates are edited via the vCard
            case "PUT" or "DELETE":
                ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;

            default:
                ctx.Response.StatusCode = StatusCodes.Status405MethodNotAllowed;
                return;
        }
    }

    // --- helpers ---

    static bool IsDepthZero(HttpContext ctx) =>
        string.Equals(ctx.Request.Headers["Depth"].FirstOrDefault(), "0", StringComparison.OrdinalIgnoreCase);

    static IEnumerable<string> HrefsOf(XDocument doc) =>
        doc.Descendants().Where(e => e.Name.LocalName == "href").Select(e => e.Value.Trim());

    static string ContactIdOf(string href, string prefix)
    {
        var idx = href.IndexOf(prefix, StringComparison.Ordinal);
        return idx >= 0 ? href[(idx + prefix.Length)..] : href;
    }

    /// <summary>
    /// Parses caldav:time-range attributes (RFC 4791 forms) into an inclusive
    /// date window; the RFC's exclusive end at midnight becomes "day before".
    /// </summary>
    static (DateOnly from, DateOnly to)? TimeRangeOf(XDocument doc)
    {
        var timeRange = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "time-range");
        if (timeRange is null)
            return null;

        var from = DateOnly.MinValue;
        if (timeRange.Attribute("start")?.Value is { } start && TryParseDate(start, out var startMoment))
            from = DateOnly.FromDateTime(startMoment);

        var to = DateOnly.MaxValue;
        if (timeRange.Attribute("end")?.Value is { } end && TryParseDate(end, out var endMoment))
        {
            var endDay = DateOnly.FromDateTime(endMoment);
            to = endMoment.TimeOfDay == TimeSpan.Zero
                ? endDay.AddDays(-1) // exclusive end at midnight
                : endDay;
        }

        return (from, to);
    }

    static bool TryParseDate(string value, out DateTime parsed)
    {
        var formats = new[]
        {
            "yyyyMMdd'T'HHmmss'Z'", "yyyyMMdd'T'HHmmss", "yyyyMMdd'T'HHmm'Z'", "yyyyMMdd", "yyyy-MM-dd",
        };
        return DateTime.TryParseExact(value, formats, null, System.Globalization.DateTimeStyles.AllowLeadingWhite, out parsed);
    }

    static bool IsValidId(string id) =>
        id.Length > 0 && id.Length <= 200 && !id.Contains('/') && !id.Contains('\\') && !id.Contains("..") &&
        !id.Any(char.IsControl);

    static async Task WriteMultistatusAsync(HttpContext ctx, string xml)
    {
        ctx.Response.StatusCode = StatusCodes.Status207MultiStatus;
        ctx.Response.ContentType = "application/xml; charset=utf-8";
        await ctx.Response.WriteAsync(xml);
    }
}
