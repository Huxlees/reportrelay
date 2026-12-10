using System.Globalization;
using System.Text.RegularExpressions;

namespace ReportRelay;

public record Patient(string Id, string Name, string Alias);
public record LabRow(string Code, string Value, string Unit, string Range, string RangeUnit, bool Omitted = false);
public record Transcription(string Text, string Date, LabRow[] Rows);
public record SourceVersion(int Number, string Name, string Mime, string Sha256, DateTimeOffset AddedAt, string? OcrText);
public record AuditEvent(DateTimeOffset At, string Action, string Detail);
public record Report(
    Guid Id, string PatientId, string Status, int Revision, string ReportDate,
    SourceVersion[] Sources, Transcription Extracted, LabRow[] Rows,
    string Note, AuditEvent[] Audit, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt,
    DateTimeOffset? ApprovedAt, CatalogPanel? Definition = null);
public record ReviewInput(int Revision, string? PatientId, string? ReportDate, LabRow[]? Rows, string? Note, bool Attested);
public record ActionInput(int Revision, string? Reason);
public record Extraction(string Text, string Mime, bool Available);

public static partial class Panel
{
    public static readonly Patient[] Patients =
    [
        new("RR-1001", "Aanya Rao", "AR"),
        new("RR-1002", "Dev Mehta", "DM"),
        new("RR-1003", "Isha Nair", "IN"),
        new("RR-1004", "Kabir Shah", "KS"),
        new("RR-1005", "Meera Sen", "MS")
    ];

    public static readonly (string Code, string Name, string Aliases)[] Tests =
    [
        ("WBC", "White blood cells", "WBC|White Blood Cells"),
        ("RBC", "Red blood cells", "RBC|Red Blood Cells"),
        ("HGB", "Hemoglobin", "HGB|HGB Hb|Hemoglobin"),
        ("HCT", "Hematocrit", "HCT|Hematocrit"),
        ("MCV", "Mean corpuscular volume", "MCV|Mean Corpuscular Volume"),
        ("PLT", "Platelets", "PLT|Platelets|Platelet Count")
    ];

