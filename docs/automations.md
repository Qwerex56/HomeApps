# Automations and scenes

An **automation** is a small flow that the server runs for you without an open page: it starts from one trigger, checks
conditions, and then does things. A **scene** is a flow that runs several saved manual automations one after another,
passing their results on. Both are built in the **Automations** panel (`Automatyzacje`), in your account and in each
household. This guide is for people who use them. For the API and the graph format, see
[automations-developer.md](automations-developer.md).

Automations are served by JARVIS. The rules below describe the current version (automations 2.0).

## The building blocks

Every automation is a graph of blocks joined by arrows. It reads from the top left to the bottom right; the editor
shows the blocks as a canvas on a computer and as a list on a phone.

| Block | What it does | Ports |
| --- | --- | --- |
| **Trigger** (`Wyzwalacz`) | Starts the flow: an event, a manual start or a time | one output |
| **Condition** (`Jeżeli`) | Checks comparisons, joined with "all" (AND) or "any" (OR) | `tak` (yes) and `nie` (no) |
| **Filter** (`Filtr`) | Keeps the items of a list that match (for example the results of an earlier block) | one output |
| **Action** (`Akcja`) | Calls a tool, sends a notification, calls a webhook or asks JARVIS | one output |
| **Ask Jarvis** (`Zapytaj Jarvisa`) | Asks the server's model a question and gets back fields you named | one output |
| **Output** (`Wynik`) | Names values the run returns (used by scenes and by the manual "Run" answer) | none |
| **Automation** (`Automatyzacja`) | In a scene only: runs one saved manual automation with parameters | one output |

An automation has **exactly one trigger**. A scene has **one or more triggers**, and at most one of them is manual.

### Triggers

- **Event** (`Zdarzenie`): a message from the household's event bus, for example a device changed state or a task was
  completed. You pick the source and the event from the catalog. For a device value you pick a field and when to fire:
  `przy każdym zdarzeniu` (every event), `gdy wartość się zmieni` (when the value changes), `gdy wartość wzrośnie lub
  dopiero wykryto` (when it rises or is first seen), `gdy spadnie lub przestanie` (when it falls or stops). You can limit
  the trigger to **hours** (`Tylko w godzinach`, from/to).
- **Manual** (`Ręczny`): you start it yourself, with the **Run** button (`Wykonaj`) or from JARVIS. It can ask for up to
  **5 parameters**: text (up to 2000 characters), number, yes/no, or a choice (up to 20 options). Each parameter has a
  name (up to 40 characters), a label and an optional default.
- **Schedule** (`Czasowy`): daily at a time, on chosen weekdays (`W wybrane dni`), or every N minutes
  (`Co jakiś czas`, from 5 minutes up to 7 days). Times use the time zone of the household or of the account; the
  server falls back to Europe/Warsaw. A run that was due while the server was down still happens if it is at most
  15 minutes late.

### Conditions and filters

Comparisons: `<`, `<=`, `>`, `>=`, `=`, `≠`, `zawiera` (contains), `nie zawiera` (does not contain), `zaczyna się od`
(starts with), `jest puste` (is empty), `jest na liście` (is in the list). A condition holds up to 10 comparisons.

A comparison of a number with text does not hold and the condition answers `nie` with the reason. The run is recorded as
`pominięty` (skipped) only when the `nie` branch has no blocks and nothing else happens. A missing field simply does not
hold.

A filter takes a list (for example `Lista, np. wynik wcześniejszego bloku`), keeps the items that match, and goes on
with at most **100** of them. It accepts at most **500** items as input; a longer list fails the run.

### Expressions

Fields accept `{{ ... }}` expressions that read the trigger's data, earlier blocks and the run's inputs, for example
`{{trigger.data.temperature}}`. Functions you can use: `upper`, `lower`, `trim`, `truncate`, `abs`, `round`, `default`, `add`, `sub`, `mul`, `div`, `plusMinutes`, `ago`, `date`, `count`, `first`, `last`, `sum`, `min`, `max`, `avg`, `sort`, `join`, `pluck`. Expressions cannot run code; anything else is refused when
you save.

### Actions

- **Tool** (`Wybierz narzędzie`): one of the tools of your devices, of an add-on or of a plugin. Tools that change
  something are shown with their arguments; the editor asks you to confirm them once when you save ("Zatwierdź akcje").
  Automations never change accounts or households.
- **Notify** (`Wyślij powiadomienie`): a title (up to 100 characters) and a body (up to 500) to the people you pick
  (`Odbiorcy`).
- **Webhook** (`Wyślij webhook`): a POST to an HTTPS address, with an optional body.
- **Ask Jarvis** (`Zapytaj Jarvisa`): a prompt (up to 4000 characters, expressions allowed), a list of tools JARVIS may
  use (up to 20; choosing a tool is the consent, so there is no extra confirmation), and the fields you want back, for
  example `decision: boolean, reason: string` (up to 10 fields: text, number or yes/no). JARVIS cannot be given the
  `automations_run` tool or a core tool that changes things.
  The answer is available to later blocks under the names you gave. It uses the server's model and the daily limits
  described below.

## Who can do what

| Who | Creates automations | Runs them | Notes |
| --- | --- | --- | --- |
| Owner or Admin of a household | for the household or for themselves | yes | household automations run at once |
| Member | "for me" automations (their own notifications, data, account add-ons) and household ones (a household one that touches the home waits for an admin) | their own, and approved household manual automations unless "Uruchamiają tylko admini" (only admins run) is set | "for me" automations run at once |
| Guest | none | manual automations marked **"Dla gości"** (for guests) | sees only those |

Rules that apply to everyone:

