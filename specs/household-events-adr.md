# ADR: Household Event Bus, External Event Gateway, and First Automations

Specyfikacja: [specs/household-events.md](household-events.md) · Data: 2026-12-02 · Status: accepted

---

## 1. Resolved questions

| Question | Answer | Effect |
|---|---|---|
| **Q1 (2.4, 2.25): Server-wide upper limit for household bus history (`1–30` days)** | Editable in the server admin panel UI by the server **Owner** (not only configuration); configuration (`Households:MaxBusEventDays`, default `30`) remains the default value. | `Households` stores `ServerSettings.MaxBusEventDays` in `homeapps_households` (falling back to `HouseholdSettings.MaxBusEventDays`), exposes `GET /admin/v1/households/settings` (`Admin+`) and `PUT /admin/v1/households/settings` (`Owner`-only, `1–30`), and enforces the effective ceiling in `HouseholdAssistant` validation and `GetHouseholdAssistant`. Admin UI lives on `/admin/homes` (`HouseholdsPage.vue`) for server Owners. |
| **Q2 (2.26, 2.27): Scope of a Member's "for self" automation** | A Member's self-only automation reacting to household events they can see is active immediately. | Members can create immediately active (`ApprovalStatus = Approved`) household-triggered automations without Admin approval as long as `Actions` target only themselves (`notify.userIds == [AuthorUserId]`, personal account addon tools, or personal webhooks). Any action targeting a household device, plugin, or household addon forces `ApprovalStatus = Pending`. |
| **Q3 (2.27): Approval flow when the Chat plugin is not enabled** (decided by the architects, not asked) | Without Chat, approval happens in the Automations panel plus notification; Chat card is posted when Chat is enabled. | `Jarvis` always sends `NotificationRequested` to household Admins/Owner (linking to the household **Automations** panel where `POST /jarvis/api/v1/automations/{id}/decide` always works) **and** publishes `AutomationApprovalRequested` so `HomeApps.Chat` posts an interactive Approve/Reject card in `"Dom"` when Chat is enabled, returning decisions via `AutomationApprovalSubmitted`. |
| **Q4 (2.19, 2.24): Webhook actions in automations** | Allowed for Admin and Member (Member only in self-only automations). | Both Admin+ and Member (within self-only automations) may use `https://` webhook actions guarded by `SsrfGuard` (`2.15`) and save-time confirmation (`2.24`). |
| **Q5 (2.3, 2.13): External-app consent for location events (`IsLocation`) and webhook destination** | One single location-events toggle on `/connect` covering all selected households; webhook host is shown and approved there. | `/connect` displays one `Zdarzenia lokalizacji` (`eventsLocation`) checkbox covering all selected households and an `eventsWebhook` toggle + HTTPS `eventsWebhookHost` input alongside the account/household scope picker (`householdsApi.mine()`). |

### Decisions made

| # | Decision | Reason |
|---|---|---|
| D1 | **Owner service: `Jarvis`** owns the Event Bus (`BusEvents`), External Event Gateway (SSE + webhooks), and Automations (`Automations`, `AutomationRuns`). **`HomeMix`** owns addon event declarations/consent/publish/delivery; **`Households`** owns `HouseholdAssistant.BusEventDays`, `AutomationsCanChange`, and server-wide `ServerSettings.MaxBusEventDays` (`Households:MaxBusEventDays` default `30`). | `Jarvis` already owns the MCP Gateway (`/jarvis/mcp`), `GatewayToolExecutor`, `ToolCalls` action log (`2.23`), `HouseholdsCeilings`, and OAuth ConnectedApp token validation (`AssistantEndpoints.cs:67-70`). `Households` already owns `HouseholdAssistant` retention validation (`HouseholdAssistant.cs:54-57`) and `/admin/v1/households` (`AdminEndpoints.cs:17`). |
| D2 | **Zero new NuGet or npm packages.** | `System.Net.ServerSentEvents`, `MassTransit` 8.5, `MediatR` 12.5, `EF Core` 10, `Jint`, `PrimeVue` 4.5, and `TanStack Query` already cover SSE, outbox/inbox, scripting, and UI. |
| D3 | **Single web live connection (`2.11`)** via `fetch` + `ReadableStream` SSE to `GET /jarvis/api/v1/events/stream` with `Last-Event-ID` catch-up, mounted in `AppLayout.vue:15`, `WallPage.vue:29`, and `WallMixPage.vue:16`. | Matches `src/Web/src/features/devices/stream.ts` (supports `Authorization: Bearer`, survives Cloudflare Tunnel drops via catch-up, no Pinia store). `/wall` routes (`router.ts:219-232`) do not mount `AppLayout.vue`, and `HomeMixHub` includes Guests in `RealtimeGroups.Household`, so addon live events must arrive over the role-filtered SSE stream. `Devices` SSE and `Chat` SignalR remain untouched per spec §5. |
| D4 | **Core & plugins without code changes (`2.7`):** `Jarvis` consumes existing `HomeApps.Contracts.*` messages (`Devices`, `Households`, `Accounts`, `Auth`, `Notifications`) directly and binds dynamic MassTransit raw-JSON receive endpoints to `<Namespace>:<TypeName>` exchanges for `manifest.events.publishes` of enabled plugins in `HOMEAPPS_PLUGINS`, **excluding** internal `HomeApps.Contracts.Assistant.*` RPC messages (`ChatPlugin.cs:70`) and relying on plugin write-time `HouseholdPermissionBehavior` instead of user-authenticated `/enablement` (`PluginEndpoints.cs:37-48`). | Fulfills `2.7` without modifying `Auth`, `Accounts`, `Households`, `Devices`, `Notifications`, `HomeApps.Todo`, or `HomeApps.Chat` (except `HomeApps.Chat` Stage S6 approval card), while preventing private Chat `Context` (`AssistantInvoked`) from leaking onto `BusEvents` and avoiding `401`/`404` on `/enablement`. |
| D5 | **Real-time role, consent & GDPR revocation (`2.3`, `2.17`):** `TokenIssuer.cs:105-128` emits `sid` on connected-app JWTs; `Identity.SignOut` / `SignOutEverywhere` (`Identity.SignIn.cs:166-184`) and `RevokeAppToken` publish `AppSessionRevoked`; `Jarvis` keeps an in-memory `EventStreamRegistry` keyed by `(UserId, SessionId)` and evicts/closes active SSE connections (and disables `EventWebhooks` by `SessionId`) immediately upon `MemberLeft`, `MemberRoleChanged`, `HouseholdArchived`, `UserDisabled`, `UserErased`, or `AppSessionRevoked`. `UserErased` purges the user's `BusEvents`, `EventWebhooks`, `ToolCalls`, and personal `Automations` instead of recording a `BusEvent`. | Guarantees immediate stop of event delivery and webhook dispatch without waiting up to 15 min for JWT expiry, and preserves GDPR erasure across `BusEvents` and `ToolCalls` (`RunRepository.cs:17-28`). |
| D6 | **No history for high-frequency device `state` (`2.5`), private `NotificationRequested` (`2.12`):** `DeviceStateChanged` is broadcast live to `EventStreamRegistry` and evaluated by active automation triggers, but **not** persisted to `BusEvents`. `NotificationRequested` is recorded per recipient (`Scope = Account`, one `BusEvent` per `UserId`) rather than as a `Household` event. | Prevents DB bloat from 5-second sensor updates and prevents private DM/room/admin notifications from leaking to other household members. |
| D7 | **Connected App granular consent & audience isolation (`2.13`, `2.17`):** Store `EventsRead`, `EventsWebhook`, `EventsLocation`, `EventsAccount`, `EventsHouseholdIds`, and `EventsWebhookHost` on `AuthorizationCode` and `Session` (`Session.cs:9`) in `homeapps_auth`; expose on `/auth/oauth/consent` and `/auth/v1/me/apps`; embed as claims (`ev_read`, `ev_wh`, `ev_loc`, `ev_acc`, `ev_hh`, `ev_wh_host`, `sid`) in connected-app JWTs. Enforce `aud == JwtOptions.Audience` (matching `AssistantEndpoints.cs:67-70`) on all `/jarvis/api/v1/*` routes so connected apps can only access `/jarvis/events*` and `/jarvis/mcp`. | Prevents connected-app JWTs from bypassing consent on `/jarvis/api/v1/events*` or mutating `/jarvis/api/v1/automations*`, and enforces location and webhook-host consent server-side. |
| D8 | **Rate limits, loop guard, & retry constants (`2.8`, `2.15`, `2.21`, `2.29`):** Addon `events.publish`: `60/min` per installation (`429 rate_limited` + `Retry-After`). Webhooks: 5 retries (`10s, 30s, 2m, 10m, 30m`), auto-disable after 10 consecutive failed deliveries + `NotificationRequested`. Automations: `15s` execution timeout, `10s` per-target mutation cooldown + `5/min` per-automation rate limit + `CorrelationDepth` max `3`, auto-disable after `5` consecutive failures. `SsrfGuard` validates resolved IPs inside `SocketsHttpHandler.ConnectCallback` and connects to the validated IP directly. | Closes DNS-rebinding TOCTOU in `SsrfGuard` and catches automation loops caused by external services (`Devices`, plugins) that emit unmodified contracts without correlation fields. |
| D9 | **PWA Service Worker, Traefik routes, & UI guards:** Add `PathPrefix('/jarvis/events')` to `compose.dev.yaml:355`, `compose.prod.yaml:271`, `dynamic/dev-routes.yaml:43`; exclude `/^\/jarvis\/(api|mcp|events)(\/|$)/` in `servicePaths.ts:16`; hide and route-guard `household-automations` for `Guest` in `HouseholdPage.vue:42-49,81-86`; add `account-automations` tab in `AccountPage.vue:7-16`; expose Owner-only `MaxBusEventDays` editor on `/admin/homes` (`HouseholdsPage.vue`). | Prevents Traefik/SW from falling through to SPA `index.html` on `/jarvis/events*` and enforces `2.25`/`2.26`/Q1 in UI. |

