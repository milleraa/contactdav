using System.Net;
using System.Text;

namespace ContactDav.Server.Dav;

/// <summary>Builds DAV multistatus responses (PROPFIND/REPORT bodies).</summary>
public sealed class Multistatus
{
    readonly StringBuilder sb = new();

    public Multistatus() =>
        sb.Append("<?xml version=\"1.0\" encoding=\"utf-8\"?>")
          .Append("<D:multistatus xmlns:D=\"DAV:\"")
          .Append(" xmlns:C=\"urn:ietf:params:xml:ns:carddav\"")
          .Append(" xmlns:K=\"urn:ietf:params:xml:ns:caldav\"")
          .Append(" xmlns:CS=\"http://calendarserver.org/ns/\">");

    public Multistatus Add(string href, string propXml)
    {
        sb.Append("<D:response><D:href>").Append(WebUtility.HtmlEncode(href)).Append("</D:href>")
          .Append("<D:propstat><D:prop>").Append(propXml).Append("</D:prop>")
          .Append("<D:status>HTTP/1.1 200 OK</D:status></D:propstat></D:response>");
        return this;
    }

    public Multistatus AddMissing(string href)
    {
        sb.Append("<D:response><D:href>").Append(WebUtility.HtmlEncode(href)).Append("</D:href>")
          .Append("<D:status>HTTP/1.1 404 Not Found</D:status></D:response>");
        return this;
    }

    public override string ToString() => sb.Append("</D:multistatus>").ToString();
}

public static class DavXml
{
    /// <summary>Principal properties served at /dav/ and via well-known PROPFIND.</summary>
    public const string PrincipalProps =
        """
        <D:resourcetype><D:principal/></D:resourcetype>
        <D:current-user-principal><D:href>/dav/</D:href></D:current-user-principal>
        <C:addressbook-home-set><D:href>/dav/contacts/</D:href></C:addressbook-home-set>
        <K:calendar-home-set><D:href>/dav/events/</D:href></K:calendar-home-set>
        """;

    public static string AddressbookCollectionProps(string ctag) =>
        $"""
        <D:resourcetype><D:collection/><C:addressbook/></D:resourcetype>
        <D:displayname>{WebUtility.HtmlEncode(Localization.AppStrings.ContactsDisplayName)}</D:displayname>
        <CS:getctag>{WebUtility.HtmlEncode(ctag)}</CS:getctag>
        <D:supported-report-set>
        <D:supported-report><D:report><C:addressbook-query/></D:report></D:supported-report>
        <D:supported-report><D:report><C:addressbook-multiget/></D:report></D:supported-report>
        </D:supported-report-set>
        <D:current-user-privilege-set><D:privilege><D:all/></D:privilege></D:current-user-privilege-set>
        """;

    public static string CalendarCollectionProps(string ctag) =>
        $"""
        <D:resourcetype><D:collection/><K:calendar/></D:resourcetype>
        <D:displayname>{WebUtility.HtmlEncode(Localization.AppStrings.EventsDisplayName)}</D:displayname>
        <CS:getctag>{WebUtility.HtmlEncode(ctag)}</CS:getctag>
        <K:supported-calendar-component-set><K:comp name="VEVENT"/></K:supported-calendar-component-set>
        <D:supported-report-set>
        <D:supported-report><D:report><K:calendar-query/></D:report></D:supported-report>
        <D:supported-report><D:report><K:calendar-multiget/></D:report></D:supported-report>
        </D:supported-report-set>
        <D:current-user-privilege-set><D:privilege><D:read/></D:privilege></D:current-user-privilege-set>
        """;

    public static string ContactProps(Storage.StoredContact contact) =>
        $"""
        <D:resourcetype/>
        <D:getetag>{WebUtility.HtmlEncode(ETags.Quoted(contact.ETag))}</D:getetag>
        <D:getcontenttype>text/vcard; charset=utf-8</D:getcontenttype>
        <D:getlastmodified>{WebUtility.HtmlEncode(contact.UpdatedAt.ToString("R"))}</D:getlastmodified>
        """;

    public static string ContactPropsWithData(Storage.StoredContact contact) =>
        ContactProps(contact) +
        $"<C:address-data>{WebUtility.HtmlEncode(contact.VCardText)}</C:address-data>";

    public static string EventProps(DerivedEvent e) =>
        $"""
        <D:resourcetype/>
        <D:getetag>{WebUtility.HtmlEncode(ETags.Quoted(e.ETag))}</D:getetag>
        <D:getcontenttype>text/calendar; charset=utf-8</D:getcontenttype>
        <D:getlastmodified>{WebUtility.HtmlEncode(e.Contact.UpdatedAt.ToString("R"))}</D:getlastmodified>
        """;

    public static string EventPropsWithData(DerivedEvent e) =>
        EventProps(e) + $"<K:calendar-data>{WebUtility.HtmlEncode(e.Ics)}</K:calendar-data>";
}