    [GeneratedRegex(@"^\s*Report date\s*:\s*(\d{4}-\d{2}-\d{2})\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase)]
    private static partial Regex Dates();

    [GeneratedRegex(@"^(?<value>[0-9]+(?:\.[0-9]+)?)(?:\s*[|:]\s*|\s+)(?<unit>[^\s|]+)(?:(?:\s*[|]\s*|\s+)(?<range>.*))?$")]
    private static partial Regex Fields();

    [GeneratedRegex(@"^(-?[0-9]+(?:\.[0-9]+)?)\s*[-–—]\s*(-?[0-9]+(?:\.[0-9]+)?)$")]
    private static partial Regex Interval();

    [GeneratedRegex(@"^(?<compare><=|>=|[<>≤≥])?\s*(?<value>[+-]?(?:[0-9]+(?:\.[0-9]+)?|\.[0-9]+))(?=$|\s|\|)")]
    private static partial Regex MeasurementPrefix();

    public static Transcription Read(string text, CatalogPanel? definition = null)
    {
        var dates = Dates().Matches(text).Select(m => m.Groups[1].Value).Where(ValidDate).Distinct().ToArray();
        var date = dates.Length == 1 ? dates[0] : "";
        var lines = text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (definition is not null) return new Transcription(text, date, ReadCatalog(definition, lines));
        var rows = Tests.Select(test =>
        {
            var pattern = $"^(?:{test.Aliases})(?=\\s|[|:])\\s*[|:]?\\s*";
            var matches = lines.Where(line => Regex.IsMatch(line, pattern, RegexOptions.IgnoreCase)).ToArray();
            if (matches.Length != 1) return new LabRow(test.Code, "", "", "", "");
            var fields = Fields().Match(Regex.Replace(matches[0], pattern, "", RegexOptions.IgnoreCase));
            if (!fields.Success) return new LabRow(test.Code, "", "", "", "");
            var recognizedUnit = fields.Groups["unit"].Value;
            var unit = ValidUnit(test.Code, recognizedUnit) ? recognizedUnit : "";
            var range = fields.Groups["range"].Value.Trim();
            // Both supported layouts label the one unit column as applying to the result and printed interval.
            return new LabRow(test.Code, fields.Groups["value"].Value, unit, range, range.Length == 0 ? "" : unit);
        }).ToArray();
        return new Transcription(text, date, rows);
    }

    private static LabRow[] ReadCatalog(CatalogPanel definition, string[] lines)
    {
        var byName = definition.Fields.ToLookup(field => field.Name, StringComparer.OrdinalIgnoreCase);
        var labels = string.Join('|', byName.Select(group => group.Key).OrderByDescending(name => name.Length).Select(Regex.Escape));
        var labelPattern = new Regex($"^(?:{labels})(?=\\s|[|:])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        var matchingLines = lines.Select(line => (Line: line, Label: labelPattern.Match(line)))
            .Where(item => item.Label.Success).ToLookup(item => item.Label.Value, item => item.Line, StringComparer.OrdinalIgnoreCase);
        return definition.Fields.Select(field =>
        {
            var empty = new LabRow(field.Code, "", "", "", "");
            if (byName[field.Name].Count() != 1) return empty;
            var matches = matchingLines[field.Name].ToArray();
            if (matches.Length != 1) return empty;
            var remainder = matches[0][field.Name.Length..].TrimStart();
            var explicitDelimiter = remainder.StartsWith('|') || remainder.StartsWith(':');
            if (explicitDelimiter) remainder = remainder[1..].TrimStart();
            if (!field.Numeric)
            {
                var result = remainder.Split('|', 2)[0].Trim();
                return explicitDelimiter && result.Length is > 0 and <= 250 ? empty with { Value = result } : empty;
            }

            var measurement = MeasurementPrefix().Match(remainder);
            if (!measurement.Success) return empty;
            var value = measurement.Value.Trim();
            var suffix = remainder[measurement.Length..].TrimStart(' ', '|', '\t');
            foreach (var expected in field.Units.OrderByDescending(unit => unit.Length))
            {
                var prefix = Regex.Match(CanonicalUnit(suffix), "^" + Regex.Escape(CanonicalUnit(expected)) + @"(?=$|\s|\|)");
                if (!prefix.Success) continue;
                var unit = suffix[..prefix.Length];
                var range = suffix[prefix.Length..].TrimStart(' ', '|', '\t').TrimEnd();
                return new LabRow(field.Code, value, unit, range, range.Length == 0 ? "" : unit);
            }
            return empty with { Value = value };
        }).ToArray();
    }

    public static string[] Codes(CatalogPanel? definition) =>
        definition?.Fields.Select(field => field.Code).ToArray() ?? Tests.Select(test => test.Code).ToArray();

    public static string Label(string code, CatalogPanel? definition) =>
        definition?.Fields.FirstOrDefault(field => field.Code == code)?.Name
        ?? Tests.FirstOrDefault(test => test.Code == code).Name ?? code;

    public static bool IsComplete(LabRow row, CatalogPanel? definition)
    {
        if (definition is null) return !row.Omitted && Number(row.Value) is not null && ValidUnit(row.Code, row.Unit);
        var field = definition.Fields.First(item => item.Code == row.Code);
        if (row.Omitted) return true;
        if (!field.Numeric) return row.Value.Length > 0 && row.Unit.Length == 0;
        return Quantity(row.Value) is not null &&
            (field.Units.Length == 0 ? row.Unit.Length == 0 :
                field.Units.Any(unit => CanonicalUnit(unit) == CanonicalUnit(row.Unit)));
    }

    public static (decimal Value, string? Comparator)? Quantity(string value)
    {
        var match = MeasurementPrefix().Match(value);
        if (!match.Success || match.Length != value.Length || !decimal.TryParse(match.Groups["value"].Value,
            NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number))
            return null;
        var comparator = match.Groups["compare"].Value switch { "≤" => "<=", "≥" => ">=", "" => null, var symbol => symbol };
        return (number, comparator);
    }

    public static bool IsNumeric(string code, CatalogPanel? definition) =>
        definition is null || definition.Fields.Any(field => field.Code == code && field.Numeric);

    public static (decimal Value, string? Comparator)? ResultQuantity(LabRow row, CatalogPanel? definition)
    {
        if (definition is null) return Number(row.Value) is { } value ? (value, null) : null;
        return IsNumeric(row.Code, definition) ? Quantity(row.Value) : null;
    }

    public static string? CleanPatient(string? patient) =>
        Patients.Any(candidate => candidate.Id == patient) ? patient : null;

    public static bool ValidDate(string date) =>
        DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
        && parsed.Year >= 1900 && parsed <= DateOnly.FromDateTime(DateTime.UtcNow);

    public static decimal? Number(string value)
    {
        if (decimal.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var parsed)
            && parsed is >= 0 and <= 1_000_000 && value.Length > 0 && char.IsAsciiDigit(value[0]))
            return parsed;
        return null;
    }

    public static (decimal Low, decimal High)? Bounds(LabRow row, CatalogPanel? definition)
    {
        if (row.Unit.Length == 0 || CanonicalUnit(row.Unit) != CanonicalUnit(row.RangeUnit)) return null;
        var match = Interval().Match(row.Range);
        if (!match.Success) return null;
        var low = definition is null ? Number(match.Groups[1].Value) : Quantity(match.Groups[1].Value)?.Value;
        var high = definition is null ? Number(match.Groups[2].Value) : Quantity(match.Groups[2].Value)?.Value;
        return low is { } start && high is { } end && start <= end ? (start, end) : null;
    }

    public static string Flag(LabRow row, CatalogPanel? definition = null)
    {
        if (row.Omitted || ResultQuantity(row, definition) is not { Comparator: null } value
            || Bounds(row, definition) is not { } bounds) return "Unavailable";
        if (value.Value < bounds.Low) return "Below";
        if (value.Value > bounds.High) return "Above";
        return "Within";
    }

    public static bool ValidUnit(string code, string unit)
    {
        var normalized = CanonicalUnit(unit).ToLowerInvariant();
        return code switch
        {
            "WBC" or "PLT" => normalized is "k/ul" or "10^3/ul" or "x10^3/ul" or "10^9/l",
            "RBC" => normalized is "m/ul" or "10^6/ul" or "x10^6/ul" or "10^12/l",
            "HGB" => normalized is "g/dl" or "g/l",
            "HCT" => normalized is "%" or "l/l",
            "MCV" => normalized is "fl",
            _ => false
        };
    }

    private static string CanonicalUnit(string unit) => unit.Replace("µ", "u").Replace("μ", "u");
}
