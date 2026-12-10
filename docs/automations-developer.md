# Automations and scenes: developer guide

For the user-facing rules see [automations.md](automations.md). This page is the contract as the code implements it
(automations 2.0, stages AU-0 to AU-6): the graph format, the HTTP and MCP surfaces, the run results, the
`outputSchema` that add-ons, plugins and devices declare, and how HomeApps works with n8n. Where the design
(`specs/automation/automations-adr.md`) and the code differ, the code is listed here and in the table at the end.

Code: `src/Jarvis/` (see the map in `.agents/project-map.md`, section Jarvis, "Automations"). Domain types live in
`Jarvis.Domain/Automations/`, use cases in `Jarvis.Application/Automations/`, the HTTP endpoints in
`Jarvis.Api/Endpoints/AutomationEndpoints.cs`.

## 1. The graph (version 2)

A flow is stored as JSON in `Automations.GraphJson` (migration `AddAutomationGraphV2`). A saved graph is at most
**32 KB** and at most **30 nodes**.

```json
{
  "version": 2,
  "nodes": [
    { "id": "trig_1", "type": "trigger_event", "label": "Stacja salon",
      "position": { "x": 80, "y": 140 },
      "config": { "scope": "Household", "source": "devices", "eventType": "device.state",
                  "deviceId": "…", "field": "temperature", "edge": "fellTo" } },
    { "id": "if_1", "type": "condition", "position": { "x": 340, "y": 140 },
      "config": { "op": "and", "rules": [ { "field": "{{trigger.data.temperature}}", "cmp": "lt", "value": 19 } ] } },
    { "id": "mcp_1", "type": "mcp_tool", "position": { "x": 620, "y": 80 },
      "config": { "tool": "device_thermostat_set", "args": { "target": 21 } } }
  ],
  "edges": [
    { "id": "e1", "from": "trig_1", "fromPort": "out", "to": "if_1" },
    { "id": "e2", "from": "if_1", "fromPort": "true", "to": "mcp_1" }
  ]
}
```

- `id`, `type`, `position` (`x`, `y`), `label` (optional) and `config` per node. `config` is the type's own object.
- Edges: `from`, `fromPort`, `to` (`id` is required too). Triggers and actions leave by `out`; a condition leaves by
  `true` or `false`. Every non-trigger node has **exactly one** incoming edge; triggers have none. The graph is a tree:
  no cycles, no shared inputs.
- **Node types** (`GraphValidator.Types`):

| `type` | `config` (JSON names) |
| --- | --- |
| `trigger_event` | `scope` (`Household` or `Account`), `source`, `eventType`, `deviceId?`, `field?`, `edge?` (`any`, `changed`, `roseTo`, `fellTo`), `timeWindow?` `{from, to}` |
| `trigger_manual` | `scope`, `inputs?` `[{name, type, label?, default?, options?}]`; `type` is `text`, `number`, `boolean` or `choice` (at most 5 inputs) |
| `trigger_schedule` | `scope`, `mode` (`daily`, `weekly`, `interval`), `time?` (`HH:mm`), `days?`, `everyMinutes?` (5 to 10080) |
| `condition` | `op` (`and`/`or`), `rules` (at most 10) of `{field, cmp, value}`; `cmp` is `lt`, `lte`, `gt`, `gte`, `eq`, `neq`, `contains`, `notContains`, `startsWith`, `isEmpty`, `inList` |
| `filter` | `list` (expression), `op` (`and`/`or`), `rules` as above, field of each item |
| `mcp_tool` | `tool`, `args?` (string arguments at most 2000 characters) |
| `notify` | `userIds`, `title` (at most 100), `body` (at most 500) |
| `webhook` | `url` (HTTPS, public address), `body?` |
| `ask_jarvis` | `prompt` (at most 4000), `allowedTools?` (at most 20), `responseSchema?` object of field name to `string`, `number` or `boolean` (at most 10 fields) |
| `output` | `values`: object of name to expression; becomes the run's `outputs` |
| `automation_call` | `automationId` (guid), `inputs?` (object; values may be expressions). Scenes only |

