# T04 intake

## Role

Act as a OCR and API engineer.

## Context

T03 foundation and demo roster. See [project context](../task_template.md).

## Task

Implement bounded JPEG/PNG intake, local OCR, deterministic draft parsing, bundled fixtures, and duplicate detection.

## Constraints

Validate decoded images. Keep raw OCR separate. Reject unsupported units instead of approximating them. Check both report layouts.

## Examples

An obscured PLT value stays empty. The same exact image returns the existing report.

## Output format

Deliver Fixture images, parser, upload API, and OCR result assertions. Record the status, verification command or artifact, observed outcome, and any blocker in [the evidence pack](../CODEX_EVIDENCE.md).