---

## 2. Contract and data model

### Owner component

- **`Jarvis` (`src/Jarvis/`)**: Event Bus (`BusEvents`), SSE live stream & catch-up, External Event Gateway (`/jarvis/events*`), Automations engine (`Automations`, `AutomationRuns`), `ToolCalls` attribution & role-scoped `/jarvis/api/v1/actions`, retention & webhook delivery workers.
- **`Households` (`src/Households/`)**: Server-wide `ServerSettings.MaxBusEventDays` (`GET/PUT /admin/v1/households/settings`, default from `Households:MaxBusEventDays = 30`), `HouseholdAssistant.BusEventDays` & `AutomationsCanChange` (`PUT /households/v1/{id}/assistant`, `GET /internal/v1/households/{id}/assistant`).
- **`HomeMix` (`src/HomeMix/`)**: `AddonManifest.Events` (`publishes`, `listens`), `Installation` consent diffing, `AddonInstallationRemoved` on uninstall, `POST /homemix/api/v1/installations/{id}/events` (with `.AllowAssistant()`), internal event catalog for `Jarvis`, `ScriptSession` & `TriggerSession` `events.publish`, `TriggerDispatcher` across `Household` & `User` targets for `TriggerKind.BusEvent`.
- **`Auth` (`src/Auth/`)**: Connected App event scopes (`eventsRead`, `eventsWebhook`, `eventsLocation`, `eventsAccount`, `eventsHouseholdIds`, `eventsWebhookHost`) on `/auth/oauth/consent` and `/auth/v1/me/apps`, `sid` claim in `TokenIssuer`, `AppSessionRevoked` on `Identity.SignOut`/`SignOutEverywhere` and `RevokeAppToken`.
- **`Web` (`src/Web/`)**: `features/events/` (single SSE stream mounted in `AppLayout.vue`, `WallPage.vue`, `WallMixPage.vue`), `features/automations/` (catalog, flow editor, runs, approvals), updates to `servicePaths.ts`, `router.ts`, `HouseholdsPage.vue` (Owner `MaxBusEventDays`), `AccountPage.vue`, `HouseholdPage.vue`, `AssistantCard.vue`, `ConnectPage.vue`, `ConnectedAppsPage.vue`, `appsApi.ts`, `homemix/api.ts`, `ConsentPanel.vue`, `useMixHost.ts`.
- **Sibling repo `../HomeApps.Chat` (conditional, Stage S6)**: Consumes `AutomationApprovalRequested` / `AutomationApprovalDecided` and publishes `AutomationApprovalSubmitted` (`scripts/pack.sh` packs `HomeApps.Contracts` first) to render interactive Approve/Reject card in `"Dom"` room.

### Implementation stages (covering 2.1–2.29)

