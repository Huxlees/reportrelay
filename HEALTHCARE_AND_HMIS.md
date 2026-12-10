# Why ReportRelay and how a clinic could adopt it

## The point of friction

An outside laboratory may send a photo or attachment while the receiving clinic works from a structured patient chart. The clinic then has to match the patient, find the report date, retype the values and units, and retain the source. A simple file upload preserves the photo but leaves individual results difficult to look up. Manual re-entry introduces an opportunity for omissions, digit or unit mistakes, and association to the wrong chart. A NIST interoperability presentation gives a safety scenario in which manually transcribing lab results from an outside attachment introduced an error. That scenario illustrates a failure mode. It does not measure its prevalence. [NIST interoperability scenarios](https://www.nist.gov/system/files/documents/2016/09/08/sheryl_taylor_and_rob_snelick_standards_for_interoperability-life_and_death_implications_in_health_it.pdf)

## Why I chose this idea

*Suggested wording for the project entry.*

I chose external lab report intake because the clinic already has a patient record and the report already contains the answers. Staff still have to bridge the gap between the photo and the structured chart. CBCs make the idea concrete. I can demonstrate whether the tool saves retyping while keeping the patient, date, result units, and original image visible. I also wanted the difficult case to be part of the demo. An unreadable number stays missing, and the reviewer sees exactly what must be checked before approval.

## How a client uses it with its existing HMIS

1. **Identify the patient.** The HMIS remains the source of its patient identifier. During a pilot, connect the clinic's authorized roster lookup to ReportRelay or launch intake from a selected patient record. Match on the HMIS ID and have the reviewer confirm the report belongs to that person. The public demo uses a synthetic roster and no vendor connection.
2. **Capture and verify.** Configure a local export of the HMIS lab catalog. Staff choose its report type when they upload a photo using the clinic's approved intake channel. Compare the image and draft, correct OCR output, and approve only once the source is legible. The exported record carries the review timestamp and an immutable source snapshot for the report version.
3. **Import to a sandbox first.** For a CSV-capable HMIS, map patient ID, test, number, unit, and date to its lab intake schema. Preserve the report UUID as the import identifier and keep a source image reference or attachment. For FHIR R4, map the logical patient identifier to the vendor's Patient resource, agree on the Observation code and unit vocabulary, and validate a DiagnosticReport plus its result Observations against the vendor's implementation guide. ReportRelay's collection is an exchange file. The vendor controls the import API and profile. [HL7 FHIR R4 DiagnosticReport](https://hl7.org/fhir/R4/diagnosticreport.html) · [HL7 FHIR R4 Observation](https://hl7.org/fhir/R4/observation.html)
4. **Reconcile delivery.** In the sandbox, import the same report twice and confirm the receiving adapter updates or rejects the existing report ID. Route unmatched patients, invalid units and failed imports for human resolution. Record the HMIS record ID and receipt in a client adapter and compare a sample of imported results directly against the original report.
5. **Pilot under clinic controls.** Choose named staff with access scoped by role, configure encrypted persistent storage and backup restore, audit each staff action, define retention, and validate the mapping and OCR on actual client layouts under the clinic's approved processes. Use the free deployment only with synthetic data.

| ReportRelay data | Destination mapping |
| --- | --- |
| Patient ID | Existing HMIS patient ID or mapped FHIR Patient reference |
| Report UUID and date | External lab report key and source report date |
| Verified lab results | Map the local field code to the vendor test dictionary or an approved LOINC mapping. Preserve the numeric or text result, any comparator, and the original unit. |
| Printed range and comparison | Reference range only when its units agree; comparison describes the printed interval |
| Original source and SHA-256 | Vendor attachment or protected link, preserved checksum for reconciliation |
| Approval time | Review provenance; add authenticated reviewer attribution in the pilot |

## How to measure the benefit

Use the same labeled synthetic reports for manual entry and assisted review. Alternate the order across participants, measure from opening a photo to saving a verified record, and record total time, exact pre-review OCR matches, staff corrections, wrong-patient attempts, and final field errors. Include clean, alternative-layout, rotated, blurred, and obscured samples. Report sample size and failed extracts. Before rollout, repeat with an approved, representative dataset and compare reconciliation outcomes. This project measures the included fixtures through automated tests. It has no measured clinic time-saving claim.

## Browser-assisted vendor entry

For the planned first pilot, staff confirm the facility, exact order or specimen, patient, and CBC panel during review. After approval, they open the vendor's lab page from ReportRelay and choose **Fill approved draft** in the Chrome extension. The extension checks the order and units, preserves existing values, and verifies the draft on screen. Staff review the result and click Save or Sign off through the vendor's form. ReportRelay records the fill outcome.

Start with one facility's approved vendor sandbox and a synthetic CBC order. Confirm the order identifiers, analyte mappings, units, staff authorization and extension deployment. Observe what the form does on typing and blur, then have staff save and reopen the order to verify what persisted. Exercise conflicting values, interrupted fills, and the vendor's correction workflow before using the adapter outside the sandbox.

The synthetic demo uses the ReportRelay UUID as the order ID and the demo workspace session to claim jobs. It demonstrates CBC DOM verification and staff-controlled Save. External order association, named staff authorization, and the vendor-specific adapter are tracked in [T15](task_templates/T15-hmis-browser-entry.md).
