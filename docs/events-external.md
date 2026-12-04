# Listening to the event bus from your own app

How a script, a service or an agent outside HomeApps connects to an instance and reacts to what happens in a home or on
an account, HomeMix add-ons included. How the bus works inside: [jarvis.md](jarvis.md#household-events-automations-and-the-event-gateway).

In the examples the instance is `https://home.example.com`.

## What you can and cannot do

- An app **reads** events for one person, never more than that person may see and never more than they allowed.
- Two ways to receive them: a **live stream** (SSE; your app opens the connection, so it works from a home network) or
  a **webhook** (the instance calls you; needs a public `https` address).
- An app **cannot publish** to the bus (`403 jarvis.external_publish_forbidden`). To act, it uses the MCP tools at
  `https://home.example.com/jarvis/mcp` with the same token.

## 1. Sign in (OAuth 2.1 with PKCE)

Connected apps must be switched on (`Auth:ConnectedApps:Resources`, set by `compose.prod.yaml`). Endpoint details:
[auth.md](auth.md). Metadata: `GET /.well-known/oauth-authorization-server`.

1. **Register** once. Redirect URIs are `https` or `http://localhost`; there is no client secret. An app that gets no
   tokens for 30 days is removed.

   ```bash
   curl -s https://home.example.com/auth/oauth/register -H 'Content-Type: application/json' -d '{"client_name":"My listener","redirect_uris":["http://localhost:8765/callback"]}'
   ```

2. **Authorize** in a browser: `/auth/oauth/authorize` with `response_type=code`, `client_id`, `redirect_uri`,
   `state`, `code_challenge`, `code_challenge_method=S256` and `resource=https://home.example.com/jarvis/mcp`.
3. **The person decides** on the consent screen. Nothing about events is allowed unless ticked:

   | On the consent screen | Needed for |
   | --- | --- |
   | Read events | the history and the stream |
   | Send events to a webhook address, with the host | webhooks; only that host is accepted later |
   | My account | `account` scope, e.g. add-ons installed on the account |
   | Households (pick them) | `household` scope for those households |
   | Location events | events marked `isLocation` |

   Changing the choice means authorizing again.
4. **Get tokens**: `POST /auth/oauth/token`, form-encoded, `grant_type=authorization_code` with `client_id`, `code`,
   `redirect_uri`, `code_verifier`, `resource`. The access token lives 15 minutes. Renew it with
   `grant_type=refresh_token`; the refresh token **rotates**, so store the new one every time. Using an old one again
   is treated as theft.

The person can disconnect the app under "Połączone aplikacje"; its stream closes and its webhooks stop.

## 2. The event

```json
{
  "id": "0192…",
  "scope": "Household",
  "householdId": "…",
  "userId": null,
  "source": "devices",
  "type": "device.event.button",
  "summary": "Hall button: button",
  "visibility": "Member",
  "isLocation": false,
  "occurredAt": "2026-12-04T10:15:00+00:00",
  "data": { "deviceId": "…" }
}
```

An event names a change; read the full data with your own rights (the MCP tools).

| `source` | `type` |
| --- | --- |
| `devices` | `device.event.<name>`, `device.removed`, `device.went_silent`, `device.paired` (admins), `device.state` (stream only) |
| `households` | `invite.created`, `member.joined`, `member.left`, `member.role_changed`, `household.updated`, `household.archived`, `household.restored`, `household.ownership_transferred` |
| `accounts` | `account.profile_updated`, `account.signed_in` (`method`, `clientApp`), `account.disabled`, `account.enabled` |
| `homemix` | `addon.removed` (household admins, or the account's owner) |
| `notifications` | `notification.requested` |
| an add-on's id | what its manifest declares (section 5) |

Enabled plugins add the events their manifests declare (the type is the message's class name in snake case, e.g.
`task_completed`; only its ids reach the bus).

An MCP client that cannot keep a stream open asks the gateway's read-only tool `jarvis_events` (`scope`, `householdId`,
`since`, `limit` 1-50) with the same token: the same events, under the same consent ("Read events").

## 3. The live stream and the history

| Request | |
| --- | --- |
| `GET /jarvis/events/stream?scope=&householdId=&since=` | Server-sent events. |
| `GET /jarvis/events?scope=&householdId=&since=&limit=` | History, oldest first; `limit` 1-200 (default 50). Without `since`: the newest. |

`scope` is `account`, `household` or `all` (default). Both need `Authorization: Bearer <access token>`.

```bash
curl -N -H "Authorization: Bearer $TOKEN" "https://home.example.com/jarvis/events/stream?scope=household&householdId=$HOUSEHOLD"
```

On the stream:

| SSE `event` | |
| --- | --- |
| `bus_event` | An event; the SSE `id` is its id. |
| `device_state` | A device's change. Live only: no id, never in the history. |
| `ping` | Every 20 quiet seconds. The first one carries an `id` to catch up from. |

The server ends a stream after at most 15 minutes. Reconnect with a fresh token and `Last-Event-ID: <last id seen>`
to get what you missed. Keep the ids you have handled and ignore repeats. History lasts as long as the household keeps
it (7 days by default; accounts 7 days).

## 4. Webhooks

| Request (app token) | |
| --- | --- |
| `POST /jarvis/events/webhooks` | Register; at most 5 enabled per app. `201`. |
| `GET /jarvis/events/webhooks` | This app's webhooks, with failures and the last error. |
| `DELETE /jarvis/events/webhooks/{id}` | Remove one. |

```json
{
  "url": "https://hooks.example.com/homeapps",
  "secret": "at-least-16-characters-of-randomness",
  "scope": "household",
  "householdId": "…",
  "eventTypes": ["device.event.button"]
}
```

- `scope` is `account` (no `householdId`) or `household` (with it). Register one webhook per scope.
- `secret`: 16 characters to 128 bytes. Without it the server makes one and returns it **only in this answer**.
- `eventTypes`: exact names, at most 50; empty for all.
- The host must be the one approved on the consent screen. Private addresses (localhost, the home network, Docker,
  cloud metadata) are refused.

Each delivery is a `POST` with the event above as its body and:

| Header | |
| --- | --- |
| `X-HomeApps-Event-Id` | The event's id. |
| `X-HomeApps-Timestamp` | Unix seconds of this attempt. |
| `X-HomeApps-Signature` | `sha256=<hex HMAC-SHA256 of "timestamp.body" with the secret>` |

```python
import hashlib, hmac, time

def verify(secret: str, timestamp: str, signature: str, body: bytes) -> bool:
    expected = "sha256=" + hmac.new(secret.encode(), timestamp.encode() + b"." + body, hashlib.sha256).hexdigest()
    return hmac.compare_digest(expected, signature) and abs(time.time() - int(timestamp)) < 300
```

Check the raw body, before parsing it. Answer `2xx` quickly and work afterwards. A failed delivery is retried after
10 s, 30 s, 2 min, 10 min and 30 min; ten events in a row that fail for good switch the webhook off and notify its
owner. A delivery may repeat, so skip event ids you have seen. The queue is in memory: after a restart of JARVIS, or
when a receiver falls far behind, catch up through `GET /jarvis/events`.

## 5. Events from a HomeMix add-on

An add-on is heard only if it declares the type and the installer accepted it. In `homemix.json`
(see [homemix-authoring.md](homemix-authoring.md)):

```json
"events": {
  "publishes": [
    {
      "type": "meal.planned",
      "title": { "pl": "Zaplanowano posiłek", "en": "Meal planned" },
      "data": { "day": { "type": "string" }, "servings": { "type": "integer" } }
    }
  ]
}
```

- `type`: lowercase letters, digits, `.` and `_`, up to 64. Field types: `string`, `integer`, `number`, `boolean`.
- In a trigger script: `await ctx.events.publish('meal.planned', 'Dinner planned', { day: 'monday', servings: 4 })`.
  Over HTTP: `POST /homemix/api/v1/installations/{id}/events` with `{ "type", "summary", "data" }`.
- `summary` up to 256 characters; `data` an object up to 8192 characters; 60 events a minute per installation.
- On the bus, `source` is the add-on's id. Installed in a household, members see it (subscribe with that
  `householdId`); installed on an account, only its owner does (`scope=account`, "My account" consent).

