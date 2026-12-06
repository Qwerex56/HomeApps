# Plugins

**Plugins** are separate services in their own repositories, built on the same kit as Auth, Accounts and Households,
switched on per household (today: Todo with the planner, and Chat). HomeApps itself knows nothing about any particular
plugin. Add-ons that a household or a person adds from the web app, without the server, are a different thing:
[HomeMix](homemix.md), and they come first: a new app is a HomeMix add-on unless it needs one of the reasons in
["Plugin or HomeMix"](homemix.md#plugin-or-homemix). Weather and Pomodoro are add-ons, not plugins; so are Notes, and
Shopping will be. This page is the contract between the two sides; the reasons are in
`plans/ideas/jarvis-hub.md` (9b) and `plans/features/todo-plugin.md`.

```mermaid
flowchart LR
    T[Traefik] -->|/plugins/todo/*| P[Plugin container]
    T -->|/households/*| H[Households]
    P -->|GET /households/id/members/me<br/>with the caller's token| H
    H -.->|MemberLeft, MemberRoleChanged, ...| P
    W[Web app] -->|GET /plugins/todo/manifest<br/>import ui/entry.js| T
    J[JARVIS] -->|/plugins/todo/mcp| T
```

## What a plugin is

- A .NET service with the usual four layers (see [how a service is built](how-a-service-is-built.md)) that references
  the kit as NuGet packages instead of projects: `HomeApps.Plugins.Hosting` brings everything else with it.
- Everything it serves lives under **`/plugins/{id}`**. Traefik routes that prefix to the plugin and does not strip
  it; the plugin sets it as its path base, so it also answers without the prefix inside the Docker network.
- It has **its own database** on the shared Postgres (`homeapps_{id}`) and its own queues on the shared RabbitMQ,
  prefixed with its id.
- It keeps **no copy of users or memberships.** It asks Households for the caller's role (cached for a minute,
  dropped at once when Households publishes a change) and stores only user ids.
- It describes itself in a **manifest**: what it is, who may do what, where its API, UI, screens and MCP server are.

## The manifest

Declared once in code as a `PluginManifest` and checked when the plugin starts (`PluginManifestValidator`: every
problem at once). Clients read it as JSON at `GET /plugins/{id}/manifest`, anonymously, with every path made absolute.

```csharp
public static PluginManifest Manifest { get; } = new()
{
    Id = "todo",                              // also the path prefix and the queue prefix
    Version = "1.0.0",
    MinHomeAppsVersion = "2.2.0",             // the web app skips the plugin on an older HomeApps
    Name = new LocalizedText("Zadania", "Tasks"),
    Icon = "pi-check-square",                 // PrimeIcons
    Scopes = [DataScope.HouseholdUser],
    Enablement = new PluginEnablementRule(HouseholdRole.Admin),
    Permissions =
    [
        new PluginPermission("tasks.read", HouseholdRole.Guest),
        new PluginPermission("tasks.write", HouseholdRole.Member),
    ],
    Ui = new PluginUi
    {
        Routes = [new PluginRoute("", new LocalizedText("Zadania", "Tasks"))],
        Widgets = [new PluginWidget("today", new LocalizedText("Na dziś", "Today"), WidgetSize.Medium, [WidgetPlace.Household, WidgetPlace.Wall])],
    },
    Display = [new DisplayScreen("today", new LocalizedText("Na dziś", "Today"), "households/{householdId}/display/today", 300)],
    Mcp = new PluginMcp(["add_task", "my_tasks", "complete_task"]),
    Notifications = [new PluginNotificationCategory("assigned", new LocalizedText("Przydzielone zadania", "Assigned tasks"))],
    Events = new PluginEvents([typeof(TaskCompleted)], [typeof(MemberLeft)]),
};
```

What clients get (abridged):

