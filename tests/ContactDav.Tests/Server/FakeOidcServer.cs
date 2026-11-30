using System.Collections.Specialized;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace ContactDav.Tests.Server;

/// <summary>
/// Minimal in-process OIDC provider (discovery, authorize, token, jwks)
/// with real RS256 signatures — implemented as an HttpMessageHandler so it never
/// collides with WebApplicationFactory's interception of WebApplication.CreateBuilder.
/// </summary>
public sealed class FakeOidcServer : IDisposable
{
    public const string Issuer = "https://id.test";
    public const string ClientId = "contactdav";
    public const string ClientSecret = "oidc-secret";

    public string UserId { get; set; } = "user-777";
    public string UserName { get; set; } = "Тестовый Юзер";

    readonly RSA rsa = RSA.Create(2048);
    readonly string kid = "test-key-1";
    readonly Dictionary<string, string> nonceByCode = [];

    public HttpMessageHandler CreateHandler() => new Handler(this);

    sealed class Handler(FakeOidcServer s) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            return path switch
            {
                "/.well-known/openid-configuration" => Json(new
                {
                    issuer = Issuer,
                    authorization_endpoint = $"{Issuer}/authorize",
                    token_endpoint = $"{Issuer}/token",
                    jwks_uri = $"{Issuer}/jwks",
                    response_types_supported = new[] { "code" },
                    subject_types_supported = new[] { "public" },
                    id_token_signing_alg_values_supported = new[] { "RS256" },
                    code_challenge_methods_supported = new[] { "S256" },
                    scopes_supported = new[] { "openid", "profile" },
                }),
                "/jwks" => Json(s.Jwks()),
                "/authorize" => Authorize(request),
                "/token" when request.Method == HttpMethod.Post => await TokenAsync(request),
                _ => new HttpResponseMessage(HttpStatusCode.NotFound),
            };
        }

        static HttpResponseMessage Json(object payload)
        {
            var json = JsonSerializer.Serialize(payload);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json"),
            };
        }

        static NameValueCollection Query(HttpRequestMessage request) =>
            System.Web.HttpUtility.ParseQueryString(request.RequestUri!.Query);

        HttpResponseMessage Authorize(HttpRequestMessage request)
        {
            var query = Query(request);
            if (query["client_id"] != ClientId || query["response_type"] != "code" ||
                query["redirect_uri"] is not { } redirect || !redirect.StartsWith("http://localhost"))
                return new HttpResponseMessage(HttpStatusCode.BadRequest);

            var code = $"code-{Guid.NewGuid():N}";
            lock (s.nonceByCode)
                s.nonceByCode[code] = query["nonce"] ?? "";

            var separator = redirect.Contains('?') ? '&' : '?';
            var location = $"{redirect}{separator}code={Uri.EscapeDataString(code)}&state={Uri.EscapeDataString(query["state"] ?? "")}";
            return new HttpResponseMessage(HttpStatusCode.Found) { Headers = { Location = new Uri(location) } };
        }

        async Task<HttpResponseMessage> TokenAsync(HttpRequestMessage request)
        {
            var form = System.Web.HttpUtility.ParseQueryString(await request.Content!.ReadAsStringAsync());

            string nonce;
            lock (s.nonceByCode)
            {
                if (form["grant_type"] != "authorization_code" ||
                    form["client_id"] != ClientId || form["client_secret"] != ClientSecret ||
                    !s.nonceByCode.Remove(form["code"] ?? "", out var bound))
                    return new HttpResponseMessage(HttpStatusCode.BadRequest);
                nonce = bound;
            }

            var idToken = s.CreateIdToken(nonce);
            return Json(new
            {
                access_token = "fake-access-token",
                token_type = "Bearer",
                expires_in = 3600,
                id_token = idToken,
            });
        }
    }

    object Jwks()
    {
        var parameters = rsa.ExportParameters(false);
        string B64(byte[] bytes) => Convert.ToBase64String(bytes)
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');

        return new
        {
            keys = new object[]
            {
                new
                {
                    kty = "RSA",
                    use = "sig",
                    alg = "RS256",
                    kid,
                    n = B64(parameters.Modulus!),
                    e = B64(parameters.Exponent!),
                },
            },
        };
    }

    string CreateIdToken(string nonce)
    {
        var credentials = new SigningCredentials(
            new RsaSecurityKey(rsa) { KeyId = kid },
            SecurityAlgorithms.RsaSha256);

        var now = DateTime.UtcNow;
        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = ClientId,
            IssuedAt = now,
            NotBefore = now,
            Expires = now.AddMinutes(10),
            SigningCredentials = credentials,
            Subject = new ClaimsIdentity(
            [
                new Claim("sub", UserId, ClaimValueTypes.String, Issuer),
                new Claim("name", UserName, ClaimValueTypes.String, Issuer),
                new Claim("nonce", nonce, ClaimValueTypes.String, Issuer),
            ]),
        };
        return new JsonWebTokenHandler().CreateToken(descriptor);
    }

    public void Dispose() => rsa.Dispose();
}
