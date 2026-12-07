# ADR: Automations & Scenes 2.0 — Node Editor, New Triggers, Data Flow & Jarvis Nodes

Spec: [specs/automation/automations.md](automation/automations.md) · Plan: [specs/automation/automations-plan.md](automation/automations-plan.md) · Builds on: [specs/household-events-adr.md](household-events-adr.md) · Date: 2026-12-07 · Status: accepted

Target repo: `/Users/adrianczubaty/Documents/RiderProjects/HomeApps` (plus sibling plugin repos `../HomeApps.Todo`, `../HomeApps.Chat`, `../HomeApps.Notes` in Stage AU-3).

---

## 1. Owner-level Business Questions (Resolved & Open)

Owner decisions **A1–A16** from [automations-plan.md](automation/automations-plan.md) §13 are **resolved** and binding (Scene = composition of manual automations; 1 trigger per automation; tree graph without loops or `for-each`; expression whitelist without arbitrary code; `outputSchema` + read-only sample; Member manual run with per-automation `adminOnlyRun` option; Jarvis node read-only by default with author-selected mutating tools = consent; 5 min min schedule interval; household/account IANA timezone; BFS level-order execution; dry-run skips mutating actions; Vue Flow MIT allowed; 50 runs / 7 days retention; no nested scenes; phone vertical card-list editor).

Owner answers (2026-12-07):

| # | Question | Answer | Effect |
|---|---|---|---|
| **Q1** | Limits and timeout of the `ask_jarvis` node | Already decided by A8: start at 50 calls/day per household and 20 per account, step timeout set by measurement on the server 8B in AU-5; limits editable by the server Owner | Provisional step timeout 30 s, configurable; calibrated in AU-5 |
| **Q2** | `ask_jarvis` vs unbuilt `jarvis-model-per-scope` | **Wait for `jarvis-model-per-scope`** (owner, not the recommended interim) | **AU-5 is blocked until `jarvis-model-per-scope` is implemented and merged**; no interim `ILlmConnection` path. AU-0..AU-4, AU-6 and AU-7 do not depend on it (AU-6 scenes ship without the Jarvis block; AU-7 docs cover `ask_jarvis` after AU-5). |



## 2. Decisions Made

| # | Decision | Reason |
|---|---|---|
| **D1** | **Extend `Jarvis` (`Automation`, `AutomationRun`, `AutomationExecutor`), no new microservice.** Scenes are `Automation` rows with `Kind = AutomationKind.Scene`. | `Jarvis` already owns `Automations`, `AutomationRuns`, `McpGateway`, `GatewayToolExecutor`, `HouseholdsCeilings`, and `ToolCalls` (`src/Jarvis/`). Reusing the aggregate keeps E9/E11/E12 permissions, approval workflow, and `ToolCalls` attribution intact. |
| **D2** | **Zero new NuGet packages; one allowed npm family: `@vue-flow/core` (+ `@vue-flow/background`, `@vue-flow/controls`, `@vue-flow/minimap`, MIT).** | Approved by owner (**A13**). Backend uses existing `System.Text.Json`, `TimeProvider`, `MediatR`, `EF Core`, `MassTransit`, `ModelContextProtocol.AspNetCore`. |
| **D3** | **Graph v2 (`GraphJson` + `GraphVersion = 2`) with lossless v1→v2 data migration.** | Migrating existing linear flows (`TriggerJson`, `ConditionJson`, `ActionsJson`) to `trigger → condition → then/else` nodes preserves `ConfirmedActionsHash` **only** where `ConfirmedActionsHash IS NOT NULL` and matches `FlowDefinition.Hash(ActionsJson)`, preventing accidental auto-confirmation of unconfirmed flows (`2.4`). |
| **D4** | **Tree-only DAG & deterministic BFS level-order execution (`A3`, `A11`).** | Enforced at save: 1 trigger (automation) or ≥ 1 trigger (scene), `inDegree <= 1` for every non-trigger node, acyclic, `<= 30` nodes, `<= 32 KB` JSON. Execution runs level-by-level (`depth = 0, 1, ...`), sorting siblings by `(Position.Y, Id)` with no async concurrency. Branch error marks `AutomationRunStatus.PartialFailure` if another branch succeeded (`2.3`), stopping only the failed branch. |
| **D5** | **Custom zero-eval expression parser (`{{ path \| fn arg }}`, `A4`).** | Supports `trigger.*`, `input.*`, `nodes.<id>.*`, `now`, `household.name`, `me.name`, list indexing (`items[0]`, `items[-1]`), and whitelisted pipe functions only. Single-expression argument (`"{{trigger.data.temperature}}"`) preserves JSON type; embedded expression yields string. Missing field without `default` fails the step (`2.24`). |
| **D6** | **Unified schema discovery (`outputSchema` + `structuredContent` + persisted `Fetch sample`).** | `ToolResult` (`src/BuildingBlocks/HomeApps.BuildingBlocks.Mcp/ToolResult.cs`) gains `Structured(...)` returning `CallToolResult.StructuredContent` alongside text `Content`; `Devices`, `HomeMix`, and plugins declare `outputSchema` (depth ≤ 3). `POST /jarvis/api/v1/automations/catalog/sample` executes read-only tools with the **editor's** `ICurrentUser.RequiredUserId` (`2.31`), discards raw data immediately, and persists schema-only metadata in `homeapps_jarvis.CatalogSamples` keyed by `(Scope, HouseholdId, ToolName, SourceVersion)` (`2.27`). |
| **D7** | **`Ask Jarvis` (`ask_jarvis`) node governance (`2.16–2.18`, `2.29`, `A7`, `A8`).** | Resolves LLM via `IScopedLlmConnection` (hard prerequisite: `jarvis-model-per-scope`, owner decision Q2, no interim path) once it lands (honoring "tylko model domu i serwera"). `AutomationBrainRunner` executes tools via `IAutomationTools` / `ActionExecutor` rules (`HouseholdCeiling.AllowsForAutomation`, `AllowedTools[]` consent hash, `IsSelfOnly` / `IsOwnAccountTool` guards, no interactive confirmation, `automations_run` blocked). Daily counters + `EstimatedCostUsd` (`JarvisAutomationUsages`) checked against `JarvisLlmSettings.DailyBudgetUsd` (for server model) fail with non-disabling `429 jarvis.jarvis_daily_limit` (`2.18`). |
| **D8** | **Manual & Scene execution (`2.5–2.8`, `2.39–2.43`).** | `POST /jarvis/api/v1/automations/{id}/run` and MCP tool `automations_run` validate `AllowMembersToRun` / `AllowGuests`, validate ≤ 5 typed `InputParameters`, and run synchronously outside long-lived DB transactions within `60 s` (automation) / `120 s` (scene). Scenes run own flow nodes with caller/owner rights, while each `automation_call` node executes the target manual automation with **that automation's** `EffectiveUserId` and approvals (`2.40`). |
| **D9** | **Scheduled trigger (`2.10–2.12`, `A9`, `A10`).** | Three modes (`daily`, `weekly`, `interval >= 5 min`); `NextRunAt` (UTC `timestamptz`) indexed on `Automations` and recomputed on save, enable/approval, `HouseholdTimeZoneChanged` / `UserProfileUpdated`, and after each run. `ScheduledAutomationWorker` polls every `30 s`, executes only the single latest missed slot `< 15 min` old (`2.11`), deduplicates via deterministic `TriggerEventId` (`(AutomationId, SlotUtc)`), and spreads within-minute starts by `AutomationId` hash. |
| **D10** | **Dry-run ("Próba", `2.35`, `A12`), step history & retention (`2.36–2.37`, `A14`).** | `POST /jarvis/api/v1/automations/dry-run` evaluates saved or unsaved graphs using **strictly `ICurrentUser.RequiredUserId`** (`2.31`) for read-only tools and `ask_jarvis` (applying throttle + `JarvisAutomationUsage` accounting), returning `SkippedDryRun` for mutating steps. `AutomationRun.StepsJson` stores `{ nodeId, status, durationMs, summary (<= 1 KB), error? }`, capturing type-mismatch reasons when numeric `condition` evaluates `"nie"` (`2.13`), with `summary` redacted when `!canEdit` (`2.36`). Retention prunes runs only when both `StartedAt < now - 7 days` **and** per-automation rank `> 50` (`2.36`). |
| **D11** | **Optimistic concurrency on editor save (`§4`).** | `PUT /jarvis/api/v1/automations/{id}` accepts `expectedUpdatedAt?` and checks `Automation.ChangedSince(expectedUpdatedAt)` (`Stamp(seen) < Stamp(UpdatedAt)`), returning `409 concurrency.conflict` on stale tabs (`Automation.cs:138-140`). |
| **D12** | **Dual-mode Vue editor on one graph model (`A13`, `A16`).** | Desktop (`>= 768px`) renders `@vue-flow/core` (`FlowCanvas.vue`) with left palette, center canvas + minimap + zoom, right inspector + `Dane` tree. Phone (`< 768px`) renders `MobileFlowList.vue` (indented vertical cards, `+ Dodaj krok`, full-screen `NodeSettingsDrawer.vue`, read-only canvas preview modal). Both mutate the same `AutomationGraph` state. |

