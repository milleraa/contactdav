using ContactDav.Server.Storage;
using Xunit;

namespace ContactDav.Tests.Storage;

public class ContactStoreTests : IDisposable
{
    readonly string dbPath;

    public ContactStoreTests()
    {
        dbPath = Path.Combine(Path.GetTempPath(), $"contactdav-tests-{Guid.NewGuid():N}.db");
    }

    public void Dispose()
    {
        try { SqliteContactStore.DeleteDatabase(dbPath); } catch { /* best effort */ }
    }

    static string Card(string uid, string fn) =>
        $"BEGIN:VCARD\r\nVERSION:4.0\r\nUID:{uid}\r\nFN:{fn}\r\nEND:VCARD\r\n";

    [Fact]
    public void Upsert_ThenGet_RoundTrips()
    {
        var store = new SqliteContactStore(dbPath);
        var stored = store.Upsert("a.vcf", Card("uid-1", "Иван"));

        Assert.Equal("a.vcf", stored.Id);
        Assert.Equal("uid-1", stored.Uid);
        Assert.Equal(Card("uid-1", "Иван"), stored.VCardText);
        Assert.False(string.IsNullOrEmpty(stored.ETag));
        Assert.Equal("Иван", stored.VCard.TextOf("FN"));

        var fetched = store.Get("a.vcf");
        Assert.Equal(stored, fetched);
    }

    [Fact]
    public void Upsert_SameIdTwice_UpdatesContentAndEtag()
    {
        var store = new SqliteContactStore(dbPath);
        var first = store.Upsert("a.vcf", Card("uid-1", "Иван"));
        var second = store.Upsert("a.vcf", Card("uid-1", "Иван Петров"));

        Assert.Equal("a.vcf", second.Id);
        Assert.NotEqual(first.ETag, second.ETag);
        Assert.Equal("Иван Петров", second.VCard.TextOf("FN"));
        Assert.True(second.UpdatedAt >= first.UpdatedAt);
    }

    [Fact]
    public void Get_MissingId_ReturnsNull()
    {
        var store = new SqliteContactStore(dbPath);
        Assert.Null(store.Get("nope.vcf"));
    }

    [Fact]
    public void Delete_RemovesContact()
    {
        var store = new SqliteContactStore(dbPath);
        store.Upsert("a.vcf", Card("uid-1", "Иван"));

        Assert.True(store.Delete("a.vcf"));
        Assert.Null(store.Get("a.vcf"));
        Assert.False(store.Delete("a.vcf"));
    }

    [Fact]
    public void List_ReturnsAllContacts()
    {
        var store = new SqliteContactStore(dbPath);
        store.Upsert("a.vcf", Card("uid-1", "Иван"));
        store.Upsert("b.vcf", Card("uid-2", "Мария"));

        var ids = store.List().Select(c => c.Id).OrderBy(x => x).ToList();
        Assert.Equal(["a.vcf", "b.vcf"], ids);
    }

    [Fact]
    public void CTag_ChangesOnEveryModification()
    {
        var store = new SqliteContactStore(dbPath);
        var initial = store.GetCTag();

        store.Upsert("a.vcf", Card("uid-1", "Иван"));
        var afterUpsert = store.GetCTag();
        Assert.NotEqual(initial, afterUpsert);

        store.Upsert("a.vcf", Card("uid-1", "Иван П"));
        Assert.NotEqual(afterUpsert, store.GetCTag());

        store.Delete("a.vcf");
        var afterDelete = store.GetCTag();
        Assert.NotEqual(afterUpsert, afterDelete);

        // reads do not change the ctag
        store.List();
        store.Get("missing.vcf");
        Assert.Equal(afterDelete, store.GetCTag());
    }

    [Fact]
    public void Store_PersistsAcrossReopen()
    {
        var store = new SqliteContactStore(dbPath);
        store.Upsert("a.vcf", Card("uid-1", "Иван"));
        var ctag = store.GetCTag();

        var reopened = new SqliteContactStore(dbPath);
        Assert.Equal("Иван", reopened.Get("a.vcf")!.VCard.TextOf("FN"));
        Assert.Equal(ctag, reopened.GetCTag());
    }
}
