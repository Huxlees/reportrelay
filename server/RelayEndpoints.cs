using Microsoft.AspNetCore.Mvc;

namespace ReportRelay;

public static class RelayEndpoints
{
    private const int MaxImageBytes = 4 * 1024 * 1024;
    private const string Review = "needs_review";
    private const string Failed = "extraction_failed";
    private const string Approved = "approved";
    private const string Rejected = "rejected";

    private static readonly Dictionary<string, (string Name, string Patient, string Panel)> Samples = new()
    {
        ["clear"] = ("northstar-cbc.png", "RR-1001", ""),
        ["alternate"] = ("riverbend-cbc.png", "RR-1002", ""),
        ["obscured"] = ("northstar-obscured.png", "RR-1001", ""),
        ["thyroid"] = ("thyroid-panel.png", "RR-1003", "demo-thyroid"),
        ["lipid"] = ("lipid-panel.png", "RR-1004", "demo-lipid"),
        ["glucose"] = ("glucose-a1c.png", "RR-1005", "demo-glucose")
    };

    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/workspace", Workspace);
        api.MapGet("/hmis/demo/orders/{id:guid}/result", HmisDemoResult);
        api.MapPost("/hmis/demo/orders/{id:guid}/claim", ClaimDemoFill);
        api.MapPut("/hmis/demo/orders/{id:guid}/attempts/{attempt:guid}", RecordDemoFill);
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

    private static IResult Workspace(HttpContext context, RelayStore store, LabCatalog catalog, IConfiguration config)
    {
        var space = Space(context);
        var hmisDemoEnabled = HmisDemoEnabled(context, config);
        var states = hmisDemoEnabled ? store.FillStates(space, DateTimeOffset.UtcNow) : [];
        return Results.Ok(new
        {
            hmisDemoEnabled,
            patients = Panel.Patients,
            tests = Panel.Tests.Select(row => new { row.Code, row.Name }),
            panels = catalog.Panels.Concat(DemoSamples.Panels).Select(panel => new { panel.Id, panel.Name, panel.Group, panel.Category, panel.Template, count = panel.Fields.Length }),
            catalogRows = catalog.InputRows,
            unlabeledRows = catalog.UnlabeledRows,
            reports = store.List(space).Select(report => new
            {
                report.Id, report.PatientId, report.Status, report.ReportDate, report.CreatedAt, report.UpdatedAt,
                source = report.Sources[^1].Name, audit = report.Audit, panelName = report.Definition?.Name ?? "CBC",
                panelId = report.Definition?.Id ?? "CBC",
                fillStatus = states.GetValueOrDefault(report.Id),
                issues = report.Rows.Count(row => !Panel.IsComplete(row, report.Definition)),
                results = report.Status == Approved
                    ? report.Rows.Where(row => !row.Omitted).Select(row => new
                    {
                        row.Code, row.Value, row.Unit, name = Panel.Label(row.Code, report.Definition),
                        flag = Panel.Flag(row, report.Definition)
                    })
                    : null
            })
        });
    }

    private static bool HmisDemoEnabled(HttpContext context, IConfiguration config) =>
        (config.GetValue<bool>("Relay:EnableHmisDemo") && context.Request.Host.Host == "127.0.0.1" &&
        context.Connection.RemoteIpAddress is { } address &&
        System.Net.IPAddress.IsLoopback(address)) ||
        (config.GetValue<bool>("Relay:SecureCookie") && config["Relay:HostedHmisDemoHost"] is { Length: > 0 } host &&
         context.Request.Host.Host.Equals(host, StringComparison.OrdinalIgnoreCase));

    private static IResult HmisDemoResult(HttpContext context, RelayStore store, IConfiguration config, Guid id)
    {
        if (!HmisDemoEnabled(context, config) ||
            store.Find(Space(context), id) is not { Status: Approved, Definition: null } report)
            return Missing();

        return Results.Ok(FillPayload.From(report));
    }

