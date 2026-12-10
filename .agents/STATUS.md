# STATUS

Written only by the Coordinator (agent teams). Read it first when a session starts.

| Feature | Stage | State | Branch | ADR | Updated |
|---|---|---|---|---|---|
| household-jarvis-devices | H-0..H-4c | done | smart-devices/* | specs/household-jarvis-devices-adr.md | 2026-11-19 |
| household-jarvis-devices | H-5 | done (PR #65) | | same | 2026-11-21 |
| household-jarvis-devices | H-6 | done (PR #64) | | same | 2026-11-19 |
| household-jarvis-devices | H-7 | done (PR #66) | | same | 2026-11-21 |
| household-jarvis-devices | H-8 | done (PR #67) | | same | 2026-11-21 |
| household-jarvis-devices | H-9 | done (PR #68) | feat/household-jarvis-devices-h9 | same | 2026-11-21 |
| harness | lean-v2 (agent hub, cheaper teams) | doing | harness/lean-v2 | | 2026-11-22 |
| household-planner | ADR (spec-debate) | done | | specs/household-planner-adr.md | 2026-11-22 |
| release-3.0 | ADR (spec-debate) | done | | specs/release-3.0-adr.md | 2026-11-25 |
| release-3.0 | Stage 0 | done (PR pending) | feat/release-3.0-stage-0 | specs/release-3.0-adr.md | 2026-11-25 |
| release-3.0 | Stage 1 | done (PR pending) | feat/release-3.0-stage-1 | specs/release-3.0-adr.md | 2026-11-26 |
| release-3.0 | Stage 2 | done (PR #74) | feat/release-3.0-stage-2 | specs/release-3.0-adr.md | 2026-11-26 |
| release-3.0 | Stage 3 | done (PR #75) | feat/release-3.0-stage-3 | specs/release-3.0-adr.md | 2026-11-26 |
| release-3.0 | Stage 4 | done (PR pending) | feat/release-3.0-stage-4 | specs/release-3.0-adr.md | 2026-11-26 |
| fix-3.0-post-release | ADR (spec-debate) | done | | specs/fix-3.0-post-release-adr.md | 2026-11-26 |
| fix-3.0-post-release | Stages 1-4 (HomeApps + Chat) | done (PR pending) | feat/fix-3.0-post-release | specs/fix-3.0-post-release-adr.md | 2026-11-26 |
| jarvis-desktop-rework | ADR (spec-debate) | done | | specs/jarvis-desktop-rework-adr.md (stages S1-S4 here, D1-D4 in ../HomeApps.Desktop) | 2026-11-27 |
| jarvis-desktop-rework | S2 | done | feat/jarvis-desktop-rework-s2 | specs/jarvis-desktop-rework-adr.md | 2026-11-27 |
| jarvis-desktop-rework | S1 | done | feat/jarvis-desktop-rework-s1 | specs/jarvis-desktop-rework-adr.md | 2026-11-27 |
| jarvis-desktop-rework | S3 | done (PR pending) | feat/jarvis-desktop-rework-s3 | specs/jarvis-desktop-rework-adr.md | 2026-11-28 |
| jarvis-desktop-rework | D3 | done (PR HomeApps.Desktop#3) | feat/jarvis-desktop-rework-d3 | same | 2026-11-28 |
| jarvis-desktop-rework | S5 | done (PR pending) | feat/jarvis-desktop-rework-s5 | specs/jarvis-desktop-rework-adr.md (D14) | 2026-11-28 |
| jarvis-desktop-rework | S4 | done (PR pending) | feat/jarvis-desktop-rework-s4 | specs/jarvis-desktop-rework-adr.md | 2026-11-28 |
| jarvis-desktop-rework | S6 (fix: repeated identical tool call) | done (PR pending) | fix/jarvis-duplicate-tool-calls | specs/jarvis-desktop-rework-adr.md (D16) | 2026-11-28 |
| devboard | 2.13 (JARVIS remembers confirmation; addon in ../HomeApps.DevBoard) | done (PR pending; review 2 rounds, DA approved; Docker API tests NOT RUN) | feat/devboard-preapproved-tools | specs/devboard-adr.md | 2026-11-29 |
| household-events | ADR (spec-debate) | done | | specs/household-events-adr.md (stages S1-S6; S6 also ../HomeApps.Chat) | 2026-12-02 |
| household-events | S1 | done (PR #89 merged; Docker tests NOT RUN; docs and retro after last stage) | feat/household-events-s1 | specs/household-events-adr.md | 2026-12-02 |
| household-events | S2 | done (PR pending; review 2 rounds, DA approved; Docker tests NOT RUN; docs and retro after last stage) | feat/household-events-s2 | specs/household-events-adr.md | 2026-12-04 |
| household-events | S3 | done (PR pending; review 3 rounds, DA approved after 1 fix; Docker API tests NOT RUN; docs and retro after last stage) | feat/household-events-s3 | specs/household-events-adr.md | 2026-12-04 |
| household-events | S4 | done (PR pending; review 2 rounds, DA approved; Docker tests NOT RUN; docs and retro after last stage) | feat/household-events-s4 | specs/household-events-adr.md | 2026-12-04 |
| household-events | S5 | done (PR pending; review 2 rounds, DA approved after 1 fix; Docker API tests NOT RUN; docs and retro after last stage) | feat/household-events-s5 | specs/household-events-adr.md | 2026-12-04 |
| household-events | S6 (HomeApps + HomeApps.Chat) | done (PR pending; review 1 round, DA approved after 1 fix; 6 Jarvis API tests fail also on master; docs done for S1-S6) | feat/household-events-s6 | specs/household-events-adr.md | 2026-12-04 |
| jarvis-model-per-scope | Stage 1 (domain, data, brain) | done (PR pending; review 2 rounds, DA approved; Docker live migration NOT RUN; docs and retro after last stage) | feat/jarvis-model-per-scope-s1 | specs/jarvis-model-per-scope-adr.md | 2026-12-07 |
| jarvis-model-per-scope | Stage 2 (scoped settings API, consent) | done (PR pending; review 2 rounds, DA approved; 38 baseline Api test failures (identical on master; first noted as 5); key-reuse test on POST test missing: no HTTP fake; docs and retro after last stage) | feat/jarvis-model-per-scope-s2 | specs/jarvis-model-per-scope-adr.md | 2026-12-07 |
| jarvis-model-per-scope | Stage 3 (/jarvis/model-link tunnel) | done (PR pending; review 2 rounds, DA approved; 38 baseline Api failures identical on master; consent_request householdName empty, no name source in Jarvis; docs and retro after last stage) | feat/jarvis-model-per-scope-s3 | specs/jarvis-model-per-scope-adr.md | 2026-12-07 |
| jarvis-model-per-scope | Stage 4 (Web UI) | done (PR pending; review 2 rounds, DA approved; 249 Vitest pass; api types hand-written in scopedModelApi.ts, run `npm run api:types` after merge; docs and retro after stage 5) | feat/jarvis-model-per-scope-s4 | specs/jarvis-model-per-scope-adr.md | 2026-12-08 |
| automations | AU-0 (graph v2 and lossless migration) | done (PR #106 merged; review 2 rounds, DA approved after 1 fix round; integration fixed migration Down; 4 baseline Jarvis.Api.Tests failures identical on master; 64 KB run-data cap deferred to AU-2; docs and retro after last stage) | feat/automations-au0 | specs/automation/automations-adr.md | 2026-12-08 |
| automations | AU-1 (manual and scheduled triggers) | done (PR #108 merged; review 2 rounds, DA approved after 1 fix round, integration ready with migration AddAutomationAuthorOnlyRun; 4 baseline Jarvis.Api.Tests failures; docs and retro after last stage) | feat/automations-au1 | specs/automation/automations-adr.md | 2026-12-10 |
| automations | AU-3 (schema discovery, HomeApps only) | done (PR #109 merged; review 2 rounds, DA approved on Claude; integration ready; 5 baseline test failures; AU-2 not done yet; plugin repos Todo/Chat/Notes wait for a kit package release; docs and retro after last stage) | feat/automations-au3 | specs/automation/automations-adr.md | 2026-12-10 |
| automations | AU-2 (expressions, node results, filter and output blocks) | done (PR #110 merged; review 2 rounds, DA approved after 1 fix round; no infra changes; AU-4 next; docs and retro after last stage) | feat/automations-au2 | specs/automation/automations-adr.md | 2026-12-10 |
| automations | AU-4 (node editor, phone card list, dry run) | done (PR #111 merged; review 2 rounds, DA approved; dry-run read tool calls stay in the audit log marked 'Próba'; no real-browser visual check; AU-5 next; docs and retro after last stage) | feat/automations-au4 | specs/automation/automations-adr.md | 2026-12-10 |
| automations | AU-5 (ask_jarvis block, daily limits) | done (PR #112 merged; review 2 rounds, DA approved; integration ready; 8B benchmark not run, 30 s / 50 / 20 provisional; 4 baseline test failures; AU-6 next; docs and retro after last stage) | feat/automations-au5 | specs/automation/automations-adr.md | 2026-12-10 |
| automations | AU-6 (scenes) | done (PR #113 merged; review 2 rounds, DA approved; no infra changes, no migration; 4 baseline Jarvis.Api.Tests failures; wire shapes to record in AU-7; AU-7 docs next; docs and retro after it) | feat/automations-au6 | specs/automation/automations-adr.md | 2026-12-10 |
| automations | AU-7 (user and developer guides) | done (PR #114 open; docs only; review 2 rounds, DA approved; 30 s / 50 / 20 still provisional; plugin repos still wait for the kit release) | feat/automations-au7 | specs/automation/automations-adr.md | 2026-12-10 |

## Decisions
- 2026-11-21 (owner): agy roles run directly from the Coordinator, never through a Claude subagent. Devil's Advocate on agy uses `gemini-4-argon-<effort>`.
- 2026-11-21 (owner): retro once per feature; one documenter after all stages; reviewer round 1 exhaustive; Devil's Advocate reads `diff.stat` and opens the patch only for blockers.
- 2026-11-22 (owner): household-planner Q1-Q4 per recommendation (A): Guest gets push; both recurrence modes; one overdue recurring task; imported calendars stored in full and masked as "busy".
- 2026-11-25 (owner): release-3.0: okno /v1 = cały cykl 3.x; historia usuniętego urządzenia zostaje do końca retencji; strefa domu z konta właściciela (nullable, efektywna = dom ?? właściciel ?? Europe/Warsaw).
- 2026-11-26 (owner): release-3.0 Stage 1 includes the web UI; 2.11 zone propagation (JARVIS prompt, HomeMixContext, plugin header) deferred until its contract is defined.
- 2026-11-26 (owner): release-3.0 Stage 3: raise HomeMix board MaxWidth 3 -> 8 so the editor's widths 1-8 can be saved.
- 2026-11-26 (owner): fix-3.0-post-release: nowy dodatek nie dodaje się sam na zapisaną tablicę (admin dodaje z palety); odinstalowany dodatek znika z siatki.
- 2026-12-02 (owner): household-events: górny limit historii zdarzeń domu edytowalny także w panelu admina (Owner serwera); automatyzacja Membera "dla siebie" działa od razu; webhook jako akcja dla Admina i Membera (Member tylko "dla siebie"); jeden przełącznik zgody na zdarzenia lokalizacji.

- 2026-11-29 (owner): devboard: no HomeMix core changes (GitHub refresh and push only from the open board; authorName from settings); tool `summary` ships as `devboard_overview`.
- 2026-12-02 (owner): household-events S1: add new DeviceRemoved (Devices) and InviteCreated (Households) messages. S2 must use the real route /admin/households/v1/settings (ADR path is wrong).

- 2026-12-08 (owner): automations AU-0: a branchless condition that says no records a Skipped run only for a type mismatch (number vs text), not for a missing field.
- 2026-12-10 (owner): automations AU-1: without admin approval or with "my account" tools only the author runs an automation; only Admin+ sets "for guests" / "only admins run"; connected apps may call automations_run but the household read-only ceiling blocks them.
- 2026-12-10 (owner): automations: build AU-2 before AU-4, as two separate PRs.

## Blockers
- Argon quality as a gate, Haiku as developer and agy token measurement are not measured yet (pilots).
- 2026-11-27 (owner): jarvis-desktop-rework Q1-Q4 per recommendation (A): pending setting waits indefinitely; server turn lease for multi-PC; full PC tool parity on macOS and Windows; history view-only.
