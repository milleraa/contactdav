using System.Security.Cryptography;
using System.Text;
using ContactDav.Server.VCards;
using Microsoft.Data.Sqlite;

namespace ContactDav.Server.Storage;

public sealed record StoredContact(
    string Id,
    string VCardText,
    string ETag,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt)
{
    public VCard VCard => VCard.Parse(VCardText);

    public string? Uid => VCard.TextOf("UID");
}

public interface IContactStore
{
    IReadOnlyList<StoredContact> List();

    StoredContact? Get(string id);

    /// <summary>Creates or replaces the contact under the given id. Returns the stored state.</summary>
    StoredContact Upsert(string id, string vcardText);

    bool Delete(string id);

    /// <summary>Changes whenever any contact is created, updated or deleted.</summary>
    string GetCTag();
}

public sealed class SqliteContactStore(string databasePath) : IContactStore
{
    public static void DeleteDatabase(string databasePath)
    {
        foreach (var suffix in new[] { "", "-wal", "-shm" })
            if (File.Exists(databasePath + suffix))
                File.Delete(databasePath + suffix);
    }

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

    public SqliteContactStore() : this("contactdav.db") { }

    SqliteConnection Open()
    {
        var connection = new SqliteConnection(ConnectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            """
            CREATE TABLE IF NOT EXISTS contacts(
                id         TEXT PRIMARY KEY,
                vcard      TEXT NOT NULL,
                etag       TEXT NOT NULL,
                created_at TEXT NOT NULL,
                updated_at TEXT NOT NULL
            );
            """;
        command.ExecuteNonQuery();
        return connection;
    }

    public IReadOnlyList<StoredContact> List()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT id, vcard, etag, created_at, updated_at FROM contacts ORDER BY id";
        var result = new List<StoredContact>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
            result.Add(ReadContact(reader));
        return result;
    }

    public StoredContact? Get(string id)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT id, vcard, etag, created_at, updated_at FROM contacts WHERE id = $id";
        command.Parameters.AddWithValue("$id", id);
        using var reader = command.ExecuteReader();
        return reader.Read() ? ReadContact(reader) : null;
    }

    public StoredContact Upsert(string id, string vcardText)
    {
        var now = DateTimeOffset.UtcNow;
        var etag = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(vcardText)));
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            """
            INSERT INTO contacts(id, vcard, etag, created_at, updated_at)
            VALUES ($id, $vcard, $etag, $now, $now)
            ON CONFLICT(id) DO UPDATE SET
                vcard = excluded.vcard,
                etag = excluded.etag,
                updated_at = excluded.updated_at
            RETURNING id, vcard, etag, created_at, updated_at
            """;
        command.Parameters.AddWithValue("$id", id);
        command.Parameters.AddWithValue("$vcard", vcardText);
        command.Parameters.AddWithValue("$etag", etag);
        command.Parameters.AddWithValue("$now", now.ToString("o"));
        using var reader = command.ExecuteReader();
        reader.Read();
        return ReadContact(reader);
    }

    public bool Delete(string id)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM contacts WHERE id = $id";
        command.Parameters.AddWithValue("$id", id);
        return command.ExecuteNonQuery() > 0;
    }

    public string GetCTag()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*), COALESCE(MAX(updated_at), '') FROM contacts";
        using var reader = command.ExecuteReader();
        reader.Read();
        return $"{reader.GetInt64(0)}-{reader.GetString(1)}";
    }

    static StoredContact ReadContact(SqliteDataReader reader) => new(
        reader.GetString(0),
        reader.GetString(1),
        reader.GetString(2),
        DateTimeOffset.Parse(reader.GetString(3), null),
        DateTimeOffset.Parse(reader.GetString(4), null));
}
