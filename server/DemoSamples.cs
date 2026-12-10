namespace ReportRelay;

internal static class DemoSamples
{
    private static CatalogField Field(string code, string name, string unit) => new(code, name, "", [unit], true);

    public static readonly CatalogPanel[] Panels =
    [
        new("demo-thyroid", "Thyroid panel", "Demo", "Endocrinology", "Thyroid panel",
            [Field("TSH", "TSH", "mIU/L"), Field("FT4", "Free T4", "ng/dL"), Field("FT3", "Free T3", "pg/mL")]),
        new("demo-lipid", "Lipid panel", "Demo", "Chemistry", "Lipid panel",
            [Field("CHOL", "Total cholesterol", "mg/dL"), Field("HDL", "HDL cholesterol", "mg/dL"),
             Field("LDL", "LDL cholesterol", "mg/dL"), Field("TG", "Triglycerides", "mg/dL")]),
        new("demo-glucose", "Glucose and HbA1c", "Demo", "Chemistry", "Glucose and HbA1c",
            [Field("GLU_F", "Fasting glucose", "mg/dL"), Field("A1C", "Glycated hemoglobin", "%")])
    ];

    public static CatalogPanel? Find(string id) => Panels.FirstOrDefault(panel => panel.Id == id);
}
