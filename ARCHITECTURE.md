# ReportRelay architecture

React and TypeScript render the inbox, source review, audit log, timeline, and exchange. ASP.NET Core 10 serves the SPA and API from one origin. SQLite stores the report, review state, audit history, and uploaded image bytes in a single database. A constrained Node worker decodes images with Sharp and performs English OCR with Tesseract. The bundled OCR language model runs locally.

```mermaid
flowchart LR
    B[React workspace] -->|Same-origin API| A[ASP.NET Core 10]
    C[Optional HMIS lab catalog] -->|Panel definitions| A
    A -->|Bounded image pipe| O[Sharp and Tesseract OCR]
    O -->|Text only| A
    A -->|Versioned transactions| S[(SQLite)]
    A -->|Approved downloads| H[HMIS import sandbox]
```

## Intake and review contracts

| Step | Contract |
| --- | --- |
| Intake | Member of the synthetic roster, explicit synthetic-only confirmation, one PNG/JPEG up to 4 MB, 200×200 minimum, and 12 megapixels maximum. Validate signature and decoded image. Calculate SHA-256 over the original and scope duplicate lookup to the workspace. Bundled samples include CBC, thyroid, lipid, and glucose/HbA1c. |
| OCR | Separate process, two concurrent slots with a short queue and a 45-second worker timeout. Preserve raw text. Parse one explicitly labeled report date, one unique line per supported test, and recognized report units. Missing values and unsupported OCR tokens remain reviewable. |
| Review | Retain OCR rows separately from edited draft rows. Save the selected patient, date, rows, and optional note at an expected revision. Source replacement archives the previous image and OCR text and creates a new draft. |
| Approval | Require current revision, a roster patient, a valid report date, and an explicit verification checkbox. Built-in CBC requires six legible measurements. Catalog panels require at least one verified result, supported units where configured, and a recorded omission for each absent field. Persist approval and audit in one transaction. |
| Rejection | Close an unresolved report with a reason. Approved and rejected reports remain read-only. |
| Lookup | Only approved results contribute to the patient timeline or exports. The inbox tracks all report states. |
| Exchange | CSV contains report/patient IDs, result rows, printed ranges, comparison flags, and source SHA-256. The FHIR R4 collection contains a DiagnosticReport, one Observation per included result, the original image, and a logical reference to a demo patient identifier. Catalog values can be numeric quantities, including inequalities, or text. |

SQLite uses foreign keys, WAL, an explicit schema version and per-workspace lookup indexes. The report payload includes a revision, OCR snapshot, working rows, source metadata, and bounded history. Source bytes are stored separately inside SQLite. Every update checks the expected revision in the database as well as on input. Replacement commits the new image and new report revision together. Duplicate races resolve on the unique workspace-and-image digest.

The server loads the optional catalog at startup. The selected panel definition is saved with each report, so retries, review, and exports keep using the selected field list after a catalog update. The catalog parser drafts values only for unique exact labels and keeps overlapping or repeated labels available for manual review where the source is ambiguous. Approved exports exclude absent fields. The browser can read the configured test catalog through the demo workspace API, so private catalogs belong on a locally restricted instance.

## States and recovery

A decoded image starts in **Needs review** if OCR produces text, or **OCR unavailable** if local recognition produces none. An OCR process timeout or capacity failure returns HTTP 503 so the upload can be retried. OCR unavailable reports preserve their source and allow retry, replacement, or a staff transcription. A stale write returns HTTP 409. Approval and rejection close the report. An unavailable or mismatched reference interval keeps its printed text and produces **Unavailable**. No clinical interpretation is generated.

The web app sends `Prefer: respond-async` for OCR actions. The server returns HTTP 202 and a workspace-scoped job URL. The browser polls with short requests and retries transient polling errors. A report appears in the inbox once processing commits. While a job runs, its workspace cannot start a second background OCR job or reset. A process restart interrupts in-memory jobs. API clients that omit the preference continue to receive the synchronous result.

The browser holds a signed, HttpOnly, same-site cookie for a randomly generated 24-hour synthetic workspace. Every report read and mutation is scoped to that workspace. API responses disable shared caching. Mutations require a custom request header and the app exposes no cross-origin API. Storage and revision caps bound anonymous use. This identity represents a demo browser workspace. Real staff identity, authorizations, immutable review attribution, retention, and protected storage are client pilot requirements.

