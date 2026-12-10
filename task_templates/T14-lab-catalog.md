# T14 extend lab intake with an HMIS catalog

## Role

Act as a .NET and React engineer implementing a configurable lab intake workflow.

## Context

T04–T08 provide CBC intake, review, approval, retrieval, and export. A client HMIS can supply a file with report types, fields, units, and section rows.

## Task

Import TSV or JSON on startup. Register a report type for each panel with labeled results. Use its fields, section labels, and units in intake and review. Store the selected definition with the report and expose approved values in the timeline and HMIS exports.

## Constraints

Keep the client catalog private. Exercise the OCR and review path with synthetic reports. Verify values and printed ranges against their source. Preserve raw OCR and require a reviewer to resolve each ambiguous field or mark it absent when appropriate.

## Examples

A repeated age variant shares one review field. Two results with the same label at different positions stay distinct and require manual confirmation. An approved text result becomes a FHIR string. A qualified numeric result becomes a quantity with its comparator. An absent field stays recorded in the report and is excluded from CSV and FHIR.

## Output format

Deliver the importer, UI, exports, operating instructions, and test evidence. Report imported counts and any OCR layouts or vendor mappings still awaiting validation in [the evidence pack](../CODEX_EVIDENCE.md).