## 6. A complete listener

Python 3.10+, standard library only. It registers, signs in through the browser and prints events, renewing the token
and catching up after each reconnect. It keeps tokens in memory, so each start signs in again.

```python
import base64, hashlib, json, secrets, time, urllib.parse, urllib.request, webbrowser
from http.server import BaseHTTPRequestHandler, HTTPServer

BASE = "https://home.example.com"
RESOURCE = BASE + "/jarvis/mcp"
REDIRECT = "http://localhost:8765/callback"


def send(path, data, content_type):
    request = urllib.request.Request(BASE + path, data=data, headers={"Content-Type": content_type})
    with urllib.request.urlopen(request) as response:
        return json.load(response)


def token(**fields):
    return send("/auth/oauth/token", urllib.parse.urlencode(fields).encode(), "application/x-www-form-urlencoded")


def sign_in():
    registration = {"client_name": "My listener", "redirect_uris": [REDIRECT]}
    client = send("/auth/oauth/register", json.dumps(registration).encode(), "application/json")["client_id"]
    verifier, state = secrets.token_urlsafe(48), secrets.token_urlsafe(16)
    challenge = base64.urlsafe_b64encode(hashlib.sha256(verifier.encode()).digest()).rstrip(b"=").decode()
    answer = {}

    class Callback(BaseHTTPRequestHandler):
        def do_GET(self):
            answer.update(urllib.parse.parse_qsl(urllib.parse.urlparse(self.path).query))
            self.send_response(200)
            self.end_headers()
            self.wfile.write(b"You can close this page.")

    with HTTPServer(("localhost", 8765), Callback) as server:
        webbrowser.open(BASE + "/auth/oauth/authorize?" + urllib.parse.urlencode({
            "response_type": "code", "client_id": client, "redirect_uri": REDIRECT, "state": state,
            "code_challenge": challenge, "code_challenge_method": "S256", "resource": RESOURCE}))
        while "state" not in answer:
            server.handle_request()
    if answer["state"] != state or "code" not in answer:
        raise SystemExit(f"Not allowed: {answer.get('error', 'wrong state')}")
    return client, token(grant_type="authorization_code", client_id=client, code=answer["code"],
                         redirect_uri=REDIRECT, code_verifier=verifier, resource=RESOURCE)


def on_event(kind, event):
    print(kind, event["source"], event["type"], event["summary"], event.get("data"))


def listen(access, last_id):
    headers = {"Authorization": "Bearer " + access, "Accept": "text/event-stream"}
    if last_id:
        headers["Last-Event-ID"] = last_id
    with urllib.request.urlopen(urllib.request.Request(BASE + "/jarvis/events/stream", headers=headers), timeout=60) as stream:
        fields = {}
        for raw in stream:
            line = raw.decode().rstrip("\r\n")
            if line:
                name, _, value = line.partition(":")
                fields[name] = value.removeprefix(" ")
                continue
            if fields.get("event") in ("bus_event", "device_state"):
                on_event(fields["event"], json.loads(fields["data"]))
            last_id = fields.get("id") or last_id
            yield last_id
            fields = {}


def main():
    client, tokens = sign_in()
    last_id = None
    while True:
        try:
            for last_id in listen(tokens["access_token"], last_id):
                pass
        except OSError as error:  # network trouble, an expired token, a restart
            print("reconnecting:", error)
        time.sleep(5)
        try:
            tokens = token(grant_type="refresh_token", client_id=client,
                           refresh_token=tokens["refresh_token"], resource=RESOURCE)
        except urllib.error.HTTPError as error:
            if error.code in (400, 401):
                raise SystemExit("The app was disconnected; sign in again.")
        except OSError:
            pass


if __name__ == "__main__":
    main()
```

## Errors

| Code | |
| --- | --- |
| `403 jarvis.events_consent_required` | The person did not allow this (reading, webhooks, that household or the account), or the token is not a connected app's. |
| `400 jarvis.invalid_query` | Bad `scope`, id or `limit`. |
| `404 households.not_found` | The person is not a member of that household. |
| `400 jarvis.invalid_webhook_url` | Not a public `https` address. |
| `403 jarvis.webhook_host_mismatch` | Not the approved host. |
| `409 jarvis.webhook_limit` | Five webhooks are already enabled. |
| `404 jarvis.webhook_not_found` | No such webhook of this app. |
