using System.Text;
using System.Xml.Linq;

namespace ContactDav.Tests.Server;

public record DavResource(string Href, XElement Response)
{
    /// <summary>Text of the first descendant with the given local name (any namespace).</summary>
    public string? Prop(string localName) =>
        Response.Descendants().FirstOrDefault(e => e.Name.LocalName == localName)?.Value.Trim();

    public bool HasProp(string localName) =>
        Response.Descendants().Any(e => e.Name.LocalName == localName);

    public string? PropValue(string container, string localName) =>
        Response.Descendants().FirstOrDefault(e => e.Name.LocalName == container)
            ?.Descendants().FirstOrDefault(e => e.Name.LocalName == localName)?.Value.Trim();
}

public static class DavTestXml
{
    public static Task<HttpResponseMessage> PropfindAsync(this HttpClient client, string uri, string body = "", string depth = "0") =>
        client.SendAsync(new HttpRequestMessage(new HttpMethod("PROPFIND"), uri)
        {
            Headers = { { "Depth", depth } },
            Content = new StringContent(body, Encoding.UTF8, "application/xml"),
        });

    public static Task<HttpResponseMessage> ReportAsync(this HttpClient client, string uri, string body, string depth = "1") =>
        client.SendAsync(new HttpRequestMessage(new HttpMethod("REPORT"), uri)
        {
            Headers = { { "Depth", depth } },
            Content = new StringContent(body, Encoding.UTF8, "application/xml"),
        });

    public static List<DavResource> Multistatus(HttpResponseMessage response)
    {
        var xml = response.Content.ReadAsStringAsync().Result;
        var root = XDocument.Parse(xml).Root ?? throw new InvalidOperationException("empty multistatus");
        return root.Elements()
            .Where(e => e.Name.LocalName == "response")
            .Select(r => new DavResource(
                r.Elements().First(e => e.Name.LocalName == "href").Value,
                r))
            .ToList();
    }

    public static string HrefBody(params string[] hrefs) =>
        string.Join("\r\n", hrefs.Select(h => $"<D:href>{h}</D:href>"));
}