---

## 3. Contract and Data Model

### Owner & Participating Components

- **`Jarvis` (`src/Jarvis/`)** — **Owner**: `Automation` (v2 graph + `Kind` + `NextRunAt` + `AllowMembersToRun` + `AllowGuests`), `AutomationRun` (`StepsJson`, `OutputsJson`, `ParentRunId`, `TriggeredByUserId`, `TriggeredVia`), `CatalogSample`, `JarvisAutomationUsage`, `JarvisLlmSettings.DailyBudgetUsd`, expression engine, BFS `GraphExecutor` (outside `TransactionBehavior` for external I/O), `ScheduledAutomationWorker`, `automations_run` MCP tool, and `/jarvis/api/v1/automations*` endpoints.
- **`BuildingBlocks` (`src/BuildingBlocks/`)**:
  - `HomeApps.BuildingBlocks.Domain/Errors/AppError.cs`: add `ErrorKind.TooManyRequests` (`429`) and `ErrorKind.BadGateway` (`502`).
  - `HomeApps.BuildingBlocks.Api/Results/ResultHttpMapper.cs`: map `TooManyRequests` → `429`, `BadGateway` → `502`.
  - `HomeApps.BuildingBlocks.Mcp/ToolResult.cs`: add `Structured(...)` (`CallToolResult.StructuredContent`) and `Title(...)` cases for `TooManyRequests` / `BadGateway`.
  - `HomeApps.Plugins*`: extend plugin manifest/event schema kit for `outputSchema` and nested `events.publishes[].data` (depth ≤ 3).
- **`Devices` (`src/Devices/`)**: `DeviceToolsServer.cs` (`outputSchema` + `structuredContent`) and `DeviceDescriptionView.cs` (`/internal/v1/households/{id}/devices`, nested `array`/`object` fields up to depth 3).
- **`HomeMix` (`src/HomeMix/`)**: `EventsReader.cs` & `ToolsReader.cs` (nested `array`/`object` depth ≤ 3; `tools[].output` → MCP `outputSchema`), `ToolRunner.cs` (`structuredContent`), `GetEventCatalogHandler.cs` (propagate `sourceVersion` + nested fields).
- **`Households` (`src/Households/`)**: Already publishes `HomeApps.Contracts.Households.HouseholdTimeZoneChanged(Guid HouseholdId, string TimeZone)` (`HouseholdEvents.cs:11`); `Jarvis` consumes it in `AutomationAccessConsumer.cs`.
- **`Web` (`src/Web/`)**: `@vue-flow/*`, `src/features/automations/`, `src/features/households/pages/HouseholdPage.vue` (Guest access to `household-automations`), `src/shared/i18n/pl.json`.
- **Sibling Plugin Repos (`../HomeApps.Todo`, `../HomeApps.Chat`, `../HomeApps.Notes`)**: Declare `outputSchema` + `structuredContent` on plugin MCP tools and nested event schemas in AU-3. (`Pogoda` and `Pomodoro` are HomeMix add-ons packaged via `.homemix` manifests, covered by `HomeMix` `outputSchema` and `events.publishes` support in AU-3).