| Stage | Scope & Criteria Covered | Mode & Dependencies | Target Repo |
|---|---|---|---|
| **S1** | **Core Event Bus, History & Households Settings** (`2.1–2.7`, `2.12`, `2.25` setting, Q1 backend): `BusEvents` table + retention job in `Jarvis` (pruning by `min(ExpiresAt, OccurredAt + BusEventDays)`); `CoreEventsConsumer` for `Devices`, `Households`, `Accounts`, `Auth`, `Notifications` (per-recipient `Account` scope), `UserErased` purge (no `BusEvent` recorded), and `PluginEventsHostedBridge` for dynamic `<Namespace>:<TypeName>` plugin exchanges (excluding `HomeApps.Contracts.Assistant.*`); `Households` `ServerSettings` (`MaxBusEventDays` editable via `GET/PUT /admin/v1/households/settings`, `Policies.Owner`), `HouseholdAssistant` gains `BusEventDays` (validated & capped by effective `MaxBusEventDays`) + `AutomationsCanChange` + `TimeZone` in `AssistantView`; `BusEventRecorded` integration event. | **Sequential** (foundational) | `HomeApps` |
| **S2** | **Web Live Stream, Catch-Up & Retention UI** (`2.4`, `2.11`, Q1 UI): `GET /jarvis/api/v1/events` & `GET /jarvis/api/v1/events/stream` SSE in `Jarvis` (first-party `aud == JwtOptions.Audience` enforced); `EventStreamRegistry` with instant eviction on `MemberLeft` / `MemberRoleChanged` / `HouseholdArchived` / `UserDisabled` / `UserErased`; `IHouseholdRoles` adapter (`HouseholdsRoles` -> `/internal/v1/households/{id}/members`); `src/Web/src/features/events/` single SSE client mounted in `AppLayout.vue:15`, `WallPage.vue:29`, `WallMixPage.vue:16`; `AssistantCard.vue` fields (`busEventDays`, `maxBusEventDays`, `automationsCanChange`); Owner-only `MaxBusEventDays` editor in `HouseholdsPage.vue` (`/admin/homes`). | **Sequential** after S1 | `HomeApps` |
| **S3** | **HomeMix Addon Events & Consent** (`2.8–2.10`, `2.18` catalog, `§4`): `events.publishes` / `events.listens` in `homemix.json`; `Installation` re-consent; `RemoveInstallationHandler` publishes `AddonInstallationRemoved`; `POST /homemix/api/v1/installations/{id}/events` (`.AllowAssistant()`, 60/min rate limit); `ScriptSession` (`ScriptBridge.cs:14`), `TriggerSession.cs:18-39`, & `TriggerScriptRunner.cs:20` `events.publish` + `TriggerKind.BusEvent`; `TriggerDispatcher.cs:34-37` generalized for `Household` & `User` targets without requiring `Devices` capability; `GET /internal/v1/homemix/events/catalog` for `Jarvis`; `AddonEventPublished` → `Jarvis`; `Jarvis` `BusEventRecorded` → `useEventBusStream` → `useMixHost.ts` & `BusEventTriggerConsumer`; `@home-apps/sdk` + `ConsentPanel.vue:37` addon consent UI. | **Parallel** with S4 (after S1, S2) | `HomeApps` |
| **S4** | **External Event Gateway & OAuth Consent** (`2.13–2.17`): `Auth` consent scopes (`eventsRead`, `eventsWebhook`, `eventsLocation`, `eventsAccount`, `eventsHouseholdIds`, `eventsWebhookHost`) on `AuthorizationCode` & `Session.cs:9` + `sid` claim in `TokenIssuer.cs:105-128` + `AppSessionRevoked` from `Identity.SignOut`/`SignOutEverywhere`; `Jarvis` `/jarvis/events` (catch-up), `/jarvis/events/stream` (SSE), `/jarvis/events/webhooks` (CRUD + HMAC-SHA256 delivery worker + `ConnectCallback` `SsrfGuard`), `POST /jarvis/events*` → `403`; Traefik `PathPrefix('/jarvis/events')` in `compose.dev.yaml`, `compose.prod.yaml`, `dev-routes.yaml` + `servicePaths.ts` SW bypass; `appsApi.ts`, `ConnectPage.vue` (`householdsApi.mine()`, single location-events toggle + webhook host), & `ConnectedAppsPage.vue` UI. | **Parallel** with S3 (after S1) | `HomeApps` |
| **S5** | **Automations Engine, Catalog & Flow Editor** (`2.18–2.26`, `2.28`, `2.29`): `Automations` & `AutomationRuns` in `Jarvis`; `ToolCall.RunId` nullable (`SetNull`) + `UserId` + `HouseholdId` + `AutomationId`/`AutomationName` + GDPR delete in `RunRepository` (`ForgetAsync`/`ApplyRetentionAsync`); role-scoped `GET /jarvis/api/v1/actions` (`2.23`); `AddonInstallationRemovedConsumer` & `DeviceRemoved` auto-disablement; `HouseholdsCeilings` updated for `AutomationsCanChange` & independent `ToolSources` (`2.25`); catalog endpoint; flow evaluator (trigger, `LastTriggerStateJson` edge detection `2.21`, `[from, to)` `timeWindow` in household IANA timezone, comparisons, `AND/OR`, `if/else`); action execution via `GatewayToolExecutor` (`device_` prefix); save-time confirmation (`2.24`); Member "for self" strict action guard (`2.26`); loop cooldown + 5/min rate limit + 15s timeout + 5-failure disable (`2.29`); Web flow editor, `AccountPage.vue` & `HouseholdPage.vue` tabs (Guest-guarded). | **Sequential** after S2, S3 | `HomeApps` |
| **S6** | **Member Household Automations & Approval Flow** (`2.26`, `2.27`, `2.28`): Pending approval state for Member household automations (and reset on any non-Admin edit); `POST /jarvis/api/v1/automations/{id}/decide`; Admin Approve/Reject UI in `AutomationsPage.vue`; `NotificationRequested` + `AutomationApprovalRequested` / `AutomationApprovalDecided` / `AutomationApprovalSubmitted` contracts (packed via `scripts/pack.sh`); `Jarvis` `AutomationApprovalSubmittedConsumer`; `HomeApps.Chat` interactive card (`AutomationApprovalConsumer`, `DecideAutomationApproval`, `AssistantEndpoints.cs`, `MessageItem.vue`, `ActionCard.vue`). | **Sequential** after S5 | `HomeApps` + `../HomeApps.Chat` |

### Endpoints & messages with error codes

| Method | Route (Traefik prefix) | Caller | Request / Params | Response | Error codes (`status code`) |
|---|---|---|---|---|---|
| `GET` | `/admin/v1/households/settings` | Server Admin+ | — | `HouseholdsServerSettingsView { maxBusEventDays, defaultMaxBusEventDays }` | `401`, `403` |
| `PUT` | `/admin/v1/households/settings` | Server **Owner** (`Policies.Owner`) | `{ maxBusEventDays: int }` (`1..30`) | `HouseholdsServerSettingsView` | `400 household.max_bus_event_days_invalid`, `401`, `403` |
| `GET` | `/jarvis/api/v1/events` | Signed-in user (`aud == homeapps`) | `?scope=all\|account\|household&householdId=&since=&limit=50` | `BusEventView[]` | `400 jarvis.invalid_query`, `403 jarvis.forbidden`, `404 households.not_found` |
| `GET` | `/jarvis/api/v1/events/stream` | Signed-in user (`aud == homeapps`) | `?lastEventId=` (or `Last-Event-ID` header) | `text/event-stream` (`bus_event`, `device_state`, `ping`) | `401`, `403 jarvis.forbidden` |
| `GET` | `/jarvis/events` | Connected App (`ev_read`) | `?scope=&householdId=&since=&limit=50` | `BusEventView[]` | `401`, `403 jarvis.events_consent_required` |
| `GET` | `/jarvis/events/stream` | Connected App (`ev_read`) | `?scope=&householdId=&since=` / `Last-Event-ID` | `text/event-stream` (`bus_event`, `device_state`, `ping`) | `401`, `403 jarvis.events_consent_required` |
| `POST` | `/jarvis/events` | Connected App | — | — | `403 jarvis.external_publish_forbidden` |
| `POST` | `/jarvis/events/webhooks` | Connected App (`ev_wh`) | `{ url, secret?, scope, householdId?, eventTypes? }` | `201 WebhookView` | `400 jarvis.invalid_webhook_url`, `403 jarvis.events_consent_required`, `403 jarvis.webhook_host_mismatch`, `409 jarvis.webhook_limit` |
| `GET` | `/jarvis/events/webhooks` | Connected App (`ev_wh`) | — | `WebhookView[]` | `403 jarvis.events_consent_required` |
| `DELETE` | `/jarvis/events/webhooks/{id}` | Connected App (`ev_wh`) / 1st party | — | `204` | `404 jarvis.webhook_not_found` |
| `POST` | `/homemix/api/v1/installations/{id}/events` | Addon iframe / script / trigger / assistant | `{ type, summary, data? }` | `202` | `400 homemix.undeclared_event`, `403 homemix.forbidden`, `404 homemix.not_found`, `429 rate_limited` + `Retry-After` |
| `GET` | `/internal/v1/homemix/events/catalog` | `Jarvis` service (`X-Client-Id`/`Secret`) | `?householdId=&userId=` | `AddonEventSchemaView[]` | `401` |
| `GET` | `/jarvis/api/v1/actions` | Signed-in user (`aud == homeapps`) | `?householdId=&limit=50` (no `householdId`: own calls; `Member`: own household calls; `Admin+`: household automation calls + own) | `ActionLogView[]` (incl. `automationId`, `automationName`) | `403 jarvis.forbidden` |
| `GET` | `/jarvis/api/v1/automations/catalog` | Member+ / User (`aud == homeapps`) | `?householdId=` | `AutomationCatalogView` | `403 jarvis.forbidden`, `404 households.not_found` |
| `GET` | `/jarvis/api/v1/automations` | Member+ / User (`aud == homeapps`) | `?householdId=` | `AutomationView[]` | `403 jarvis.forbidden`, `404 households.not_found` |
| `POST` | `/jarvis/api/v1/automations` | Member+ / User (Guest: 403) | `SaveAutomationRequest` | `201 AutomationView` | `400 validation`, `403 jarvis.forbidden`, `409 jarvis.confirmation_required`, `400 jarvis.action_never_allowed` |
| `PUT` | `/jarvis/api/v1/automations/{id}` | Author / Admin+ (`aud == homeapps`) | `SaveAutomationRequest` | `200 AutomationView` | `403 jarvis.forbidden`, `404 jarvis.automation_not_found`, `409 jarvis.confirmation_required` |
| `PATCH` | `/jarvis/api/v1/automations/{id}/enabled` | Author (self) / Admin+ | `{ enabled: bool }` | `200 AutomationView` | `403 jarvis.forbidden`, `409 jarvis.awaiting_approval` |
| `DELETE` | `/jarvis/api/v1/automations/{id}` | Author / Admin+ (`aud == homeapps`) | — | `204` | `403 jarvis.forbidden`, `404 jarvis.automation_not_found` |
| `POST` | `/jarvis/api/v1/automations/{id}/decide` | Household Admin+ (`aud == homeapps`) | `{ approve: bool, reason? }` | `200 AutomationView` | `403 jarvis.forbidden`, `404 jarvis.automation_not_found`, `409 jarvis.not_pending_approval` |
| `GET` | `/jarvis/api/v1/automations/{id}/runs` | Author / Admin+ (`aud == homeapps`) | `?limit=50` | `AutomationRunView[]` | `403 jarvis.forbidden`, `404 jarvis.automation_not_found` |

