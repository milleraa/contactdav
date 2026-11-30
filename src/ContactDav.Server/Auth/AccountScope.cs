using System.Security.Cryptography;
using System.Text.Json;

namespace ContactDav.Server.Auth;

public sealed class AccountScope
{
    public const string Local = "local";
    string? owner;
    public string Owner => owner ?? throw new InvalidOperationException("Missing authenticated account");
    public void Bind(string account) => owner = account;

    public static string Oidc(string issuer, string subject) => Convert.ToHexStringLower(
        SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new[] { issuer, subject })));

    public string ContactsPath(string database) => Owner == Local ? database :
        Path.Combine(database + ".accounts", Owner + ".db");
}