### Implementation Stages (`AU-0` .. `AU-7`, Parallel vs Sequential)

| Stage | Scope & Acceptance Criteria | Mode & Dependencies | Target Repo(s) |
|---|---|---|---|
| **AU-0** | **Graph v2 & Lossless Migration** (`2.1–2.4`, `2.33–2.34`, `2.36`, `2.38`): `GraphJson` + `GraphVersion = 2` on `Automation`; v1→v2 migration preserving `ConfirmedActionsHash` only when non-null & matching `FlowDefinition.Hash(ActionsJson)`; `AutomationRun.StepsJson` (≤ 1 KB/step, incl. `condition` type-mismatch reason) + `PartialFailure`; BFS `GraphExecutor` (external I/O outside DB transaction); tree/cycle/size validator with per-node `nodeId` errors; `Automation.ChangedSince(expectedUpdatedAt)` → `409`; `RecordBusEventCommand` (`automation.run.completed` / `automation.run.failed`) + catalog triggers; update all v1 call-sites (`AutomationSummary`, `DisableAutomationsHandler`, `ForgetUserHandler`, `AutomationView`, `ToggleAutomationHandler`, `DecideApprovalHandler`, `FlowEditor.vue`). | **Sequential** (foundational) | `HomeApps` |
| **AU-1** | **Manual & Scheduled Triggers** (`2.5–2.12`, `2.32`, `A6`, `A9`, `A10`): `manual` trigger (≤ 5 `InputParameter`s, `allowMembersToRun`, `allowGuests`), `POST /automations/{id}/run`, `automations_run` MCP tool (blocked for `automation:*`/`scene:*` actors); `ListAutomationsHandler`, `ListRunsHandler`, `AutomationAccess`, and `HouseholdPage.vue` Member/Guest visibility; `schedule` trigger (`daily`/`weekly`/`interval >= 5m`), `NextRunAt` + DST + `ScheduledAutomationWorker` (15 min catch-up, deterministic `TriggerEventId`), `IConsumer<HouseholdTimeZoneChanged>`. | **Sequential** after AU-0 | `HomeApps` |
| **AU-2** | **Expressions, Node Outputs & `Filter` / `Output` Nodes** (`2.13–2.15`, `2.19–2.25`, `A4`): `{{ path \| fn arg }}` parser & evaluator, `nodes.<id>.result` in 64 KB run context, `filter` node (≤ 500 in, ≤ 100 out, never blocks), `output` node, `condition` extended operators (`startsWith`, `isEmpty`, `inList`). | **Sequential** after AU-1 | `HomeApps` |
| **AU-3** | **Schema Discovery Index & `outputSchema`** (`2.26–2.28`, `A5`): `ErrorKind` + `ResultHttpMapper` (`429`/`502`), `ToolResult.Structured`; nested `array`/`object` (depth ≤ 3) + `sourceVersion` in `Devices` (`DeviceDescriptionView`), `HomeMix` (`EventsReader`, `ToolsReader`, `ToolRunner`, `GetEventCatalogHandler`), `PluginEventTranslation`, `HomeMixCatalogClient`, and `HomeApps.Plugins*`; `POST /automations/catalog/sample` + `CatalogSamples`; `warnings[]` computed from 5-min scoped `IMemoryCache` catalog (no N+1). | **Parallel** with AU-2 (after AU-0); plugin repos in **parallel** branches | `HomeApps` + `../HomeApps.{Todo,Chat,Notes}` |
| **AU-4** | **Node Editor (Vue Flow) & Phone Card List** (`2.35`, `2.37`, `§3`, `A13`, `A16`): Install `@vue-flow/*`; `FlowCanvas.vue`, `NodeInspector.vue`, `DataTreePicker.vue`; `POST /automations/dry-run` (`ICurrentUser.RequiredUserId`) + canvas overlay; `MobileFlowList.vue` + `NodeSettingsDrawer.vue`; starter templates. | **Parallel** with AU-2/AU-3 once AU-0 & AU-3 DTOs are frozen | `HomeApps` |
| **AU-5** | **`Ask Jarvis` Node & 8B Calibration** (`2.16–2.18`, `A7`, `A8`): `ask_jarvis` in `GraphExecutor` via `AutomationBrainRunner` (`IScopedLlmConnection` (hard prerequisite: `jarvis-model-per-scope`; no interim path) when `jarvis-model-per-scope` lands; `AllowsForAutomation`, `AllowedTools` consent hash, `IsSelfOnly`/`IsOwnAccountTool`, no interactive confirmation, no `automations_run`); `JarvisAutomationUsage` + `JarvisLlmSettings.DailyBudgetUsd` (`50`/`20` daily caps, applied to runs & dry-runs); **8B local benchmark**. | **Sequential** after AU-2 & AU-3 | `HomeApps` |
| **AU-6** | **Scenes** (`2.39–2.43`, `A1`, `A15`): `AutomationKind.Scene`, multi-trigger scenes, `automation_call` node (runtime `Kind == Automation` guard before child `_gates`, preserves child `EffectiveUserId` & approvals, scene-child param drift `warnings[]`), `ParentRunId` linking & two-level run history UI, `Sceny` tab. | **Sequential** after AU-1, AU-2, AU-4 | `HomeApps` |
| **AU-7** | **Documentation** (`§10`, `AU-7`): User guide and developer guide (`outputSchema`, `HomeApps + n8n`) in `docs/`. | **Sequential** after AU-6 | `HomeApps` |

