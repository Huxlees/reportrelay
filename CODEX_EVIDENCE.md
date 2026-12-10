# ReportRelay Codex evidence pack

Build log dated 9 December 2026. Codex worked from the participant's healthcare project request and existing ReportRelay concept. The session identifies the model family as GPT-6. Exact model variant and reasoning-effort settings were not visible in the work record.

| Stage | Codex capability and why it fit | Evidence |
| --- | --- | --- |
| Understand | Workspace inspection and source research grounded the intake problem in a concrete document-to-chart handoff. | [Healthcare rationale and evaluation](HEALTHCARE_AND_HMIS.md) |
| Plan | Structured decomposition converted the requested framework into 13 phase-specific engineering prompts with failure cases and outputs. | [Task catalog](TASKS.md), [reusable prompt](task_template.md), [architecture](ARCHITECTURE.md) |
| Build | Source editing and package restoration implemented a single-origin .NET 10, React, SQLite, and local OCR application. | [Server](server), [web](web), [fixtures](fixtures), Git history |
| Test | Command execution and real browser/API checks exercised the image-to-export path and its failure cases. | [Test suite](tests/workflow.spec.ts), local check results below |
| Review | Inspected OCR output, package audit results, and a browser accessibility snapshot during diagnosis. | [Iteration log](#iterations) |
| Document | Authored a judge walkthrough and practical HMIS sandbox mapping. | [Demo walkthrough](DEMO.md), [client guide](HEALTHCARE_AND_HMIS.md) |
| Ship | Pushed the public source, verified a fast-forward-only pull, and published the tested Windows distribution with checksum and screenshots. | [GitHub repository](https://github.com/Huxlees/reportrelay), [public release](https://github.com/Huxlees/reportrelay/releases/tag/v1.0.1), [release procedure](DEPLOYMENT.md) |
| Automate | Added locked builds, browser tests, and a Docker smoke check to run on changes. | [GitHub Actions workflow](.github/workflows/checks.yml), [passing hosted run](https://github.com/Huxlees/reportrelay/actions/runs/48326004620) |

## Engineering choices

- The participant requested .NET, React, and either MSSQL or SQLite. SQLite supports a self-contained runnable release. ASP.NET Core 10 is the supported LTS runtime used here.
- The existing ReportRelay concept was selected from the workspace. Local OCR and bundled English data avoid external keys and keep the demonstration reproducible.
- The release has a complete workflow within the supported CBC scope. The included vendor exchange uses approved downloads. Client-specific HMIS import and identity integration are pilot work.

## Local verification

- `npm run check`, `npm run build`, and `dotnet build server --no-restore -warnaserror` passed.
- `npm audit` reported zero known vulnerabilities after the Sharp update. The patched SQLite restore and warnings-as-errors build passed.
- The OCR suite verified 12 of 12 numeric values across the two clean synthetic examples and five visible values in the obscured sample. It verified that the obscured platelet value remained empty and that approval was blocked. A manual-entry timing baseline and validation on real client reports remain unmeasured.
- All six Playwright tests passed using pinned Chromium, covering the API and desktop and mobile browser flows.
- `tools/smoke-package.ps1` verified the Windows x64 archive checksum, React entry page, bundled OCR, approval, SQLite persistence across process restart, and FHIR export. The project uses a separate public demo configuration for Render.
- The Linux Docker image built successfully and passed health, React entry, local OCR, approval, range comparison, and CSV smoke checks.

## Iterations

| Observation | Prompt adjustment and implementation | Verification |
| --- | --- | --- |
| OCR misread the power-of-ten exponent in an early fixture unit. | Require recognition against supported unit formats, keep ambiguous units empty, and retain the original OCR text. Changed fixture typography to a valid, OCR-readable count unit. | Test requires supported values/units on the clean fixtures and rejects explicit approval with a damaged unit token. |
| The first SQLite restore surfaced a native dependency advisory, and npm reported inherited Sharp decoder advisories. | Require dependency audit and a clean rebuild after upgrades. Use the newer SQLite bundle and patched Sharp. | Restore, build, npm audit, and image processing checks. |
| The mobile test used label text where the browser exposed the correct combobox role. A later Edge run lost its browser context. | Use accessible-role locators and the pinned Chromium release for repeatable browser execution. | Six of six checks passed on pinned Chromium. |
| The first hosted CI runner used Ubuntu 26.04, which the pinned Playwright release does not support. | Pin the test job to Ubuntu 24.04 and keep the browser and runner compatible. | [First CI run](https://github.com/Huxlees/reportrelay/actions/runs/48323764186). |
| The hosted browser detected horizontal overflow that the original Windows viewport missed. | Make the review controls wrap, contain table scrolling, and verify both 390 px and 320 px layouts. | Windows and the [hosted browser suite](https://github.com/Huxlees/reportrelay/actions/runs/48325363602) passed the updated tests. |
| Docker forwarded the port before the .NET health endpoint was ready, and curl encountered a connection reset. | Retry startup connection errors and print container logs on failures. | [Passing hosted run](https://github.com/Huxlees/reportrelay/actions/runs/48326004620). |
| On free hosting, synchronous OCR held the connection open for about 14–16 seconds. Render also logged 401 responses when an existing browser tab used an expired workspace. | Start OCR as a workspace-scoped background job. Poll with short requests and retry dropped status checks. Renew an expired session before submitting OCR. | [Passing CI](https://github.com/Huxlees/reportrelay/actions/runs/48494996759) covers queuing, workspace isolation, a dropped poll, and session renewal. On Render the OCR job was accepted in 0.94 s and finished in about 18 s. Verified approval, CSV and FHIR R4, and opened the processed sample in the browser. |

## T14 catalog verification

- TypeScript check, Vite build, and .NET warnings-as-errors build passed. All eight Playwright tests passed on pinned Chromium. The catalog test exercises real OCR, repeated labels, manual text entry, explicit omission, the timeline, and both approved exports.
- The initial mobile test attempted intake without choosing a report type. The test now selects CBC explicitly when a catalog is configured. The mixed-panel fixture also prints its manual-entry fields on the source so reviewers can verify them.
- A private local import accepted 1,004 rows with 278 selectable panels and 727 labeled result fields. Three unlabeled rows and four groups without a labeled result were skipped. Generated LFT and KFT images matched all 16 expected values and units before review. Both reports were approved and exported to CSV and FHIR R4. OCR accuracy on client layouts and actual vendor imports remain unmeasured.

## Competition status

The [official challenge](https://www.geeksforgeeks.org/build-with-codex-access-code) calls for a public GitHub repository with history and AGENTS.md, evidence across eight stages, and a live URL or runnable release. The submission window is one month from workshop attendance.

- [x] Root AGENTS.md, task prompts, application, tests, and evidence pack.
- [x] Windows runnable ZIP built, independently verified from its extracted files, and published with its SHA-256 checksum.
- [x] GitHub Actions passed the build, browser and API suite, and Docker smoke check.
- [x] Deployed the Docker service to Render's free plan and verified the live site on 10 December 2026. The public checks covered health, React entry, HTTPS-only session cookies, OCR of the Riverbend sample, approval, CSV and FHIR R4 exports, and isolation from a second demo workspace. [Live demo](https://reportrelay.onrender.com/)
- [ ] Enter confirmed workshop attendance details and submit the official form as the participant.

## T15 browser-assisted HMIS entry

- Codex implemented the synthetic Manifest V3 prototype and reusable fill planner. The runtime-provided model identifier and reasoning effort were unavailable. The new-tab workflow was selected as the default because the vendor's framing and sign-in behavior are unverified.
- `node --test extension/result-fill.test.mjs` passed three tests covering exact matching, repeat fill, unapproved data, mismatches, duplicate mappings and conflicts.
- `node tools/smoke-hmis-extension.mjs` passed with Playwright Chromium. Switching orders during fetch and entering a conflicting value both blocked filling. Fetch filled approved values without persisting them. Explicit save survived reload, and a repeat fetch left matching fields unchanged. The fixture server supplied synthetic data.
- `npm run check`, `npm run build`, and the .NET Release build with warnings as errors passed. Playwright reported success for all eight existing workflow cases. T15 remains open for the ReportRelay launch and approved-result lookup, vendor field mapping, and sandbox save/reopen verification.

### T15 connected synthetic workflow

- Codex replaced the static approved-result fixture with a workspace-scoped ReportRelay response and added the opt-in **Open in HMIS demo** action. The demo uses the report UUID as its synthetic order ID and the same-origin session cookie for lookup. The runtime-provided model identifier and reasoning effort were unavailable.
- `node tools/smoke-hmis-extension.mjs` passed against the running opt-in ReportRelay server in Chromium. The test approved a synthetic report through the UI and verified draft rejection, workspace isolation, launch in a new tab, conflict handling, fill, explicit save, reload, and repeat fetch.
- TypeScript, Vite production build, .NET Release build with warnings as errors, and three fill planner tests passed. Vendor sandbox verification remains open.

- Added a built-in synthetic-page fetch action for the in-app browser. After reloading the open order, the in-app browser showed all six approved CBC values and prompted for review and save. TypeScript and Vite builds passed.

### T15 release verification

- The Docker build stage now includes the HMIS HTML entry point and its shared fill planner. CI runs the planner tests and checks that the release container serves the page while keeping HMIS result lookup disabled by default.
- The .NET Release build with warnings as errors, TypeScript check, Vite build, eight Playwright workflow checks, three fill planner tests, and the local extension smoke test passed. The smoke test verified workspace isolation, approval, new-tab launch, conflict handling, explicit save, and reopen.

### T15 vendor pilot planning

- Codex documented the implementation sequence for the verified order link, immutable fill job, Chrome adapter and DOM read-back, and staff-controlled Save. The plan uses the existing extension as the workstation runner and Playwright for automated verification. The [T15 plan](task_templates/T15-hmis-browser-entry.md) lists acceptance checks and vendor sandbox inputs. This planning update adds documentation only. Vendor sandbox verification remains open.
- `node --test extension/result-fill.test.mjs` passed all three existing planner tests during the documentation update.

### T15 synthetic job implementation

- Codex implemented the SQLite job and attempt migration, workspace-scoped claims and receipts, shared browser draft verification, and three new synthetic image fixtures for thyroid, lipids, and glucose/HbA1c. The runtime-provided model identifier and reasoning effort were unavailable.
- A Release build with warnings as errors, `npm run check`, `npm run build`, and all three planner tests passed. The Playwright suite passed all 11 workflow tests against an isolated Release server. The installed-extension smoke test also passed through conflict handling, draft verification, staff Save, and reopen.
- The HbA1c sample uses the printed label **Glycated hemoglobin** after OCR read the numeral in **HbA1c** as a letter. The tests assert the approved A1C value and FHIR entry count. The real-vendor adapter and sandbox checks remain open.
