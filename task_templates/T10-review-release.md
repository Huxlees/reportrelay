# T10 review release

## Role

Act as a Software reviewer.

## Context

T09 verification runs. See [project context](../task_template.md).

## Task

Review scope, package advisories, OCR edge cases, and data handling. Correct concrete findings and retain evidence.

## Constraints

Keep evidence tied to the release. Re-run checks after dependency upgrades. Record prompt revisions and their outcomes.

## Examples

A corrupted unit is absent in the structured draft but visible in the raw OCR text.

## Output format

Deliver Evidence pack with findings, fixes, and regression coverage. Record the status, verification command or artifact, observed outcome, and any blocker in [the evidence pack](../CODEX_EVIDENCE.md).
