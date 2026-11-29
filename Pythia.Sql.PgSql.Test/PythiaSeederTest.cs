using Fusi.Api.DataServices;
using Fusi.DbManager;
using Fusi.DbManager.PgSql;
using Npgsql;
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Pythia.Sql.PgSql.Test;

/// <summary>
/// Tests for <see cref="PythiaSeeder"/>. Each test uses its own database,
/// and the dumps are written from the test database.
/// </summary>
[Collection(nameof(NonParallelResourceCollection))]
public sealed class PythiaSeederTest : IDisposable
{
    private const string CST = "User ID=postgres;Password=postgres;" +
        "Host=localhost;Port=5432;Database={0};Include Error Detail=True";

    // the tables written by pythia bulk-write
    private static readonly string[] _tables =
    [
        "app_role", "app_role_claim", "app_user", "app_user_claim",
        "app_user_login", "app_user_role", "app_user_token",
        "profile", "document", "document_attribute", "corpus",
        "document_corpus", "lemma", "word", "span", "span_attribute",
        "word_count", "lemma_count"
    ];

    private static readonly Lazy<string> _dumpDir = new(WriteDumps);

    private readonly PgSqlDbManager _manager = new(CST);
    private readonly string _dbName =
        "pythia-seeder-test-" + Guid.NewGuid().ToString("N")[..8];
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(),
        "pythia-seeder-test-" + Guid.NewGuid().ToString("N")[..8]);

    private static string WriteDumps()
    {
        TestDatabase.EnsureCreated();
        string dir = Path.Combine(Path.GetTempPath(),
            "pythia-seeder-test-dumps-" + Guid.NewGuid().ToString("N")[..8]);
        using PgSqlBulkTableCopier copier = new(TestDatabase.ConnectionString);
        BulkTablesCopier tables = new(copier);
        tables.Begin();
        tables.Write(_tables, dir, CancellationToken.None, null);
        tables.End();
        return dir;
    }

    private string ConnectionString => string.Format(
        CultureInfo.InvariantCulture, CST, _dbName);

    private PythiaSeeder CreateSeeder(string? dir, bool replace = false) =>
        new(ConnectionString, dir) { ReplaceExisting = replace };

    private static long Count(string cs, string table)
    {
        using NpgsqlConnection connection = new(cs);
        connection.Open();
        using NpgsqlCommand cmd = new($"SELECT COUNT(*) FROM {table}",
            connection);
        return Convert.ToInt64(cmd.ExecuteScalar(),
            CultureInfo.InvariantCulture);
    }

    private static void Execute(string cs, string sql)
    {
        using NpgsqlConnection connection = new(cs);
        connection.Open();
        using NpgsqlCommand cmd = new(sql, connection);
        cmd.ExecuteNonQuery();
    }

    public void Dispose()
    {
        NpgsqlConnection.ClearAllPools();
        if (_manager.Exists(_dbName)) _manager.RemoveDatabase(_dbName);
        if (Directory.Exists(_tempDir)) Directory.Delete(_tempDir, true);
    }

    [Fact]
    public void GetPythiaTables_IncludesCorpusIndexAndAccounts()
    {
        var tables = PythiaSeeder.GetPythiaTables();

        foreach (string table in _tables) Assert.Contains(table, tables);
    }

    [Fact]
    public async Task Check_NoDatabase_NotReady()
    {
        DataReadiness readiness = await CreateSeeder(null).CheckAsync(
            TestContext.Current.CancellationToken);

        Assert.False(readiness.IsReady);
        Assert.Contains("not found", readiness.Message);
    }

    [Fact]
    public async Task Seed_NoDataDirectory_CreatesEmptyReadyDatabase()
    {
        PythiaSeeder seeder = CreateSeeder(null);

        DataReadiness readiness = await seeder.SeedAsync(
            TestContext.Current.CancellationToken);

        Assert.True(readiness.IsReady);
        Assert.Contains("no documents", readiness.Message);
        Assert.Equal(0, Count(ConnectionString, "document"));
    }

    [Fact]
    public async Task Seed_WithDumps_ImportsAllTables()
    {
        PythiaSeeder seeder = CreateSeeder(_dumpDir.Value);
        Assert.False((await seeder.CheckAsync(
            TestContext.Current.CancellationToken)).IsReady);

        DataReadiness readiness = await seeder.SeedAsync(
            TestContext.Current.CancellationToken);

        Assert.True(readiness.IsReady);
        foreach (string table in new[] { "document", "span", "word", "lemma" })
        {
            Assert.Equal(Count(TestDatabase.ConnectionString, table),
                Count(ConnectionString, table));
        }
        Assert.True(Count(ConnectionString, "document") > 0);
        Assert.Equal(Count(ConnectionString, "document").ToString(
            CultureInfo.InvariantCulture), readiness.Metadata!["documents"]);
    }

    [Fact]
    public async Task Seed_WithDumps_SynchronizesSequences()
    {
        await CreateSeeder(_dumpDir.Value).SeedAsync(
            TestContext.Current.CancellationToken);

        // a new document gets an ID not conflicting with the imported ones
        Execute(ConnectionString, "INSERT INTO document(author,title," +
            "source,profile_id,date_value,sort_key,last_modified) " +
            "SELECT author,title,source,profile_id,date_value,sort_key," +
            "now() FROM document LIMIT 1");

        Assert.Equal(Count(TestDatabase.ConnectionString, "document") + 1,
            Count(ConnectionString, "document"));
    }

    [Fact]
    public async Task Seed_Twice_DoesNotReimport()
    {
        PythiaSeeder seeder = CreateSeeder(_dumpDir.Value);
        await seeder.SeedAsync(TestContext.Current.CancellationToken);
        long spans = Count(ConnectionString, "span");

        DataReadiness readiness = await seeder.SeedAsync(
            TestContext.Current.CancellationToken);

        Assert.True(readiness.IsReady);
        Assert.Equal(spans, Count(ConnectionString, "span"));
    }

    [Fact]
    public async Task Seed_EmptyDatabaseThenDumps_Imports()
    {
        // e.g. the dumps volume was mounted only after the first start
        await CreateSeeder(null).SeedAsync(
            TestContext.Current.CancellationToken);
        PythiaSeeder seeder = CreateSeeder(_dumpDir.Value);
        Assert.False((await seeder.CheckAsync(
            TestContext.Current.CancellationToken)).IsReady);

        DataReadiness readiness = await seeder.SeedAsync(
            TestContext.Current.CancellationToken);

        Assert.True(readiness.IsReady);
        Assert.Equal(Count(TestDatabase.ConnectionString, "document"),
            Count(ConnectionString, "document"));
    }

    [Fact]
    public async Task Seed_ExistingDocumentsWithForce_ReplacesThem()
    {
        await CreateSeeder(_dumpDir.Value).SeedAsync(
            TestContext.Current.CancellationToken);
        long spans = Count(ConnectionString, "span");

        DataReadiness readiness = await CreateSeeder(_dumpDir.Value, true)
            .SeedAsync(TestContext.Current.CancellationToken);

        Assert.True(readiness.IsReady);
        Assert.Equal(spans, Count(ConnectionString, "span"));
    }

    [Fact]
    public async Task Seed_CorruptDump_RollsBackImport()
    {
        // copy the dumps, truncating the span table one
        Directory.CreateDirectory(_tempDir);
        foreach (string path in Directory.EnumerateFiles(_dumpDir.Value))
        {
            string target = Path.Combine(_tempDir, Path.GetFileName(path));
            if (path.EndsWith("_span.bin", StringComparison.Ordinal))
            {
                byte[] bytes = File.ReadAllBytes(path);
                File.WriteAllBytes(target, bytes[..(bytes.Length / 2)]);
            }
            else
            {
                File.Copy(path, target);
            }
        }
        PythiaSeeder seeder = CreateSeeder(_tempDir);

        await Assert.ThrowsAnyAsync<Exception>(() => seeder.SeedAsync(
            TestContext.Current.CancellationToken));

        // nothing was imported, so the import is retried at the next start
        Assert.Equal(0, Count(ConnectionString, "document"));
        Assert.False((await seeder.CheckAsync(
            TestContext.Current.CancellationToken)).IsReady);
    }

    [Fact]
    public async Task Seed_ForeignDatabase_RefusesAndLeavesItUnchanged()
    {
        _manager.CreateDatabase(_dbName,
            "CREATE TABLE something(id int); INSERT INTO something VALUES(1);",
            null);
        PythiaSeeder seeder = CreateSeeder(_dumpDir.Value);

        Assert.NotNull(seeder.GetSeedingUnavailableReason());
        Assert.False((await seeder.CheckAsync(
            TestContext.Current.CancellationToken)).IsReady);
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => seeder.SeedAsync(TestContext.Current.CancellationToken));

        Assert.Equal(1, Count(ConnectionString, "something"));
    }

    [Fact]
    public async Task Seed_IncompleteDatabaseWithoutAccounts_IsRecreated()
    {
        // a failed creation: only some Pythia tables
        _manager.CreateDatabase(_dbName,
            "CREATE TABLE lemma(id int); CREATE TABLE word(id int);", null);
        PythiaSeeder seeder = CreateSeeder(null);
        Assert.Null(seeder.GetSeedingUnavailableReason());

        DataReadiness readiness = await seeder.SeedAsync(
            TestContext.Current.CancellationToken);

        Assert.True(readiness.IsReady);
        Assert.True(PythiaSeeder.GetPythiaTables().Contains("span"));
        Assert.Equal(0, Count(ConnectionString, "span"));
    }

    private long GetDatabaseOid()
    {
        using NpgsqlConnection connection = new(
            string.Format(CultureInfo.InvariantCulture, CST, "postgres"));
        connection.Open();
        using NpgsqlCommand cmd = new(
            "SELECT oid FROM pg_database WHERE datname=$1", connection);
        cmd.Parameters.Add(new() { Value = _dbName });
        return Convert.ToInt64(cmd.ExecuteScalar(),
            CultureInfo.InvariantCulture);
    }

    [Fact]
    public async Task Seed_EmptyExistingDatabase_GetsSchemaInPlace()
    {
        // e.g. created by the PostgreSQL container from POSTGRES_DB
        _manager.CreateDatabase(_dbName, "SELECT 1;", null);
        long oid = GetDatabaseOid();

        DataReadiness readiness = await CreateSeeder(_dumpDir.Value)
            .SeedAsync(TestContext.Current.CancellationToken);

        Assert.True(readiness.IsReady);
        Assert.Equal(oid, GetDatabaseOid());
        Assert.Equal(Count(TestDatabase.ConnectionString, "document"),
            Count(ConnectionString, "document"));
    }

    [Fact]
    public void Describe_RedactsPassword()
    {
        string description = CreateSeeder("dumps").Describe();

        Assert.DoesNotContain("Password=postgres", description,
            StringComparison.OrdinalIgnoreCase);
        Assert.Contains("dumps", description);
    }
}
