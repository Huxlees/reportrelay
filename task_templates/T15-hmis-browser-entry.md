# T15 assist entry into a vendor HMIS lab form

## Role

Own the ReportRelay browser integration through implementation and verification. Use the shared [task prompt](../task_template.md) and record observed results in [the evidence log](../CODEX_EVIDENCE.md).

## Context

ReportRelay serves approved lab results and CSV/FHIR exports from a synthetic browser workspace. Its patient ID and report UUID do not identify an HMIS order. The vendor cannot call the exchange API. Staff already sign into the vendor's web HMIS.

## Task

1. Build and test a Chrome Manifest V3 form adapter against a synthetic CBC form. Keep field mappings specific to each supported vendor and form version.
2. Add an **Open in HMIS** action for configured sites. Start with a new tab. Use a vendor order link when supported and the lab module landing page otherwise. Consider embedding after verifying that the vendor allows the exchange origin and that sign-in works inside the frame.
3. Capture the facility and exact HMIS order ID during intake or through a verified link. Confirm the patient and panel mapping before approval. Use a workspace-scoped approved-result contract for the synthetic demo. For a vendor pilot, use authorized staff identity and facility-scoped access. Return only the approved revision and fields required for entry.
4. Add **Fetch result** on the supported HMIS form. Fetch over HTTPS via the extension, validate the active order again immediately before filling, and preserve the form's native validation. Staff review and click the vendor's Save button. Track a fill attempt separately from any confirmed HMIS save.
5. Run the synthetic workflow and the approved vendor sandbox workflow. Diagnose failures, fix regressions, and rerun checks. Record the specific dependency if vendor verification is blocked. Keep the architecture and rollout docs aligned with the behavior that ships.

## Acceptance checks

- An approved synthetic CBC fills the correct tests and units for the matching facility, order, patient and panel. Staff save using the normal UI, then reopen the same order and verify persistence.
- Drafts, rejected reports, cross-facility requests, ambiguous matches, invalid sessions, missing mapped fields, and mismatched units leave the form untouched.
- Switching orders while a request is in flight leaves the new form untouched. Repeating the fetch is harmless. Conflicting populated fields require staff resolution. Corrected results require review under the vendor's correction workflow.
- Form drift, a vendor validation failure, and a failed save produce actionable feedback. A successful fill alone does not indicate that HMIS saved a record.
- Existing approval, timeline, CSV and FHIR behavior passes regression checks. Use synthetic records in fixtures, logs, screenshots, and demo evidence.

## Pilot dependencies

Obtain the approved vendor sandbox URL, a synthetic test account through the approved channel, one redacted form fixture or sandbox form, the order/patient/test mapping, and the normal and corrected result save workflows. Confirm hospital approval for browser extension deployment and restrict permissions to configured hosts.

## Output

Report synthetic and vendor sandbox results separately. For each check, record the command or reproducible steps, observed result, and any unresolved dependency. Close T15 after end-to-end save and reopen passes on the first supported vendor form.

## Implementation status

The loopback demo now launches from HMIS exchange and fetches approved built-in CBC results from the active ReportRelay workspace. The synthetic HMIS form validates and saves the entry for reload testing. The first vendor adapter, verified facility and order association, authorized pilot access, and vendor sandbox Save and reopen remain open.