### Endpoints, MCP Tools & Contracts

All HTTP endpoints sit under `/jarvis/api/v1/automations` with `.RequireFirstParty()` (`aud == JwtOptions.Audience`), extending `AutomationEndpoints.cs:22`.

| Method | Route | Caller | Request / Params | Response | Error Codes (`status`) |
|---|---|---|---|---|---|
| `GET` | `/jarvis/api/v1/automations/catalog` | Member+ / User | `?householdId=&kind=automation\|scene` | `200 AutomationCatalogView` (nested `EventField[]`, `sourceVersion`, `outputSchema`, `sampleSchema?`, `callableAutomations?`) | `403 jarvis.forbidden`, `404 households.not_found` |
| `POST` | `/jarvis/api/v1/automations/catalog/sample` | Member+ / User (`ICurrentUser.RequiredUserId`) | `{ householdId?: guid, tool: string, args?: object }` | `200 SampleSchemaView { tool, sourceVersion, outputSchema }` | `400 jarvis.sample_mutating_forbidden`, `403 jarvis.forbidden`, `404 jarvis.tool_not_found`, `502 jarvis.tool_unreachable` |
| `GET` | `/jarvis/api/v1/automations` | Member+ / User / Guest (`allowGuests` manual items only for Guest; Members see own + runnable household manual items) | `?householdId=&kind=automation\|scene` | `200 AutomationView[]` (incl. `kind`, `graph`, `warnings[]`, `canRun`, `canEdit`, `allowMembersToRun`, `allowGuests`) | `403 jarvis.forbidden`, `404 households.not_found` |
| `POST` | `/jarvis/api/v1/automations` | Member+ / User (Guest: 403) | `SaveAutomationRequest` (v2 `graph`, `kind`, `allowMembersToRun`, `allowGuests`, `confirmActions`) | `201 AutomationView` | `400 jarvis.invalid_automation` (`errors[]` with `nodeId`), `400 jarvis.action_never_allowed`, `403 jarvis.forbidden`, `409 jarvis.confirmation_required` |
| `PUT` | `/jarvis/api/v1/automations/{id}` | Author / Admin+ | `SaveAutomationRequest` (`+ expectedUpdatedAt?`) | `200 AutomationView` | `400 jarvis.invalid_automation` (`errors[]` with `nodeId`), `403 jarvis.forbidden`, `404 jarvis.automation_not_found`, `409 jarvis.confirmation_required`, `409 concurrency.conflict` |
| `POST` | `/jarvis/api/v1/automations/{id}/run` | Permitted User (Member/Admin/Guest per `2.8`) | `{ inputs?: Record<string, unknown> }` | `200 AutomationRunResultView { runId, status, outputs, steps, error? }` | `400 jarvis.invalid_inputs`, `403 jarvis.forbidden`, `404 jarvis.automation_not_found`, `409 jarvis.automation_disabled`, `429 jarvis.rate_limited`, `429 jarvis.jarvis_daily_limit` |
| `POST` | `/jarvis/api/v1/automations/dry-run` | Author / Admin+ (`ICurrentUser.RequiredUserId`) | `{ automationId?: guid, householdId?: guid, scope, kind, graph, sampleEventId?: guid, inputs?: object }` | `200 AutomationRunResultView` (mutating steps `SkippedDryRun`) | `400 jarvis.invalid_automation`, `403 jarvis.forbidden`, `429 jarvis.rate_limited`, `429 jarvis.jarvis_daily_limit` |
| `GET` | `/jarvis/api/v1/automations/{id}/runs` | Viewer (`canEdit` or runnable Member; Guest: 403) | `?limit=50` | `200 AutomationRunView[]` (`steps[].summary` omitted when `!canEdit`) | `403 jarvis.forbidden`, `404 jarvis.automation_not_found` |

**MCP Gateway Tool (`McpGateway.cs`)**:
- `automations_run`: `{ automationId?: guid, name?: string, householdId?: guid, inputs?: object }` — runs a manual automation or scene **on behalf of `caller.UserId`**, returning structured `outputs` + `status` or denial reason (`2.7`, `2.8`). Blocked whenever `Caller` carries an `automation:*` or `scene:*` actor claim (`2.41`), and excluded from `AutomationBrainRunner`'s tool list.

**Integration & Bus Events**:
- **Reuse existing `HomeApps.Contracts.Households.HouseholdTimeZoneChanged(Guid HouseholdId, string TimeZone)`** (`HouseholdEvents.cs:11`): add `IConsumer<HouseholdTimeZoneChanged>` to `AutomationAccessConsumer.cs` to recalculate `NextRunAt` for scheduled automations in that household.
- **Emit run bus events (`2.38`)**: `RunAutomationHandler` and `RunManualHandler` dispatch `RecordBusEventCommand` on completion (`automation.run.completed` / `automation.run.failed`, with `CorrelationAutomationId = automation.Id`, `CorrelationDepth = signal.Depth + 1`, and `partial = true` in `DataJson` for `PartialFailure`), registered as triggers in `GetCatalogHandler.cs`.

### Data Model & Migrations (`Jarvis`, `homeapps_jarvis`)

