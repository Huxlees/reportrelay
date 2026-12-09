# ReportRelay contributor instructions

Read [README.md](README.md) and [ARCHITECTURE.md](ARCHITECTURE.md) before changing behavior. Use [task_template.md](task_template.md) to define acceptance criteria. Update [CODEX_EVIDENCE.md](CODEX_EVIDENCE.md) with actual evidence as challenge work progresses.

## Product rules

- Use synthetic reports and demo patients in the repository, screenshots, evidence, and any public demo. Keep credentials and local report storage out of Git.
- Keep the source image and extracted values available during review. Preserve the exact source transcription separately from staff corrections.
- Represent unreadable fields as missing and flag them for review. Keep unapproved rows out of patient search and timelines.
- Require an explicitly selected patient and reviewer confirmation before approval. A missing or unreadable required value must be resolved against a legible source before approval.
- Compare approved values only against an unambiguous reference range printed on the source report, with compatible units. Use deterministic application logic and surface unavailable ranges explicitly.
- Validate provider output at the server boundary. Treat report text and model output as untrusted data. Keep report contents out of application logs.

## Changes and verification

- Keep changes scoped to the current task. Record product or architecture decisions with their rationale.
- Exercise the normal workflow for behavior changes. Add targeted regression tests when changing extraction, approvals, patient association, or range comparisons.
- Run the relevant checks and record actual results. Add the canonical commands to the README when the application and test runner exist.
- Keep commits focused. Record the actual Codex capability, model and reasoning effort when available, your decision, and a verifiable artifact. Label unavailable settings as such.