**Auth consent & connected apps (`src/Auth/`):**
- `POST /auth/oauth/consent`: `ConsentDecisionRequest` adds `{ eventsRead: bool, eventsWebhook: bool, eventsLocation: bool, eventsAccount: bool, eventsHouseholdIds: Guid[], eventsWebhookHost?: string }`. (`ConnectPage.vue` loads user households via `householdsApi.mine()`).
- `GET /auth/v1/me/apps`: `ConnectedApp` adds `{ eventsRead, eventsWebhook, eventsLocation, eventsAccount, eventsHouseholdIds, eventsWebhookHost }`.

**Integration events (`src/Contracts/HomeApps.Contracts/`):**
- `HomeApps.Contracts.Events/BusEventRecorded(Guid EventId, string Scope, Guid? HouseholdId, Guid? UserId, string Source, string Type, string Summary, string Visibility, bool IsLocation, DateTimeOffset OccurredAt, string? DataJson, Guid? CorrelationAutomationId, int CorrelationDepth)`
- `HomeApps.Contracts.HomeMix/AddonEventPublished(Guid InstallationId, string AddonId, string TargetKind, Guid TargetId, Guid ActorUserId, string Type, string Summary, string? DataJson, DateTimeOffset OccurredAt)`
- `HomeApps.Contracts.HomeMix/AddonInstallationRemoved(Guid InstallationId, string AddonId, string TargetKind, Guid TargetId, DateTimeOffset RemovedAt)`
- `HomeApps.Contracts.Auth/AppSessionRevoked(Guid SessionId, Guid UserId, string ClientId, DateTimeOffset RevokedAt)`
- `HomeApps.Contracts.Events/AutomationApprovalRequested(Guid AutomationId, Guid HouseholdId, Guid AuthorUserId, string AuthorName, string Name, string Summary, IReadOnlyList<Guid> AdminUserIds, DateTimeOffset RequestedAt)`
- `HomeApps.Contracts.Events/AutomationApprovalSubmitted(Guid AutomationId, Guid HouseholdId, Guid DecidedByUserId, bool Approved, string? Reason, DateTimeOffset SubmittedAt)`
- `HomeApps.Contracts.Events/AutomationApprovalDecided(Guid AutomationId, Guid HouseholdId, bool Approved, Guid DecidedByUserId, string? Reason, DateTimeOffset DecidedAt)`

### Data & migrations

1. **`Jarvis` (`homeapps_jarvis`, migrations: `AddEventBus`, `AddEventWebhooks`, `AddAutomations`):**
   - `BusEvents`: `Id (Guid PK, v7)`, `Scope (string 16: Household|Account)`, `HouseholdId (Guid?)`, `UserId (Guid?)`, `Source (string 64)`, `Type (string 128)`, `Summary (string 256)`, `Visibility (string 16: Guest|Member|Admin|OwnerOnly)`, `IsLocation (bool)`, `DataJson (jsonb?)`, `OccurredAt (timestamptz)`, `ExpiresAt (timestamptz)`. Indexes: `(HouseholdId, Id)`, `(UserId, Id)`, `(ExpiresAt)`.
   - `EventWebhooks`: `Id (Guid PK)`, `UserId (Guid)`, `SessionId (Guid)`, `ClientId (string 64)`, `Url (string 512)`, `SecretHash (string 128)`, `EncryptedSecret (string 512, DataProtection)`, `Scope (string 16)`, `HouseholdId (Guid?)`, `AllowLocation (bool)`, `EventTypes (jsonb)`, `Enabled (bool)`, `ConsecutiveFailures (int)`, `LastError (string? 500)`, `CreatedAt (timestamptz)`. Index: `(UserId, SessionId)`.
   - `Automations`: `Id (Guid PK)`, `Scope (string 16)`, `HouseholdId (Guid?)`, `AuthorUserId (Guid)`, `EffectiveUserId (Guid)`, `Name (string 100)`, `Enabled (bool)`, `ApprovalStatus (string 24: Approved|Pending|Rejected)`, `ApprovalReason (string? 300)`, `TriggerJson (jsonb)`, `ConditionJson (jsonb?)`, `ActionsJson (jsonb)`, `LastTriggerStateJson (jsonb?)`, `ConfirmedActionsHash (string? 64)`, `ConsecutiveFailures (int)`, `DisabledByFailures (bool)`, `LastRunAt (timestamptz?)`, `LastError (string? 500)`, `CreatedAt`, `UpdatedAt`, `Version (xmin)`.
   - `AutomationRuns`: `Id (Guid PK, v7)`, `AutomationId (Guid FK cascade)`, `TriggerEventId (Guid)`, `Status (string 24: Succeeded|Failed|Skipped|Rejected)`, `Summary (string? 500)`, `Error (string? 500)`, `StartedAt`, `FinishedAt`. Unique index: `(AutomationId, TriggerEventId)`.
   - `ToolCalls` (`ToolCall.cs:10`, `ToolCallConfiguration.cs:17`): make `RunId` nullable (`Guid?`, `IsRequired(false)`, `OnDelete(DeleteBehavior.SetNull)`), add `UserId (Guid)`, `HouseholdId (Guid?)`, `AutomationId (Guid?)`, and `AutomationName (string? 100)` with index on `(HouseholdId, CalledAt)` and `(UserId, CalledAt)` for `2.23` attribution and GDPR deletion.