1. **Migration `AddAutomationGraphV2` (AU-0)**:
   - `Automations`: add `Kind (string 16, default "Automation")`, `GraphVersion (int, default 2)`, `GraphJson (jsonb)`, `AllowMembersToRun (bool, default true)`, `AllowGuests (bool, default false)`, `NextRunAt (timestamptz?)`. Make `TriggerJson`, `ActionsJson` nullable during transition. Add filtered index `IX_Automations_NextRunAt` (`WHERE "Enabled" = true AND "NextRunAt" IS NOT NULL`).
   - Data migration converts every `GraphVersion = 1` row into `GraphJson` (`trigger → condition? → then/else`), recomputing `ConfirmedActionsHash` canonically **only** where `ConfirmedActionsHash IS NOT NULL` and equals `FlowDefinition.Hash(ActionsJson)`.
   - `AutomationRuns`: add `StepsJson (jsonb?)`, `OutputsJson (jsonb?)`, `ParentRunId (Guid? FK self-reference, OnDelete SetNull)`, `TriggeredByUserId (Guid?)`, `TriggeredVia (string? 16)`. Extend `AutomationRunStatus` with `PartialFailure`. Filtered index on `(ParentRunId)`.
2. **Migration `AddCatalogSamplesAndJarvisUsage` (AU-3 / AU-5)**:
   - `CatalogSamples`: `Id (Guid PK)`, `Scope (string 16)`, `HouseholdId (Guid?)`, `ToolName (string 128)`, `SourceVersion (string 64)`, `OutputSchemaJson (jsonb)`, `SampledAt (timestamptz)`. Unique index `(Scope, HouseholdId, ToolName)`.
   - `JarvisAutomationUsages`: `Scope (string 16)`, `ScopeId (Guid)`, `DateUtc (date)`, `Count (int)`, `EstimatedCostUsd (decimal(10,4))`. Composite PK `(Scope, ScopeId, DateUtc)`.
   - `JarvisLlmSettings`: add nullable `DailyBudgetUsd (decimal(10,4)?)` for server-model daily spend cap.

### UI States & UX (`src/Web/src/features/automations/`)

- **List (`AutomationsPage.vue` + `HouseholdPage.vue`)**: `HouseholdPage.vue` allows `Guest` on `household-automations` and shows the `Automations` tab; `AutomationsPage.vue` renders `Automations` and `Scenes` tabs, `Wykonaj` button, `warnings[]` badge, and starter templates. `Guest` calls `list()` only, sees only `allowGuests` manual cards with `Wykonaj`, and has `Nowa`, `ToggleSwitch`, `Edytuj`, `Historia`, `Usuń`, and `memberHint` hidden (`2.32`).
- **Desktop Editor (`>= 768px`, `FlowCanvas.vue`)** & **Phone Editor (`< 768px`, `MobileFlowList.vue`)**: Full-viewport `<Dialog>` with dirty-state close confirmation and `409 concurrency.conflict` reload banner; left palette / `Dane` tree / inspector / `Próba` (`POST /automations/dry-run`) / `Wykonaj naprawdę`; `RunHistoryDialog.vue` shows `PartialFailure`, expandable `steps` (`summary` hidden when `!canEdit`), `ParentRunId` navigation, and `Pokaż na kanwie`.

---

## 4. Developer Implementation Blueprint

### (1) Exact Files to Create / Modify (One Top-Level Type Per File)

- **`src/BuildingBlocks/`**:
  - `[MODIFY]` `HomeApps.BuildingBlocks.Domain/Errors/AppError.cs:6-25` — add `TooManyRequests` (`429`), `BadGateway` (`502`).
  - `[MODIFY]` `HomeApps.BuildingBlocks.Api/Results/ResultHttpMapper.cs:86-94` — map `TooManyRequests` → `429`, `BadGateway` → `502`.
  - `[MODIFY]` `HomeApps.BuildingBlocks.Mcp/ToolResult.cs:15-65` — add `Structured(...)` (`CallToolResult.StructuredContent`) and `Title(...)` for `429`/`502`.
  - `[MODIFY]` `HomeApps.Plugins*` — extend plugin manifest/event schema kit for `outputSchema` and nested `events.publishes[].data` (depth ≤ 3).
- **`src/Devices/`**:
  - `[MODIFY]` `Devices.Api/Mcp/DeviceToolsServer.cs:31-43,68-74` — `Tool.OutputSchema` + `ToolResult.Structured(...)`.
  - `[MODIFY]` `Devices.Application/Common/DeviceDescriptionView.cs:41-43` — preserve nested `array`/`object` properties (depth ≤ 3) in `/internal/v1/households/{id}/devices`.
- **`src/HomeMix/`**:
  - `[MODIFY]` `HomeMix.Domain/Manifests/EventsReader.cs:115-126` & `ToolsReader.cs:16-20` — allow nested `array`/`object` (depth ≤ 3) in `events.publishes[].data`; parse `tools[].output`.
  - `[MODIFY]` `HomeMix.Api/Mcp/ToolRunner.cs:45-92` — expose `OutputSchema` and return `StructuredContent`.
  - `[MODIFY]` `HomeMix.Application/Events/GetEventCatalog/GetEventCatalogHandler.cs:38-43` — propagate nested fields and `sourceVersion` (`package.Manifest.Version`).