```json
{
  "manifestVersion": 1,
  "id": "todo",
  "version": "1.0.0",
  "requires": { "homeApps": "2.2.0" },
  "name": { "pl": "Zadania", "en": "Tasks" },
  "icon": "pi-check-square",
  "scopes": ["HouseholdUser"],
  "enablement": { "scope": "Household", "minRole": "Admin", "path": "/plugins/todo/api/households/{householdId}/enablement" },
  "permissions": [ { "id": "tasks.read", "minRole": "Guest" }, { "id": "tasks.write", "minRole": "Member" } ],
  "endpoints": {
    "api": "/plugins/todo/api",
    "openApi": "/plugins/todo/openapi/v1.json",
    "mcp": "/plugins/todo/mcp",
    "health": "/plugins/todo/health/ready",
    "realtime": null
  },
  "ui": {
    "entry": "/plugins/todo/ui/entry.js",
    "style": "/plugins/todo/ui/entry.css",
    "routes": [ { "path": "", "title": { "pl": "Zadania", "en": "Tasks" }, "menu": true } ],
    "widgets": [ { "id": "today", "title": { "pl": "Na dziś", "en": "Today" }, "size": "Medium", "places": ["Household", "Wall"] } ],
    "settings": false
  },
  "display": [ { "id": "today", "path": "/plugins/todo/api/households/{householdId}/display/today", "refreshSeconds": 300 } ],
  "mcp": { "tools": ["add_task", "my_tasks", "complete_task"] },
  "notifications": [ { "id": "assigned", "name": { "pl": "Przydzielone zadania", "en": "Assigned tasks" } } ],
  "events": { "publishes": ["HomeApps.Todo.Contracts.TaskCompleted"], "consumes": ["HomeApps.Contracts.Households.MemberLeft"] }
}
```

| Field | Meaning |
|---|---|
| `manifestVersion` | The shape of this document. It only grows by optional fields; anything else is a new version, which older web apps skip. |
| `requires.homeApps` | Oldest HomeApps version the plugin works with. |
| `scopes` | Whose data: `User`, `Household`, `Application` (whole instance) or `HouseholdUser` (in a household, but items may be private). |
| `enablement` | Who switches the plugin on in a household. Required for household data; absent means always on. |
| `permissions` | Named permissions, each with the lowest household role that has it. The web app hides what the role cannot do; the plugin checks the same thing. |
| `endpoints` | API, OpenAPI (always served, anonymous), MCP server (`null` without one), readiness and the realtime hub (`realtime`, HomeApps 2.2.0+, `null` without one). |
| `ui` | The ES module the web app imports, its pages inside a household (`/homes/{id}/apps/{plugin}/{path}`) and its widgets with where they may stand. |
| `display` | Compact JSON for e-paper and small screens, with how often to fetch it. |
| `mcp.tools` | Tool names, so JARVIS knows what to expect before it connects. |
| `events` | Integration messages it publishes and consumes. Documentation only: since 3.1.0 the instance's event bus (JARVIS) takes every message listed in `HOMEAPPS_PLUGINS` plugins' `events.publishes`, except the internal `HomeApps.Contracts.Assistant.*` ones. Add-ons declare theirs in `homemix.json` ([homemix-authoring.md](homemix-authoring.md)). |
| `notifications` | The kinds of notifications it sends (HomeApps 2.2.0+). People mute a plugin per household on their notification settings; only plugins listed here appear there. |

## Switching a plugin on in a household

Every plugin with household data has the same switch, from the kit:

- `GET /plugins/{id}/api/households/{householdId}/enablement` for any member: `{ householdId, enabled, changedBy, changedAt }`.
- `PUT` the same path with `{ "enabled": true }` for `enablement.minRole` and up.

No record means off. The plugin keeps the switch in its own `PluginEnablements` table (`PluginDbContext`), so
Households stays unaware of plugins. Switching raises the domain event `PluginSwitchedOn` (with `FirstTime` on the
very first time) or `PluginSwitchedOff`; a plugin handles it to seed a household's starting data in the same transaction.

## Who may do what

A command or query about a household implements `IHouseholdRequest`:

```csharp
public sealed record AddTaskCommand(Guid HouseholdId, Guid ListId, string Title) : ICommand<Guid>, IHouseholdRequest
{
    public string Permission => TodoPermissions.Write;
}
```

`HouseholdPermissionBehavior` runs right before the handler, for HTTP and MCP alike, and answers in this order:

