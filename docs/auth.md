# Auth service

Auth owns who you are: sign-up, sign-in (password and Google), tokens, sessions, invitations and the server role
(User < Admin < Owner). Everything else about a person lives in Accounts, which follows Auth through events.
The specification is `plans/features/auth.md`. This page covers running it and building on it.

## Run it locally

Everything is served at `https://app.localhost` through Traefik. `/auth` and `/.well-known` go to Auth, and
everything else goes to the Vue app (vite on port 5173). The certificate comes from `scripts/dev-cert.sh` (mkcert); the whole setup is [development.md](development.md).

1. Start the infrastructure: Traefik, Postgres, RabbitMQ and Mailpit.

   ```bash
   docker compose -f compose.dev.yaml up -d traefik postgres rabbitmq mailpit
   ```

2. Run `Auth.Api` from Rider with the `http` profile (port 5100). Traefik forwards `https://app.localhost/auth`
   to it (`dynamic/dev-routes.yaml`). In Development Auth applies its migrations on start and keeps a generated
   signing key in `src/Auth/Auth.Api/.keys/` (ignored by git).
3. Open the inbox at <http://localhost:8025>. Every email Auth sends lands there.

To run Auth in a container as well, add the `services` profile: `docker compose -f compose.dev.yaml --profile services up -d --build` (the default with `.env.example`).
The container's route has a higher priority than the route to Rider, so stop one of the two.

`.env.example` lists what compose reads. Every value has a working default, so `.env` is optional; it is never committed.

### The first Owner

On an empty database Auth invites the address in `Auth:Bootstrap:Email` (from Rider: user secrets or
`appsettings.Development.json`; in compose: `AUTH_BOOTSTRAP_EMAIL`). Open the email in Mailpit, follow the link
and set a password. That account becomes the Owner. In Development `Auth:RegistrationOpen` is on, so anyone can
also sign up with `POST /auth/register`.

### Google sign-in

Without Google settings the Google endpoints answer `external_login.provider_disabled`, and nothing else is affected.

1. In Google Cloud Console, open APIs & Services, then Credentials, and create an OAuth client ID of type "Web application".
2. Add the authorized redirect URI `https://app.localhost/auth/external/google/callback`.
3. Keep the client id and secret out of the repository:

   ```bash
   dotnet user-secrets --project src/Auth/Auth.Api set "Auth:Google:ClientId" "<id>"
   dotnet user-secrets --project src/Auth/Auth.Api set "Auth:Google:ClientSecret" "<secret>"
   ```

   For the container, put them in `.env` as `AUTH_GOOGLE_CLIENT_ID` and `AUTH_GOOGLE_CLIENT_SECRET`.

## Configuration