- **`src/Jarvis/`**:
  - `[NEW]` `Jarvis.Domain/Automations/AutomationKind.cs`
  - `[NEW]` `Jarvis.Domain/Automations/AutomationGraph.cs`
  - `[NEW]` `Jarvis.Domain/Automations/GraphNode.cs`
  - `[NEW]` `Jarvis.Domain/Automations/GraphEdge.cs`
  - `[NEW]` `Jarvis.Domain/Automations/ManualInputParam.cs`
  - `[NEW]` `Jarvis.Domain/Automations/ScheduleConfig.cs`
  - `[NEW]` `Jarvis.Domain/Automations/RunStepRecord.cs`
  - `[NEW]` `Jarvis.Domain/Automations/ExpressionParser.cs`
  - `[NEW]` `Jarvis.Domain/Automations/ExpressionEvaluator.cs`
  - `[NEW]` `Jarvis.Domain/Automations/GraphValidator.cs`
  - `[NEW]` `Jarvis.Domain/Automations/CatalogSample.cs`
  - `[NEW]` `Jarvis.Domain/Automations/JarvisAutomationUsage.cs`
  - `[MODIFY]` `Jarvis.Domain/Settings/JarvisLlmSettings.cs:7-29` — add nullable `DailyBudgetUsd`.
  - `[MODIFY]` `Jarvis.Domain/Automations/Automation.cs:10-204` — add `Kind`, `GraphVersion`, `GraphJson`, `AllowMembersToRun`, `AllowGuests`, `NextRunAt`, `DefineGraph(...)`, `ComputeNextRunAt(...)`.
  - `[MODIFY]` `Jarvis.Domain/Automations/AutomationRun.cs:4-40` — add `StepsJson`, `OutputsJson`, `ParentRunId`, `TriggeredByUserId`, `TriggeredVia`; add `PartialFailure` to `AutomationRunStatus`.
  - `[MODIFY]` `Jarvis.Domain/Automations/AutomationErrors.cs:6-19` — add `InvalidInputs`, `AutomationDisabled`, `RateLimited` (`TooManyRequests`), `SampleMutatingForbidden`, `ToolUnreachable` (`BadGateway`), `JarvisDailyLimit` (`TooManyRequests`), `ConcurrencyConflict` (`Conflict`).
  - `[NEW]` `Jarvis.Application/Automations/RunManual/` (`RunManualCommand.cs`, `RunManualValidator.cs`, `RunManualHandler.cs`)
  - `[NEW]` `Jarvis.Application/Automations/DryRun/` (`DryRunCommand.cs`, `DryRunValidator.cs`, `DryRunHandler.cs`)
  - `[NEW]` `Jarvis.Application/Automations/SampleTool/` (`SampleToolCommand.cs`, `SampleToolValidator.cs`, `SampleToolHandler.cs`)
  - `[NEW]` `Jarvis.Application/Automations/EvaluateGraph/` (`GraphExecutor.cs`, `NodeExecutionResult.cs`)
  - `[NEW]` `Jarvis.Application/Abstractions/ICatalogSampleRepository.cs`
  - `[NEW]` `Jarvis.Application/Abstractions/IAutomationJarvisUsageRepository.cs`
  - `[NEW]` `Jarvis.Application/Abstractions/IAutomationBrainRunner.cs`
  - `[MODIFY]` `Jarvis.Application/Abstractions/IAutomationRepository.cs:5-43` — add `ListDueScheduledAsync(...)`, `DeleteExcessRunsAsync(...)`, `ListAllowGuestsManualAsync(...)`.
  - `[MODIFY]` `Jarvis.Application/Events/PluginEventTranslation.cs:83-86` — preserve nested/non-GUID plugin event fields (depth ≤ 3).
  - `[MODIFY]` `Jarvis.Application/Automations/AutomationAccess.cs:12-43` — add `ViewAsync` / `MemberOrGuestAsync` for Guest/Member visibility.
  - `[MODIFY]` `Jarvis.Application/Automations/ListAutomations/ListAutomationsHandler.cs:12-37` — return `allowGuests` manual items to `Guest`, runnable household manual items to `Member`, and compute `warnings[]` from 5-min cached catalog + scene child params.
  - `[MODIFY]` `Jarvis.Application/Automations/ListRuns/ListRunsHandler.cs:10-20` — allow `ViewAsync` (forbid `Guest`), redact `steps[].summary` when `!canEdit`.
  - `[MODIFY]` `Jarvis.Application/Automations/AutomationView.cs:5-20` — v2 `Kind`, `Graph`, `Warnings`, `CanRun`, `CanEdit`, `AllowMembersToRun`, `AllowGuests`.
  - `[MODIFY]` `Jarvis.Application/Automations/AutomationSummary.cs:16-40` — format v2 `Graph` (including `ask_jarvis.allowedTools` and `automation_call`).
  - `[MODIFY]` `Jarvis.Application/Automations/DisableAutomations/DisableAutomationsHandler.cs:26-50` — inspect v2 `Graph`, `ask_jarvis.allowedTools`, and deleted child automations in Scenes.
  - `[MODIFY]` `Jarvis.Application/Accounts/ForgetUser/ForgetUserHandler.cs:18-29` — scrub `AutomationRuns.TriggeredByUserId` and `JarvisAutomationUsages` user rows.
  - `[MODIFY]` `Jarvis.Application/Automations/ToggleAutomation/` & `DecideApproval/DecideApprovalHandler.cs:40-48` — recompute `NextRunAt` when enabling/approving scheduled items.
  - `[MODIFY]` `Jarvis.Application/Automations/GetCatalog/GetCatalogHandler.cs:9-107` — nested `EventField` (depth ≤ 3), `sourceVersion`, `OutputSchema`, `SampleSchema`, `CallableAutomations`, `automation.run.completed`/`failed` triggers.
  - `[MODIFY]` `Jarvis.Application/Automations/SaveAutomation/SaveAutomationHandler.cs:12-154` — validate `AutomationGraph` (returning `nodeId` on `ValidationErrors`), `ask_jarvis.allowedTools` hash + `IsSelfOnly`/`IsOwnAccountTool`, `schedule` `NextRunAt`, `scene` no-nesting, `Automation.ChangedSince(expectedUpdatedAt)`.
  - `[MODIFY]` `Jarvis.Application/Automations/EvaluateEvent/RunAutomationHandler.cs:14-127` & `ActionExecutor.cs:15-256` — run external I/O outside long-lived DB transaction, delegate to `GraphExecutor`, emit `RecordBusEventCommand` (`automation.run.completed` / `automation.run.failed`).
  - `[MODIFY]` `Jarvis.Application/Housekeeping/ApplyRetention/ApplyRetentionHandler.cs:16` — call `DeleteExcessRunsAsync(now - 7d, 50, ct)`.
  - `[MODIFY]` `Jarvis.Infrastructure/Automations/AutomationExecutor.cs:16-48` — keep `_gates` serialization; ensure `RunManual` / `ScheduledAutomationWorker` execute external I/O outside DB transaction and check `Kind == Automation` before acquiring child `_gates`.
  - `[MODIFY]` `Jarvis.Infrastructure/Automations/AutomationAccessConsumer.cs:13-19` — add `IConsumer<HouseholdTimeZoneChanged>` (`HomeApps.Contracts.Households.HouseholdTimeZoneChanged`).
  - `[MODIFY]` `Jarvis.Infrastructure/Automations/HomeMixCatalogClient.cs:56-63,107-111` — nested `FieldModel`, `sourceVersion`, plugin event fields with Polish titles.
  - `[MODIFY]` `Jarvis.Infrastructure/Persistence/{Configurations/AutomationConfiguration.cs,Configurations/AutomationRunConfiguration.cs,AutomationRepository.cs}` + migrations `AddAutomationGraphV2`, `AddCatalogSamplesAndJarvisUsage`.
  - `[NEW]` `Jarvis.Infrastructure/Automations/ScheduledAutomationWorker.cs`
  - `[NEW]` `Jarvis.Infrastructure/Automations/AutomationBrainRunner.cs`
  - `[NEW]` `Jarvis.Infrastructure/Automations/CatalogSampleRepository.cs`
  - `[NEW]` `Jarvis.Infrastructure/Automations/JarvisAutomationUsageRepository.cs`
  - `[MODIFY]` `Jarvis.Infrastructure/Tools/GatewayToolExecutor.cs:34-40,68-74` — capture `Tool.OutputSchema` and `CallToolResult.StructuredContent`.
  - `[MODIFY]` `Jarvis.Infrastructure/DependencyInjection.cs:53-58` — register worker, runner, and repositories.
  - `[MODIFY]` `Jarvis.Api/Endpoints/AutomationEndpoints.cs:20-58` — add `POST /catalog/sample`, `POST /{id}/run`, `POST /dry-run`; allow `Guest` on `GET /automations`; update `SaveAutomationRequest.cs`.
  - `[MODIFY]` `Jarvis.Api/Gateway/Caller.cs:21-35` & `McpGateway.cs:123-140` — expose `IsAutomationActor` (`automation:*` / `scene:*`), register `automations_run`, block it for automation actors.
