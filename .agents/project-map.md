# HomeApps Project Map

- **HEAD**: `a4236a0` (branch `master`, household-events S1-S4 merged: PRs #89, #90, #91, #92; S5 next), last updated 2026-12-04 (incremental from `5f9ef7c`: S4 external event gateway, Jarvis webhooks, Auth event consent, Traefik route, Web connect/connected apps). Earlier: from `868e1bf`, `d73f7c6`, `6290274`, `8222a94` (see git log).
- **Stack**: .NET 10 (`HomeApps.slnx`), Vue 3 + TypeScript (`src/Web`), PostgreSQL, RabbitMQ (MassTransit), SignalR, MCP (`ModelContextProtocol.AspNetCore`). npm scope `@home-apps/*`.
- **API versioning**: every service serves `/v1/...` (`MapVersionedGroup`, `EndpointExtensions.MapVersionedEndpoints`); legacy unversioned routes answer with `Deprecation`/`Sunset` (2028-01-01). Unversioned by design: OAuth and sockets. Clients and tests use `/v1`.
- **Tools**: Mac Device Emulator (`tools/mac-device-emulator/MacDeviceEmulator.slnx`).
- **Agent harness**: roles and skills live in `~/.agent-hub`; repo keeps only project-specific overrides (see Agent Overrides).

## Build & Test
- Build all (.NET, warnings = errors): `dotnet build HomeApps.slnx`
- Unit tests (no Docker): `dotnet test tests/<Svc>/<Svc>.Domain.Tests --blame-hang-timeout 30s` (also `*.Application.Tests`, `HomeApps.BuildingBlocks.Tests`, `HomeApps.Plugins.Tests`, `ExternalConfirmationUnitTests` in `Jarvis.Api.Tests`). Run `Jarvis.Api.Tests` with `TZ=UTC`: on a non-UTC host 29 tests fail (4 remain under UTC); follow-up: UTC offset handling at `src/Jarvis/Jarvis.Application/Runs/Agent.cs:131`
- Integration/API tests (requires Docker): `dotnet test HomeApps.slnx --blame-hang-timeout 120s`
- Mac Emulator: `dotnet build tools/mac-device-emulator/MacDeviceEmulator.slnx` & `dotnet test tools/mac-device-emulator/tests/MacDeviceEmulator.Tests/MacDeviceEmulator.Tests.csproj`
- Web: `cd src/Web && npm run type-check && npx eslint . && npm run test:run`
- Versioning tests: `tests/<Svc>/<Svc>.Api.Tests/VersioningTests.cs` (dual route, legacy headers, unversioned sockets)
- OpenAPI types: `cd src/Web && npm run api:types`

## Services (`src/`)
Each service has 4 layers: `<Svc>.Domain`, `<Svc>.Application`, `<Svc>.Infrastructure`, `<Svc>.Api`.

- **`src/Auth/`** (`/auth`): Users, OAuth/OIDC, connected apps, JWTs, refresh tokens.
  - Endpoints: `src/Auth/Auth.Api/Endpoints/`, `src/Auth/Auth.Api/ConnectedApps/ConnectedAppEndpoints.cs` (`ConsentDecisionRequest.cs`)
  - Security/JWT: `src/Auth/Auth.Infrastructure/Security/TokenIssuer.cs` (always emits `client_id` on first-party tokens; distinguish first-party vs connected-app by `aud == JwtOptions.Audience`; carries `sid`), `ClientRegistry.cs`, `SigningKeys.cs`, `PasswordHasher.cs`
  - Sessions: `src/Auth/Auth.Domain/Identities/Session.cs` (`Start` l.57), `Identities/Events/AppSessionEnded.cs`; endpoints `Auth.Api/Endpoints/MeEndpoints.cs` (`GET /sessions` l.56, `DELETE /sessions/{id}` l.59)
  - Connected apps & event consent (S4): `Auth.Application/ConnectedApps/{DecideConsent,PreviewConsent,RedeemCode,ListConnectedApps}/`, `Auth.Domain/ConnectedApps/{EventGrant.cs,AuthorizationCode.cs}`, `Auth.Domain/Identities/Identity.ConnectedApps.cs`; event mapping `Auth.Infrastructure/Persistence/Configurations/EventGrantMapping.cs`; publish `Auth.Application/Events/PublishIntegrationEvents.cs`; contract `src/Contracts/HomeApps.Contracts/Auth/AppSessionRevoked.cs`; migration `AddConnectedAppEventGrants`
- **`src/Accounts/`** (`/accounts`): Profiles, preferences, avatars, user lifecycle.
  - Endpoints: `src/Accounts/Accounts.Api/Endpoints/` (`MeEndpoints.cs` [`POST /users/v1/me/avatar`], `AdminEndpoints.cs`, `ReactivationEndpoints.cs`)
  - Use cases: `Accounts.Application/{MyAccount,Admin}/<Feature>/` (one folder per command/query; `MyAccount/UploadMyAvatar`, `GetUserAvatar`); `Common/AvatarImage.cs`, `Abstractions/IAvatarStore.cs`
  - Storage: `Accounts.Infrastructure/Persistence/FileAvatarStore.cs` (volume `homeapps_avatars` at `/var/data/avatars`); startup `Jobs/ProfileRepublishOnStart.cs` + `StartupMarker.cs` (migration `StartupMarkers`)
  - Domain: `Accounts.Domain/Users/` (`AvatarUrl.cs`, `Profile.cs`, `User.Profile.cs`, `Events/UserProfileUpdated.cs`)
  - Server about (admin): `GET /users/v1/admin/users/server/about` in `AdminEndpoints.cs`; `Accounts.Application/Admin/GetServerAbout/`, port `Abstractions/IServerInfo.cs`, adapter `Accounts.Infrastructure/About/ServerInfo.cs`
  - Shared about/migrations plumbing: `BuildingBlocks.Api/ServiceVersion.cs`, `BuildingBlocks.Application/Abstractions/IAppliedMigrations.cs`, `BuildingBlocks.Infrastructure/Persistence/AppliedMigrations.cs`
- **`src/Households/`** (`/households`): Households, memberships, roles (`Guest < Member < Admin < Owner`), invites.
  - Endpoints: `src/Households/Households.Api/Endpoints/` (`HouseholdEndpoints.cs` [incl. `PUT /households/v1/{id}/timezone`], `MemberEndpoints.cs`, `InviteEndpoints.cs`, `AssistantEndpoints.cs`, `InternalEndpoints.cs`, `AdminEndpoints.cs`)
  - Application is split per feature: `Households.Application/{Households,Members,Invites}/<Feature>/`; time zone rule: `Households.Application/Common/HouseholdTimeZones.cs`; account sync: `AccountsSync/AccountsSync.cs`
  - Server settings (admin, bus event limits): `Households.Application/Admin/{GetServerSettings,UpdateServerSettings}/`, `Households.Domain/Settings/HouseholdsServerSettings.cs`, `Households.Infrastructure/Persistence/ServerSettingsRepository.cs`; assistant bus settings `Assistant/` (`UpdateAssistant`, `GetHouseholdAssistant`), `Households.Domain/Households/HouseholdAssistant.cs`; events `Households.Domain/Households/Events/HouseholdEvents.cs`, `Households.Application/Events/PublishIntegrationEvents.cs`; invites `Household.Invites.cs` (publishes `InviteCreated`); migration `AddAssistantEventBusSettings`
- **S5 locator (Automations, not built yet)**: spec `specs/household-events-adr.md` §S5; closest existing pieces: Jarvis bus `src/Jarvis/Jarvis.Application/Events/`, HomeMix triggers `src/HomeMix/HomeMix.Application/Triggers/`, `HomeMix.Infrastructure/Triggers/`, event catalog `HomeMix.Application/Events/GetEventCatalog/`
- **`src/Notifications/`** (`/notifications`): In-app & push notifications. No SignalR hub here: push goes out via port `Notifications.Application/Abstractions/IPushSender.cs` (`SendAsync` → `PushOutcome`); recipients/targets in `Notifications.Domain/Recipients/` (`Recipient.cs`, `PushTarget.cs`).
  - Endpoints: `src/Notifications/Notifications.Api/Endpoints/InAppEndpoints.cs` → `/notifications/v1/in-app`
  - In-app center: `Notifications.Application/InApp/` (`ListInApp`, `MarkInAppRead`, `MarkAllInAppRead`), `Notifications.Domain/InApp/InAppNotification.cs`, `Notifications.Infrastructure/Persistence/InAppNotificationRepository.cs`
  - Realtime to the browser: SignalR hubs are in HomeMix (`HomeMixHub`) and Chat (`HubRealtime`), not here.
- **`src/HomeMix/`** (`/homemix`): Plugin/mix items, shared lists, chat/todo plugins (plugin code lives in sibling repos, see Plugins).
  - Endpoints: `src/HomeMix/HomeMix.Api/Endpoints/` (`BoardEndpoints`, `PackageEndpoints`, `StoreEndpoints`, `TriggerEndpoints`, `InstallationEndpoints`, `DataEndpoints`, `DeviceEndpoints`, `NotifyEndpoints`, `AdminEndpoints`)
  - Addon data store: `DataEndpoints.cs` (`/homemix/api/installations/{id}/data/{collection}`); use cases `HomeMix.Application/Data/`; domain `HomeMix.Domain/Data/AddonDocument.cs` (`ExpiresAt`, `IsExpired`); repo `HomeMix.Infrastructure/Persistence/DocumentRepository.cs`; migration `DocumentExpiration`
  - Boards: `HomeMix.Api/Endpoints/BoardEndpoints.cs` → `GET|PUT /homemix/api/households/{householdId}/boards/{place}`; `HomeMix.Application/Boards/`; domain `HomeMix.Domain/Boards/WidgetBoard.cs`. Stale save → 409 `homemix.board_conflict` (`Boards/BoardErrors.cs`); DB race → 409 `concurrency.conflict` (`BuildingBlocks.Application/Abstractions/ConcurrencyConflictException.cs`)
  - Realtime hub: `HomeMix.Api/Realtime/HomeMixHub.cs`, `RealtimeExtensions.cs`, `HubRealtimeSender.cs`, port `HomeMix.Application/Realtime/IRealtimeSender.cs`; web client `src/Web/src/features/homemix/realtime.ts`
  - Startup: fails before migrations if `HOMEMIX_CLIENT_SECRET` is empty (`HomeMix.Api/Program.cs`)
  - Devices client: `HomeMix.Infrastructure/Devices/DevicesServiceClient.cs`, `DevicesHttp.cs`
  - Add-on events (S3): manifest `HomeMix.Domain/Manifests/` (`events.publishes`/`events.listens`), consent re-check `HomeMix.Domain/Installations/`, publish `HomeMix.Application/Events/PublishAddonEvent/`, catalog `Events/GetEventCatalog/` (`GET /internal/v1/homemix/events/catalog`), triggers `Application/Triggers/`, `Infrastructure/Triggers/`; endpoint `POST /homemix/api/v1/installations/{id}/events`; `AddonEventPublished`/`AddonInstallationRemoved` in `src/Contracts/HomeApps.Contracts/HomeMix/`; SDK `src/Web/homemix/sdk/src/{client,manifest,protocol,trigger}.ts`
- **`src/Devices/`** (`/devices`): Household satellites, pairing codes, device states, built-in computer capabilities.
  - Endpoints: `src/Devices/Devices.Api/Endpoints/` (`CapabilitiesEndpoints.cs`, `DeviceStateEndpoints.cs` [SSE `/v1/devices/households/{householdId}/stream`], `HouseholdDevicesEndpoints.cs`, `InternalEndpoints.cs`, `MyDevicesEndpoints.cs`)
  - Startup: fails before migrations if `DEVICES_CLIENT_SECRET` is empty (`Devices.Api/Program.cs`, `DevicesOptions.cs`); MCP tools: `Devices.Api/Mcp/DeviceToolsServer.cs`
  - Domain & State: `src/Devices/Devices.Domain/Devices/` (`Device.cs`, `DeviceState.cs`, `StatusOutcome.cs`, `StatusReport.cs`), `Descriptors/` (`DeviceDescriptor.cs`, `DescriptorParser.cs`)
  - Application & Stream: `Devices.Application/Common/DeviceViews.cs` (`DeviceDescriptorView` l.145), `Abstractions/IDeviceStream.cs`, `Frames/ProcessFrames/ProcessFramesHandler.cs`, `Heartbeat/CheckHeartbeats/`; realtime SSE `Devices.Api/Stream/`
  - Removing a device publishes `DeviceRemoved`: `Devices.Application/MyDevices/RemoveDevice/RemoveDeviceHandler.cs`
  - Pending settings & row version: `Devices.Domain/Devices/DeviceState.cs`, `Devices.Infrastructure/Persistence/Configurations/DeviceStateConfiguration.cs`; sleepy devices `Devices.Application/Frames/ProcessFrames/`, tests `SleepyDownlinkTests.cs`, `Devices.Api.Tests/SleepyReportTests.cs`
- **`src/Jarvis/`** (`/jarvis`): AI assistant runs, conversations, external MCP gateway, tool confirmations, voice bridge, household event bus and external event gateway.
  - Endpoints: `src/Jarvis/Jarvis.Api/Endpoints/` (`AssistantEndpoints.cs`, `ConversationEndpoints.cs`, `LlmSettingsEndpoints.cs`, `ConnectedAppCaller.cs`); use cases `Jarvis.Application/Conversations/`; household ceilings & devices: `Jarvis.Infrastructure/Gateway/HouseholdsCeilings.cs`, `HouseholdDevices.cs`, `AuthDelegation.cs`
  - MCP Gateway (tools for the assistant): `src/Jarvis/Jarvis.Api/Gateway/{McpGateway.cs,Caller.cs,GatewayExtensions.cs}`; tool execution `src/Jarvis/Jarvis.Infrastructure/Tools/GatewayToolExecutor.cs` (`IToolSources`, `SourceConnector`, `IDelegation`)
  - Tool confirmations (ToolCalls): domain `Jarvis.Domain/ToolCalls/ToolCall.cs` (`Status` NeedsConfirmation → Done/Failed/Denied/Expired; `ConfirmBy` = +10 min; `StatusAt(now)`), `ToolCallStatus.cs`, `ToolCallErrors.cs`; repo `Jarvis.Infrastructure/Persistence/ToolCallRepository.cs`; use cases `Jarvis.Application/ToolCalls/{CheckRun,AwaitConfirmation,AwaitExternalConfirmation,RecordCall}/` (`AwaitConfirmationHandler.cs` → `IRunFeed`); approval via bus `Jarvis.Infrastructure/Messaging/AssistantConfirmedConsumer.cs`; cards `Application/Common/Cards.cs`, `ActionView.cs`; live feed `Jarvis.Infrastructure/Live/RunFeed.cs`
  - Confirmation HTTP: `AssistantEndpoints.cs` — `GET /confirmations?pending=` (l.30, handler `Application/Actions/ListPendingConfirmations/`), `POST /confirmations/{id}` decide (l.41), `GET /preapproved-tools` (l.46). Person's own token only; connected apps refused.
  - Retention (housekeeping): `Jarvis.Application/Housekeeping/ApplyRetention/ApplyRetentionHandler.cs` (runs/conversations content + row lifetimes; bus events per household ceiling `BusEventDays`, l.32)
  - Web: `src/Web/src/features/jarvis/` (`api.ts`, `ActionCard.vue`, `JarvisSettingsDialog.vue`). Chat plugin (`../HomeApps.Chat`) consumes the same endpoints.
  - Voice WebSocket & Session: `src/Jarvis/Jarvis.Api/Voice/` (`VoiceEndpoint.cs` at `/jarvis/voice`, `VoiceSession.cs`, `TurnLeases.cs`)
  - LLM backend: `Jarvis.Infrastructure/Brain/` (`OpenAiChatBrain.cs`, `LlmSettingsStore.cs`); settings `Jarvis.Domain/Settings/JarvisLlmSettings.cs`; web admin `src/Web/src/features/admin/pages/JarvisSettingsPage.vue`
  - Pre-approved tools: `Jarvis.Domain/Settings/UserPreApprovedTool.cs`, `Jarvis.Application/Abstractions/IPreApprovedToolStore.cs`, `Jarvis.Infrastructure/Persistence/PreApprovedToolStore.cs`
  - Event bus (S1-S3): domain `Jarvis.Domain/Events/` (`BusEvent.cs`, `EventScope.cs`, `EventVisibility.cs`, `EventErrors.cs`); use cases `Application/Events/RecordBusEvent/`, `Events/ListBusEvents/`, `Events/PluginEventTranslation.cs`, `Events/BusEventView.cs`, `Events/EventAudience.cs`; repo `Jarvis.Infrastructure/Persistence/BusEventRepository.cs`; consumers `Jarvis.Infrastructure/Events/{CoreEventsConsumer,DeviceEventsConsumer,LiveEventsConsumer,StreamAccessConsumer,PluginEventsHostedBridge}.cs`; live streams `Events/EventStreamRegistry.cs`, `EventSubscription.cs`; ports `Application/Abstractions/{IEventStreamRegistry,IBusEventRepository,IHouseholdRoles,BusEventFilter,StreamFrame}.cs` (`IHouseholdRoles` → `Gateway/HouseholdsRoles.cs`); ceilings `Gateway/HouseholdCeiling.cs`, `HouseholdsCeilings.cs`; migration `AddEventBus`
    - Internal HTTP (first-party only, `RequireFirstParty()`): `src/Jarvis/Jarvis.Api/Endpoints/BusEventsEndpoints.cs` → `GET /jarvis/api/v1/events` (l.34), `GET /jarvis/api/v1/events/stream` (SSE, l.52); guard `Endpoints/FirstPartyOnly.cs`
  - External event gateway (S4): `src/Jarvis/Jarvis.Api/Endpoints/ExternalEventsEndpoints.cs` → `/jarvis/events` (connected apps with event grant): `GET /` (l.30), `GET /stream` (SSE, l.47), `POST /` refused (l.68, `ExternalPublishForbidden`), webhooks `/webhooks` POST (l.72), GET (l.87), DELETE `/{id}` (l.99); request `Jarvis.Api/Requests/RegisterWebhookRequest.cs`
    - Webhook use cases: `Jarvis.Application/Events/{RegisterWebhook,ListWebhooks,DeleteWebhook,DisableWebhooks,FindWebhooksForEvent,DeliverWebhook,ListBusEvents}/`, views `Events/WebhookView.cs`, port `Application/Abstractions/{IEventWebhookRepository,IWebhookQueue,IWebhookSender,IWebhookSecrets,ISsrfGuard,ExternalGrant}.cs`; domain `Jarvis.Domain/Events/EventWebhook.cs`
    - Delivery: `Jarvis.Infrastructure/Events/{WebhookDeliveryWorker,WebhookSender,WebhookSecrets,WebhookEventsConsumer,WebhookAccessConsumer,SsrfGuard,EventSubscription}.cs`; repo `Persistence/EventWebhookRepository.cs`, config `Persistence/Configurations/EventWebhookConfiguration.cs`; migration `AddEventWebhooks`
    - Auth on this route: connected-app token with `aud`/event grant (`Jarvis.Api/Endpoints/ExternalEventsEndpoints.cs` `ClaimsPrincipal`+`JwtOptions`); edge: Traefik `compose.prod.yaml` (~l.273), `compose.dev.yaml` (~l.357), `dynamic/dev-routes.yaml`
    - Tests: `tests/Jarvis/Jarvis.Api.Tests/{ExternalEventsApiTests,ExternalEventsUnitTests,ExternalDeliveryUnitTests,ExternalWebhookUnitTests,BusEventsApiTests,BusStreamUnitTests,BusEventUnitTests,DecideHandlerTests}.cs`; fakes `FakeBusEventRepository.cs`, `FakeEventWebhookRepository.cs`
- **`src/Contracts/`**: `HomeApps.Contracts` (`IIntegrationEvent` records: `DeviceStateChanged`, `Devices/DeviceRemoved.cs`, `Households/InviteCreated.cs`, `Events/BusEventRecorded.cs`, `Auth/AppSessionRevoked.cs`, `HomeMix/`).
- **`src/BuildingBlocks/`**: `HomeApps.BuildingBlocks.{Domain,Application,Infrastructure,Api,Mcp}`, `HomeApps.Plugins`, `HomeApps.Plugins.Hosting`.
- **`src/Web/`**: Vue 3 SPA, API calls on `/v1` paths (`src/api/http.ts`), plugin UI SDK `@home-apps/plugin-sdk`, `src/api/types/`, `src/api/errorMessage.ts`, `src/shared/i18n/pl.json`; router `src/Web/src/app/router.ts` (`account` l.34, `sessions` l.48, household routes l.117, admin `accounts/:id` l.182); service-worker/API path bypass `src/Web/src/app/servicePaths.ts` (l.16), `src/Web/src/sw.ts`.
  - Household pages: `src/Web/src/features/households/pages/` (`HouseholdPage.vue`, `MainTab.vue`, `MembersTab.vue`, `InvitesTab.vue`, `SettingsTab.vue`, `WidgetsTab.vue`, `HouseholdAppsSection.vue`, `JoinPage.vue`, `MemberNames.vue`); API `features/households/api.ts`, `useCurrentHousehold.ts`, `tags.ts`; components `features/households/components/`
  - Account pages: `src/Web/src/features/account/pages/` (`AccountPage.vue`, `ProfilePage.vue`, `SecurityPage.vue`, `SessionsPage.vue`, `ConnectedAppsPage.vue` [event consent], `HistoryPage.vue`, `InvitationsPage.vue`); APIs `features/account/{api.ts,appsApi.ts [ConsentPreview, EventConsent, ConnectedApp],securityApi.ts}`; tests `features/account/__tests__/{ConnectedAppsPage,webhookHost}.spec.ts`
  - Connect flow (S4): `src/Web/src/features/auth/pages/ConnectPage.vue` (+ `__tests__/ConnectPage.spec.ts`)
  - Devices UI: `src/Web/src/features/devices/` (`api.ts`, `stream.ts`, `useDeviceStream.ts`, `pages/HouseholdDevicesTab.vue`, `pages/MyDevicesPage.vue`, `components/DeviceCard.vue`, `components/PairingCodeDialog.vue`, `components/DeviceAdminPanel.vue`)
  - HomeMix host & widgets: `src/Web/src/features/homemix/` (`useMixHost.ts`, `api.ts`, `realtime.ts`, `frameEvents.ts`, `widgets.ts`)
  - Widget board editor/grid: `src/Web/src/features/widgets/` (`board.ts`, `layout.ts`, `useGridWidth.ts`, `BoardEditor.vue`, `WidgetGrid.vue`, `WidgetTile.vue`, `HouseholdCard.vue`)
  - Event bus client: `src/Web/src/features/events/` (`api.ts`, `stream.ts`, `useEventBusStream.ts`, `__tests__/stream.spec.ts`); wall stream test `features/wall/__tests__/WallStream.spec.ts`; event settings `features/admin/pages/EventSettingsCard.vue`
  - Plugin registry `features/plugins/registry.ts`; admin server about `features/admin/pages/ServerAboutPage.vue`
  - HomeMix addon SDK & local CLI (not in npm workspace): `src/Web/homemix/sdk/src/`, `src/Web/homemix/cli/host/host.js`, `src/Web/homemix/create-homemix/`, `src/Web/homemix/vue/`

## Plugins (sibling repos)
- Plugins and HomeMix addons are NOT in this repo. Todo: `../HomeApps.Todo`; Chat and Notes: `../HomeApps.Chat`, `../HomeApps.Notes` (not checked here).
- Plugin contract/hosting here: `src/BuildingBlocks/HomeApps.Plugins`, `src/BuildingBlocks/HomeApps.Plugins.Hosting` (`PluginEndpoints.cs`, `DevicesHttpClient.cs`, `HouseholdsHttpDirectory.cs`)
- Shared API kit: `src/BuildingBlocks/HomeApps.BuildingBlocks.Api/Endpoints/` (`EndpointExtensions.cs`, `VersionedRouteBuilder.cs`)
- Docs: `docs/plugins.md`, `docs/plugin-todo.md`, `docs/plugin-chat.md`, `docs/homemix-authoring.md`, ADR `docs/adr/0009-homemix-addons-in-a-sandbox.md`

## Tools & Emulators (`tools/`)
- **`tools/mac-device-emulator/`**: macOS satellite & computer emulator (`MacDeviceEmulator.slnx`).
  - Core: `tools/mac-device-emulator/src/MacDeviceEmulator/` (`Devices/`, `Services/` [voice, WS, `HomeAppsClient.cs`], `Abstractions/`, `Protocol/`, `Configuration/`)
  - Tests: `tools/mac-device-emulator/tests/MacDeviceEmulator.Tests/`

## Tests (`tests/`)
- Per-service: `tests/{Accounts,Auth,Devices,HomeMix,Households,Jarvis,Notifications}/*.Tests`
  - Auth S4: `tests/Auth/Auth.Api.Tests/ConnectedAppTests.cs`, `Auth.Application.Tests/EventTests.cs`, `Auth.Domain.Tests/ConnectedAppEventTests.cs`, `Auth.Infrastructure.Tests/AppTokenEventClaimTests.cs`
- Shared: `tests/BuildingBlocks/HomeApps.BuildingBlocks.{Tests,Plugins.Tests}`, `tests/BuildingBlocks/HomeApps.BuildingBlocks.Testing/TestJwt.cs` (`TestJwt.CreateToken` / `CreateTokenWithClient`), `tests/Integration/`

## Specs, Docs & Agent Overrides
- **`specs/`** (owner + `/spec-debate` write; agents read only): `household-jarvis-devices.md` + `-adr.md`, `household-planner.md` + `-adr.md`, `release-3.0.md` + `-adr.md`, `fix-3.0-post-release.md` + `-adr.md`, `devboard.md` + `-adr.md`, `devboard-household.md` + `-adr.md`, `household-events.md` + `-adr.md` (S1-S4 merged; **S5 Automations next**, S6 pending; plan `plans/features/household-events.md`), `jarvis-desktop-rework.md` + `-adr.md`, `jarvis-model-per-scope.md` (spec only), `_TEMPLATE.md`, `CLAUDE_PROJECT_INSTRUCTIONS.md`
- **Firmware (ESP32-C3)**: `firmware/homeapps-device/` (`src/homeapps_device.c`, `src/homeapps_transport_ble.c`, `CMakeLists.txt`, `Kconfig`); power-lab `firmware/tests/c3-power-lab/`; CI `.github/workflows/firmware.yml`; docs `docs/ble-bridge.md`, `docs/c3-power-lab.md`, `docs/devices-protocol.md`
- **Stage progress**: `.agents/STATUS.md` (committed, Coordinator only). Release 3.0 runs `/run-feature @specs/release-3.0.md --base master "Stage N"`. household-events: S1 PR #89, S2 PR #90, S3 PR #91, S4 PR #92 merged (Docker tests not run; docs/retro after last stage).
- **Changelog & upgrade notes**: `CHANGELOG.md` (`### Upgrading` per release); `docs/homemix.md`, `docs/accounts.md`, `docs/development.md`
- **Release CI**: `.github/workflows/release.yaml` (see `docs/working-with-the-repo.md#releases`)
- **Doc index**: `docs/README.md` (reading path and topic table). Upgrade path 2.4 → 3.0 in `docs/deployment.md#upgrading-from-24-to-30`.
- **`docs/`**: `README.md`, `how-a-service-is-built.md`, `adr/0001`–`0009`, `auth.md`, `accounts.md`, `households.md`, `notifications.md`, `homemix.md`, `homemix-authoring.md`, `devices.md`, `devices-protocol.md`, `device-capabilities.md`, `jarvis.md`, `mcp.md`, `plugins.md`, `plugin-chat.md`, `plugin-todo.md`, `web.md`, `deployment.md`, `development.md`, `working-with-the-repo.md`, `schemas/`
- **Agents & skills**: none project-local. Roles and skills come from `~/.agent-hub`; HomeApps conventions are hub skills `homeapps-*`, profiles `dotnet`, `vue` (see `.claude/CLAUDE.md` `## Agents`).
- **Docker/env**: `compose.yaml`, `compose.dev.yaml` (Traefik route ~l.357), `compose.prod.yaml` (Traefik route ~l.273, volume `homeapps_avatars`), `dynamic/dev-routes.yaml`, `Dockerfile`, `Directory.Build.props`, `Directory.Packages.props`, `global.json`, `nuget.config`, `scripts/pack.sh`; `src/Accounts/Accounts.Api/Dockerfile`; `.claude/settings.json`, `.claude/CLAUDE.md`
