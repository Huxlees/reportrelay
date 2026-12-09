using System.Text;
using System.Text.Json;

namespace ReportRelay;

public static class Exchange
{
    private const string SourceSystem = "https://reportrelay.example/identifiers/report";
    private const string PatientSystem = "https://reportrelay.example/identifiers/demo-patient";

    public static byte[] Csv(Report report)
    {
        var csv = new StringBuilder("report_id,patient_id,report_date,approved_at,test_code,test_name,value,unit,printed_range,range_unit,range_flag,source_sha256\r\n");
        foreach (var row in report.Rows)
        {
            var fields = new[] { report.Id.ToString(), report.PatientId, report.ReportDate, report.ApprovedAt!.Value.ToString("O"),
                row.Code, Panel.Tests.Single(test => test.Code == row.Code).Name, row.Value, row.Unit,
                row.Range, row.RangeUnit, Panel.Flag(row), report.Sources[^1].Sha256 };
            csv.AppendJoin(',', fields.Select(Quote)).Append("\r\n");
        }
        return Encoding.UTF8.GetBytes(csv.ToString());
    }

    private static string Quote(string value)
    {
        var trimmed = value.TrimStart();
        if (trimmed.Length > 0 && "=+-@".Contains(trimmed[0])) value = "'" + value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }

    public static byte[] Fhir(Report report, byte[] bytes)
    {
        var source = report.Sources[^1];
        var patient = Panel.Patients.Single(item => item.Id == report.PatientId);
        var subject = new { type = "Patient", identifier = new { system = PatientSystem, value = patient.Id }, display = patient.Name };
        var observations = report.Rows.Select((row, index) =>
        {
            var guid = ObservationId(report.Id, index);
            var name = Panel.Tests.Single(test => test.Code == row.Code).Name;
            var bounds = Panel.Bounds(row);
            var flag = Panel.Flag(row);
            var fields = new Dictionary<string, object?>
            {
                ["resourceType"] = "Observation",
                ["id"] = guid.ToString(),
                ["status"] = "final",
                ["category"] = new[] { LabCategory() },
                ["code"] = new { text = name },
                ["subject"] = subject,
                ["effectiveDateTime"] = report.ReportDate,
                ["valueQuantity"] = new { value = Panel.Number(row.Value)!.Value, unit = row.Unit }
            };
            if (bounds is { } interval)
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
            code = new { text = "CBC (external report transcription)" },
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
        // Six stable child IDs derived from the parent and fixed, ordered CBC panel.
        var bytes = report.ToByteArray();
        bytes[15] ^= (byte)(index + 1);
        return new Guid(bytes);
    }

    private static object LabCategory() => new
    {
        coding = new[] { new { system = "http://terminology.hl7.org/CodeSystem/observation-category", code = "laboratory" } }
    };
}