- **`src/Web/`**:
  - `[MODIFY]` `src/Web/package.json:21-34` — add `@vue-flow/*`; verify Axios/MCP client timeout `>= 120 s` for scenes.
  - `[MODIFY]` `src/features/households/pages/HouseholdPage.vue:48,88-90` & `src/features/households/__tests__/automationsGuard.spec.ts` — allow `Guest` on `household-automations`.
  - `[MODIFY]` `src/features/automations/api.ts:1-173` & `flow.ts:1-60` — v2 types, `canEdit`, `expectedUpdatedAt`, `automationKeys.catalog(householdId, kind)`, `run()`, `dryRun()`, `sample()`, `needsConfirmation` for `ask_jarvis.allowedTools`.
  - `[NEW]` `src/features/automations/components/{FlowCanvas.vue,MobileFlowList.vue,NodePalette.vue,NodeInspector.vue,NodeSettingsDrawer.vue,DataTreePicker.vue,RunInputsDialog.vue,DryRunBanner.vue}`
  - `[MODIFY]` `src/features/automations/components/AutomationCard.vue:21-79`, `RunHistoryDialog.vue:17-50`, `FlowEditor.vue:1-205`, `pages/AutomationsPage.vue:1-152`, `src/shared/i18n/pl.json`.

### (2) Exact Graph JSON & Wire Shapes

```json
{
  "version": 2,
  "nodes": [
    {
      "id": "trig_1",
      "type": "trigger_event",
      "label": "Stacja salon",
      "position": { "x": 80, "y": 140 },
      "config": { "scope": "Household", "source": "devices", "eventType": "device.state", "deviceId": "...", "field": "temperature", "edge": "fellTo" }
    },
    {
      "id": "if_1",
      "type": "condition",
      "label": "Czy zimno?",
      "position": { "x": 340, "y": 140 },
      "config": { "op": "and", "rules": [{ "field": "{{trigger.data.temperature}}", "cmp": "lt", "value": 19 }] }
    },
    {
      "id": "mcp_1",
      "type": "mcp_tool",
      "label": "Grzejnik 21°C",
      "position": { "x": 620, "y": 80 },
      "config": { "tool": "device_thermostat_set", "args": { "target": 21 } }
    },
    {
      "id": "jarvis_1",
      "type": "ask_jarvis",
      "label": "Zapytaj Jarvisa",
      "position": { "x": 620, "y": 240 },
      "config": {
        "prompt": "Oceń temperaturę {{trigger.data.temperature}}",
        "allowedTools": [],
        "responseSchema": { "decision": "boolean", "reason": "string" }
      }
    }
  ],
  "edges": [
    { "id": "e1", "from": "trig_1", "fromPort": "out", "to": "if_1" },
    { "id": "e2", "from": "if_1", "fromPort": "true", "to": "mcp_1" },
    { "id": "e3", "from": "if_1", "fromPort": "false", "to": "jarvis_1" }
  ]
}
```

### (3) Concurrency, Timeout & Failure-Mode Invariants