| Situation | Status | `code` |
|---|---|---|
| Not a member, archived household, guest access ended | 404 | `household.not_found` (as in Households: no access looks like no household) |
| The plugin is off in this household | 404 | `plugin.disabled` (the web app offers to switch it on) |
| The role is below the permission's `minRole` | 403 | `plugin.forbidden` |

A permission the manifest does not declare is a bug and throws. Rules that depend on the data itself ("only the
author sees a private list") stay in the domain; the handler can ask `IHouseholdAccess` again, which is cached:
`GetRoleAsync` for the role, `GetMembershipAsync` for the role, `JoinedAt` and a guest's `AccessUntil` (the chat
shows a guest messages only from `JoinedAt` on).

Names and avatars of everyone in the household, for showing who did what, come from Households'
`GET /households/{id}/members/names` with the caller's token. It answers every member, guests included; the full
member list (`/members`) stays for Member and up. The plugin asks it from its UI or its API; it keeps no copy.

`IHouseholdAccess` calls Households' `GET /households/{id}/members/me` with the caller's own token, so Households
applies its own rules. Roles are cached for 60 seconds and "no access" for 5 seconds (`Plugin:AccessCacheSeconds`,
`Plugin:NoAccessCacheSeconds`); `MemberJoined`, `MemberLeft`, `MemberRoleChanged`, `OwnershipTransferred`,
`HouseholdArchived` and `HouseholdRestored` drop the cached answers at once. With several copies of one plugin running,
only one of them hears those events; the others catch up when their cache expires. When Households is down, the
plugin refuses (500) rather than guesses.

## Realtime

