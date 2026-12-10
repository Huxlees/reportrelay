using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace ReportRelay;

public sealed partial class RelayStore
{
    private readonly string connectionString;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public RelayStore(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        connectionString = new SqliteConnectionStringBuilder { DataSource = path, ForeignKeys = true, DefaultTimeout = 5 }.ToString();
        using var connection = Open();
        using var journal = Command(connection, null, "PRAGMA journal_mode = WAL");
        journal.ExecuteNonQuery();
        using var migration = connection.BeginTransaction();
        using var version = Command(connection, migration, "PRAGMA user_version");
        var current = Convert.ToInt32(version.ExecuteScalar());
        if (current == 0)
        {
            using var schema = Command(connection, migration, """
                CREATE TABLE IF NOT EXISTS workspace (
                    id TEXT PRIMARY KEY, expires TEXT NOT NULL
                );
                CREATE INDEX IF NOT EXISTS workspace_expiry ON workspace(expires);
                CREATE TABLE IF NOT EXISTS report (
                    id TEXT PRIMARY KEY, space TEXT NOT NULL REFERENCES workspace(id) ON DELETE CASCADE,
                    revision INTEGER NOT NULL, updated TEXT NOT NULL, payload TEXT NOT NULL
                );
                CREATE INDEX IF NOT EXISTS report_space ON report(space, updated DESC);
                CREATE TABLE IF NOT EXISTS report_source (
                    report_id TEXT NOT NULL REFERENCES report(id) ON DELETE CASCADE,
                    space TEXT NOT NULL REFERENCES workspace(id) ON DELETE CASCADE,
                    number INTEGER NOT NULL, sha256 TEXT NOT NULL, bytes BLOB NOT NULL,
                    PRIMARY KEY(report_id, number), UNIQUE(space, sha256)
                );
                PRAGMA user_version = 1;
                """);
            schema.ExecuteNonQuery();
        }
        if (current is 0 or 1) MigrateFillJobs(connection, migration);
        else if (current != 2) throw new InvalidOperationException("Unsupported ReportRelay database version.");
        migration.Commit();
    }

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection(connectionString);
        connection.Open();
        return connection;
    }

    private static SqliteCommand Command(SqliteConnection db, SqliteTransaction? transaction, string sql,
        params (string Name, object Value)[] values)
    {
        var command = db.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        foreach (var (name, value) in values) command.Parameters.AddWithValue(name, value);
        return command;
    }

    public bool CreateWorkspace(string id, DateTimeOffset expires, DateTimeOffset now)
    {
        using var db = Open();
        using var transaction = db.BeginTransaction();
        using var prune = Command(db, transaction, "DELETE FROM workspace WHERE expires <= $now", ("$now", now.ToString("O")));
        prune.ExecuteNonQuery();
        // Bound anonymous demo storage even when every workspace holds its full allowance.
        using var insert = Command(db, transaction, """
            INSERT INTO workspace(id, expires) SELECT $id, $expires WHERE (SELECT count(*) FROM workspace) < 100
            """, ("$id", id), ("$expires", expires.ToString("O")));
        var inserted = insert.ExecuteNonQuery() == 1;
        transaction.Commit();
        return inserted;
    }

    public bool HasWorkspace(string id, DateTimeOffset now)
    {
        using var db = Open();
        using var query = Command(db, null, "SELECT 1 FROM workspace WHERE id=$id AND expires > $now",
            ("$id", id), ("$now", now.ToString("O")));
        return query.ExecuteScalar() is not null;
    }

    public IReadOnlyList<Report> List(string space)
    {
        using var db = Open();
        using var query = Command(db, null, "SELECT payload FROM report WHERE space=$space ORDER BY updated DESC", ("$space", space));
        using var reader = query.ExecuteReader();
        var reports = new List<Report>();
        while (reader.Read()) reports.Add(Deserialize(reader.GetString(0)));
        return reports;
    }

    public Report? Find(string space, Guid id)
    {
        using var db = Open();
        using var query = Command(db, null, "SELECT payload FROM report WHERE id=$id AND space=$space",
            ("$id", id.ToString()), ("$space", space));
        return query.ExecuteScalar() is string json ? Deserialize(json) : null;
    }

    public Report? Duplicate(string space, string hash)
    {
        using var db = Open();
        return Duplicate(db, null, space, hash);
    }

    private static Report? Duplicate(SqliteConnection db, SqliteTransaction? transaction, string space, string hash)
    {
        using var query = Command(db, transaction, """
            SELECT payload FROM report JOIN report_source ON report.id=report_source.report_id
            WHERE report_source.space=$space AND sha256=$hash
            """, ("$space", space), ("$hash", hash));
        return query.ExecuteScalar() is string json ? Deserialize(json) : null;
    }

    public byte[]? ReadSource(string space, Guid id, int number)
    {
        using var db = Open();
        using var query = Command(db, null, "SELECT bytes FROM report_source WHERE space=$space AND report_id=$id AND number=$number",
            ("$space", space), ("$id", id.ToString()), ("$number", number));
        return query.ExecuteScalar() as byte[];
    }

    public (Report? Report, bool Existing) Insert(string space, Report report, byte[] image)
    {
        using var db = Open();
        using var transaction = db.BeginTransaction();
        var existing = Duplicate(db, transaction, space, report.Sources[0].Sha256);
        if (existing is not null) return (existing, true);
        using var insert = Command(db, transaction, """
            INSERT INTO report(id, space, revision, updated, payload)
            SELECT $id, $space, $revision, $updated, $json WHERE
                EXISTS (SELECT 1 FROM workspace WHERE id=$space)
                AND (SELECT count(*) FROM report WHERE space=$space) < 20
                AND (SELECT coalesce(sum(length(bytes)),0) FROM report_source WHERE space=$space) + $length <= 12582912
            """, ("$id", report.Id.ToString()), ("$space", space), ("$revision", report.Revision),
            ("$updated", report.UpdatedAt.ToString("O")), ("$json", JsonSerializer.Serialize(report, Json)), ("$length", image.Length));
        if (insert.ExecuteNonQuery() != 1) return (null, false);
        InsertSource(db, transaction, space, report.Id, report.Sources[0], image);
        transaction.Commit();
        return (report, false);
    }

    public string? Update(string space, Report report, int expected, byte[]? image = null, bool queueFill = false)
    {
        using var db = Open();
        using var transaction = db.BeginTransaction();
        if (image is not null)
        {
            if (Duplicate(db, transaction, space, report.Sources[^1].Sha256) is not null) return "duplicate";
            using var size = Command(db, transaction, "SELECT coalesce(sum(length(bytes)),0) FROM report_source WHERE space=$space",
                ("$space", space));
            if (Convert.ToInt64(size.ExecuteScalar()) + image.Length > 12582912) return "limit";
        }
        using var update = Command(db, transaction, """
            UPDATE report SET revision=$revision, updated=$updated, payload=$json
            WHERE id=$id AND space=$space AND revision=$expected
            """, ("$id", report.Id.ToString()), ("$space", space), ("$expected", expected),
            ("$revision", report.Revision), ("$updated", report.UpdatedAt.ToString("O")),
            ("$json", JsonSerializer.Serialize(report, Json)));
        if (update.ExecuteNonQuery() != 1) return "stale";
        if (image is not null) InsertSource(db, transaction, space, report.Id, report.Sources[^1], image);
        if (queueFill) InsertFillJob(db, transaction, report);
        transaction.Commit();
        return null;
    }

    public void Clear(string space)
    {
        using var db = Open();
        using var command = Command(db, null, "DELETE FROM report WHERE space=$space", ("$space", space));
        command.ExecuteNonQuery();
    }

    private static void InsertSource(SqliteConnection db, SqliteTransaction transaction, string space, Guid id,
        SourceVersion source, byte[] image)
    {
        using var insert = Command(db, transaction, """
            INSERT INTO report_source(report_id,space,number,sha256,bytes) VALUES($id,$space,$number,$hash,$bytes)
            """, ("$id", id.ToString()), ("$space", space), ("$number", source.Number),
            ("$hash", source.Sha256), ("$bytes", image));
        insert.ExecuteNonQuery();
    }

    public static string Digest(byte[] image) => Convert.ToHexStringLower(SHA256.HashData(image));

    private static Report Deserialize(string json) => JsonSerializer.Deserialize<Report>(json, Json)
        ?? throw new InvalidOperationException("Stored report could not be read.");
}
