# Full application task catalog

Each row summarizes a filled prompt in [task_templates](task_templates). Use [task_template.md](task_template.md) to extend the catalog. Execute in dependency order where tasks share a contract.

| ID / stage | Context and implementation task | Acceptance examples and evidence |
| --- | --- | --- |
| T01 Understand | Map external lab intake, duplicate keying, retrieval, and handoff. Identify the clinic staff, reviewer, and HMIS owner. | Document the problem and rationale, supported scope, research source, and measurable pilot criteria. Record unmeasured outcomes as hypotheses. |
| T02 Plan | Design report/patient association, PDF-free image intake, query surfaces, state machine, deployment, and interoperability contract. | Trace source → extracted draft → approval → patient timeline → export. Define unknown ranges, invalid OCR, stalls, concurrent writes, and secrets. |
| T03 Build · Foundation | Create .NET/React services, versioned SQLite schema, roster, browser workspace, request guards, and health endpoint. | Fresh database boots, restarting with the same store keeps reports, and a different browser cannot read images or export another workspace. |
| T04 Build · Intake | Implement JPEG/PNG upload, label and size validation, decode limits, OCR integration, and representative sample selection. | Both layouts extract from pixels. Invalid images leave no report. Per-workspace dedupe returns the existing report. |
| T05 Build · Review | Present source and OCR side by side, preserve unedited transcription, capture field corrections, save drafts, retry OCR, and replace failed sources. | Incomplete or uncertain rows stay reviewable. Replacing a photo retains source history. Duplicate/stale updates are handled. |
| T06 Build · Approval | Require an assigned patient, source verification, complete panel, and valid report date. Implement range comparison, reject, and audit history. | An unreadable required value blocks approval. Unit mismatch yields Unavailable. Concurrent approval has one committed result. |
| T07 Build · Retrieval | Add status filters, work counts, patient and test search, patient history, and original image access. | Drafts never appear in patient history or exports. Approved results can be found by test name and patient ID. |
| T08 Build · Exchange | Export approved patient-associated values and provenance as CSV and a FHIR R4 collection. Document vendor sandbox mapping. | Bundle references resolve, IDs remain stable, and raw files are available to authorized review. App never writes into a vendor HMIS directly. |
| T09 Test | Exercise OCR, blurry/cropped inputs, validation, permissions, concurrency, restart durability, API, and responsive browser workflows. | Run automated checks using synthetic truth labels and record exact OCR matches. Describe the manual-entry timing protocol and any unmeasured baselines. |
| T10 Review | Review state boundaries, image handling, workspace isolation, failure recovery, keyboard navigation, and export claims. Apply corrections. | Capture concrete findings with the corresponding checks. Revise the prompt wherever an observed failure revealed an omitted case. |
| T11 Document | Write setup, architecture, healthcare rationale, client migration guide, judge script, and evidence pack. | A reviewer can run the demo, complete the verification path, and explain exactly what must happen before a vendor pilot. |
| T12 Ship | Make clean restart artifacts, create Git history, publish via a connected account, and deploy a public synthetic demo. | Verify the checked-out release and public URL. Mark any account-dependent actions as pending until actually completed. |
| T13 Automate | Configure GitHub Actions for locked dependencies, build, browser suite, and release packaging. | Pull-request checks run from an empty database, fail on regressions, and retain useful artifacts on failure. |
| T14 Extend lab intake | Import a local HMIS lab catalog, allow staff to choose a panel, and reuse the review, timeline, and exchange workflow for its fields. | Catalog sections and units appear in review. Age variants share a field. Missing and ambiguous results require review. Approved text and quantity values reach CSV and FHIR. Existing CBC behavior passes its regression tests. |
| T15 Browser-assisted HMIS entry | Launch the configured vendor lab page and fill an exact matching order with approved results via Chrome. | Synthetic workflow and vendor sandbox save and reopen, with checks for wrong order, conflicting values, and form drift. |

## Definition of done

A reviewer can perform a complete, repeatable intake and export with synthetic information. OCR has a tested fallback path. Report and source history are auditable. The patient timeline and exports only contain approved material. A release has reproducible commands, clean checks, and real links for any public claims.
