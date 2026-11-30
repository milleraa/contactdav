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
    (AppTokenInfo Info, string Secret) Create(string owner, string name);

    IReadOnlyList<AppTokenInfo> List(string owner);

    bool Delete(string owner, string id);

    /// <summary>Returns the owner and updates last_used_at on success.</summary>
    string? Verify(string name, string secret);

    bool AnyExist();
}

/// <summary>
/// App passwords (API tokens) for DAV clients. The secret is shown once at
/// creation; only its SHA-256 hash is stored.
/// </summary>
public sealed class SqliteAppTokenStore(string databasePath) : IAppTokenStore
{
    readonly string connectionString = new SqliteConnectionStringBuilder { DataSource = databasePath }.ToString();

    readonly Lazy<bool> initialized = new(() => Initialize(databasePath));

    SqliteConnection Open()
    {
        _ = initialized.Value;
        var connection = new SqliteConnection(connectionString);
        connection.Open();
        return connection;
    }

    static bool Initialize(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path }.ToString());
        connection.Open();
        using var tx = connection.BeginTransaction(deferred: false);
        using var command = connection.CreateCommand();
        command.Transaction = tx;
        command.CommandText = "SELECT COUNT(*) FROM pragma_table_info('app_tokens') WHERE name='name' AND NOT EXISTS (SELECT 1 FROM pragma_table_info('app_tokens') WHERE name='owner')";
        var legacy = (long)command.ExecuteScalar()! != 0;
        if (legacy)
        {
            command.CommandText = "ALTER TABLE app_tokens RENAME TO legacy_tokens";
            command.ExecuteNonQuery();
        }
        command.CommandText =
            """
            CREATE TABLE IF NOT EXISTS app_tokens(
                id          TEXT PRIMARY KEY,
                owner       TEXT NOT NULL,
                name        TEXT NOT NULL,
                secret_hash TEXT NOT NULL UNIQUE,
                prefix      TEXT NOT NULL,
                created_at  TEXT NOT NULL,
                last_used_at TEXT,
                UNIQUE(owner, name)
            );
            """;
        command.ExecuteNonQuery();
        if (legacy)
        {
            command.CommandText = """
                INSERT INTO app_tokens(id, owner, name, secret_hash, prefix, created_at, last_used_at)
                SELECT id, 'local', name, secret_hash, prefix, created_at, last_used_at FROM legacy_tokens;
                DROP TABLE legacy_tokens;
                """;
            command.ExecuteNonQuery();
        }
        tx.Commit();
        return true;
    }

    public (AppTokenInfo Info, string Secret) Create(string owner, string name)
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
                INSERT INTO app_tokens(id, owner, name, secret_hash, prefix, created_at, last_used_at)
                VALUES ($id, $owner, $name, $hash, $prefix, $created, NULL)
                """;
            command.Parameters.AddWithValue("$id", info.Id);
            command.Parameters.AddWithValue("$owner", owner);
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

    public IReadOnlyList<AppTokenInfo> List(string owner)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT id, name, prefix, created_at, last_used_at FROM app_tokens WHERE owner = $owner ORDER BY created_at";
        command.Parameters.AddWithValue("$owner", owner);
        var result = new List<AppTokenInfo>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
            result.Add(Read(reader));
        return result;
    }

    public bool Delete(string owner, string id)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM app_tokens WHERE id = $id AND owner = $owner";
        command.Parameters.AddWithValue("$owner", owner);
        command.Parameters.AddWithValue("$id", id);
        return command.ExecuteNonQuery() > 0;
    }

    public string? Verify(string name, string secret)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE app_tokens SET last_used_at = $now WHERE secret_hash = $hash AND name = $name RETURNING owner";
        command.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("o"));
        command.Parameters.AddWithValue("$name", name);
        command.Parameters.AddWithValue("$hash", Hash(secret));
        return command.ExecuteScalar() as string;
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

    static AppTokenInfo Read(SqliteDataReader reader) => new(
        reader.GetString(0),
        reader.GetString(1),
        reader.GetString(2),
        DateTimeOffset.Parse(reader.GetString(3), null),
        reader.IsDBNull(4) ? null : DateTimeOffset.Parse(reader.GetString(4), null));
}