2. **`Households` (`homeapps_households`, migration: `AddAssistantEventBusSettings`):**
   - `Households` table (`HouseholdConfiguration.cs:34`): add `AssistantBusEventDays (int, default 7)` and `AssistantAutomationsCanChange (bool, default true)`.
   - `ServerSettings` table (`Key (string 32 PK, "default")`, `MaxBusEventDays (int?)`, `UpdatedAt (timestamptz)`, `UpdatedByUserId (Guid?)`).
3. **`Auth` (`homeapps_auth`, migration: `AddConnectedAppEventGrants`):**
   - `AuthorizationCodes` & `Sessions` (`Session.cs:9`): add `EventsRead (bool)`, `EventsWebhook (bool)`, `EventsLocation (bool)`, `EventsAccount (bool)`, `EventsHouseholdIds (jsonb)`, `EventsWebhookHost (string? 255)`.
4. **`HomeMix` (`homeapps_homemix`, migration: `AddInstallationEventConsents`):**
   - `Installations` (`Installation.cs:12`): add `DeclaredPublishEvents (jsonb)`, `DeclaredListenEvents (jsonb)` to detect new event types on update (`2.9`).

### UI states

- **Admin → Domy (`/admin/homes`, `HouseholdsPage.vue`)**: When `session.isOwner`, show a compact "Ustawienia zdarzeń domów" card with `InputNumber` (`1..30`) for `Maksymalna historia zdarzeń domu (dni)` and Save button (`PUT /admin/v1/households/settings`); non-Owner server Admins do not see the edit control.
- **Household → JARVIS tab (`AssistantCard.vue:222-258`)**: new inputs `busEventDays` (`1..maxBusEventDays`, labeled clearly as bus history separate from `eventDays`) and `automationsCanChange` toggle (Admin+ edit; Member/Guest read-only).
- **Household → Automations tab (`homes/:id/automations`, hidden & guarded for `Guest`) & Account → Automations (`account/automations`, listed in `AccountPage.vue:7-16`)**:
  - Loading (`Skeleton`), Error (`Message`), Empty (Admin/Member CTA "+ Nowa automatyzacja"; Guest: hidden tab + route guard + 403), Data (list with status badges: Aktywna / Wyłączona / Wyłączona po 5 błędach / Czeka na zgodę admina / Odrzucona).
  - Pending approval actions for Admin+: Approve / Reject buttons + optional reason (`POST /jarvis/api/v1/automations/{id}/decide`) directly on pending cards (`AutomationCard.vue`).
  - Flow editor: Trigger picker (Source → Event Type → Field), Edge/Condition builder (`<, <=, >, >=, =, ≠, zawiera`, `I/LUB`, `Jeśli / W przeciwnym razie`), Action builder (Device control, Addon/Plugin tool, Notification, Webhook), Save-time confirmation modal (`2.24`) when any selected action has `DestructiveHint` or is a webhook.
  - Run history drawer/panel + JARVIS action log (`GET /jarvis/api/v1/actions`) showing automation-executed tool calls with `automationName`.
- **HomeMix install / re-consent (`ConsentPanel.vue:37`, `StoreEntryPage.vue`, `HomeMixSettings.vue`)**:
  - Display `Ogłasza zdarzenia: …` (`events.publishes`) and `Słucha zdarzeń: …` (`events.listens`) alongside `capabilities`, `network`, and `jarvis` (`Consent` in `homemix/api.ts:12`).
