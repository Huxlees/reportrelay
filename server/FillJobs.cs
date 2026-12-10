using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace ReportRelay;

public sealed record FillRow(string Code, string Value, string Unit);
public sealed record FillPayload(string Adapter, string FacilityId, Guid OrderId, Guid ReportId,
    string PatientId, string PanelId, int Revision, string Status, FillRow[] Rows)
{
    public static FillPayload From(Report report) => new("synthetic-cbc-v1", "demo", report.Id, report.Id,
        report.PatientId, "CBC", report.Revision, report.Status,
        report.Rows.Select(row => new FillRow(row.Code, row.Value, row.Unit)).ToArray());
}

public sealed record FillClaimInput(string? PatientId, string? PanelId);
public sealed record FillFieldOutcome(string Code, string Outcome);
public sealed record FillReceiptInput(string? Status, string? Reason, FillFieldOutcome[]? Fields);
public sealed record FillClaim(Guid AttemptId, string Payload, string PayloadHash, DateTimeOffset ExpiresAt);

public sealed partial class RelayStore
{
    private static void MigrateFillJobs(SqliteConnection db, SqliteTransaction transaction)
    {
        using var command = Command(db, transaction, """
            CREATE TABLE fill_job (
                report_id TEXT NOT NULL REFERENCES report(id) ON DELETE CASCADE,
                revision INTEGER NOT NULL, payload TEXT NOT NULL, hash TEXT NOT NULL,
                PRIMARY KEY(report_id, revision)
            );
            CREATE TABLE fill_attempt (
                id TEXT PRIMARY KEY, report_id TEXT NOT NULL, revision INTEGER NOT NULL,
                expires TEXT NOT NULL, status TEXT NOT NULL, receipt TEXT,
                FOREIGN KEY(report_id, revision) REFERENCES fill_job(report_id, revision) ON DELETE CASCADE
            );
            CREATE INDEX fill_attempt_report ON fill_attempt(report_id);
            CREATE UNIQUE INDEX fill_attempt_active ON fill_attempt(report_id) WHERE status='in_progress';
            PRAGMA user_version = 2;
            """);
        command.ExecuteNonQuery();
    }

    private static void InsertFillJob(SqliteConnection db, SqliteTransaction transaction, Report report)
    {
        var payload = JsonSerializer.Serialize(FillPayload.From(report), Json);
        using var command = Command(db, transaction, """
            INSERT INTO fill_job(report_id,revision,payload,hash) VALUES($id,$revision,$payload,$hash)
            ON CONFLICT(report_id,revision) DO NOTHING
            """, ("$id", report.Id.ToString()), ("$revision", report.Revision), ("$payload", payload),
            ("$hash", Digest(Encoding.UTF8.GetBytes(payload))));
        command.ExecuteNonQuery();
    }

    public (FillClaim? Claim, string? Error) ClaimFill(string space, Guid id, FillClaimInput input, DateTimeOffset now)
    {
        using var db = Open();
        using var transaction = db.BeginTransaction();
        using var query = Command(db, transaction, "SELECT payload FROM report WHERE id=$id AND space=$space",
            ("$id", id.ToString()), ("$space", space));
        if (query.ExecuteScalar() is not string json || Deserialize(json) is not { Status: "approved", Definition: null } report)
            return (null, "missing");
        if (report.PatientId != input.PatientId || input.PanelId != "CBC") return (null, "context");

        var reportId = report.Id.ToString();
        using var expiry = Command(db, transaction, """
            UPDATE fill_attempt SET status='unverified' WHERE report_id=$id AND status='in_progress' AND expires<=$now
            """, ("$id", reportId), ("$now", now.ToString("O")));
        expiry.ExecuteNonQuery();
        using var count = Command(db, transaction, "SELECT count(*) FROM fill_attempt WHERE report_id=$id", ("$id", reportId));
        if (Convert.ToInt64(count.ExecuteScalar()) >= 30) return (null, "limit");

        // Older approved reports can be used after the demo is enabled.
        InsertFillJob(db, transaction, report);
        using var job = Command(db, transaction, "SELECT payload,hash FROM fill_job WHERE report_id=$id AND revision=$revision",
            ("$id", reportId), ("$revision", report.Revision));
        string payload, hash;
        using (var row = job.ExecuteReader())
        {
            if (!row.Read()) return (null, "missing");
            payload = row.GetString(0);
            hash = row.GetString(1);
        }
        if (Digest(Encoding.UTF8.GetBytes(payload)) != hash) return (null, "integrity");

        var attemptId = Guid.NewGuid();
        var expires = now.AddMinutes(2);
        using var insert = Command(db, transaction, """
            INSERT INTO fill_attempt(id,report_id,revision,expires,status)
            VALUES($attempt,$id,$revision,$expires,'in_progress') ON CONFLICT DO NOTHING
            """, ("$attempt", attemptId.ToString()), ("$id", reportId), ("$revision", report.Revision), ("$expires", expires.ToString("O")));
        if (insert.ExecuteNonQuery() != 1) return (null, "active");
        transaction.Commit();
        return (new FillClaim(attemptId, payload, hash, expires), null);
    }

    public string? RecordFill(string space, Guid reportId, Guid attemptId, FillReceiptInput receipt, DateTimeOffset now)
    {
        using var db = Open();
        using var transaction = db.BeginTransaction();
        using var query = Command(db, transaction, """
            SELECT a.status,a.expires,a.receipt FROM fill_attempt a JOIN report r ON r.id=a.report_id
            WHERE a.id=$attempt AND a.report_id=$report AND r.space=$space AND r.revision=a.revision
            """, ("$attempt", attemptId.ToString()), ("$report", reportId.ToString()), ("$space", space));
        var json = JsonSerializer.Serialize(receipt, Json);
        using (var row = query.ExecuteReader())
        {
            if (!row.Read()) return "missing";
            if (!row.IsDBNull(2)) return row.GetString(2) == json ? null : "closed";
            if (row.GetString(0) != "in_progress" || string.CompareOrdinal(row.GetString(1), now.ToString("O")) <= 0)
                return "closed";
        }
        using var update = Command(db, transaction, "UPDATE fill_attempt SET status=$status,receipt=$json WHERE id=$attempt",
            ("$status", receipt.Status!), ("$json", json), ("$attempt", attemptId.ToString()));
        update.ExecuteNonQuery();
        transaction.Commit();
        return null;
    }

    public Dictionary<Guid, string> FillStates(string space, DateTimeOffset now)
    {
        using var db = Open();
        using var query = Command(db, null, """
            SELECT a.report_id,a.status,a.expires FROM fill_attempt a JOIN report r ON r.id=a.report_id
            WHERE r.space=$space AND a.rowid=(SELECT max(latest.rowid) FROM fill_attempt latest WHERE latest.report_id=a.report_id)
            """, ("$space", space));
        using var reader = query.ExecuteReader();
        var states = new Dictionary<Guid, string>();
        while (reader.Read())
        {
            var status = reader.GetString(1);
            if (status == "in_progress" && string.CompareOrdinal(reader.GetString(2), now.ToString("O")) <= 0)
                status = "unverified";
            states.Add(Guid.Parse(reader.GetString(0)), status);
        }
        return states;
    }
}