A plugin that pushes changes to open pages (the chat's new messages) runs its own hub, SignalR or a plain WebSocket,
and names its path in the manifest: `Realtime = "hub"` becomes `endpoints.realtime: "/plugins/chat/hub"`. The kit
does not bring SignalR; the plugin maps the hub itself after `UseHomeAppsPlugin()`:

```csharp
builder.Services.AddSignalR();
// ...
app.UseHomeAppsPlugin();
app.MapHub<ChatHub>("/hub").RequireAuthorization();
```

Browsers cannot send an Authorization header with a WebSocket, so the hub's requests carry the token as
`?access_token=`. The kit accepts it **only on the hub's path** (anywhere else a token in the query is ignored),
and `IHouseholdAccess` passes it on to Households, so `GetMembershipAsync` works in the hub as in the API. A
connection keeps the token it started with: check membership when someone connects or joins a household's group,
and send changes through the API, which always has a fresh token. Traefik and Cloudflare Tunnel pass WebSockets
through without settings; Traefik's access log, when turned on, would show the query, so leave it off or drop the
query there.

In the UI `useHost().accessToken()` gives the current token, refreshed when needed:

```ts
const host = useHost()
const connection = new HubConnectionBuilder()
  .withUrl(host.manifest.endpoints.realtime!, { accessTokenFactory: host.accessToken })
  .withAutomaticReconnect()
  .build()
```

`accessTokenFactory` runs on every (re)connect, so a reconnect after an hour uses a new token.

## Notifications

A plugin tells people about something with `INotifier` (registered by the kit); [notifications.md](notifications.md)
describes the rest. The category must be in the manifest's `Notifications`, otherwise `NotifyAsync` throws:

```csharp
internal sealed class AssignTaskHandler(TodoDbContext db, INotifier notifier) : ICommandHandler<AssignTaskCommand>
{
    public async Task<Result> Handle(AssignTaskCommand command, CancellationToken cancellationToken)
    {
        var task = await db.Tasks.SingleAsync(t => t.Id == command.TaskId, cancellationToken);
        task.AssignTo(command.AssigneeId);
        await notifier.NotifyAsync(
            new PluginNotification(
                UserIds: [command.AssigneeId],
                Category: "assigned",
                Title: "Nowe zadanie",
                Body: task.Title,
                Url: $"/homes/{command.HouseholdId}/apps/todo",
                HouseholdId: command.HouseholdId,
                Tag: $"todo-{command.HouseholdId}"),
            cancellationToken);
        return Result.Ok();
    }
}
```

- **The plugin picks the people.** Notifications does not know who belongs where; send to the ids that should hear
  it and that may see it (members of the room, without the author). An empty list sends nothing.
- It goes out through the outbox with the handler's transaction: a command that fails notifies nobody.
- `Url` is a page of the app (it starts with `/`); a click opens it. `Tag` replaces the previous notification with
  the same tag on a device. `BodyWhenHidden` is what people who hide previews see on the lock screen.
- Mutes, quiet hours and devices are Notifications' business; the plugin never sees them.

## MCP

With `Mcp = new PluginMcp(["add_task", ...])` in the manifest (HomeApps 2.3.0+), the kit serves the plugin's MCP
server at `/plugins/{id}/mcp` from the tool classes in the API assembly, and refuses to start when they differ from
the manifest's list. JARVIS calls the tools with the person's delegated token: the same permission checks as HTTP,
plugin data may change, switching the plugin may not. How to write a tool: [mcp.md](mcp.md).

People name households and each other, not ids. `IHouseholdDirectory` lists the caller's households and the people
of one (Households' `GET /households` and `GET /households/{id}/members/names`, with the caller's token, not
cached), and `FindHouseholdAsync` / `FindPersonAsync` pick one by name (case-insensitive) or id with `NameLookup`:

```csharp
var found = await directory.FindHouseholdAsync(household, cancellationToken);
if (found.IsFailed) return ToolResult.Error(found.Errors);  // household.not_found lists the names, household.ambiguous the ids
```

A tool where the household may be left out ("my tasks") looks through `HouseholdsToSearchAsync(household)`: the one
named, or all of the caller's households, skipping those where `PluginErrors.IsOffOrForbidden(errors)` holds.

In tests, give the directory's client the same fake handler as `IHouseholdAccess`:
`services.AddHttpClient(nameof(IHouseholdDirectory)).ConfigurePrimaryHttpMessageHandler(() => Households)`.

## Devices

A plugin finds household devices by what they can do, not by name (household-jarvis-devices.md 2.5, D8).
`IDevicesClient` (kit namespace `HomeApps.Plugins.Devices`, registered by `AddHomeAppsPlugin`) calls Devices' REST API
with the caller's own token, so Devices applies its own rules: guests read, members control. It works inside a
request, like `IHouseholdAccess`.

```csharp
var stations = await devices.ListAsync(householdId, new DeviceFilter(Capability: "weather"), withState: true, ct);
var first = stations.FirstOrDefault(d => d.Online) ?? stations.FirstOrDefault();   // the default pick: first online
var temperature = first?.State?.Values.GetProperty("temperature").GetDouble();

var state = await devices.GetStateAsync(deviceId, ct);                              // null: not there, or not yours
var result = await devices.SetAsync(deviceId, "level", JsonDocument.Parse("40").RootElement, ct);
if (result.IsFailed) { /* Devices' own code, e.g. devices.offline, devices.read_only, devices.control_not_found */ }
```

`DeviceFilter(Capability, Role, Model)` narrows the list; every part given must match (`capability: "switch"` also
matches `switch:lampka`). Removed devices are left out. `Plugin:DevicesUrl` (default `http://devices:8080`, from an
IDE `http://localhost:5800`) is the address.

**Reacting without a request.** Devices publishes two contracts that a plugin may consume like any other
(`Events = new PluginEvents([], [typeof(DeviceStateChanged), typeof(DeviceEventOccurred)])` in the manifest, then a
MassTransit consumer in the plugin's assembly):

- `DeviceStateChanged(HouseholdId, DeviceId, Slug, Changed, At, ChangedBy?, Device?)`: a state frame changed stored values; `Changed` is a
  JSON object with only the values that differ; `ChangedBy` is `homemix:{installationId}` for a change an add-on asked for a moment ago, `Device` the name, model, roles and capabilities. A frame that repeats the stored values publishes nothing.
- `DeviceEventOccurred(HouseholdId, DeviceId, Slug, Name, Payload, OccurredAt, IsLocation, Device?)`: an event the descriptor
  declares (`button`, `motion`). Location events (`IsLocation`) are for members only; do not show them to guests.

```csharp
public sealed class DoorbellConsumer(IPluginEnablement enablement, INotifier notifier) : IConsumer<DeviceEventOccurred>
{
    public async Task Consume(ConsumeContext<DeviceEventOccurred> context)
    {
        var e = context.Message;
        if (e.Name != "pressed" || !await enablement.IsEnabledAsync(e.HouseholdId, context.CancellationToken)) return;
        // ... notify the household; a consumer has no caller token, so it cannot call IDevicesClient: act on the message alone
    }
}
```

A consumer runs without a person, so it has no token for `IDevicesClient`; use what the message carries, or store the
fact and let the next request read the device. Triggers declared in a manifest come with H-4b.

## Program.cs

```csharp
var builder = WebApplication.CreateBuilder(args);

builder.AddHomeAppsPlugin(TodoPlugin.Manifest, typeof(Program).Assembly);               // kit defaults, manifest, household access
builder.Services.AddHomeAppsPluginApplication(TodoPlugin.Manifest, typeof(TodoApplication).Assembly); // MediatR + permission check
builder.Services.AddHomeAppsPluginInfrastructure<TodoDbContext>(builder.Configuration, TodoPlugin.Manifest, typeof(TodoInfrastructure).Assembly);

var app = builder.Build();
app.UseHomeAppsPlugin();   // path base, UI files, kit pipeline, endpoints under /api, manifest, switch
await app.MigrateDatabaseOnStartupAsync<TodoDbContext>();
await app.RunAsync();
```

The DbContext derives from `PluginDbContext` instead of `HomeAppsDbContext`. Configuration:

| Key | Default | |
|---|---|---|
| `ConnectionStrings:Database` | | `Host=postgres;Database=homeapps_todo;...` |
| `Jwt:Authority`, `Jwt:Issuer` | | as for the core services |
| `RabbitMq:*` | | as for the core services |
| `Plugin:HouseholdsUrl` | `http://households:8080` | from an IDE: `http://localhost:5300` |
| `Plugin:DevicesUrl` | `http://devices:8080` | from an IDE: `http://localhost:5800` |

## UI

The plugin's UI is a small Vue project (in Todo: `src/Todo.Web`) built into the API project's `wwwroot/ui`. The kit
serves it at `/plugins/{id}/ui/` anonymously and with `Cache-Control: no-cache`, since `entry.js` keeps its name between
versions. The web app reads the manifest, imports `ui.entry`, adds `ui.style` and shows the module's pieces:

| Manifest | Module (`definePlugin`) | Where the web app shows it |
|---|---|---|
| `ui.routes[]` | `routes[path]` | a page at `/homes/{householdId}/apps/{pluginId}/{path}`; with `menu` also a tab in the household |
| `ui.widgets[]` | `widgets[id]` | a tile on the household's first page (`Household`) and on `/wall` (`Wall`) |
| `ui.settings` | `settings` | a section under "Aplikacje" in the household's settings, while the plugin is on there |
| `enablement` | | the switch under "Aplikacje", usable from `enablement.minRole` up |

Only plugins that are on in the household appear. A plugin that fails to load or throws breaks only its own piece.

```ts
// src/main.ts of the plugin's UI
import { definePlugin } from '@homeapps/plugin-sdk'
import TodayWidget from './TodayWidget.vue'

export default definePlugin({
  id: 'todo',
  routes: { '': () => import('./TasksPage.vue') },
  widgets: { today: TodayWidget },
  messages: { pl: { title: 'Zadania w {name}' } },
})
```

Inside its components the plugin calls `useHost()`: `http` (Axios with the user's token and the app's refresh),
`accessToken()` (the token itself, for a realtime hub), `apiBase`, `household` (id, name, `myRole`), `user`, `can('tasks.write')` (the manifest's permissions for the role),
`t('title', { … })` (its own `messages`), `notify(...)` and `errorMessage(error)`. Widgets get `householdId` and
`place` as props.

**Shared, not bundled.** The plugin's Vite config uses `homeAppsPlugin()` from `@homeapps/plugin-sdk/vite`:

```ts
export default defineConfig({ plugins: [vue(), homeAppsPlugin({ outDir: '../Todo.Api/wwwroot/ui' })] })
```

It builds one ES module and reads `vue`, `vue-router`, `vue-i18n`, `pinia` and `@tanstack/vue-query` from the web app
(`globalThis.__HOMEAPPS_SHARED__`) instead of bundling them, so there is one Vue and one query cache. PrimeVue
components are used by name without importing them (`<Button>`, `<InputText>`, `<DatePicker>`, `<Dialog>`…; the list
is `PLUGIN_COMPONENTS` in `src/Web/src/features/plugins/shared.ts`) and carry the app's theme. A plugin's own CSS should
be scoped (`<style scoped>`); it can use the app's Tailwind classes only where the app already uses them.

**The instance's plugins** come from `/plugins.json`, an array of ids: in production the web image writes it at start
from `HOMEAPPS_PLUGINS` (`.env`, e.g. `HOMEAPPS_PLUGINS=todo`), during development `vite` serves it from the same
variable in the shell or in HomeApps' `.env`. A listed plugin that is not running is left out; one whose manifest
needs a newer HomeApps or has an unknown `manifestVersion` shows as such under "Aplikacje" and is never loaded.
The Owner sees every listed plugin, the ones that are not running included, with its health and UI state under
Administracja → "Pluginy serwera" (`/admin/plugins`). It is read-only: a plugin is added or removed on the server
(`HOMEAPPS_PLUGINS`, compose, restart), never from the web app (ADR 0009).

## The kit as packages

```bash
scripts/pack.sh     # → ~/.homeapps/packages (HOMEAPPS_PACKAGES to change), version from Directory.Build.props
```

It packs `HomeApps.BuildingBlocks.*`, `HomeApps.Contracts`, `HomeApps.Plugins`, `HomeApps.Plugins.Hosting` and
`HomeApps.BuildingBlocks.Testing`, and drops that version from the local NuGet cache so a repack is picked up. It also
packs the UI side as `homeapps-plugin-sdk-<version>.tgz` (run `npm ci` in `src/Web` once first); a plugin's UI
installs it with `npm install ~/.homeapps/packages/homeapps-plugin-sdk-2.2.0.tgz`. The plugin's `nuget.config`:

```xml
<configuration>
  <packageSources>
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
    <add key="homeapps" value="%HOME%/.homeapps/packages" />
  </packageSources>
</configuration>
```

`tests/BuildingBlocks/HomeApps.Plugins.Hello` is the smallest working plugin and the kit's own test subject, with a UI
in `ui/` (`npm install && npm run build` there; the build in `wwwroot/ui` is committed).

## Running a plugin next to HomeApps

**In containers** (production, or development with the `services` profile): the plugin's compose file joins HomeApps'
network and claims its prefix with labels.

```yaml
services:
  todo:
    image: homeapps/todo:1.0.0
    environment:
      ConnectionStrings__Database: "Host=postgres;Database=homeapps_todo;Username=${POSTGRES_USER:-homeapps};Password=${POSTGRES_PASSWORD}"
      RabbitMq__Host: rabbitmq
      Jwt__Authority: http://auth:8080
      Jwt__Issuer: https://${HOMEAPPS_DOMAIN}
    labels:
      - "traefik.enable=true"
      - "traefik.http.routers.todo.rule=Host(`${HOMEAPPS_DOMAIN}`) && PathPrefix(`/plugins/todo`)"
      - "traefik.http.routers.todo.entrypoints=websecure"
      - "traefik.http.services.todo.loadbalancer.server.port=8080"
networks:
  default:
    name: homeapps_default
    external: true
```

**From an IDE** during development: Todo (5400) and Chat (5410) already have routes in `dynamic/dev-routes.yaml`
([development.md](development.md)). Another plugin gets one in `dynamic/plugin-<id>.yaml` (ignored by git; Traefik
picks it up at once):

```yaml
http:
  routers:
    todo-host:
      rule: "Host(`app.localhost`) && PathPrefix(`/plugins/todo`)"
      priority: 100
      entryPoints: [websecure]
      service: todo-host
      tls: {}
  services:
    todo-host:
      loadBalancer:
        servers:
          - url: "http://host.docker.internal:5400"
```

Plugin ports from an IDE start at 5400 (Auth 5100, Accounts 5200, Households 5300).

A worked example with every step, checks and troubleshooting: [the Todo plugin in HomeApps](plugin-todo.md).