- **OAuth `/connect` (`ConnectPage.vue`) & `ConnectedAppsPage.vue`**:
  - Checkboxes for `Czytanie zdarzeń` (`eventsRead`), single `Zdarzenia lokalizacji` (`eventsLocation`) toggle covering all selected households, `Wysyłanie zdarzeń na adres (webhook)` (`eventsWebhook` + HTTPS `eventsWebhookHost` input), and scope picker (`Moje konto` + multi-select of user's households from `householdsApi.mine()`). `ConnectedAppsPage.vue` renders granted event scopes + webhook host and `<Message v-if="error">` on load failure.

---

## Developer Implementation Blueprint

### (1) Exact project and file paths to create or modify

- **`compose.dev.yaml`**, **`compose.prod.yaml`**, **`dynamic/dev-routes.yaml`**:
  - `[MODIFY]` `compose.dev.yaml:355`, `compose.prod.yaml:271`, `dynamic/dev-routes.yaml:43` (add `|| PathPrefix('/jarvis/events')` to `jarvis` / `jarvis-host` Traefik rules).
- **`src/Contracts/HomeApps.Contracts/`**:
  - `[NEW]` `Events/BusEventRecorded.cs`, `Events/AutomationApprovalRequested.cs`, `Events/AutomationApprovalSubmitted.cs`, `Events/AutomationApprovalDecided.cs`
  - `[NEW]` `HomeMix/AddonEventPublished.cs`, `HomeMix/AddonInstallationRemoved.cs`
  - `[NEW]` `Auth/AppSessionRevoked.cs`
- **`src/Households/`**:
  - `[NEW]` `Households.Domain/Settings/HouseholdsServerSettings.cs`, `Households.Application/Abstractions/IServerSettingsRepository.cs`, `Households.Application/Admin/GetServerSettings/`, `Households.Application/Admin/UpdateServerSettings/`, `Households.Infrastructure/Persistence/Configurations/ServerSettingsConfiguration.cs`, `Households.Infrastructure/Persistence/ServerSettingsRepository.cs`
  - `[MODIFY]` `Households.Domain/Households/HouseholdAssistant.cs:10-66` (add `BusEventDays`, `AutomationsCanChange`, `DefaultBusEventDays = 7`, `MaxBusEventDays = 30`, update `Update(.., int maxBusEventDays)` at `:40`), `Households.Domain/Households/HouseholdErrors.cs` (`MaxBusEventDaysInvalid`)
  - `[MODIFY]` `Households.Application/Common/HouseholdSettings.cs:4-10` (add `MaxBusEventDays = 30`), `Households.Application/Assistant/AssistantView.cs:6-10`, `UpdateAssistant/UpdateAssistantCommand.cs`, `UpdateAssistant/UpdateAssistantHandler.cs:12-25`, `UpdateAssistant/UpdateAssistantValidator.cs`, `GetHouseholdAssistant/GetHouseholdAssistantHandler.cs` (include `MaxBusEventDays`, `BusEventDays`, `AutomationsCanChange`, `TimeZone`)
  - `[MODIFY]` `Households.Infrastructure/Persistence/HouseholdsDbContext.cs:14-21`, `Households.Infrastructure/Persistence/Configurations/HouseholdConfiguration.cs:34-43` + migration `AddAssistantEventBusSettings`
  - `[MODIFY]` `Households.Api/DependencyInjection.cs:20-33` (add `Policies.Owner = "households-owner"` requiring `"Owner"`), `Households.Api/Endpoints/AdminEndpoints.cs:15-22` (add `GET/PUT /settings`), `Households.Api/Endpoints/AssistantEndpoints.cs:12,26`, `Households.Api/appsettings.json:16-20` (`Households:MaxBusEventDays = 30`)
- **`src/Jarvis/`**:
  - `[NEW]` `Jarvis.Domain/Events/BusEvent.cs`, `Jarvis.Domain/Events/EventScope.cs`, `Jarvis.Domain/Events/EventVisibility.cs`, `Jarvis.Domain/Events/EventWebhook.cs`, `Jarvis.Domain/Events/EventErrors.cs`
  - `[NEW]` `Jarvis.Domain/Automations/Automation.cs`, `Jarvis.Domain/Automations/AutomationRun.cs`, `Jarvis.Domain/Automations/AutomationErrors.cs`, `Jarvis.Domain/Automations/FlowDefinition.cs`
  - `[MODIFY]` `Jarvis.Domain/ToolCalls/ToolCall.cs:10,40` (nullable `Guid? RunId`, add `UserId`, `HouseholdId`, `AutomationId`, `AutomationName`, `RecordForAutomation(...)`)
  - `[NEW]` `Jarvis.Application/Events/{RecordBusEvent,ListBusEvents,RegisterWebhook,DeleteWebhook,ListWebhooks}/` + `Abstractions/{IBusEventRepository,IEventWebhookRepository,IEventStreamRegistry,IHouseholdRoles,ISsrfGuard}.cs`
  - `[NEW]` `Jarvis.Application/Automations/{GetCatalog,ListAutomations,SaveAutomation,ToggleAutomation,DeleteAutomation,DecideApproval,ListRuns,EvaluateEvent}/` + `Abstractions/IAutomationRepository.cs`
  - `[NEW]` `Jarvis.Application/Actions/ListActionLog/` (queries `ToolCalls` with caller/role scoping for `2.23`)
  - `[MODIFY]` `Jarvis.Application/Gateway/HouseholdCeiling.cs:16-33` (add `AutomationsCanChange`, `BusEventDays`, `TimeZone`, and `AllowsForAutomation(ToolSource, bool readOnly)` independent of `Enabled`), `Jarvis.Application/Gateway/IHouseholdDevices.cs`
  - `[MODIFY]` `Jarvis.Application/Housekeeping/ApplyRetention/ApplyRetentionHandler.cs` (prune `BusEvents` by `min(ExpiresAt, OccurredAt + BusEventDays)`)
  - `[MODIFY]` `Jarvis.Infrastructure/Persistence/JarvisDbContext.cs:16-24`, `Persistence/Configurations/ToolCallConfiguration.cs:17` (`IsRequired(false)` + `DeleteBehavior.SetNull` + `UserId`/`HouseholdId` indexes), `Persistence/RunRepository.cs:17-28` (delete `ToolCalls` in `ApplyRetentionAsync` and `ForgetAsync`), + new configurations + repositories + migrations
  - `[MODIFY]` `Jarvis.Infrastructure/Gateway/HouseholdsCeilings.cs:60` (extend `View` with `AutomationsCanChange`, `BusEventDays`, `TimeZone`), `Jarvis.Infrastructure/Tools/GatewayToolExecutor.cs:13-40` (enforce `IHouseholdCeilings` + `NeverAllowed` for automation calls)
  - `[NEW]` `Jarvis.Infrastructure/Gateway/HouseholdsRoles.cs` (implements `IHouseholdRoles` via `GET /internal/v1/households/{id}/members`, 45s cache)
  - `[NEW]` `Jarvis.Infrastructure/Events/{CoreEventsConsumer,DeviceEventsConsumer,PluginEventsHostedBridge,EventStreamRegistry,SsrfGuard,WebhookDeliveryWorker}.cs`
  - `[NEW]` `Jarvis.Infrastructure/Automations/{AutomationEventConsumer,AutomationExecutor,HomeMixCatalogClient}.cs`
  - `[NEW]` `Jarvis.Infrastructure/Messaging/{AutomationApprovalSubmittedConsumer,AddonInstallationRemovedConsumer}.cs`
  - `[MODIFY]` `Jarvis.Infrastructure/DependencyInjection.cs:27-72` (register repos, `HouseholdsRoles`, `EventStreamRegistry`, `SsrfGuard`, `WebhookDeliveryWorker`, `PluginEventsHostedBridge`, `HomeMixCatalogClient`)
  - `[NEW]` `Jarvis.Api/Endpoints/{BusEventsEndpoints,ExternalEventsEndpoints,AutomationEndpoints}.cs` + `Requests/{RegisterWebhookRequest,SaveAutomationRequest,DecideAutomationRequest}.cs`
  - `[MODIFY]` `Jarvis.Api/Endpoints/AssistantEndpoints.cs:31-70` (extract shared `FirstPartyOnly` filter enforcing `aud == JwtOptions.Audience` for all `/jarvis/api/v1/*`; add `GET /actions`)
- **`src/HomeMix/`**:
  - `[MODIFY]` `HomeMix.Domain/Manifests/AddonManifest.cs:10` (add `AddonEventsDeclaration? Events`), `AddonManifestParser.cs`
  - `[MODIFY]` `HomeMix.Domain/Installations/Installation.cs:12,69,107` (store & diff `Events.Publishes` / `Events.Listens` for re-consent)
  - `[MODIFY]` `HomeMix.Application/Installations/RemoveInstallation/RemoveInstallationHandler.cs:22-43` (publish `AddonInstallationRemoved` on removal), `HomeMix.Application/Triggers/TriggerDispatcher.cs:31-58` (support `BusEventTriggerOccurrence` across `InstallTarget.Household` & `InstallTarget.User`, without requiring `AddonCapabilities.Devices`), + extend consent/package/store views with `Publishes` / `Listens` + `GetEventCatalog` query
  - `[NEW]` `HomeMix.Application/Events/PublishAddonEvent/` + `HomeMix.Infrastructure/Triggers/BusEventTriggerConsumer.cs`
  - `[NEW]` `HomeMix.Api/Endpoints/EventEndpoints.cs` (with `.AllowAssistant()`), `HomeMix.Api/Endpoints/InternalEventsEndpoints.cs`, `HomeMix.Api/Requests/PublishAddonEventRequest.cs`
  - `[MODIFY]` `HomeMix.Api/Mcp/ScriptBridge.cs:14`, `HomeMix.Api/Mcp/ScriptSession.cs:46`, `HomeMix.Api/Triggers/TriggerSession.cs:18-39`, `HomeMix.Api/Triggers/TriggerScriptRunner.cs:20,122` (add `events.publish` & `TriggerKind.BusEvent`)
- **`src/Auth/`**:
  - `[MODIFY]` `Auth.Domain/ConnectedApps/AuthorizationCode.cs:11`, `Auth.Domain/Identities/Session.cs:9`, `Auth.Domain/Identities/Identity.SignIn.cs:166-184` (store event scopes + `EventsWebhookHost`; raise `SessionRevokedDomainEvent` in `SignOut` / `SignOutEverywhere`)
  - `[MODIFY]` `Auth.Application/ConnectedApps/{PreviewConsent,DecideConsent,ListConnectedApps,RedeemCode,RefreshAppTokens,RevokeAppToken}/` + `Auth.Infrastructure/Security/TokenIssuer.cs:105-128` (emit `sid`, `ev_read`, `ev_wh`, `ev_loc`, `ev_acc`, `ev_hh`, `ev_wh_host` claims; publish `AppSessionRevoked`)
  - `[MODIFY]` `Auth.Api/ConnectedApps/ConnectedAppEndpoints.cs:93-103`
- **`src/Web/`**:
  - `[NEW]` `src/features/events/{api.ts,stream.ts,useEventBusStream.ts}`
  - `[NEW]` `src/features/automations/{api.ts,pages/AutomationsPage.vue,components/{FlowEditor.vue,AutomationCard.vue,RunHistoryDialog.vue,ApprovalConfirmDialog.vue}}`
  - `[MODIFY]` `src/app/servicePaths.ts:16` (`/ ^\/jarvis\/(api|mcp|events)(\/|$)/`)
  - `[MODIFY]` `src/app/layouts/AppLayout.vue:15`, `src/features/wall/WallPage.vue:29`, `src/features/wall/WallMixPage.vue:16` (mount `useEventBusStream`)
  - `[MODIFY]` `src/app/router.ts:34-80,113-160` (add `account-automations` & `household-automations`)
  - `[MODIFY]` `src/features/admin/pages/HouseholdsPage.vue:65-120`, `src/features/households/api.ts:46-60` (Owner-only `MaxBusEventDays` editor)
  - `[MODIFY]` `src/features/account/pages/AccountPage.vue:7-16`, `src/features/households/pages/HouseholdPage.vue:42-49,81-86` (`Guest` hidden + route-guarded)
  - `[MODIFY]` `src/features/devices/api.ts:119-126`, `src/features/devices/components/AssistantCard.vue:45-121,222-258` (`busEventDays`, `maxBusEventDays`, `automationsCanChange`)
  - `[MODIFY]` `src/features/account/appsApi.ts:16-30,66-68`, `src/features/auth/pages/ConnectPage.vue:17,23,31-38,62-75` (call `householdsApi.mine()`, single location-events toggle + webhook-host inputs), `src/features/account/pages/ConnectedAppsPage.vue:19,44-57`
  - `[MODIFY]` `src/features/homemix/api.ts:12`, `src/features/homemix/ConsentPanel.vue:37`, `src/features/homemix/useMixHost.ts:66-100` (render `events.publishes`/`listens` + forward `bus_event` from `useEventBusStream`)
  - `[MODIFY]` `src/shared/i18n/pl.json`, `src/Web/homemix/sdk/src/protocol.ts` (`events.publish`, `events.on`)
- **`../HomeApps.Chat` (Stage S6; run root `scripts/pack.sh` first so `Directory.Packages.props:11` picks up new `HomeApps.Contracts`):**
  - `[NEW]` `Chat.Infrastructure/Messaging/AutomationApprovalConsumer.cs` (handles `AutomationApprovalRequested` & `AutomationApprovalDecided`), `Chat.Application/Automations/DecideAutomationApproval/` (publishes `AutomationApprovalSubmitted`)
  - `[MODIFY]` `Chat.Api/Endpoints/AssistantEndpoints.cs:27-34` (add `POST /messages/{messageId:guid}/automation-approvals/{automationId:guid}`), `Chat.Web/src/MessageItem.vue:49,108-114`, `Chat.Web/src/ActionCard.vue:63` (allow Admin+ to Approve/Reject automation approval cards).

### (2) Exact public contracts and wire protocols

1. **SSE Frame (`/jarvis/api/v1/events/stream` & `/jarvis/events/stream`)** — mirrors `DeviceStateEndpoints.cs`:
   - `KeepAlive = 20s` (`event: ping`, `data: {}`), `MaxLifetime = 15m` (client reconnects with `Last-Event-ID`).
   - `id: <BusEvent.Id (UUIDv7)>`, `event: bus_event`, `data: {"id":"...","scope":"Household","householdId":"...","userId":null,"source":"devices","type":"device.event.button","summary":"Przycisk wciśnięty","visibility":"Member","isLocation":false,"occurredAt":"2026-12-02T20:00:00Z","data":{"clicks":1}}`.
   - Live-only `device.state` uses `event: device_state`, `id` omitted (`2.5`).
2. **Webhook HTTP POST (`2.15`)**:
   - Headers: `Content-Type: application/json`, `X-HomeApps-Event-Id: <id>`, `X-HomeApps-Timestamp: <unix>`, `X-HomeApps-Signature: sha256=<hex(HMAC-SHA256(secret, timestamp + "." + body))>`.
   - Timeout: `10s`, `AllowAutoRedirect = false`.
3. **Core & Plugin Event-to-Visibility Inventory (`CoreEventsConsumer` & `PluginEventsHostedBridge`)**:
   - `Devices`: `DeviceStateChanged` (live-only, `Member`), `DeviceEventOccurred` (`Member`; `IsLocation = true` when location event), `DeviceRemoved` (`Member`, disables referencing automations).
   - `Households`: `MemberJoined` (`Member`), `MemberLeft` (`Member` + evicts streams), `MemberRoleChanged` (`Admin` + evicts streams), `HouseholdArchived` (`Member` + evicts streams + disables automations), `InviteCreated` (`Admin`).
   - `Accounts`: `UserProfileUpdated` (`Account`), `UserDisabled` (`Account` + evicts streams + disables automations), `UserErased` (no `BusEvent` recorded; evicts streams, purges user `BusEvents`, `EventWebhooks`, `ToolCalls`, personal `Automations`, and disables household automations authored/approved by user).
   - `Auth`: `AppSessionRevoked` (evicts `EventStreamRegistry` & disables `EventWebhooks` by `SessionId`).
   - `Notifications`: `NotificationRequested` (`Account`, recorded once per `UserId` in `UserIds`).
   - `Plugins` (`PluginEventsHostedBridge`): binds raw-JSON queues to MassTransit `<Namespace>:<TypeName>` exchanges for `manifest.events.publishes` **excluding** `HomeApps.Contracts.Assistant.*` RPC messages; relies on plugin write-time `HouseholdPermissionBehavior` and routes private items (`UserId != null`) as `Account`-scoped.
4. **FlowDefinition JSON (`Automations.TriggerJson` / `ConditionJson` / `ActionsJson`)**:
   - `Trigger`: `{ "scope": "Household"|"Account", "source": "devices", "eventType": "device.state"|"device.event.motion"|..., "deviceId?": "guid", "field?": "temperature", "edge?": "roseTo"|"fellTo"|"changed"|"any", "timeWindow?": { "from": "22:00", "to": "06:00" } }` (`[from, to)` in household/account IANA timezone).
   - `Condition`: `{ "op": "and"|"or", "rules": [{ "field": "temperature", "cmp": "lt"|"lte"|"gt"|"gte"|"eq"|"neq"|"contains", "value": 19 }] }`.
   - `Actions`: `[{ "kind": "mcp_tool"|"notify"|"webhook", "tool?": "device_thermostat_set", "args?": {...}, "notify?": { "userIds": [...], "title": "...", "body": "..." }, "webhook?": { "url": "https://..." } }]` (+ optional `elseActions`).

### (3) Concurrency, timeout & failure-mode invariants

- **Permission, role & consent invariant (`2.3`, `2.26–2.28`)**:
  - `EventStreamRegistry.Publish` checks `IHouseholdRoles.GetRoleAsync(householdId, userId)` + `IsLocation` (requires `ev_loc` for connected apps, never `Guest`) + `Visibility` before writing to any SSE channel.
  - `AutomationExecutor` checks `IHouseholdRoles.GetRoleAsync(householdId, effectiveUserId)` **before** executing actions; if `effectiveUserId` lost the required role or left, the automation is disabled, `AutomationRun` is logged `Rejected`, and Admins are notified.
  - Unapproved Member household automations ("for self") are forced to `ApprovalStatus = Pending` at save if `Actions` contain anything other than `notify.userIds == [AuthorUserId]`, personal account addon tools, or personal webhooks; any non-Admin `PUT` on a household automation resets `ApprovalStatus = Pending`, `Enabled = false`, `EffectiveUserId = AuthorUserId`.
  - `GET /jarvis/api/v1/actions` enforces strict isolation: Members only see `ToolCalls` with `UserId == currentUser`; Admin+ with `householdId` see `AutomationId != null` or their own `UserId`, never another member's private JARVIS run arguments.
- **Automation loop, edge & failure invariants (`2.21`, `2.29`)**:
  - Loop guard combines (a) `CorrelationAutomationId == Automation.Id || CorrelationDepth >= 3` on `BusEventRecorded`, (b) a `10s` per-`(AutomationId, TargetKey)` mutation cooldown in `IMemoryCache` for cross-service side effects (`Devices`, plugins), and (c) a `5 runs / 60s` per-automation rate limit.
  - Edge conditions (`roseTo`, `fellTo`, `changed`) compare against `Automations.LastTriggerStateJson` persisted atomically with `AutomationRuns`.
  - `15s` execution timeout per run; `5` consecutive `Failed` runs set `Enabled = false, DisabledByFailures = true` and publish `NotificationRequested` to Admins.
- **Idempotency**: `AutomationRuns` unique index on `(AutomationId, TriggerEventId)` prevents duplicate execution on message replay.
- **SSRF invariant (`2.15`)**: `SsrfGuard` validates every resolved `IPAddress` inside `SocketsHttpHandler.ConnectCallback` (rejecting non-HTTPS, loopback `127.0.0.0/8`, `::1`, private `10/8`, `172.16/12`, `192.168/16`, `fc00::/7`, link-local/metadata `169.254.0.0/16`, `fe80::/10`, `0.0.0.0/8`, `100.64.0.0/10`, and unmapped IPv4-in-IPv6 `::ffff:0:0/96`), connects the socket directly to the validated IP, and disables redirects (`AllowAutoRedirect = false`).

---

## 3. Risks and concrete test scenarios

### Key risks
1. **Dynamic plugin exchange binding (`2.7`):** If a plugin is offline when `Jarvis` starts, `PluginEventsHostedBridge` retries discovery every 60s until bound to `<Namespace>:<TypeName>`.
2. **Stale household role cache on `MemberLeft`:** `Jarvis` invalidates `IHouseholdRoles` and `HouseholdsCeilings` caches in the same consumer that closes SSE streams.
3. **Cloudflare Tunnel SSE drops (`2.14`):** `Last-Event-ID` catch-up from `BusEvents` ensures zero missed events within retention.
4. **Prompt/data injection in event summaries:** `Summary` is capped at 256 chars, stripped of control characters, and never passed as raw instructions.

### Concrete test scenarios

- **S1 (`Households.Api.Tests` + `Jarvis.Api.Tests`):** Owner updates `PUT /admin/v1/households/settings` (`maxBusEventDays = 14`), non-Owner Admin gets `403`, `busEventDays = 15` fails with `400 household.assistant_retention_invalid`; `DeviceStateChanged` streams live without inserting into `BusEvents`; `NotificationRequested` inserts `Account`-scoped rows per recipient; `UserErased` purges user `BusEvents`, `EventWebhooks`, `ToolCalls`, and personal `Automations`; `PluginEventsHostedBridge` ignores `AssistantInvoked`.
- **S2 (`Jarvis.Api.Tests` + `src/Web`):** Guest receives `Guest`-visible events only and zero `IsLocation` events; `MemberLeft` immediately terminates active SSE stream; reconnect with `Last-Event-ID` replays missed events; `/wall` receives live events via `useEventBusStream`; `/admin/homes` renders `MaxBusEventDays` editor only for server Owner.
- **S3 (`HomeMix.Api.Tests`):** Undeclared addon event → `400 homemix.undeclared_event`; 61st event in 1 min → `429 rate_limited` + `Retry-After`; manifest update adding `events.listens` → `409 homemix.consent_required`; `TriggerKind.BusEvent` fires on matching `BusEventRecorded` for both `Household` and `User` targets without requiring `Devices` capability; `RemoveInstallationHandler` publishes `AddonInstallationRemoved` and disables referencing automations.
- **S4 (`Auth.Api.Tests` & `Jarvis.Api.Tests`):** Connected app JWT (`aud = Jarvis:Resource`) calling `/jarvis/api/v1/events*` or `/jarvis/api/v1/automations*` → `403`; `POST /jarvis/events` → `403`; connected app without `ev_loc` receives zero `IsLocation` events; webhook URL `http://127.0.0.1` / `http://169.254.169.254` / `http://[::ffff:127.0.0.1]` / host mismatch → `400`/`403`; `DELETE /auth/v1/me/sessions/{id}` publishes `AppSessionRevoked`, closes external SSE, and disables webhooks.
- **S5 (`Jarvis.Domain.Tests` & `Jarvis.Api.Tests` + `src/Web`):**
  - Temperature `< 19` triggers `device_thermostat_set` via `GatewayToolExecutor`, logged in `ToolCalls` (`RunId = null`, `AutomationId` set) and visible in `GET /jarvis/api/v1/actions` (Members cannot see other members' calls).
  - Edge condition `roseTo: true` fires once on `false → true`, ignores `true → true`; `timeWindow` `[22:00, 06:00)` evaluates in household IANA timezone.
  - `AutomationsCanChange = false` skips mutating `mcp_tool`, executes `notify`, logs `Skipped`, independent of `Assistant.Enabled`.
  - Member "for self" automation with another member in `notify.userIds` or household tool → forced `Pending`; non-Admin `PUT` resets `EffectiveUserId` & `ApprovalStatus = Pending`.
  - Cooldown/rate-limit stops cross-service loop; 5 consecutive failures disable automation and notify Admins; `Guest` cannot see or navigate to `household-automations`.
- **S6 (`Jarvis.Api.Tests` + `HomeApps.Chat`):** Member household automation saved as `Pending`; Admin approves (via Chat card publishing `AutomationApprovalSubmitted` or `AutomationsPage.vue`) → runs with Admin's rights and updates Chat card via `AutomationApprovalDecided`; Admin loses role → next run `Rejected`, automation disabled, Admins notified.

---

## 4. Rejected and deferred scope

- **New standalone `Events` microservice:** Rejected (D1) — unnecessary operational and cross-service overhead when `Jarvis` already owns the MCP Gateway, `ToolCalls`, and `HouseholdsCeilings`.
- **External apps publishing events to the bus (`2.16`):** Deferred per spec §5 (read-only + MCP tool responses only).
- **Scenes ("Aktywuj scenę"), time/cron triggers, delays ("przez X minut"), variables, reading another device's state in conditions, JARVIS creating automations:** Deferred per spec §5.
- **Migrating `Devices` SSE and `Chat` SignalR onto `/jarvis/api/v1/events/stream`:** Deferred per spec §5.
- **Cross-household / public events:** Rejected per spec §5.