1. **No DB transaction across external IO (`AutomationExecutor.cs:16-48`)**: `RunManual`, `ScheduledAutomationWorker`, and `RunAutomationHandler` run external MCP/webhook/LLM I/O outside `TransactionBehavior`, persisting `AutomationRun` and `Automation` state in a short unit-of-work on completion. `automation_call` checks `Kind == Automation` before acquiring child `_gates`.
2. **Idempotency & Optimistic Concurrency**: `AutomationRuns` unique index `(AutomationId, TriggerEventId)` prevents duplicate runs (`ScheduledAutomationWorker` uses UUIDv5 of `(AutomationId, SlotUtc)`). `PUT /automations/{id}` checks `Automation.ChangedSince(expectedUpdatedAt)` → `409 concurrency.conflict`.
3. **Timeouts & size caps (`2.34`)**: Step `15 s` (`ask_jarvis` `30 s`), total `60 s` (automation) / `120 s` (scene); save caps `<= 30` nodes, `<= 10` rules/node, `<= 32 KB` `GraphJson`, `<= 5` manual inputs; runtime `filter` `<= 500` in / `<= 100` out, `<= 64 KB` run context, rendered field limits (`notify.title <= 100`, `notify.body <= 500`, `ask_jarvis.prompt <= 4000`, `mcp_tool` string arg `<= 2000`).
4. **Loop & rate-limit invariants (`2.33`)**: `CorrelationAutomationId == Automation.Id` or `CorrelationDepth >= 3` skipped; `5 runs / 60 s` applies to all trigger kinds + `dry-run`; `5` consecutive `Failed`/`PartialFailure` runs auto-disable (`jarvis_daily_limit` does not).
5. **Security & permission invariants (`2.29–2.32`, `2.40`)**: `Fetch sample` and `dry-run` execute strictly with `ICurrentUser.RequiredUserId`; `ask_jarvis` uses `AllowsForAutomation`, `AllowedTools[]` consent hash, `IsSelfOnly` / `IsOwnAccountTool` guards, no interactive confirmation, and blocks `automations_run`; `automation_call` runs child under child's `EffectiveUserId` & `ApprovalStatus == Approved`.

---

## 5. Concrete Test Scenarios

- **`Jarvis.Domain.Tests`**: `GraphValidator` (nodeId errors, >1 trigger automation vs scene, cycles, `inDegree > 1`, >30 nodes, scene-in-scene); `ExpressionEvaluator` (type preservation, `default`, missing-field fail, length caps); `ScheduleConfig` (DST spring/fall, `< 5m` rejected).
- **`Jarvis.Application.Tests`**: `GraphExecutor` (BFS `(Y, Id)`, `PartialFailure`, `filter` bounds, `condition` type-mismatch `summary` on `"nie"`, `dry-run` skips mutating); `AskJarvis` (`AllowsForAutomation`, `AllowedTools` hash, `IsSelfOnly`, no `automations_run`, daily quota + `DailyBudgetUsd` non-disabling).
- **`Jarvis.Api.Tests`**: `AutomationV2MigrationTests` (preserves `ConfirmedActionsHash` only when non-null); `ManualAndSceneApiTests` (Member/Guest list & runs visibility, `summary` redaction, `dry-run` under `ICurrentUser.RequiredUserId`, `409 concurrency.conflict`, `429`/`502` HTTP mapping); `CatalogSampleApiTests` (`400` mutating, schema-only persistence).
- **`src/Web` (`vitest`)**: `HouseholdPage` Guest guard (`automationsGuard.spec.ts`), `FlowEditor` desktop/mobile switch, `DataTreePicker` upstream-only nodes.

---

## 6. Rejected / Deferred Scope

- Arbitrary code execution (JS/Python/Jint); loops (`for-each`), global variables, join/merge, async parallel branches, mid-flow `delay`/`wait`; scenes inside scenes or automations calling scenes; JARVIS-authored automations; remote third-party MCP (`E13`) & public template store.

---

## Contract summary

- `POST /jarvis/api/v1/automations/dry-run` and `POST /jarvis/api/v1/automations/catalog/sample` execute read-only tools/LLM strictly as `ICurrentUser.RequiredUserId`; `GET /automations` and `GET /automations/{id}/runs` support Member/Guest visibility with `steps[].summary` redacted when `!canEdit`.
- `PUT /jarvis/api/v1/automations/{id}` enforces `expectedUpdatedAt` via `Automation.ChangedSince` (`409 concurrency.conflict`) and returns per-block `nodeId` errors on `400 jarvis.invalid_automation`.
- `AppError` / `ResultHttpMapper` / `ToolResult` add `TooManyRequests` (`429`) and `BadGateway` (`502`); `ToolResult.Structured` populates MCP `structuredContent`.
- `Jarvis` consumes existing `HomeApps.Contracts.Households.HouseholdTimeZoneChanged(Guid, string)` and emits `automation.run.completed` / `automation.run.failed` via `RecordBusEventCommand`.
- `automations_run` MCP tool is blocked for `automation:*` / `scene:*` actors; `AutomationBrainRunner` enforces `AllowsForAutomation`, `AllowedTools[]`, `IsSelfOnly`, and `JarvisAutomationUsage` + `DailyBudgetUsd`.

## Top risks

1. **v1→v2 migration & untouched call-sites**: Mitigated by conditional `ConfirmedActionsHash` recomputation (only when non-null & matching) and updating every v1 call-site (`AutomationSummary`, `DisableAutomationsHandler`, `ForgetUserHandler`, `DecideApprovalHandler`).
2. **Long-running `60 s` / `120 s` external IO starving DB pool**: Mitigated by executing `GraphExecutor` I/O outside `TransactionBehavior` and persisting runs in a short completion unit-of-work.
3. **Privilege escalation via `dry-run` or `ask_jarvis`**: Mitigated by running `dry-run` as `ICurrentUser.RequiredUserId`, applying `AllowsForAutomation` + `IsSelfOnly` + `AllowedTools[]`, and blocking `automations_run` recursion.
4. **Local 8B latency/JSON reliability in `ask_jarvis`**: Mitigated by AU-5 benchmark before GA, strict JSON schema validation, and non-disabling daily quotas + `DailyBudgetUsd`.
5. **N+1 catalog checks & stale schema warnings**: Mitigated by computing `warnings[]` against the 5-min scoped `IMemoryCache` catalog with `sourceVersion` and bus invalidation.
