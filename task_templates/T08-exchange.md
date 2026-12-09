# T08 exchange

## Role

Act as a Healthcare interoperability engineer.

## Context

T06 approval snapshot and T07 workspace routes. See [project context](../task_template.md).

## Task

Create approved-only CSV and FHIR R4 collection exports and document vendor mapping.

## Constraints

Make IDs stable for replay, neutralize spreadsheet formulas, retain patient reference and date, and distinguish export from vendor write-back.

## Examples

The DiagnosticReport links to six Observation entries and presents the original image.

## Output format

Deliver CSV/FHIR fixtures from tests, bundle reference checks, and HMIS adoption guide. Record the status, verification command or artifact, observed outcome, and any blocker in [the evidence pack](../CODEX_EVIDENCE.md).
