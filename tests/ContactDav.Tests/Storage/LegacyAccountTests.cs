using System.Security.Cryptography;
using System.Text;
using ContactDav.Server.Auth;
using ContactDav.Server.Storage;
using Microsoft.Data.Sqlite;
using Xunit;

namespace ContactDav.Tests.Storage;

public class LegacyAccountTests
{
    [Fact]
    public void Upgrade_PreservesLegacyCredentialForLocalBookOnly()
    {
        var path = Path.Combine(Path.GetTempPath(), $"contactdav-upgrade-{Guid.NewGuid():N}.db");
        try
        {
            using (var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path }.ToString()))
            {
                db.Open();
                using var cmd = db.CreateCommand();
                cmd.CommandText = """
                    CREATE TABLE app_tokens(id TEXT PRIMARY KEY, name TEXT NOT NULL UNIQUE, secret_hash TEXT NOT NULL,
                        prefix TEXT NOT NULL, created_at TEXT NOT NULL, last_used_at TEXT);
                    INSERT INTO app_tokens VALUES('old-id','phone',$hash,'ct_123','2026-01-01T00:00:00Z',NULL);
                    """;
                cmd.Parameters.AddWithValue("$hash", Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("old-secret"))));
                cmd.ExecuteNonQuery();
            }
            var store = new SqliteAppTokenStore(path);
            Assert.Equal(AccountScope.Local, store.Verify("phone", "old-secret"));
            var owner = AccountScope.Oidc("https://issuer.example", "subject");
            Assert.Empty(store.List(owner));
            Assert.False(store.Delete(owner, "old-id"));
            var device = store.Create(owner, "phone");
            var reopened = new SqliteAppTokenStore(path);
            Assert.Equal(owner, reopened.Verify("phone", device.Secret));
            Assert.Equal("old-id", Assert.Single(reopened.List(AccountScope.Local)).Id);
        }
        finally { SqliteContactStore.DeleteDatabase(path); }
    }
}
