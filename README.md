# ReportRelay

**Turn external lab report photos into verified, searchable patient results.**

ReportRelay is a complete synthetic demonstration of the CBC intake workflow. Staff select a demo patient, run local OCR, inspect the source photo beside the transcription, save corrections, and explicitly approve the record. Approved results appear in the patient timeline and can be exported for a mapped HMIS import.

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

The supported release handles one JPEG or PNG page, English printed CBCs in the two synthetic layouts, and six CBC result types. The range label compares a result with the interval printed on its own report. Demo output is for workflow testing and uses synthetic records.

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
