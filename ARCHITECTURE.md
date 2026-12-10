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
| Intake | Member of the synthetic roster, explicit synthetic-only confirmation, one PNG/JPEG up to 4 MB, 200×200 minimum, and 12 megapixels maximum. Validate signature and decoded image. Calculate SHA-256 over the original and scope duplicate lookup to the workspace. |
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

The vendor workflow is designed to launch a configured lab page in a new tab. An installed Chrome extension fetches approved values from ReportRelay and fills a vendor-specific lab form for staff review. HMIS validates and saves the record under the staff member's session. Optional embedding requires vendor framing permission and a working sign-in flow.

```mermaid
sequenceDiagram
    actor Staff
    participant Relay as ReportRelay
    participant Extension as Chrome extension
    participant HMIS as Vendor lab form
    Staff->>Relay: Open in HMIS
    Relay-->>HMIS: Open configured lab page
    Staff->>Extension: Fetch result for the open order
    Extension->>Relay: Request approved result for facility and order
    Relay-->>Extension: Approved revision and mapped results
    Extension->>HMIS: Verify active order and fill mapped fields
    Staff->>HMIS: Review and save
```

The lookup must require a verified facility/order association and authorized access. The extension checks patient, panel, tests and units before filling. Form values, raw reports and credentials stay out of extension logs. Retain report ID and revision for traceability. The current synthetic session is suitable for demo testing. Vendor rollout requires staff identity, facility authorization and a vendor-specific adapter. See [T15](task_templates/T15-hmis-browser-entry.md) for implementation and release criteria.

### Implemented local workflow

With `Relay__EnableHmisDemo=true` and a loopback request, the exchange offers **Open in HMIS demo** for approved built-in CBC reports. Each report UUID deterministically identifies its synthetic order. The order and synthetic patient identifier are carried in the URL fragment. The demo form stores explicit saves in the current tab for reload testing.

The extension content script uses the same-origin, workspace-scoped `GET /api/hmis/demo/orders/{id}/result` route and the existing demo cookie. The route requires an approved built-in CBC report in the active workspace and returns the synthetic order, patient, panel, report revision, and included test values and units. The extension service worker plans edits. The content script rechecks the form snapshot before applying the plan.

A vendor deployment still needs a verified external facility and order association, staff authorization, and a mapping for the vendor's form and save workflow.

The synthetic page also offers a built-in Fetch result action for browsers without the extension. It uses the same approved-result endpoint and field matching logic. If the extension is present, its Fetch result action replaces the built-in action.