| Key | What it is |
| --- | --- |
| `ConnectionStrings:Database` | Auth's own Postgres database. |
| `RabbitMq:*`, `Messaging:Transport` | The broker (`RabbitMq`, or `InMemory` for tests only). |
| `Auth:Signing:Issuer` | Auth's public address, e.g. `https://app.localhost`; the `iss` of every token. |
| `Jwt:Authority` | Where Auth validates its own tokens from; the same public address. |
| `Auth:Signing:PrivateKeyPem` | RSA key in PEM. Required outside Development. When changing keys, put the old public key in `PreviousPublicKeyPem` for 15 minutes. |
| `Auth:Clients` | The apps that may ask for tokens. `Browser` gets the refresh token in a cookie, `Native` gets it in the body. `RedirectUris` limits where Google sign-in may return. `Service` (with a `Secret` of 32+ characters) never signs anyone in: it asks `POST /internal/delegation` for a 5-minute token to act for one person, with `act` and `amr: delegated` ([mcp.md](mcp.md)). |
| `Auth:ConnectedApps:Resources` | The resources apps may connect to through OAuth, e.g. `https://home-apps.dev/jarvis/mcp` (see "Connected apps" below). Empty (the default): OAuth is off and registration refuses every app. `MaxClients` (500) caps how many apps may be registered. |
| `Auth:RegistrationOpen` | Sign-up without an invitation. Off by default. |
| `Auth:Bootstrap:Email` | The first Owner (see above). |
| `Auth:Google:ClientId`, `ClientSecret` | Google sign-in. Secrets, never committed. |
| `Auth:Email:FrontendBaseUrl`, `From`, `Smtp:*` | Emails. Without an SMTP host, Development writes the emails to the log; any other environment does not start. |
| `Auth:DataProtection:KeysPath` | Keys that encrypt the Google sign-in cookie. Keep them on a volume in a container. |
| `Auth:Proxy:KnownNetworks`, `ForwardLimit` | Proxies whose `X-Forwarded-For` is trusted (Traefik), so rate limits see the real caller, and how many of them stand in front of Auth: 1 (Traefik) by default, 2 behind a Cloudflare Tunnel (cloudflared, then Traefik). |
| `Auth:RefreshGraceWindow` | How long a just-rotated refresh token still works, `00:00:10` by default (R6a). A browser that reloads the page in the middle of a refresh never gets the new token and comes back with the old one; inside the window that gets a new token, after it (or from another client) it counts as theft and ends the session (R7). |
| `Auth:RateLimits:*` | Anonymous attempts per IP and minute (`PerMinute`, 10); token refreshes per IP and minute (`RefreshPerMinute`, 60, a separate budget so open tabs never use up sign-in attempts); device token requests per IP and minute (`DeviceTokenPerMinute`, 600, its own budget so a household full of devices never uses up the browsers' refreshes); emails per IP and per address and hour. |

## Connected apps (OAuth 2.1)

Apps that act for a person, such as Claude Code or claude.ai connected to the JARVIS gateway (jarvis-v1.md 3.1),
use OAuth 2.1 the way the MCP authorization specification asks. Auth implements it itself, on its own sessions and
refresh tokens:

```mermaid
sequenceDiagram
    participant A as App (Claude Code)
    participant B as Browser
    participant V as Vue /connect
    participant Au as Auth
    A->>Au: GET /.well-known/oauth-authorization-server
    A->>Au: POST /auth/oauth/register (client_name, redirect_uris)
    Au-->>A: client_id (public, no secret)
    A->>B: open /auth/oauth/authorize?...&code_challenge&resource
    B->>V: redirect /connect?... (sign in first if needed)
    V->>Au: GET /auth/oauth/consent (what to show)
    V->>Au: POST /auth/oauth/consent {allow}
    Au-->>B: redirect_uri?code&state
    A->>Au: POST /auth/oauth/token (code, code_verifier)
    Au-->>A: access_token (aud = resource, 15 min) + refresh_token
```

| Endpoint | |
| --- | --- |
| `GET /.well-known/oauth-authorization-server` | RFC 8414 metadata; the OAuth addresses are built from `Auth:Signing:Issuer`. |
| `POST /auth/oauth/register` | RFC 7591, anonymous, rate limited. Public clients only (`token_endpoint_auth_method: none`), redirect URIs `https` or `http://localhost`. An app that gets no tokens for 30 days is removed by the daily cleanup. |
| `GET /auth/oauth/authorize` | Redirects the browser to `/connect` in Vue with the same query. Vue makes the person sign in, then shows what the app may and may not do and where the browser goes back to. |
| `GET` / `POST /auth/oauth/consent` | The consent screen's preview and decision (signed in). An assistant's token cannot decide. |
| `POST /auth/oauth/token` | `authorization_code` (with PKCE S256, always) and `refresh_token`, form-encoded, answers in OAuth's shape (`error`, `error_description`). |
| `POST /auth/oauth/revoke` | RFC 7009: gives back a refresh token, which ends the app's session. |
| `GET /auth/me/apps` | "Connected apps" in the account settings; `DELETE /auth/me/sessions/{id}` disconnects one. |

What the person gets:

- **One app, one session.** The code (one minute, single use, bound to the app, the redirect URI and the PKCE
  verifier) starts a session of the person's identity with the app's `client_id`. Refresh tokens rotate with reuse
  detection, like HomeApps' own sessions. A code coming back a second time ends the session it started.
- **Tokens only for the resource.** The access token's `aud` is the resource (`Auth:ConnectedApps:Resources`), not
  `homeapps`, so no service accepts it directly; the JARVIS gateway exchanges it for a delegated token (J2). It has
  `scope: homeapps`, the person's `sub`, `email` and `role`, and the app's `client_id`.
- **Event access is a separate consent.** The consent screen asks for reading events, sending them to a webhook
  address (HTTPS host shown and approved), location events (one switch for all chosen households) and the person's
  account scope, plus the households. The grants are stored on the code and the session (`EventsRead`, `EventsWebhook`,
  `EventsLocation`, `EventsAccount`, `EventsHouseholdIds`, `EventsWebhookHost`), listed on `GET /auth/v1/me/apps`, and
  carried as claims. Each session has an `sid` claim; signing out or revoking the app emits `AppSessionRevoked`, which
  ends its event stream and webhooks. See [jarvis.md](jarvis.md#household-events-automations-and-the-event-gateway).
- **Always revocable.** Connected apps are listed apart from devices; disconnecting, signing out everywhere, a password
  change or a disabled account ends their sessions.

Try it with the MCP Inspector or Claude Code once the gateway exists (J2); until then the API tests in
`ConnectedAppTests` walk the whole flow.

## How other services trust Auth

Services validate access tokens themselves. They read `{Jwt:Authority}/.well-known/openid-configuration`, take
the keys from `/.well-known/jwks.json`, and check the audience `homeapps`. The metadata keeps the public `issuer`
but gives `jwks_uri` at the address the caller used. So a service can set `Jwt:Authority` to Auth's address inside
the Docker network (`http://auth:8080`, with `Jwt:Issuer` set to the public address and `Jwt:RequireHttpsMetadata`
off) and never goes through the public domain or needs a certificate for it. `AddHomeAppsDefaults` in the kit does all
of this from the `Jwt` section. The token carries `sub` (the user id, the same in every service), `email`, `role`,
`client_id` and `auth_time`. Auth only sends events (`src/Contracts/HomeApps.Contracts/Auth`). Accounts sends
`UserDisabled`, `UserEnabled` and `UserErased` back. From Households Auth reads `OwnershipTransferred`, to email a
person who became a household's Owner without choosing it ([households.md](households.md)).

## Auth as the pattern for the next service

Auth is the first service written on the kit, so Accounts and Household can copy its shape:

- **Domain** (`Auth.Domain`). Rich aggregates, value objects as sealed records, and rules that return `Result`
  with an `AppError` instead of throwing. Domain events stay inside the service.
- **Application** (`Auth.Application`). One folder per use case, with the command, its validator and its handler
  in one file. Ports (repositories, token issuer) are interfaces here. Domain events become integration events
  (`src/Contracts`) through the outbox.
- **Infrastructure** (`Auth.Infrastructure`). The EF Core configuration maps the domain without changing it. There is
  one repository per aggregate, MassTransit consumers are public classes, and options are validated on start.
- **Api** (`Auth.Api`). `Program.cs` is a few lines. There is one `IEndpoint` class per group of routes, and each
  endpoint only binds the request, sends the command and maps the result (`ToHttpResult`). Endpoints need a token
  unless they say `AllowAnonymous()`. A test pins the list of anonymous endpoints.
- **Tests**. Domain and Application tests have no infrastructure. `Auth.Infrastructure.Tests` and `Auth.Api.Tests`
  run on a real Postgres. `Auth.IntegrationTests` adds real RabbitMQ and SMTP (Mailpit) and plays the other
  service with a second bus.

### Running the database tests

They need Docker (Testcontainers starts Postgres, RabbitMQ and Mailpit), or running services named by environment variables:

```bash
AUTH_TEST_DATABASE="Host=localhost;Username=postgres;Password=postgres" \
AUTH_TEST_RABBITMQ=localhost AUTH_TEST_MAILPIT=localhost \
dotnet test HomeApps.slnx
```

With `docker compose -f compose.dev.yaml up -d` running, those three variables point the tests at the compose services.
