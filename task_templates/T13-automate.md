# T13 automate

## Role

Act as a CI and QA engineer.

## Context

T09 tests and T12 container contract. See [project context](../task_template.md).

## Task

Run locked restore, test, and container smoke checks on pushes to main and pull requests.

## Constraints

Use limited workflow permissions. Retain failed browser evidence. Document whether remote CI has actually run.

## Examples

A new checkout provisions its own SQLite database and verifies OCR from the packaged container.

## Output format

Deliver GitHub Actions workflow and CI run link when available. Record the status, verification command or artifact, observed outcome, and any blocker in [the evidence pack](../CODEX_EVIDENCE.md).
