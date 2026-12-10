using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.VisualBasic.FileIO;

namespace ReportRelay;

public sealed record CatalogField(string Code, string Name, string Section, string[] Units, bool Numeric);
public sealed record CatalogPanel(string Id, string Name, string Group, string Category, string Template, CatalogField[] Fields);

public sealed class LabCatalog
{
    public const string Cbc = "cbc";
    private const int MaxRows = 10_000;
    private const int MaxFieldsPerPanel = 250;
    private const int MaxFileBytes = 4 * 1024 * 1024;
    private readonly Dictionary<string, CatalogPanel> panels;

    private LabCatalog(IEnumerable<CatalogPanel> definitions, int inputRows, int unlabeledRows)
    {
        panels = definitions.ToDictionary(panel => panel.Id, StringComparer.Ordinal);
        InputRows = inputRows;
        UnlabeledRows = unlabeledRows;
    }

    public IEnumerable<CatalogPanel> Panels => panels.Values;
    public int InputRows { get; }
    public int UnlabeledRows { get; }
    public CatalogPanel? Find(string id) => panels.GetValueOrDefault(id);

    public static LabCatalog Load(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return new([], 0, 0);
        using var source = File.OpenRead(path);
        if (source.Length > MaxFileBytes) throw new InvalidDataException("The lab catalog exceeds the 4 MB limit.");
        using var reader = new StreamReader(source);
        var raw = reader.ReadToEnd();
        try
        {
            return Build(raw.AsSpan().TrimStart().StartsWith("{") ? ReadJson(raw) : ReadTabSeparated(raw));
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("Use a complete JSON object containing a LabTests array.", exception);
        }
    }

    private static LabCatalog Build(IEnumerable<ImportRow> source)
    {
        var rows = source.Take(MaxRows + 1).ToArray();
        if (rows.Length is 0 or > MaxRows)
            throw new InvalidDataException("The lab catalog must contain 1 to 10,000 rows.");

        var definitions = new List<CatalogPanel>();
        foreach (var group in rows.GroupBy(row => (Key(row.Group), Key(row.Category), Key(row.Test), Key(row.Template))))
        {
            var first = group.First();
            var panelId = Id(group.Key.Item1, group.Key.Item2, group.Key.Item3, group.Key.Item4);
            var fields = new List<CatalogField>();
            var section = "";
            foreach (var variants in group.Where(row => row.Label.Length > 0).OrderBy(row => row.Order)
                .GroupBy(row => (row.Order, Key(row.Label), Heading: row.Type != 0)))
            {
                var row = variants.First();
                if (variants.Key.Heading)
                {
                    section = row.Label;
                    continue;
                }
                var code = Id(panelId, row.Order.ToString(CultureInfo.InvariantCulture), variants.Key.Item2);
                var units = variants.Select(item => item.Unit).Where(unit => unit.Length > 0)
                    .Distinct(StringComparer.Ordinal).ToArray();
                fields.Add(new CatalogField(code, row.Label, section, units, units.Length > 0 || variants.Any(item => item.NumericRange)));
            }

            if (fields.Count > MaxFieldsPerPanel)
                throw new InvalidDataException("A lab panel exceeds the 250-result limit.");
            if (fields.Count > 0)
                definitions.Add(new CatalogPanel(panelId, first.Test.Length > 0 ? first.Test : first.Template,
                    first.Group, first.Category, first.Template, fields.ToArray()));
        }
        if (definitions.Count == 0) throw new InvalidDataException("No result fields were found in the lab catalog.");
        return new(definitions.OrderBy(panel => panel.Category, StringComparer.OrdinalIgnoreCase)
            .ThenBy(panel => panel.Name, StringComparer.OrdinalIgnoreCase),
            rows.Length, rows.Count(row => row.Label.Length == 0));
    }

