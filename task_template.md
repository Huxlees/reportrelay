# ReportRelay task prompt

Use the blocks below for each item in [the delivery catalog](TASKS.md). The headings delimit the instructions. [GeeksforGeeks unified prompt framework](https://www.geeksforgeeks.org/artificial-intelligence/a-unified-framework-for-an-effective-prompt/)

## Role

Act as a senior .NET and React engineer for a healthcare interoperability team. Own implementation, verification, and evidence through release.

## Context

ReportRelay is an intake workspace for synthetic external CBC report photographs. Reception receives an image, selects the HMIS patient using name and ID from the demo roster, reviews OCR against the image, and exports a verified transcription. Patient association, source traceability, and uncertainty handling matter more than automation volume.

For this task, supply the task ID, user problem, current repo evidence, contracts touched, prerequisites, and supported input boundaries.

## Task

1. Read AGENTS.md and the relevant architecture and tests.
2. State the user-visible outcome and acceptance cases from TASKS.md.
3. Implement through the normal UI or API path, including error, retry, and concurrency behavior where relevant.
4. Run the task checks, review the resulting change, and verify the release path.
5. Record the actual command, outcome, model and reasoning settings if available, tradeoffs, and any blockers in CODEX_EVIDENCE.md.

## Constraints

Use ASP.NET Core 10, React with TypeScript, and SQLite. Use synthetic data in code, logs, tests, and public deployments. Approval requires explicit source review and a selected patient. Keep a separate source transcription and approval snapshot. Calculate only comparisons to printed, unit-compatible intervals. Validate every submission on the server. Keep secrets outside Git. Claim results only when observed.

## Examples

- The report photo has a missing platelet number. OCR leaves the draft value empty. Approval returns a validation error, the timeline remains unchanged, and the reviewer can replace the source with a legible copy.
- Two tabs load revision 1. The first saves revision 2. The second receives HTTP 409 on approval and reloads the current record.
- A corrected unit differs from the unit printed for the range. The approved value is retained and its range comparison displays Unavailable.

## Output format

Return the task ID and status, changed artifact links, checks with pass or fail evidence, and remaining dependencies. Append a dated prompt adjustment if an observed failure exposed a gap. Include the regression case and the corrected instruction.