## Representative API

| Method | Route | Purpose |
| --- | --- | --- |
| POST | /api/session | Start or resume the synthetic workspace |
| GET | /api/workspace | Roster, configured catalog panels, report summaries, and audit events |
| POST | /api/reports | Multipart synthetic JPEG/PNG upload with optional `panelId`. Omitted `panelId` selects built-in CBC. |
| POST | /api/samples/{key} | Ingest a bundled fixture through the same OCR path |
| GET | /api/ocr/{id} | Read the pending status or result of a workspace OCR job |
| GET | /api/reports/{id} | Current report and range comparisons |
| PUT | /api/reports/{id} | Save a report revision |
| POST | /api/reports/{id}/approve | Verify and commit approval |
| POST | /api/reports/{id}/reject | Close the report with a reason |
| POST | /api/reports/{id}/replace | Upload a clearer source and archive the prior version |
| POST | /api/reports/{id}/retry | Repeat failed OCR |
| GET | /api/reports/{id}/sources/{version} | Read a workspace-scoped source |
| GET | /api/reports/{id}/export/{format} | Download approved CSV or FHIR R4 |
| DELETE | /api/reports | Reset this demo workspace |

## Browser-assisted HMIS entry (T15)

### Planned vendor workflow

ReportRelay will verify the link between a report and the facility, order, patient, and panel in HMIS. Approval of a supported linked report will commit an immutable `push_job` alongside the approved revision and audit event. The job contains the approved test codes, values and units, destination identifiers, adapter version, and `payload_hash`. SQLite will enforce one job per revision and destination and one active fill attempt per destination order and panel.

```mermaid
sequenceDiagram
    actor Staff
    participant Relay as ReportRelay
    participant Extension as Chrome extension
    participant HMIS as Vendor lab form
    Staff->>Relay: Confirm the destination and approve the report
    Relay->>Relay: Commit approval and fill job together
    Staff->>Relay: Open in HMIS
    Relay-->>HMIS: Open configured lab page
    Staff->>Extension: Fill approved draft
    Extension->>Relay: Claim the job for the active order
    Relay-->>Extension: Approved payload and attempt identifier
    Extension->>HMIS: Check the form, fill blank fields, and read back values
    Extension->>Relay: Record the draft outcome
    Staff->>HMIS: Review and save
```

The extension will claim jobs with named ReportRelay staff identity and facility-scoped access. It runs in the transcriber's visible browser under their existing HMIS session. A versioned adapter checks the active order and all field mappings before any write, preserves existing results, and verifies the actual DOM values after vendor validation and recalculation. A mismatch stops the attempt and leaves the draft available for inspection. The attempt receipt records field outcomes separately from the immutable payload. Final Save or Sign off remains a staff action in HMIS. Playwright exercises the workflow in automated tests. [T15 implementation plan](task_templates/T15-hmis-browser-entry.md)

### Implemented synthetic workflow

With `Relay__EnableHmisDemo=true` on loopback, or `Relay__HostedHmisDemoHost` set to the HTTPS deployment hostname with secure cookies, the exchange offers **Open in HMIS demo** for approved built-in CBC reports. The report UUID identifies the synthetic order. The order and synthetic patient identifier are in the URL fragment. The demo form stores explicit saves in the current tab for reload testing.

SQLite schema version 2 adds immutable jobs and separate attempt receipts. Approval of an enabled synthetic CBC queues its job in the approval transaction. A claim can create the job for a previously approved CBC. The same-origin `POST /api/hmis/demo/orders/{id}/claim` requires the active workspace, matching patient and panel, and approved report. It grants one active attempt for that synthetic order and returns the exact payload string and its SHA-256. `PUT /api/hmis/demo/orders/{id}/attempts/{attempt}` records a bounded, idempotent receipt with field outcomes and a reason code. Workspace status distinguishes verified drafts, partial fills, blocked attempts, and expired attempts.

The Chrome content script and the synthetic page share the same draft-fill module. It checks the payload digest, validates every expected code and unit, and writes only blank values. The module checks the context before edits, emits the synthetic form's input and change events, and reads every value back after processing. On mismatch it leaves the draft on screen for staff review. The synthetic adapter supports CBC. Other bundled samples use the existing review, timeline, and export paths.