- **Admin approval.** A Member's household automation that touches the home (a device, a plugin or a household add-on)
  waits as **"Czeka na zgodę admina"** (waiting for an admin's approval) until an Admin approves or rejects it. Admins
  see the request in the panel and, with the Chat plugin, as a card in "Dom".
- **"Uruchamiają tylko admini"** (only admins run it): the automation can be run by admins only, even when a Member
  created it.
- **My account.** Actions on "Moje konto" (my account) run only in automations "for me" that their author saved. If
  a Member's household automation is approved and runs as someone else, the editor refuses "my account" actions in it.
- **Household switch.** On the household's JARVIS card, the admin's switch **"Automatyzacje mogą wprowadzać zmiany"**
  (automations may make changes) decides whether automations change anything at home. When it is off, automations still
  read and send notifications; the rest is skipped and the run history says so.
- **Read-only household.** Where the household's ceiling is read-only, automations, including those started from a
  connected app or from JARVIS, cannot change things.
- **Author rights.** An automation runs with its author's rights. When the author loses the role that the automation
  needs, the run is refused with a clear reason.
- **Failures.** Five runs in a row that fail switch the automation off with the note "Automatyzacja wyłączona po 5 błędach
  z rzędu". Fix it and switch it on again.
- **Loops and rate.** A chain of automations that starts itself, or goes deeper than 3 levels, is stopped. An
  automation runs at most **5 times per minute** (manual, scheduled, event-driven, dry runs and scene calls alike), and
  changing tool calls or webhooks with the same arguments are limited too. A run beyond the limit fails with "ran too
  often; try again in a minute".

## Scenes

A scene runs saved manual automations, one after another, and can combine their results.

1. Open **Sceny** (Scenes) in the Automations panel and choose **Nowa scena** (new scene).
2. Add one or more triggers. A scene can be started from a manual trigger, from a schedule or from events, but at most
   one trigger is manual and all triggers belong to one scope (household or account).
3. Add **Automatyzacja** blocks. Each one points at a saved manual automation and fills its parameters; a value can be
   an expression, for example the result of an earlier block.
4. Optionally add conditions and filters between them.

Rules for scenes:

- A scene holds triggers, conditions, filters and automation blocks only. It has no actions and no output of its own.
- A scene can call only **manual** automations. A scene cannot call another scene, so scenes do not nest.
- Each called automation runs **with its own rights and approvals**. A called automation that a Member may not run, or
  that waits for an admin, stops that step and the scene says why. An author-only automation can be called only from a
  scene of the same author, and that scene becomes author-only too.
- A scene's run can take up to **120 seconds** in total; every block has its own limit (see below).
- A dry run of a scene does not run its automation blocks; it starts from the first trigger and checks the rest.
- If a called automation is deleted, the scene is not switched off. The block shows an error and the list shows a
  warning "Automatyzacji „…” już nie ma" (the automation is gone). If the called automation's parameters no longer fit,
  the list shows "Parametr … nie pasuje do automatyzacji …" (the parameter does not match the automation).

### Run history

Each run has a list of steps: one line per block, with its status and a short summary. A scene's run shows the runs of
the automations it called, and each of those shows the scene that started it ("Uruchomiona przez scenę") — you can
move between the two. Statuses you will see: `udany` (succeeded), `nieudany` (failed), `pominięty` (skipped),
`odrzucony` (rejected, for example for missing approval), `częściowo nieudany` (partly failed: one branch failed while
another one worked).

History is kept for **7 days**, and the newest **50** runs of each automation are always kept.

## Limits

These limits apply to every automation. Values marked as provisional were chosen without a full benchmark and may change.

| What | Limit |
| --- | --- |
| Blocks in one automation or scene | 30 |
| Size of an automation's saved graph | 32 KB |
| Manual parameters | 5 (name up to 40 characters, text up to 2000, choice up to 20 options) |
| Conditions per block | 10 comparisons |
| Items a filter reads / returns | 500 / 100 |
| Data a run may keep | 64 KB |
| Notification title / body | 100 / 500 characters |
| Ask Jarvis prompt | 4000 characters |
| Ask Jarvis tools | 20 |
| Time for one block | 15 seconds; **Ask Jarvis: the time set by the server Owner, default 30 seconds (provisional)** |
| Time for a whole automation | 60 seconds |
| Time for a whole scene | 120 seconds |
| Runs per automation | 5 per minute |
| Consecutive failures before switching off | 5 |

### Ask Jarvis: daily limits

Ask Jarvis blocks use the server's model, so the server Owner sets how many questions automations may ask per day (in
the admin settings, "Jarvis w automatyzacjach"):

- **per household**, default **50** questions a day, and **per account**, default **20** a day;
- an optional **daily budget in USD** for the server's model (empty means no budget);
- the day is the **UTC** day, and the budget also applies to chat.

When the limit is used up, a run that starts with an Ask Jarvis block returns "The daily limit of Jarvis in automations
is used up." (HTTP 429). A later Ask Jarvis block in the middle of a run fails only that block.

## Trying it out

- **Dry run** (`Próba`): the editor can run the graph without side effects. Reads (for example a device's state) really
  happen and appear in the action log marked as a trial; changes are skipped with "pominięto (próba)" (skipped, trial).
  Samples of tool results come from read-only tools only.
- **Manual run** (`Wykonaj`): fills in the parameters of a manual automation or scene and runs it now.
- The action log (`Zapis akcji`) lists what every automation did, with its name.

## Known limits of this version

- The Ask Jarvis limits are provisional: the 30 second time and the 50 / 20 questions a day were not benchmarked on the
  smallest supported model yet.
- The Scenes tab and the phone layout were checked with automated tests, not in a real browser on every device.
- Plugin blocks from the Todo, Chat and Notes plugins appear in the catalog once their repositories ship the new kit
  package.