Expressions are `{{ path }}` placeholders. Roots (`RunContext`): `trigger` (`data`, `source`, `type`, `summary`, `at`, `by`,
`via`, `slot`), `input` (the manual run's parameters), `nodes` (the blocks that ran, see below), `now`, `household.name`
and `me.name`. Each block writes under `nodes.<id>`: `mcp_tool` gives `result`; `notify` gives `sent`; `webhook` gives
`status`; `ask_jarvis` gives `text` and `json.<field>`; `filter` gives `items` and `count`; `automation_call` gives `status`
and `result.<output>`; `output` writes its values under `nodes.<id>.<name>`. Functions (24): `upper`, `lower`, `trim`, `truncate`, `abs`, `round`, `default`, `add`, `sub`, `mul`, `div`, `plusMinutes`, `ago`, `date`, `count`, `first`, `last`, `sum`, `min`, `max`, `avg`, `sort`, `join`, `pluck`.
Filters read at most 500 items and emit at most 100 (`{items, count}`). The run's data is capped at **64 KB**.

### Validation at save

`GraphValidator` runs on every save and dry run and returns `jarvis.invalid_automation` (HTTP 400) with the node id in
the error metadata, so the editor can mark the block:

- an automation has exactly one trigger; a scene has at least one, at most one of them `trigger_manual`, all of one
  scope;
- a scene may contain only `condition`, `filter` and `automation_call`; `automation_call` is allowed only in a scene;
- every `automation_call` names a **manual** automation of the same scope, that is not a scene, and its `inputs` fit
  that automation's parameters (`SceneParameters`); a target that is missing, not manual, a scene, of another scope, not listed for you, or whose parameters do not fit is
  rejected on save with `400 jarvis.invalid_automation` and the `nodeId`. If a saved target is later deleted or its parameters
  change, the list shows a read-time warning (`AutomationWarnings.OfScene`) instead;
- `ask_jarvis.allowedTools`: choosing a tool is the consent, so the save asks for no confirmation (`confirmActions` does not
  apply). Each tool must pass `CatalogToolFilter.InScope` for the automation's household or account; `automations_run` and a
  core tool that changes something are refused with `400 jarvis.action_never_allowed`, an unknown or out-of-scope tool
  with `400 jarvis.invalid_automation`.

## 2. Run results and the wire shapes

Enums are sent as their **PascalCase names** (the API uses `JsonStringEnumConverter`): `Kind` is `"Automation"` or
`"Scene"`, `ApprovalStatus` is `"Approved"`, `"Pending"` or `"Rejected"`, run statuses are listed below. Properties are
camelCase.

**Automation view** (`AutomationView`, from the list, `POST` and `PUT` responses):
`id`, `scope`, `householdId?`, `authorUserId`, `effectiveUserId`, `name`, `kind`, `enabled`, `approvalStatus`,
`approvalReason?`, `graph`, `allowMembersToRun`, `allowGuests`, `disabledByFailures`, `lastRunAt?`, `lastRunStatus?`,
`lastError?`, `updatedAt`, `canRun`, `canEdit`, and `warnings[]`. The list endpoint adds `warnings` per item.

**Warning** (`AutomationWarning`): `{ nodeId, field, source, sourceVersion?, kind? }`. `kind` is absent for a field the
source no longer describes (AU-3), `"parameter"` when a scene's `automation_call` input no longer fits the called
automation (`source` is that automation's name, `field` the parameter), and `"missing_automation"` when the called
automation was deleted (`field` is empty).

**Run step** (`RunStepRecord`): `{ nodeId, status, durationMs, summary?, error?, childRunId?, childAutomationId? }`.
`childRunId` and `childAutomationId` are set on an `automation_call` step and point at the called run. Step
`status` values: `Succeeded`, `Failed`, `Skipped`, `Rejected`, `PartialFailure`, and `SkippedDryRun` (a dry run did not
perform the action).

**Run** (`AutomationRunView`, `GET /{id}/runs`): `id`, `status`, `summary?`, `error?`, `startedAt`, `finishedAt`,
`steps[]`, `triggeredByUserId?`, `triggeredVia?` (for example `"jarvis"` or `"scene"`), `parentRunId?` and
`parentAutomationId?`, `parentName?`. A scene's run row is saved before its blocks run (status `Failed` with "Przebieg
przerwany." until it finishes), so each child run can point at it.

Run status values: `Succeeded`, `Failed`, `Skipped`, `Rejected`, `PartialFailure`. A run is `Rejected` when a rule (rights,
approval, household ceiling, disabled automation) refuses it before its blocks run.

**Run result** (`AutomationRunResultView`, from `POST /{id}/run`, `POST /dry-run`, and `automations_run`):
`{ runId, status, outputs: {name: value}, steps[], error? }`. `outputs` holds the values of the `output` block. A scene has no `output` block
of its own, so its `outputs` are normally empty; read a called run through the step's `childRunId`.

**Catalog** (`AutomationCatalogView`, `GET /catalog`): `triggers[]`, `actions[]` (each with `sourceVersion`,
`outputSchema?`, `sampleSchema?`) and `callableAutomations[]` (`{id, name, inputs[], outputs[]}`, scenes only).
Event fields are nested up to 3 levels (`SchemaFields.MaxDepth`) and at most 50 fields per object.

## 3. HTTP endpoints

Base: `/jarvis/api/v1/automations`. All routes are **first-party only** (`RequireFirstParty`): the web app and the
HomeApps clients. Connected apps and n8n use the MCP tool instead (section 6). `householdId` is the household a
household automation belongs to; omit it for "for me" automations.

| Method and path | Body or query | Result | Errors that matter |
| --- | --- | --- | --- |
| `GET /catalog` | `householdId?`, `kind?` (`automation` or `scene`, any case) | `AutomationCatalogView` | |
| `POST /catalog/sample` | `{householdId?, tool, args?}` | a sample of a tool's answer (`SampleSchemaView`) | `400 jarvis.sample_mutating_forbidden` (tool changes something), `404 jarvis.tool_not_found`, `502 jarvis.tool_unreachable` |
| `GET /` | `householdId?`, `kind?` | `AutomationView[]` with `warnings` | |
| `POST /` | `SaveAutomationRequest` | `201 Created` with `Location`, `AutomationView` | `400` validation with `nodeId`; `409 jarvis.confirmation_required` when a tool action needs `confirmActions` |
| `PUT /{id}` | `SaveAutomationRequest` with `expectedUpdatedAt` | `AutomationView` | `409 concurrency.conflict` when the automation changed since `expectedUpdatedAt` |
| `PATCH /{id}/enabled` | `{enabled}` | `AutomationView` | `409 jarvis.awaiting_approval` when the automation waits for approval |
| `POST /{id}/decide` | `{approve, reason?, expectedUpdatedAt?}` | `AutomationView` | `409 jarvis.not_pending_approval`, `409 concurrency.conflict` |
| `DELETE /{id}` | | no body | `404 jarvis.automation_not_found` |
| `GET /{id}/runs` | `limit?` (default 50, 1 to 200) | `AutomationRunView[]` | |
| `POST /{id}/run` | `{inputs?}` (object of parameter values) | `AutomationRunResultView` | `400 jarvis.invalid_inputs`, `409 jarvis.automation_disabled`, `429 jarvis.rate_limited`, `429 jarvis.jarvis_daily_limit` |
| `POST /dry-run` | `{scope, graph, automationId?, householdId?, kind?, sampleEventId?, inputs?}` | `AutomationRunResultView` (side effects skipped) | as for run; `400 jarvis.invalid_automation` with `nodeId` |

`SaveAutomationRequest`: `{scope, householdId?, name (at most 100), graph, kind? ("Automation" default, or "Scene";
fixed after creation), allowMembersToRun (default true), allowGuests (default false), confirmActions (default false),
expectedUpdatedAt?}`. Error codes are stable; the texts are English in the API and Polish in the web app.

Other error codes from `AutomationErrors`: `jarvis.invalid_automation` (400), `jarvis.action_never_allowed` (400),
`jarvis.confirmation_required` (409), `jarvis.awaiting_approval` (409), `jarvis.not_pending_approval` (409),
`jarvis.automation_not_found` (404), `jarvis.automation_disabled` (409), `jarvis.rate_limited` (429),
`jarvis.jarvis_daily_limit` (429), `jarvis.sample_mutating_forbidden` (400), `jarvis.tool_not_found` (404),
`jarvis.tool_unreachable` (502), `concurrency.conflict` (409). Treat `429` as retryable after a minute.

### Owner limits for Jarvis blocks

`GET /jarvis/api/v1/admin/llm-settings/automation-limits` (admin) and `PUT` (Owner of the server only) with
`{householdDaily, accountDaily, timeoutSeconds, dailyBudgetUsd?}`. Defaults: 50 and 20 questions a day, 30 seconds
(provisional), no budget. Daily counts are kept per UTC day in the `JarvisAutomationUsages` table; a budget applies to chat too.

## 4. Limits and timing

| Limit | Value | Where |
| --- | --- | --- |
| One block | 15 s; `ask_jarvis` uses the Owner's timeout (30 s default, provisional) | `GraphExecutor.StepTimeout`, `JarvisNode` |
| One automation | 60 s | `GraphExecutor.TotalTimeout` |
| One scene | 120 s | `GraphExecutor.SceneTimeout` |
| Runs | 5 per automation per minute, all paths (manual, scheduled, event, dry run, scene child) | `AutomationThrottle.RunsPerMinute` |
| Changing tool calls and webhooks | a repeat of the same change (same arguments) within the window is skipped | `AutomationThrottle.TryChange` |
| Loop depth | a chain deeper than 3 levels is refused | `AutomationNotices.FlowDepthLimit` |
| Failures | 5 in a row switch the automation off | `Automation.FailureLimit` |
| History | 7 days, newest 50 kept | `ApplyRetentionCommand` |
| Schedules | 5 min to 7 days; catch-up 15 min | `ScheduleConfig` |

Runs do not hold a database transaction while they call external services: `GraphExecutor` runs the blocks, and the
run and automation state is written in a short unit of work at the end.

## 5. outputSchema

Automations read what a tool answers. The answer shape is declared by its provider and carried into the catalog as
`outputSchema`, so the editor can offer the fields in the data tree.

- **HomeMix add-ons** (`homemix-authoring.md`): a tool may declare `"output"`, and each `events.publishes[].data` may be
  nested. Both use the same reader (`DataFieldsReader`): `type` is `string`, `integer`, `number`, `boolean`, `object`
  (with `properties`) or `array` (with `items`); up to **3 levels**. A tool with an `output` gets an `outputSchema`
  and `structuredContent` (`ToolOutput`): an object for one entry (with its `key` and fields), or for a `list` an
  object with `items`. Add-on tool calls carry the answer back this way (`HomeMix.Api/Mcp/ToolRunner`).
- **Devices** (`Devices.Application/Tools`): the `describe`, `state` and `events` tools of a device declare an
  `outputSchema` and return `structuredContent`; the `set` tool declares none. Tools with no schema are sampled with
  `POST /catalog/sample` when they are read-only.
- **Plugins** (C# manifest, `PluginManifest.Events.Schemas`): each `PluginEventSchema` gives the published message type,
  a localized `Title` and `Data`, a dictionary of `PluginField` (`type`, `title?`, `properties?`, `items?`, up to 3
  levels). A schema must name a message the plugin publishes; the validator rejects others. The plugin repositories
  (Todo, Chat, Notes) pick this up with the next kit package release.
- **Gateway** (`Jarvis.Infrastructure/Tools/GatewayToolExecutor`): captures the tool's `OutputSchema` and
  `StructuredContent`; a tool without structured content is used as text only.

## 6. MCP: `automations_run`

The MCP gateway (`POST /jarvis/mcp`, see [mcp.md](mcp.md)) exposes `automations_run` to the assistant and to connected
apps with a token that may act for the person:

- arguments: `automationId?` (guid) or `name?`, `householdId?` (guid, to tell apart equal names), `inputs?` (object);
- it runs a **manual** automation or scene as the calling person and returns the run's `status` and `outputs` (or the
  refusal reason);
- it is refused when the caller is an automation itself (an automation or scene acting through the gateway);
- a connected app may call it. A household whose JARVIS is read-only refuses `automations_run` for that household before any block runs.

## 7. HomeApps + n8n

n8n can sit on either side of HomeApps. Use the webhook and MCP paths that exist; nothing else is needed.

**n8n calls HomeApps.** Connect n8n as an app (OAuth 2.1 with PKCE, see [auth.md](auth.md#connected-apps-oauth-21)) and
give it the scopes it needs. To start a manual automation or scene, call `automations_run` on `/jarvis/mcp` with the
name or id and the inputs. To read what it may see, use the events history and stream (`eventsRead`, see
[events-external.md](events-external.md)). The event gateway never accepts publishes from apps
(`403 jarvis.external_publish_forbidden`).

**HomeApps calls n8n.** There are two different webhooks, and they differ in security:

- an automation's **webhook block** sends an **unsigned** JSON `POST` (`Content-Type: application/json`, body from
  expressions) with no custom headers. Use it only with an n8n Webhook node that has *Authentication: None* and a
  secret path (or a reverse-proxy rule) as the only protection;
- a household **event webhook** (`/jarvis/events/webhooks`, consent `eventsWebhook`, one approved HTTPS host) is
  **HMAC-SHA256 signed** and retried 5 times; verify the signature in n8n before trusting the payload.

Both need an HTTPS address. The SSRF guard that refuses private and internal addresses applies to both, so an n8n instance
on the same Docker network is not reachable by its internal name: publish it on a public HTTPS address through the
reverse proxy.

n8n Webhook node gotchas: set the method to `POST`; for the automation block choose *Authentication: None* (the block
sends no HMAC or custom auth header); set the body to *Using JSON*. For the event webhook, the host must be the approved
one and the app must hold the events consent, or nothing is delivered.

Suggested split: keep triggers, conditions and device actions in HomeApps (they run on the server, check rights and
show in the action log), and send heavy or third-party steps to n8n through one webhook. Keep n8n credentials outside
the automation definitions.

## 8. Where the code is

- Domain: `Jarvis.Domain/Automations/` (`AutomationGraph`, `GraphNode`, `GraphEdge`, `GraphValidator`,
  `FlowAction`, `FlowJarvis`, `AutomationCallConfig`, `ManualTriggerConfig`, `ScheduleConfig`, `Expression*`,
  `AutomationErrors`).
- Application: `Jarvis.Application/Automations/` (`SaveAutomation/`, `RunManual/`, `RunScheduled/`, `DryRun/`,
  `EvaluateGraph/` with `GraphExecutor`, `CallNode`, `JarvisNode`, `RunContext`; `RunChild/` for scene calls;
  `SampleTool/`, `GetCatalog/`, `ListAutomations/`, `ListRuns/`, `DecideApproval/`).
- Infrastructure: `Jarvis.Infrastructure/Automations/` (`ScheduledAutomationWorker`, `AutomationThrottle`,
  `AutomationBrainRunner`, `HomeMixCatalogClient`), migrations `AddAutomationGraphV2`, `AddCatalogSamples`,
  `AddJarvisAutomationUsage`.
- Web: `src/Web/src/features/automations/` (`flow.ts` for the graph, `components/FlowEditor.vue`,
  `components/SceneCallFields.vue`); the admin limits card is `src/Web/src/features/admin/components/AutomationLimitsCard.vue`;
  labels are in `src/Web/src/shared/i18n/pl.json`.

## 9. Differences from the ADR

The ADR (`specs/automation/automations-adr.md`) was written before the code. The code is the reference; these are the
differences a developer will meet:

| Topic | ADR | Code |
| --- | --- | --- |
| Node types | the example shows four | eleven, including `trigger_manual`, `trigger_schedule`, `filter`, `notify`, `webhook`, `output`, `automation_call` |
| Scene triggers | one or more | one or more, at most one `trigger_manual`, one scope |
| Warnings | `nodeId`, `field`, `source`, `sourceVersion` | plus `kind` (`parameter`, `missing_automation`) |
| Enum values in JSON | `automation`/`scene` | `Automation`/`Scene` (PascalCase); the query parameter accepts any case |
| Run step statuses | not listed | `Succeeded`, `Failed`, `Skipped`, `Rejected`, `PartialFailure`, `SkippedDryRun` |
| `ask_jarvis` step timeout | 30 s fixed | the Owner's setting (default 30 s, provisional) |
| Size of a block's config | 32 KB (graph) | an `automation_call` config is also capped at 8 KB (`FlowDefinition.MaxJsonLength`) |
| Rate limit | all trigger kinds and dry runs | also scene child runs; changing tool calls and webhooks have their own repeat check |
| Scene outputs | a scene's own `output` | a scene has no `output` block; it reads child results through `nodes.<id>.result` |
| Dry run of a scene | not specified | skips `automation_call` blocks and starts from the first trigger |

Provisional values: the 30 s `ask_jarvis` timeout and the 50 / 20 daily limits were not measured on the 8B model yet
(`docs/jarvis-automation-benchmark.md`). Plugin `events.schemas` and the plugin repositories need the next kit package.
