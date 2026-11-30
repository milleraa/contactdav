using System.Security.Cryptography;
using ContactDav.Server.Localization;
using Microsoft.Data.Sqlite;

namespace ContactDav.Server.Storage;

public sealed record AppTokenInfo(
    string Id,
    string Name,
    string Prefix,
    DateTimeOffset CreatedAt,
    DateTimeOffset? LastUsedAt);

public interface IAppTokenStore
{
    (AppTokenInfo Info, string Secret) Create(string name);

    IReadOnlyList<AppTokenInfo> List();

    bool Delete(string id);

    /// <summary>Constant-time secret check; updates last_used_at on success.</summary>
    bool Verify(string name, string secret);

    bool AnyExist();
}

/// <summary>
/// App passwords (API tokens) for DAV clients. The secret is shown once at
/// creation; only its SHA-256 hash is stored.
/// </summary>
public sealed class SqliteAppTokenStore(string databasePath) : IAppTokenStore
{
    string ConnectionString
    {
        get
        {
            var dir = Path.GetDirectoryName(Path.GetFullPath(databasePath));
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);
            return new SqliteConnectionStringBuilder($"Data Source={databasePath}").ToString();
        }
    }

    SqliteConnection Open()
    {
        var connection = new SqliteConnection(ConnectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            """
            CREATE TABLE IF NOT EXISTS app_tokens(
                id          TEXT PRIMARY KEY,
                name        TEXT NOT NULL UNIQUE,
                secret_hash TEXT NOT NULL,
                prefix      TEXT NOT NULL,
                created_at  TEXT NOT NULL,
                last_used_at TEXT
            );
            """;
        command.ExecuteNonQuery();
        return connection;
    }

    public (AppTokenInfo Info, string Secret) Create(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("token name is required", nameof(name));

        var secret = "ct_" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
        var info = new AppTokenInfo(
            Guid.NewGuid().ToString("N"),
            name.Trim(),
            secret[..8] + "…",
            DateTimeOffset.UtcNow,
            null);

        using var connection = Open();
        try
        {
            using var command = connection.CreateCommand();
            command.CommandText =
                """
                INSERT INTO app_tokens(id, name, secret_hash, prefix, created_at, last_used_at)
                VALUES ($id, $name, $hash, $prefix, $created, NULL)
                """;
            command.Parameters.AddWithValue("$id", info.Id);
            command.Parameters.AddWithValue("$name", info.Name);
            command.Parameters.AddWithValue("$hash", Hash(secret));
            command.Parameters.AddWithValue("$prefix", info.Prefix);
            command.Parameters.AddWithValue("$created", info.CreatedAt.ToString("o"));
            command.ExecuteNonQuery();
        }
        catch (SqliteException e) when (e.SqliteErrorCode == 19 /* UNIQUE constraint */)
        {
            throw new InvalidOperationException(AppStrings.TokenNameExists(info.Name));
        }
        return (info, secret);
    }

    public IReadOnlyList<AppTokenInfo> List()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT id, name, prefix, created_at, last_used_at FROM app_tokens ORDER BY created_at";
        var result = new List<AppTokenInfo>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
            result.Add(Read(reader));
        return result;
    }

    public bool Delete(string id)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM app_tokens WHERE id = $id";
        command.Parameters.AddWithValue("$id", id);
        return command.ExecuteNonQuery() > 0;
    }

    public bool Verify(string name, string secret)
    {
        using var connection = Open();
        string? hash;
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT secret_hash FROM app_tokens WHERE name = $name";
            command.Parameters.AddWithValue("$name", name);
            hash = command.ExecuteScalar() as string;
        }
        if (hash is null || !FixedEquals(hash, Hash(secret)))
            return false;

        using var command2 = connection.CreateCommand();
        command2.CommandText = "UPDATE app_tokens SET last_used_at = $now WHERE name = $name";
        command2.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("o"));
        command2.Parameters.AddWithValue("$name", name);
        command2.ExecuteNonQuery();
        return true;
    }

    public bool AnyExist()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT EXISTS(SELECT 1 FROM app_tokens)";
        return (long)command.ExecuteScalar()! != 0;
    }

    static string Hash(string secret) =>
        Convert.ToHexStringLower(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(secret)));

    static bool FixedEquals(string a, string b) =>
        CryptographicOperations.FixedTimeEquals(
            System.Text.Encoding.UTF8.GetBytes(a), System.Text.Encoding.UTF8.GetBytes(b));

    static AppTokenInfo Read(SqliteDataReader reader) => new(
        reader.GetString(0),
        reader.GetString(1),
        reader.GetString(2),
        DateTimeOffset.Parse(reader.GetString(3), null),
        reader.IsDBNull(4) ? null : DateTimeOffset.Parse(reader.GetString(4), null));
}
