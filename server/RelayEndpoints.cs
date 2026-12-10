using Microsoft.AspNetCore.Mvc;

namespace ReportRelay;

public static class RelayEndpoints
{
    private const int MaxImageBytes = 4 * 1024 * 1024;
    private const string Review = "needs_review";
    private const string Failed = "extraction_failed";
    private const string Approved = "approved";
    private const string Rejected = "rejected";

    private static readonly Dictionary<string, (string Name, string Patient)> Samples = new()
    {
        ["clear"] = ("northstar-cbc.png", "RR-1001"),
        ["alternate"] = ("riverbend-cbc.png", "RR-1002"),
        ["obscured"] = ("northstar-obscured.png", "RR-1001")
    };

    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/workspace", (HttpContext context, RelayStore store) => Results.Ok(new
        {
            patients = Panel.Patients,
            tests = Panel.Tests.Select(row => new { row.Code, row.Name }),
            reports = store.List(Space(context)).Select(report => new
            {
                report.Id, report.PatientId, report.Status, report.ReportDate, report.CreatedAt, report.UpdatedAt,
                source = report.Sources[^1].Name, audit = report.Audit,
                issues = report.Rows.Count(row => Panel.Number(row.Value) is null || !Panel.ValidUnit(row.Code, row.Unit)),
                results = report.Status == Approved
                    ? report.Rows.Select(row => new { row.Code, row.Value, row.Unit, flag = Panel.Flag(row) })
                    : null
            })
        }));
        api.MapDelete("/reports", (HttpContext context, RelayStore store, OcrJobs jobs) =>
            jobs.ClearWorkspace(Space(context), () => store.Clear(Space(context))));
        api.MapGet("/ocr/{id:guid}", (HttpContext context, OcrJobs jobs, Guid id) => jobs.Get(Space(context), id));
        api.MapGet("/reports/{id:guid}", (HttpContext context, RelayStore store, Guid id) =>
            store.Find(Space(context), id) is { } report ? Details(report) : Missing());
        api.MapGet("/reports/{id:guid}/sources/{version:int}", Source);
        api.MapPost("/reports", Upload);
        api.MapPost("/samples/{key}", Sample);
        api.MapPut("/reports/{id:guid}", Save);
        api.MapPost("/reports/{id:guid}/approve", Approve);
        api.MapPost("/reports/{id:guid}/reject", Reject);
        api.MapPost("/reports/{id:guid}/retry", Retry);
        api.MapPost("/reports/{id:guid}/replace", Replace);
        api.MapGet("/reports/{id:guid}/export/{format}", Export);
    }

    private static string Space(HttpContext context) => (string)context.Items["space"]!;
    private static IResult Missing() => Problem(404, "This report or source could not be found.");
    private static IResult Problem(int status, string detail) => Results.Problem(detail, statusCode: status);
    private static IResult Details(Report report) => Results.Ok(new { report, flags = report.Rows.Select(Panel.Flag) });

    private static IResult Changed(string? error, Report report) => error switch
    {
        null => Details(report),
        "duplicate" => Problem(409, "That exact image already exists in this workspace."),
        "limit" => Problem(409, "This workspace has reached its image storage limit."),
        _ => Problem(409, "This report changed in another request. Reload the current revision and try again.")
    };

    private static IResult Source(HttpContext context, RelayStore store, Guid id, int version)
    {
        var space = Space(context);
        var report = store.Find(space, id);
        var source = report?.Sources.FirstOrDefault(candidate => candidate.Number == version);
        if (source is null || store.ReadSource(space, id, version) is not { } bytes) return Missing();
        return Results.File(bytes, source.Mime);
    }

    private static async Task<IResult> Upload(HttpContext context, RelayStore store, LocalOcr ocr, OcrJobs jobs)
    {
        var form = await ReadForm(context);
        if (form is null) return Problem(400, "Upload one PNG or JPEG image no larger than 4 MB.");
        if (form["synthetic"] != "true") return Problem(400, "Confirm that the file contains synthetic information only.");
        if (Panel.CleanPatient(form["patientId"]) is not { } patient) return Problem(400, "Select the patient for this report.");
        var file = form.Files[0];
        var name = SafeName(file.FileName);
        var bytes = await Bytes(file, context.RequestAborted);
        var space = Space(context);
        return await RunOcr(context, jobs, token => Create(space, store, ocr, name, patient, bytes, token));
    }

    private static async Task<IResult> Sample(HttpContext context, RelayStore store, LocalOcr ocr,
        string key, IWebHostEnvironment environment, OcrJobs jobs)
    {
        if (!Samples.TryGetValue(key, out var sample)) return Missing();
        var path = Path.Combine(environment.ContentRootPath, "fixtures", sample.Name);
        if (!File.Exists(path)) path = Path.Combine(AppContext.BaseDirectory, "fixtures", sample.Name);
        if (!File.Exists(path)) return Problem(503, "The bundled sample image is unavailable.");
        var bytes = await File.ReadAllBytesAsync(path, context.RequestAborted);
        var space = Space(context);
        return await RunOcr(context, jobs, token => Create(space, store, ocr, sample.Name, sample.Patient, bytes, token));
    }

    private static async Task<IResult> Create(string space, RelayStore store, LocalOcr ocr, string name,
        string patient, byte[] bytes, CancellationToken cancellation)
    {
        var hash = RelayStore.Digest(bytes);
        if (store.Duplicate(space, hash) is { } duplicate) return Results.Ok(new { report = duplicate, existing = true });
        try
        {
            if (await ocr.Read(bytes, cancellation) is not { } extraction) return InvalidImage();
            var now = DateTimeOffset.UtcNow;
            var transcription = Panel.Read(extraction.Text);
            var report = new Report(Guid.NewGuid(), patient, extraction.Available ? Review : Failed, 1, transcription.Date,
                [new SourceVersion(1, name, extraction.Mime, hash, now, null)], transcription, transcription.Rows, "",
                [new AuditEvent(now, "Uploaded", "Source version 1 added."),
                 new AuditEvent(now, extraction.Available ? "Extracted" : "Extraction failed", "Local OCR · source 1.")], now, now, null);
            var result = store.Insert(space, report, bytes);
            return result.Report is { } saved ? Results.Json(new { report = saved, existing = result.Existing },
                statusCode: result.Existing ? 200 : 201) : Problem(409, "This workspace has reached its report or image limit.");
        }
        catch (OcrUnavailable) { return Busy(); }
    }

    private static IResult Save(HttpContext context, RelayStore store, Guid id, ReviewInput input) =>
        ReviewReport(context, store, id, input, false);

    private static IResult Approve(HttpContext context, RelayStore store, Guid id, ReviewInput input) =>
        ReviewReport(context, store, id, input, true);

    private static IResult ReviewReport(HttpContext context, RelayStore store, Guid id, ReviewInput input, bool approve)
    {
        var space = Space(context);
        if (store.Find(space, id) is not { } report) return Missing();
        if (Check(report, input.Revision) is { } guard) return guard;
        if (Panel.CleanPatient(input.PatientId) is not { } patient) return Problem(400, "Select the correct patient.");
        var date = input.ReportDate?.Trim() ?? "";
        if ((approve || date.Length > 0) && !Panel.ValidDate(date)) return Problem(400, "Enter the report date as shown on the source.");
        if (input.Note?.Length > 500) return Problem(400, "Keep review notes within 500 characters.");
        if (input.Rows is not { Length: 6 } rows || rows.Any(row => row is null) ||
            !rows.Select(row => row.Code).SequenceEqual(Panel.Tests.Select(test => test.Code)))
            return Problem(400, "Submit all six supported CBC rows in panel order.");
        rows = rows.Select(row => new LabRow(row.Code, row.Value?.Trim() ?? "", row.Unit?.Trim() ?? "",
            row.Range?.Trim() ?? "", row.RangeUnit?.Trim() ?? "")).ToArray();
        if (rows.Any(row => row.Value.Length > 20 || row.Unit.Length > 32 || row.Range.Length > 64 || row.RangeUnit.Length > 32))
            return Problem(400, "A result, unit, or range is longer than the supported limit.");
        if (approve && !input.Attested) return Problem(400, "Confirm the patient and each value against the legible source.");
        if (approve && rows.Any(row => Panel.Number(row.Value) is null || !Panel.ValidUnit(row.Code, row.Unit)))
            return Problem(400, "Every CBC row needs a legible numeric value and a supported result unit before approval.");

        var differences = rows.Zip(report.Extracted.Rows).Count(pair => pair.First != pair.Second);
        var updated = Advance(report, approve ? Approved : Review, approve ? "Approved" : "Draft saved",
            $"{differences} row(s) differ from the current OCR draft." + (patient != report.PatientId ? " Patient reassigned." : "")) with
        {
            PatientId = patient, ReportDate = date, Rows = rows, Note = input.Note?.Trim() ?? "",
            ApprovedAt = approve ? DateTimeOffset.UtcNow : null
        };
        return Changed(store.Update(space, updated, input.Revision), updated);
    }

    private static IResult Reject(HttpContext context, RelayStore store, Guid id, ActionInput input)
    {
        var space = Space(context);
        if (store.Find(space, id) is not { } report) return Missing();
        if (Check(report, input.Revision) is { } guard) return guard;
        if (input.Reason?.Trim() is not { Length: >= 3 and <= 500 } reason)
            return Problem(400, "Enter a closure reason between 3 and 500 characters.");
        var updated = Advance(report, Rejected, "Rejected", reason);
        return Changed(store.Update(space, updated, input.Revision), updated);
    }

    private static Task<IResult> Retry(HttpContext context, RelayStore store, LocalOcr ocr, OcrJobs jobs, Guid id, ActionInput input)
    {
        var space = Space(context);
        return RunOcr(context, jobs, token => RetryOcr(space, store, ocr, id, input, token));
    }

    private static async Task<IResult> RetryOcr(string space, RelayStore store, LocalOcr ocr, Guid id,
        ActionInput input, CancellationToken cancellation)
    {
        if (store.Find(space, id) is not { } report) return Missing();
        if (Check(report, input.Revision) is { } guard) return guard;
        if (report.Status != Failed) return Problem(409, "OCR retry is available after a failed extraction. Existing corrections are preserved.");
        if (store.ReadSource(space, id, report.Sources[^1].Number) is not { } bytes) return Missing();
        try
        {
            if (await ocr.Read(bytes, cancellation) is not { } extraction) return InvalidImage();
            var transcription = Panel.Read(extraction.Text);
            var updated = Advance(report, extraction.Available ? Review : Failed,
                extraction.Available ? "Extracted" : "Extraction failed", $"Retried source {report.Sources[^1].Number}.") with
                { Extracted = transcription, Rows = transcription.Rows, ReportDate = transcription.Date };
            return Changed(store.Update(space, updated, input.Revision), updated);
        }
        catch (OcrUnavailable) { return Busy(); }
    }

    private static async Task<IResult> Replace(HttpContext context, RelayStore store, LocalOcr ocr, OcrJobs jobs, Guid id)
    {
        var space = Space(context);
        if (store.Find(space, id) is not { } report) return Missing();
        var form = await ReadForm(context);
        if (form is null || !int.TryParse(form["revision"], out var revision))
            return Problem(400, "Select one JPEG or PNG replacement no larger than 4 MB.");
        if (form["synthetic"] != "true") return Problem(400, "Confirm that the replacement is synthetic.");
        if (Check(report, revision) is { } guard) return guard;
        if (report.Sources.Length >= 5) return Problem(409, "This report has reached its five-source limit.");
        var file = form.Files[0];
        var name = SafeName(file.FileName);
        var bytes = await Bytes(file, context.RequestAborted);
        return await RunOcr(context, jobs, token => ReplaceOcr(space, store, ocr, report, revision, name, bytes, token));
    }

    private static async Task<IResult> ReplaceOcr(string space, RelayStore store, LocalOcr ocr, Report report,
        int revision, string name, byte[] bytes, CancellationToken cancellation)
    {
        var digest = RelayStore.Digest(bytes);
        if (store.Duplicate(space, digest) is not null) return Problem(409, "That exact image already exists in this workspace.");
        try
        {
            if (await ocr.Read(bytes, cancellation) is not { } extraction) return InvalidImage();
            var transcription = Panel.Read(extraction.Text);
            var number = report.Sources[^1].Number + 1;
            var updated = Advance(report, extraction.Available ? Review : Failed, "Source replaced",
                $"Version {number} added. Previous images and OCR text are retained.") with
            {
                Sources = [.. report.Sources.SkipLast(1), report.Sources[^1] with { OcrText = report.Extracted.Text },
                    new SourceVersion(number, name, extraction.Mime, digest, DateTimeOffset.UtcNow, null)],
                ReportDate = transcription.Date, Extracted = transcription, Rows = transcription.Rows,
                Note = ""
            };
            return Changed(store.Update(space, updated, revision, bytes), updated);
        }
        catch (OcrUnavailable) { return Busy(); }
    }

    private static Task<IResult> RunOcr(HttpContext context, OcrJobs jobs, Func<CancellationToken, Task<IResult>> run) =>
        context.Request.Headers["Prefer"] == "respond-async"
            ? Task.FromResult(jobs.Start(Space(context), run))
            : run(context.RequestAborted);

    private static IResult Export(HttpContext context, RelayStore store, Guid id, string format)
    {
        var space = Space(context);
        if (store.Find(space, id) is not { Status: Approved } report) return Missing();
        var source = report.Sources[^1];
        return format switch
        {
            "csv" => Results.File(Exchange.Csv(report), "text/csv; charset=utf-8", $"reportrelay-{id}.csv"),
            "fhir" when store.ReadSource(space, id, source.Number) is { } bytes =>
                Results.File(Exchange.Fhir(report, bytes), "application/fhir+json", $"reportrelay-{id}.fhir.json"),
            _ => Missing()
        };
    }

    private static Report Advance(Report report, string status, string action, string detail)
    {
        var now = DateTimeOffset.UtcNow;
        return report with { Revision = report.Revision + 1, Status = status, UpdatedAt = now,
            Audit = [.. report.Audit, new AuditEvent(now, action, detail)] };
    }

    private static IResult? Check(Report report, int revision)
    {
        if (report.Revision != revision) return Problem(409, "This report changed. Reload before continuing.");
        if (report.Status is Approved or Rejected) return Problem(409, "Closed reports are read-only.");
        if (report.Revision >= 60) return Problem(409, "This report has reached its demo revision limit.");
        return null;
    }

    private static async Task<IFormCollection?> ReadForm(HttpContext context)
    {
        if (!context.Request.HasFormContentType) return null;
        try
        {
            var form = await context.Request.ReadFormAsync(context.RequestAborted);
            return form.Files.Count == 1 && form.Files[0].Length is > 0 and <= MaxImageBytes ? form : null;
        }
        catch (InvalidDataException) { return null; }
    }

    private static async Task<byte[]> Bytes(IFormFile file, CancellationToken cancellation)
    {
        using var output = new MemoryStream((int)file.Length);
        await file.CopyToAsync(output, cancellation);
        return output.ToArray();
    }

    private static string SafeName(string name)
    {
        var clean = string.Concat(name.Split('/', '\\')[^1].Where(c => !char.IsControl(c)).Take(100)).Trim();
        return clean.Length > 0 ? clean : "report-image";
    }

    private static IResult InvalidImage() => Problem(400, "Use one readable JPEG or PNG image of at least 200 × 200 pixels.");
    private static IResult Busy() => Problem(503, "Image processing is temporarily unavailable. Try again shortly.");
}
