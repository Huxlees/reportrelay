# T15 Browser-assisted HMIS draft entry

## Outcome

Staff approve a CBC in ReportRelay, open the verified HMIS order, and ask the Chrome extension to fill the draft. The extension verifies the values on screen and shows whether the draft is ready for review or needs attention. Staff review the draft and use the vendor's Save or Sign off control under their own HMIS login.

The first pilot covers one vendor, one form version, and one CBC panel. The Chrome Manifest V3 extension runs on the staff workstation in a visible browser. Playwright drives automated tests. Use synthetic records for development and sandbox verification.

## Starting point

The synthetic CBC workflow now creates a durable approved job, checks a workspace-scoped claim and payload hash, fills empty inputs, reads the draft back, and records the attempt outcome in SQLite. The demo uses the ReportRelay UUID as its order ID and stores explicit saves in the current tab. The checklist below tracks the full vendor pilot. The external order link, named facility-scoped access, vendor-specific form behavior, and vendor sandbox validation remain open. See the [architecture](../ARCHITECTURE.md#browser-assisted-hmis-entry-t15) and [recorded test evidence](../CODEX_EVIDENCE.md#t15-browser-assisted-hmis-entry).

## Implementation plan

### 1. Link the destination during review

- [ ] Add a verified destination to the supported report review flow. Capture the configured facility, exact vendor order identifier or uniquely identifying specimen identifier, vendor patient identifier, and panel. Confirm the association against an authorized order lookup or staff-verified reference. Bind the link to the report revision and require reconfirmation if the patient, panel, or destination changes.
- [ ] Add **Open in HMIS** and the fill status to **HMIS exchange** for supported approved reports with a verified link. Open the configured vendor order URL when supported, otherwise open the lab module and have staff select the order. Use a synthetic order association for the first end-to-end iteration.
- [ ] Use named ReportRelay staff identity and facility-scoped authorization for the vendor pilot. The extension claims through ReportRelay and uses the browser's existing staff session to interact with the HMIS page.

Start with [the existing review screen](../web/Review.tsx), [the HMIS exchange view](../web/App.tsx), and [the report API](../server/RelayEndpoints.cs).

### 2. Create and claim an immutable fill job

- [ ] In the same SQLite transaction as approval and its audit entry, create an immutable `push_job` for a supported report with a verified link. Keep reports without a supported destination eligible for the existing approval and export workflow.
- [ ] Store the report ID, approved revision, verified destination identifiers, panel, versioned adapter ID, and approved writable test codes, value strings, and units. Hash a canonical representation of that payload as `payload_hash` and verify it at claim and before filling. Keep source images, OCR text, and unrelated report data outside the job payload.
- [ ] Enforce one job per approved revision and destination in SQLite. Use a facility-scoped claim endpoint that atomically grants one active attempt per destination order and panel and rejects stale or superseded approval revisions. Return only the data the extension needs over the authorized connection.
- [ ] Store attempt state and receipts separately from the payload. Keep the attempt identifier, staff identity, adapter version, time, field codes and outcomes, and a stop reason where applicable. Make receipt submission idempotent for the attempt. Stop editing if the claim expires or the extension loses authorization. Require staff to end an interrupted attempt and recheck the current draft before starting another. Keep raw result values and credentials out of operational logs.

Use the current approval transaction and versioned SQLite store as the starting point. [Report store](../server/RelayStore.cs)

### 3. Fill and verify the draft in the Chrome extension

- [ ] Reuse the existing fill planner. Add a versioned adapter for the vendor's host, form, order identifiers, test identifiers, units, and editable controls. Limit extension permissions to the supported ReportRelay and vendor origins. Define which controls are calculated or read-only in the adapter. A required approved field with no writable mapping blocks the attempt.
- [ ] On **Fill approved draft**, check the configured origin and route, signed-in form, active order, facility, patient and panel, and any blocking modal. Resolve every expected field and unit uniquely before the first write. Classify empty fields for filling, matching values as `already_synced`, and different non-empty values as conflicts that block the attempt.
- [ ] Recheck the live context and current target immediately before each edit. Apply the vendor-tested input and blur behavior to that field and wait for its validation to settle. Allow only mapped field edits and validated draft navigation. Keep Save, Sign off, Approve, Verify, Release, Print & Lock, and patient messaging under manual control.
- [ ] Read the actual DOM value after each edit. After recalculations settle, read every expected field again, including already-matching fields. Allow only explicitly tested display normalization that preserves the approved value and units. Treat truncation, unexpected unit changes, ambiguous formatting, and navigation as failures.
- [ ] On failure before the first edit, show **Fill blocked** with the reason. On failure after editing begins, stop and show **Partial fill — review required** with the affected fields and an on-screen diff when available. Preserve the current draft for staff inspection. After a complete match, show **Draft verified — awaiting staff save**. A receipt records the draft outcome. Confirm persistence through the vendor's explicit Save and reopen workflow during testing.

Build on [the fill planner](../extension/result-fill.mjs) and [the synthetic content script](../extension/content.js).

### 4. Verify in the synthetic demo, then the vendor sandbox

- [ ] Extend the existing planner tests and Playwright smoke flow for the cases below. Run the existing approval, timeline, CSV and FHIR checks as regressions. Record results in [CODEX_EVIDENCE.md](../CODEX_EVIDENCE.md).
- [ ] In the vendor sandbox, confirm that typing, blur, and any permitted draft navigation leave final save and sign-off under staff control. Run the complete approved-order flow, have staff save through the vendor UI, and reopen the same order to check the persisted values. Keep the pilot open until these checks pass on the first supported form.

## Acceptance checks

| Scenario | Expected result |
| --- | --- |
| Approved CBC on the verified order | Every writable test and unit resolves uniquely. The extension fills blanks, verifies all visible result values after recalculation, and waits for staff Save. The same order shows the saved values after staff save and reopen. |
| Approval transaction fails or is submitted twice | A failed transaction creates neither an approved revision nor a job. Parallel or repeated approval creates at most one job for the approved revision and destination. |
| Wrong facility, order, patient, or panel, login page, or blocking modal | The form receives zero edits. |
| Draft, rejected or superseded revision, payload hash mismatch, invalid session, or cross-facility claim | No payload is released for an unauthorized claim. The extension makes zero edits if the approved payload or active context fails validation. |
| Missing or duplicate mapping, unexpected read-only field, or unit mismatch | Preflight stops before the first edit and identifies the affected field. |
| Existing matching value, conflicting value, or concurrent requests | Matching values are skipped. A conflict blocks all writes. Only one attempt can hold the destination claim. Repeating a receipt submission preserves one outcome for that attempt. |
| Order switch during claim, session expiry during fill, or form re-render | A changed order receives zero edits. If edits already occurred, the attempt stops and identifies the draft as partial or unverified. |
| Mask truncates a value, a later calculation changes it, or validation rejects it | DOM read-back detects the difference or failed validation. The extension stops and shows what requires staff review. |
| Browser closes or receipt delivery fails | No automatic replay occurs. A received receipt can be submitted again idempotently, and any new fill attempt rechecks the live draft. |
| Vendor Save fails | The draft receipt remains a record of the fill attempt. Staff see and resolve the vendor's Save failure. |

## Vendor pilot inputs

- Approved sandbox URL, synthetic CBC order, and a staff sandbox login provisioned through the clinic's approved channel.
- Verified facility, order or specimen, patient, and panel identifiers, plus the vendor's CBC field codes, units, and normal and corrected-result workflows.
- Approved extension deployment for the configured origins and a verified draft form whose editing events preserve the staff-controlled save boundary.

Record the synthetic and vendor sandbox results in the [evidence log](../CODEX_EVIDENCE.md), with reproducible steps, outcomes, and any open dependency. Follow the repository's [task template](../task_template.md) for the release record.