    private static IResult ClaimDemoFill(HttpContext context, RelayStore store, IConfiguration config, Guid id, FillClaimInput input)
    {
        if (!HmisDemoEnabled(context, config)) return Missing();
        var (claim, error) = store.ClaimFill(Space(context), id, input, DateTimeOffset.UtcNow);
        return error switch
        {
            null => Results.Ok(claim),
            "missing" => Missing(),
            "active" => Problem(409, "A draft-fill attempt is active. Wait for it to finish before checking the draft again."),
            "context" => Problem(409, "The approved report does not match this order, patient, and panel."),
            "limit" => Problem(409, "This synthetic order has reached its draft-fill attempt limit."),
            _ => Problem(409, "The approved payload could not be verified.")
        };
    }

    private static IResult RecordDemoFill(HttpContext context, RelayStore store, IConfiguration config, Guid id, Guid attempt,
        FillReceiptInput receipt)
    {
        if (!HmisDemoEnabled(context, config)) return Missing();
        var expected = Panel.Codes(null);
        if (receipt.Fields is not { } fields || fields.Length > expected.Length ||
            fields.Any(field => field is null || !expected.Contains(field.Code) ||
                field.Outcome is not ("matched" or "already_synced" or "mismatched" or "conflict")) ||
            fields.Select(field => field.Code).Distinct().Count() != fields.Length)
            return Problem(400, "The draft receipt is invalid.");
        var valid = receipt.Status switch
        {
            "draft_verified" => receipt.Reason is null && fields.Length == expected.Length &&
                                fields.All(field => field.Outcome is "matched" or "already_synced"),
            "blocked" or "partial_fill" => receipt.Reason is "context" or "mapping" or "conflict" or "integrity" or "readback" or "interrupted",
            _ => false
        };
        if (!valid) return Problem(400, "The draft receipt is invalid.");
        return store.RecordFill(Space(context), id, attempt, receipt, DateTimeOffset.UtcNow) switch
        {
            null => Results.NoContent(),
            "missing" => Missing(),
            _ => Problem(409, "This draft-fill attempt is closed.")
        };
    }

    private static string Space(HttpContext context) => (string)context.Items["space"]!;
    private static IResult Missing() => Problem(404, "This report or source could not be found.");
    private static IResult Problem(int status, string detail) => Results.Problem(detail, statusCode: status);
    private static IResult Details(Report report) => Results.Ok(new
    {
        report, flags = report.Rows.Select(row => Panel.Flag(row, report.Definition))
    });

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

    private static async Task<IResult> Upload(HttpContext context, RelayStore store, LocalOcr ocr, OcrJobs jobs, LabCatalog catalog)
    {
        var form = await ReadForm(context);
        if (form is null) return Problem(400, "Upload one PNG or JPEG image no larger than 4 MB.");
        if (form["synthetic"] != "true") return Problem(400, "Confirm that the file contains synthetic information only.");
        if (Panel.CleanPatient(form["patientId"]) is not { } patient) return Problem(400, "Select the patient for this report.");
        var panelId = form["panelId"].ToString();
        var definition = catalog.Find(panelId) ?? DemoSamples.Find(panelId);
        if (panelId.Length > 0 && panelId != LabCatalog.Cbc && definition is null)
            return Problem(400, "Select a report type from the current catalog.");
        var file = form.Files[0];
        var name = SafeName(file.FileName);
        var bytes = await Bytes(file, context.RequestAborted);
        var space = Space(context);
        return await RunOcr(context, jobs, token => Create(space, store, ocr, name, patient, bytes, definition, token));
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
        return await RunOcr(context, jobs, token => Create(space, store, ocr, sample.Name, sample.Patient, bytes, DemoSamples.Find(sample.Panel), token));
    }

    private static async Task<IResult> Create(string space, RelayStore store, LocalOcr ocr, string name,
        string patient, byte[] bytes, CatalogPanel? definition, CancellationToken cancellation)
    {
        var hash = RelayStore.Digest(bytes);
        if (store.Duplicate(space, hash) is { } duplicate) return Existing(duplicate, patient, definition);
        try
        {
            if (await ocr.Read(bytes, cancellation) is not { } extraction) return InvalidImage();
            var now = DateTimeOffset.UtcNow;
            var transcription = Panel.Read(extraction.Text, definition);
            var report = new Report(Guid.NewGuid(), patient, extraction.Available ? Review : Failed, 1, transcription.Date,
                [new SourceVersion(1, name, extraction.Mime, hash, now, null)], transcription, transcription.Rows, "",
                [new AuditEvent(now, "Uploaded", "Source version 1 added."),
                 new AuditEvent(now, extraction.Available ? "Extracted" : "Extraction failed", "Local OCR · source 1.")], now, now, null, definition);
            var result = store.Insert(space, report, bytes);
            if (result.Report is not { } saved) return Problem(409, "This workspace has reached its report or image limit.");
            return result.Existing ? Existing(saved, patient, definition) :
                Results.Json(new { report = saved, existing = false }, statusCode: 201);
        }
        catch (OcrUnavailable) { return Busy(); }
    }

