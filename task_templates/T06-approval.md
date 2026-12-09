# T06 approval

## Role

Act as a Workflow and SQLite engineer.

## Context

T05 review state. See [project context](../task_template.md).

## Task

Implement revision-aware approval, rejection, and printed range comparisons.

## Constraints

Require valid date, selected patient, supported unit, complete values, and explicit source verification. Preserve exact transcribed content. Keep closed reports read-only.

## Examples

A unit mismatch gives Unavailable, and concurrent approvals yield one success and one conflict.

## Output format

Deliver Atomic transition tests, flag cases, and rejection test. Record the status, verification command or artifact, observed outcome, and any blocker in [the evidence pack](../CODEX_EVIDENCE.md).
