using System.Text;
using System.Text.Json;

namespace ReportRelay;

public static class Exchange
{
    private const string SourceSystem = "https://reportrelay.example/identifiers/report";
    private const string PatientSystem = "https://reportrelay.example/identifiers/demo-patient";
    private const string CatalogSystem = "https://reportrelay.example/codes";

    public static byte[] Csv(Report report)
    {
        var csv = new StringBuilder("report_id,patient_id,report_date,approved_at,test_code,test_name,value,unit,printed_range,range_unit,range_flag,source_sha256\r\n");
        foreach (var row in report.Rows.Where(row => !row.Omitted))
        {
            var fields = new[] { report.Id.ToString(), report.PatientId, report.ReportDate, report.ApprovedAt!.Value.ToString("O"),
                row.Code, Panel.Label(row.Code, report.Definition), row.Value, row.Unit,
                row.Range, row.RangeUnit, Panel.Flag(row, report.Definition), report.Sources[^1].Sha256 };
            var numeric = Panel.ResultQuantity(row, report.Definition) is not null;
            csv.AppendJoin(',', fields.Select((value, index) => Quote(value, numeric && index == 6))).Append("\r\n");
        }
        return Encoding.UTF8.GetBytes(csv.ToString());
    }

    private static string Quote(string value, bool numeric)
    {
        var trimmed = value.TrimStart();
        if (!numeric && trimmed.Length > 0 && "=+-@".Contains(trimmed[0])) value = "'" + value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }

    public static byte[] Fhir(Report report, byte[] bytes)
    {
        var source = report.Sources[^1];
        var patient = Panel.Patients.Single(item => item.Id == report.PatientId);
        var subject = new { type = "Patient", identifier = new { system = PatientSystem, value = patient.Id }, display = patient.Name };
        var observations = report.Rows.Select((row, index) => (row, index)).Where(item => !item.row.Omitted).Select(item =>
        {
            var (row, index) = item;
            var guid = ObservationId(report.Id, index);
            var flag = Panel.Flag(row, report.Definition);
            var fields = new Dictionary<string, object?>
            {
                ["resourceType"] = "Observation",
                ["id"] = guid.ToString(),
                ["status"] = "final",
                ["category"] = new[] { LabCategory() },
                ["code"] = LabCode(Panel.Label(row.Code, report.Definition), "lab-field", report.Definition is null ? null : row.Code),
                ["subject"] = subject,
                ["effectiveDateTime"] = report.ReportDate
            };
            if (Panel.ResultQuantity(row, report.Definition) is { } quantity)
            {
                var measurement = new Dictionary<string, object> { ["value"] = quantity.Value };
                if (row.Unit.Length > 0) measurement["unit"] = row.Unit;
                if (quantity.Comparator is { } comparator) measurement["comparator"] = comparator;
                fields["valueQuantity"] = measurement;
            }
            else fields["valueString"] = row.Value;
            if (flag != "Unavailable" && Panel.Bounds(row, report.Definition) is { } interval)
            {
                fields["referenceRange"] = new[] { new
                {
                    low = new { value = interval.Low, unit = row.RangeUnit },
                    high = new { value = interval.High, unit = row.RangeUnit },
                    text = row.Range
                } };
                fields["interpretation"] = new[] { new { coding = new[] { new
                {
                    system = "http://terminology.hl7.org/CodeSystem/v3-ObservationInterpretation",
                    code = flag switch { "Below" => "L", "Above" => "H", _ => "N" }
                } } } };
            }
            else if (row.Range.Length > 0)
                fields["referenceRange"] = new[] { new { text = row.Range } };
            return new { fullUrl = $"urn:uuid:{guid}", resource = (object)fields };
        }).ToArray();

        var diagnostic = new
        {
            resourceType = "DiagnosticReport", id = report.Id.ToString(),
            identifier = new[] { new { system = SourceSystem, value = report.Id.ToString() } },
            status = "final", category = new[] { LabCategory() },
            code = LabCode((report.Definition?.Name ?? "CBC") + " (external report transcription)", "lab-panel", report.Definition?.Id),
            subject, effectiveDateTime = report.ReportDate, issued = report.ApprovedAt,
            result = observations.Select(entry => new { reference = entry.fullUrl }),
            presentedForm = new[] { new { contentType = source.Mime, data = Convert.ToBase64String(bytes), title = source.Name } }
        };
        var entries = observations.Prepend(new { fullUrl = $"urn:uuid:{report.Id}", resource = (object)diagnostic });
        return JsonSerializer.SerializeToUtf8Bytes(new { resourceType = "Bundle", type = "collection", entry = entries },
            new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true });
    }

    private static Guid ObservationId(Guid report, int index)
    {
        // Derive stable child IDs from the original order, including skipped positions.
        var bytes = report.ToByteArray();
        bytes[15] ^= (byte)(index + 1);
        return new Guid(bytes);
    }

    private static object LabCategory() => new
    {
        coding = new[] { new { system = "http://terminology.hl7.org/CodeSystem/observation-category", code = "laboratory" } }
    };

    private static object LabCode(string text, string kind, string? code) => code is null
        ? new { text }
        : new { text, coding = new[] { new { system = $"{CatalogSystem}/{kind}", code } } };
}
