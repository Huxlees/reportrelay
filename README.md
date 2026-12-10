# ReportRelay

**Turn external lab report photos into verified, searchable patient results.**

ReportRelay demonstrates verified lab report intake with synthetic reports and patients. Staff select a patient and report type, run local OCR, inspect the source photo beside the transcription, save corrections, and explicitly approve the record. Approved results appear in the patient timeline and can be exported for a mapped HMIS import.

## Live demo

Open [ReportRelay on Render](https://reportrelay.onrender.com/) and select a synthetic CBC sample. The free service can take about a minute to wake after inactivity.

## Run locally

For a self-contained Windows x64 build, download the [latest release](https://github.com/Huxlees/reportrelay/releases/latest), extract the ZIP, and run `Start-ReportRelay.cmd`.

Requires [.NET 10 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) and Node.js 22.12 or later in the 22.x line. From the repository root:

```sh
npm ci
dotnet restore server --locked-mode
npm run build
npm run serve
```

Open [http://127.0.0.1:5077](http://127.0.0.1:5077). The first request starts an isolated synthetic workspace. No account, OCR key, or external database is required. Report images and application state live in `.data/` by default. Use `Relay__DataPath` to place them in a different directory. A workspace cookie expires after 24 hours. Reset removes that browser workspace's reports and sources.

## Try the workflow

1. Select **Obscured CBC** on Overview. Confirm the platelet value remains empty when the source is obscured.
2. Check the verification box and attempt approval. Observe the validation error. Replace the photo with `fixtures/northstar-cbc.png` and confirm that version 1 remains accessible.
3. Review the patient identifier, report date, all six results, units, and printed ranges. Approve the corrected report.
4. Load and approve **Riverbend CBC** to demonstrate the alternate layout and an outside-range value.
5. Find the approved values in **Patient timeline**. Download a CSV or FHIR R4 collection from **HMIS exchange**. Inspect the approval history and original photo.

The bundled samples also include **Thyroid panel**, **Lipid panel**, and **Glucose and HbA1c** under **Start with a sample**. Each opens a synthetic source image, runs OCR, and uses the same review, approval, timeline, CSV, and FHIR workflow. The range label compares a result with the interval printed on its own report.

## Use a local HMIS lab catalog

Set the following environment variable in the same terminal before running `npm run serve`. Restart ReportRelay after replacing the catalog. Keep the HMIS file outside the repository and configure it only on the intended local instance.

```powershell
$env:Relay__CatalogPath = 'D:\private\lab-catalog.tsv'
npm run serve
```

Accepted formats are a tab-separated export with headers or a JSON object containing a `LabTests` array with the same column names. Use a `TestName` or `TemplateType`, `SubTestName`, `OrderNo`, `Unit`, and `RowType`. Include `labgroup` and `labsubgroup` to organize report types. Rows with type `0` are results. Types `1` and `2` are section headings. Matching rows with different age or reference ranges share one review field. Fields without labels are skipped. Catalog reference bounds can indicate a numeric field. Only ranges verified against the report are used in comparisons.

Choose **Upload a photo**, select a demo patient, and search the report type by test, category, or template. Include legible results and use **Not on report** for genuinely absent fields. Review exact-label OCR drafts against the source and transcribe missing values manually. OCR accuracy depends on each report layout. The lab catalog does not supply radiology image interpretation or a narrative radiology workflow.

For HMIS integration, map the CSV's `test_code` and `test_name` to your vendor's test identifiers in a sandbox. Imported field codes are derived from panel identity, field label, and order. They remain stable while those inputs stay the same. See [client rollout](HEALTHCARE_AND_HMIS.md) for the other mapping and validation steps.

## Test browser-assisted HMIS entry

The HMIS demo is opt-in and uses approved built-in CBC reports from the local ReportRelay workspace. Run the app with the demo enabled in PowerShell.

```powershell
npm run build
$env:Relay__EnableHmisDemo = 'true'
npm run serve
```

1. Open and approve **Riverbend CBC** or **Northstar CBC** after checking its patient and six values.
2. Go to **HMIS exchange** and select **Open in HMIS demo** beside the approved CBC.
3. In the new tab, select **Fill approved draft**. A verified receipt means all six current values matched. A conflict blocks all writes and a mid-fill problem identifies the partial draft for staff review.
4. Check the displayed values, click **Save test order**, and reload the tab. The page displays **Previously saved test order loaded** when the synthetic save persisted.

The synthetic page includes its own **Fill approved draft** button for the public and local demos. To exercise the installed extension in Chrome, open `chrome://extensions`, enable **Developer mode**, and use **Load unpacked** to load the `extension/` folder.

Run the automated checks in a separate terminal while the opt-in server is running. Set `RELAY_HMIS_DEMO_URL` if using a different loopback port.

```sh
npx playwright install chromium
node --test extension/result-fill.test.mjs
node tools/smoke-hmis-extension.mjs
```

Playwright runs the automated smoke test. The Chrome extension performs assisted entry in the browser. The synthetic draft adapter supports CBC. The [T15 plan](task_templates/T15-hmis-browser-entry.md) tracks the remaining vendor order association, staff authorization, and vendor sandbox work.

## Verify

```sh
npm run check
dotnet build server --no-restore -warnaserror
npm run build
npx playwright install chromium
npm test
```

On Windows you can use an installed Edge with PowerShell `$env:RELAY_BROWSER_CHANNEL = 'msedge'` before `npm test`. On Linux CI use `npx playwright install --with-deps chromium`. Tests provision a fresh SQLite database and process the included synthetic reports with the bundled OCR engine.

## Container and public demo

```sh
docker build -t reportrelay .
docker run --rm -p 127.0.0.1:8080:8080 -v reportrelay-data:/data reportrelay
```

Open [http://127.0.0.1:8080](http://127.0.0.1:8080). The [Render deployment guide](DEPLOYMENT.md) explains the free synthetic demo setup and restart behavior.

## Project documents

- [Healthcare problem and client rollout](HEALTHCARE_AND_HMIS.md)
- [Architecture and contracts](ARCHITECTURE.md)
- [Task prompt and delivery catalog](TASKS.md)
- [Codex evidence and submission checklist](CODEX_EVIDENCE.md)
- [Competition form fields](SUBMISSION.md)
- [Browser-assisted HMIS integration task](task_templates/T15-hmis-browser-entry.md)
