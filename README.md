<div align="center">

# HomeApps

**The self-hosted heart of a family smart home.**<br>
Accounts, households, devices and a JARVIS assistant that acts through MCP tools, on one server you own.

[![CI](https://github.com/Qwerex56/HomeApps/actions/workflows/ci.yml/badge.svg)](https://github.com/Qwerex56/HomeApps/actions/workflows/ci.yml)
[![Release tag](https://img.shields.io/github/v/tag/Qwerex56/HomeApps?sort=semver&label=release)](https://github.com/Qwerex56/HomeApps/tags)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)
[![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white)](global.json)
[![Vue 3](https://img.shields.io/badge/Vue-3-4FC08D?logo=vuedotjs&logoColor=white)](src/Web)
[![Buy me a coffee](https://img.shields.io/badge/Buy%20me%20a%20coffee-BD5FFF?logo=buymeacoffee&logoColor=white)](https://buymeacoffee.com/qwerex56)

[Features](#features) · [Quick start](#quick-start) · [Architecture](#architecture) · [Documentation](#documentation) · [Contributing](#contributing) · [AI / Transparency](#ai--transparency) · [Support](#support) · [License](#license)

</div>

HomeApps is a private home server for a family or any small group of people: everyone gets an account, people share
households with their own roles, and apps are added to a household or a person from the web app. JARVIS, the built-in
assistant, works on top of the same services through one MCP gateway, so it can do in the house exactly what the
person asking is allowed to do.

> [!IMPORTANT]
> Run a server from a **release tag** (for example `v3.1.1`), not from `master` or any other branch. `master` moves
> between releases; a tag is the code that passed the release checks and the one the [changelog](CHANGELOG.md)
> describes. See [Deploy from a release tag](docs/deployment.md#deploy-from-a-release-tag-not-a-branch).

## Features

- **Sign-in (Auth):** password or Google, JWT (RS256, keys in JWKS), refresh token in an HttpOnly cookie with
  rotation and theft detection, signed-in devices, sign out everywhere, invitation-only registration.
- **Accounts:** profile, account history, self-disable and restore, admin panel with User / Admin / Owner roles,
  soft disable by default and a separate hard erase for "forget me" requests.
- **Households:** any number per account, Owner / Admin / Member / Guest roles, invitations by code or link, a
  permanent guest link, ownership transfer, archive.
- **Notifications:** Web Push to phones and computers, quiet hours, hidden content on the lock screen, muting a
  household or a single app.
- **Devices:** a registry of a household's and a person's devices and what each can do (capabilities), paired with
  codes; a computer bridge and ESP32 satellites ([firmware component](firmware/homeapps-device)) connect over a
  WebSocket protocol.
- **JARVIS:** one MCP gateway (`/jarvis/mcp`) in front of every service, plugin and add-on; an agent on the JARVIS page
  and in the chat; a household event bus with automations that ask a member for approval; a model chosen per
  household, account or server; your own Claude Code or claude.ai can connect to the same gateway.
- **HomeMix add-ons:** apps uploaded from the web app, without touching the server, run in a sandboxed frame, keep
  their data in the HomeMix service and can give JARVIS tools; official add-ons (Weather, Pomodoro) live in
  [`homemix/official`](homemix/official), and authors start with `npm create @home-apps/homemix@latest`.
- **Plugins:** services in their own `HomeApps.*` repositories, switched on per household (Todo with a planner, Chat).
- **Web app:** Vue 3 PWA in Polish, light and dark theme, a widget board and a wall-tablet mode (`/wall`).

## Quick start

### Try it on your own machine

No domain, no open ports and no mail account needed: everything runs at https://app.localhost and every email lands
in a local Mailpit inbox. You need Docker, Node 24 and [mkcert](https://github.com/FiloSottile/mkcert)
(`brew install mkcert nss` on a Mac).

```bash
git clone --branch v3.1.1 https://github.com/Qwerex56/HomeApps.git homeapps && cd homeapps   # the newest tag
scripts/dev-cert.sh                  # a trusted certificate for app.localhost
cp .env.example .env                 # set AUTH_BOOTSTRAP_EMAIL to any address
docker compose up -d --build         # services, Postgres, RabbitMQ, Traefik, Mailpit
cd src/Web && npm ci && npm run dev  # the web app
```

Open the invitation for the first Owner in Mailpit at http://localhost:8025, set a password, and sign in at
https://app.localhost. Working on one service from Rider, plugins and add-ons: [docs/development.md](docs/development.md).

### Run it on a server

For a real home server you need a domain and an SMTP account. The default setup opens ports 80 and 443 and gets
certificates from Let's Encrypt; behind CGNAT it connects out through a Cloudflare Tunnel instead, with nothing opened
on the machine. Always from a release tag:

```bash
git clone --branch v3.1.1 https://github.com/Qwerex56/HomeApps.git homeapps && cd homeapps
cp .env.prod.example .env            # fill in every value marked "required"
scripts/generate-signing-key.sh      # once
scripts/generate-vapid-keys.sh       # once: paste the two printed lines into .env
docker compose -f compose.prod.yaml up -d --build
```

Updating is `git fetch --tags && git checkout <new tag>` after reading that version's [CHANGELOG](CHANGELOG.md)
section. Settings, the tunnel, backups and smoke tests: [docs/deployment.md](docs/deployment.md).

## Architecture

| Part | What it does | Where |
| --- | --- | --- |
| Auth | identities, sessions, tokens, server roles, OAuth 2.1 for MCP clients | [`src/Auth`](src/Auth) |
| Accounts | profiles, account history, admin panel | [`src/Accounts`](src/Accounts) |
| Households | households, members, roles, invitations | [`src/Households`](src/Households) |
| Notifications | Web Push and quiet hours | [`src/Notifications`](src/Notifications) |
| Devices | device registry, capabilities, pairing, device protocol | [`src/Devices`](src/Devices) |
| HomeMix | add-on packages, their data and tools | [`src/HomeMix`](src/HomeMix) |
| Jarvis | MCP gateway, assistant, event bus, automations | [`src/Jarvis`](src/Jarvis) |
| Web | Vue 3 + TypeScript, PrimeVue, Tailwind | [`src/Web`](src/Web) |
| Kit | shared building blocks and message contracts | [`src/BuildingBlocks`](src/BuildingBlocks), [`src/Contracts`](src/Contracts) |

Every service is .NET 10 with Minimal APIs, MediatR, FluentValidation and FluentResults, EF Core on PostgreSQL, and a
rich domain split into Domain / Application / Infrastructure / Api. Services talk through RabbitMQ (MassTransit with
an outbox); Traefik sits in front of everything. The reasons are written down as
[architecture decision records](docs/adr/README.md).

## Documentation

#### Running it
- [Deployment](docs/deployment.md): first start, settings, backups, updates, Cloudflare Tunnel
- [Development](docs/development.md) and [working with the repo](docs/working-with-the-repo.md): local setup, build, tests, CI, releases
- [Changelog](CHANGELOG.md)

#### How it is built
- [How a service is built](docs/how-a-service-is-built.md): the backend recipe, step by step
- [Architecture decisions](docs/adr/README.md)
- Services: [Auth](docs/auth.md), [Accounts](docs/accounts.md), [Households](docs/households.md), [Notifications](docs/notifications.md), [Devices](docs/devices.md), [Web](docs/web.md)

#### Extending it
- [JARVIS](docs/jarvis.md) and [MCP tools](docs/mcp.md)
- [HomeMix add-ons](docs/homemix.md) and [writing one](docs/homemix-authoring.md)
- [Plugins](docs/plugins.md): [Todo](docs/plugin-todo.md), [Chat](docs/plugin-chat.md)
- [Device capabilities](docs/device-capabilities.md) and [device protocol](docs/devices-protocol.md)
- [Listening to household events](docs/events-external.md)

The full map is in [docs/README.md](docs/README.md).

## Contributing

HomeApps is a personal project, but issues and ideas are welcome.

- Build: `dotnet build HomeApps.slnx` (warnings are errors). Tests: `dotnet test HomeApps.slnx` (API tests need Docker
  for Testcontainers). Web: `npm run type-check`, `npm run test:run`, `npx eslint .` in `src/Web`.
- Follow the recipe in [how-a-service-is-built.md](docs/how-a-service-is-built.md): one type per file, one folder per
  command or query, no new abstractions without a real need.
- Keep commits small and topical; open a pull request against `master`.
- A new app is usually a [HomeMix add-on](docs/homemix.md#plugin-or-homemix), not a new service.

## AI / Transparency

HomeApps is built with the help of AI. A large part of the code, tests and documentation is written by
[Claude Code](https://claude.com/claude-code) (Anthropic) working as a tool under my direction. I design the
architecture, decide the scope and the trade-offs, and review every change before it is merged; the
[architecture decisions](docs/adr/README.md) and specs are mine. The project's rules for the agents are in
[`.claude/CLAUDE.md`](.claude/CLAUDE.md), so the process is open to inspection.

## Support

If HomeApps is useful to you, you can buy me a coffee:

<a href="https://buymeacoffee.com/qwerex56"><img src="https://img.buymeacoffee.com/button-api/?text=Buy%20me%20a%20coffee&emoji=&slug=qwerex56&button_colour=BD5FFF&font_colour=ffffff&font_family=Lato&outline_colour=000000&coffee_colour=FFDD00" alt="Buy me a coffee" height="48"></a>

## License

HomeApps is released under the [MIT License](LICENSE).