    private static IResult Existing(Report report, string patient, CatalogPanel? definition) =>
        report.PatientId == patient && report.Definition?.Id == definition?.Id
            ? Results.Ok(new { report, existing = true })
            : Problem(409, "This image is already associated with a different patient or report type. Open it from the inbox.");

    private static IResult Save(HttpContext context, RelayStore store, IConfiguration config, Guid id, ReviewInput input) =>
        ReviewReport(context, store, config, id, input, false);

    private static IResult Approve(HttpContext context, RelayStore store, IConfiguration config, Guid id, ReviewInput input) =>
        ReviewReport(context, store, config, id, input, true);

    private static IResult ReviewReport(HttpContext context, RelayStore store, IConfiguration config, Guid id, ReviewInput input, bool approve)
    {
        var space = Space(context);
        if (store.Find(space, id) is not { } report) return Missing();
        if (Check(report, input.Revision) is { } guard) return guard;
        if (Panel.CleanPatient(input.PatientId) is not { } patient) return Problem(400, "Select the correct patient.");
        var date = input.ReportDate?.Trim() ?? "";
        if ((approve || date.Length > 0) && !Panel.ValidDate(date)) return Problem(400, "Enter the report date as shown on the source.");
        if (input.Note?.Length > 500) return Problem(400, "Keep review notes within 500 characters.");
        var definition = report.Definition;
        if (input.Rows is not { } rows || rows.Any(row => row is null) ||
            !rows.Select(row => row.Code).SequenceEqual(Panel.Codes(definition)))
            return Problem(400, "Submit the fields from the selected report type in their original order.");
        if (definition is null && rows.Any(row => row.Omitted))
            return Problem(400, "Every result is required for the built-in CBC samples.");
        rows = rows.Select(row => row.Omitted ? new LabRow(row.Code, "", "", "", "", true)
            : new LabRow(row.Code, row.Value?.Trim() ?? "", row.Unit?.Trim() ?? "", row.Range?.Trim() ?? "",
                row.RangeUnit?.Trim() ?? "")).ToArray();
        var valueLimit = definition is null ? 20 : 250;
        if (rows.Any(row => row.Value.Length > valueLimit || row.Unit.Length > 32 || row.Range.Length > 64 || row.RangeUnit.Length > 32))
            return Problem(400, "A result, unit, or range is longer than the supported limit.");
        if (approve && !input.Attested) return Problem(400, "Confirm the patient and each value against the legible source.");
        if (approve && rows.All(row => row.Omitted))
            return Problem(400, "Verify at least one result that appears on the source report.");
        if (approve && rows.Any(row => !Panel.IsComplete(row, definition)))
            return Problem(400, definition is null
                ? "Every CBC row needs a legible numeric value and a supported result unit before approval."
                : "Verify each result and its unit, or mark fields that are absent from the report.");

        var differences = rows.Zip(report.Extracted.Rows).Count(pair => pair.First != pair.Second);
        var updated = Advance(report, approve ? Approved : Review, approve ? "Approved" : "Draft saved",
            $"{differences} row(s) differ from the current OCR draft." + (patient != report.PatientId ? " Patient reassigned." : "")) with
        {
            PatientId = patient, ReportDate = date, Rows = rows, Note = input.Note?.Trim() ?? "",
            ApprovedAt = approve ? DateTimeOffset.UtcNow : null
        };
        var queueFill = approve && definition is null && HmisDemoEnabled(context, config);
        return Changed(store.Update(space, updated, input.Revision, queueFill: queueFill), updated);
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
            var transcription = Panel.Read(extraction.Text, report.Definition);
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
            var transcription = Panel.Read(extraction.Text, report.Definition);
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