    private static IEnumerable<ImportRow> ReadTabSeparated(string raw)
    {
        using var parser = new TextFieldParser(new StringReader(raw))
        {
            HasFieldsEnclosedInQuotes = false
        };
        parser.SetDelimiters("\t");
        var headings = parser.ReadFields() ?? [];
        var indexes = headings.Select((name, index) => (Name: name, Index: index))
            .GroupBy(field => field.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(field => field.Key, field => field.First().Index, StringComparer.OrdinalIgnoreCase);
        if (!new[] { "TestName", "SubTestName", "OrderNo", "RowType", "TemplateType", "Unit" }.All(indexes.ContainsKey))
            throw new InvalidDataException("The tab-separated catalog is missing required column headers.");

        while (!parser.EndOfData)
        {
            var fields = parser.ReadFields() ?? [];
            if (fields.Length != headings.Length)
                throw new InvalidDataException($"The catalog contains a partial row near line {parser.LineNumber}.");
            yield return ReadRow(key => indexes.TryGetValue(key, out var index) ? fields[index] : "");
        }
    }

    private static IEnumerable<ImportRow> ReadJson(string raw)
    {
        using var document = JsonDocument.Parse(raw);
        if (document.RootElement.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Use a JSON object with a LabTests array.");
        var array = document.RootElement.EnumerateObject()
            .FirstOrDefault(property => property.Name.Equals("LabTests", StringComparison.OrdinalIgnoreCase)).Value;
        if (array.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("The JSON catalog has no LabTests array.");
        foreach (var row in array.EnumerateArray())
        {
            if (row.ValueKind != JsonValueKind.Object) throw new InvalidDataException("A lab catalog row must be an object.");
            var fields = row.EnumerateObject().ToDictionary(property => property.Name,
                property => property.Value.ToString(), StringComparer.OrdinalIgnoreCase);
            yield return ReadRow(key => fields.GetValueOrDefault(key, ""));
        }
    }

    private static ImportRow ReadRow(Func<string, string> get)
    {
        var test = Clean(get("TestName"));
        var template = Clean(get("TemplateType"));
        if (test.Length == 0 && template.Length == 0)
            throw new InvalidDataException("Every lab row needs a test or template name.");
        if (!int.TryParse(get("OrderNo"), NumberStyles.None, CultureInfo.InvariantCulture, out var order) || order < 1
            || !int.TryParse(get("RowType"), NumberStyles.None, CultureInfo.InvariantCulture, out var type) || type is < 0 or > 2)
            throw new InvalidDataException("The lab catalog contains an unsupported row type or order.");

        var rawLabel = Clean(get("SubTestName"));
        var label = type == 0 ? rawLabel : rawLabel.TrimStart('*').Trim();
        var unit = Clean(get("Unit"));
        if (unit.Length > 32) throw new InvalidDataException("A result unit exceeds 32 characters.");
        var numericRange = new[] { "Male", "FeMale", "TransMale", "TransFeMale" }.Any(group =>
            new[] { "From", "To" }.Any(edge => CouldBeNumericBound(Clean(get("NormalRange" + group + edge)))));
        return new(Clean(get("labgroup")), Clean(get("labsubgroup")), test, template, label, order, type, unit, numericRange);
    }

    private static bool CouldBeNumericBound(string value) =>
        decimal.TryParse(value.TrimEnd('-', ' ').TrimStart('<', '>', '=', '≤', '≥', ' '),
            NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out _);

    private static string Clean(string value)
    {
        value = value.Trim();
        if (value.Length > 160 || value.Any(char.IsControl))
            throw new InvalidDataException("A lab catalog label exceeds 160 characters or contains a control character.");
        return value.Equals("NULL", StringComparison.OrdinalIgnoreCase) ? "" : value;
    }

    private static string Key(string value) => value.ToUpperInvariant();

    private static string Id(params string[] parts) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\u001f', parts))))[..24];

    private sealed record ImportRow(string Group, string Category, string Test, string Template, string Label,
        int Order, int Type, string Unit, bool NumericRange);
}
