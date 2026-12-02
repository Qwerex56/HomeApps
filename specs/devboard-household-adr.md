# ADR: Tablica dev w domu (devboard 1.1)

Specyfikacja: [devboard-household.md](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/specs/devboard-household.md) (rozszerza [devboard.md](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/specs/devboard.md) i [devboard-adr.md](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/specs/devboard-adr.md)) · Data: 2026-12-01 · Status: `draft`  
Target repo: ../HomeApps.DevBoard  
Data: 2026-12-01 · Status: `accepted`  
Etap: **Jeden etap**, wyłącznie dodatek HomeMix (`devboard` `1.1.0`), **bez zmian w rdzeniu HomeApps / HomeMix**.

---

## 1. Rozstrzygnięte i otwarte pytania biznesowe oraz podjęte decyzje

### 1.1 Rozstrzygnięte decyzje Właściciela (z `specs/devboard-household.md`)
1. **Prywatność miękka (bez zmian w rdzeniu HomeMix):** Widoczność tablic i role na tablicy egzekwuje dodatek (UI Vue oraz skrypty narzędzi Jint), a nie serwer HomeMix (każdy domownik technicznie ma dostęp odczytowy do `storage.household` w API HomeMix — [DataAccess.cs](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/HomeMix/HomeMix.Application/Data/DataAccess.cs#L36-L64)). Dodatek wyświetla jawne ostrzeżenie w UI (sekcja 2.9 specyfikacji).
2. **Dwie role członków tablicy:** `editor` (edytor) oraz `viewer` (czytelnik), obok właściciela tablicy (`ownerId`) oraz zarządców domu (`Admin` / `Owner`).
3. **Goście domu (`Guest`):** Mogą zostać dodani do tablicy wyłącznie jako czytelnicy (`viewer`); nie zakładają tablic i nie edytują danych.
4. **Push i odświeżanie GitHuba tylko z otwartej karty przeglądarki:** Zachowane ograniczenia z 1.0 ([devboard-adr.md](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/specs/devboard-adr.md#L29-L43)).

### 1.2 Pytania biznesowe rozstrzygnięte przez właściciela (2026-12-01)

#### Q1: Wyłączenie powiadomień push w ustawieniach dodatku a prywatność `storage.user` (Spec 2.7 vs 2.9)
* **Ograniczenie hosta:** Push wysyłany jest z przeglądarki **autora zmiany** przez `homemix.push({ userIds })` ([PushNotificationHandler.cs](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/HomeMix/HomeMix.Application/Notify/PushNotification/PushNotificationHandler.cs#L62-L88)), natomiast prywatna przestrzeń `storage.user` jest izolowana per `OwnerUserId == currentUser` ([DataAccess.cs](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/HomeMix/HomeMix.Application/Data/DataAccess.cs#L64), [DocumentRepository.cs](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/HomeMix/HomeMix.Infrastructure/Persistence/DocumentRepository.cs#L36-L38)). Przeglądarka Ani nie może odczytać `settings/config.pushNotifications` z `storage.user` Bartka, a serwis HomeMix publikuje `NotificationRequested` bez sprawdzania `storage.user` odbiorców. Z kolei zapis flagi wyciszenia w `storage.household` naruszałby techniczną prywatność z 2.9 i wymagałby przyznania roli `Guest` prawa zapisu do kolekcji w `storage.household` ([DataAccess.cs](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/HomeMix/HomeMix.Application/Data/DataAccess.cs#L55-L61)).
* **Opcje:**
  - **(a)** Przełącznik `pushNotifications` pozostaje wyłącznie w prywatnym `storage.user` (steruje wysyłką własnego pusha na koncie osobistym oraz lokalnym toastem `notification`), natomiast wyciszenie Web Push od innych domowników korzysta z natywnego wyciszania dodatku `devboard` / domu w ustawieniach powiadomień HomeApps ([homemix.md](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/docs/homemix.md#L277-L278), `source: "devboard"`, `category: "addon"`), co jasno komunikuje opis w [SettingsModal.vue](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/features/board/SettingsModal.vue).
  - **(b)** Zapisywać wyłącznie samą flagę `muted: boolean` w `push_prefs/{userId}` w `storage.household` z uprawnieniem `{ "id": "push_prefs.write", "minRole": "Guest" }`, pozostawiając token GitHuba i `authorName` w `storage.user` (wymaga korekty 2.9 i otwiera Gościowi zapis do kolekcji `push_prefs`).
* **Odpowiedź właściciela (2026-12-01): Opcja (a).** Skutek: brak przełącznika push dla tablic domowych w dodatku; domownik wycisza dodatek w ustawieniach powiadomień HomeApps (`PUT /notifications/mutes` z `source` = id dodatku, `docs/notifications.md`). Push z tablicy domowej wysyłany jest zawsze do pozostałych członków tablicy.
* **Rekomendacja architekta była taka sama:** **Opcja (a)** — zachowuje pełną prywatność `storage.user` z 2.9, nie daje Gościom żadnego prawa zapisu do wspólnej puli dokumentów domu i wykorzystuje gotowy mechanizm wyciszania w HomeApps. Blueprint zakłada Opcję (a).

---

### 1.3 Podjęte decyzje architektoniczne (z jednozdaniowym uzasadnieniem)

1. **Jedna paczka z `targets: ["Household", "User"]` i `capabilities: [..., "household.members"]`:** Pozwala instalować ten sam dodatek niezależnie na koncie i w domu przy zachowaniu odrębnych przestrzeni danych ([ManifestReader.cs](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/HomeMix/HomeMix.Domain/Manifests/ManifestReader.cs#L129-L155), [AddonCapabilities.cs](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/HomeMix/HomeMix.Domain/Manifests/AddonCapabilities.cs#L6-L9)).
2. **Dynamiczny dobór `scope` danych (`'household'` w domu, `'user'` na koncie) po rozwiązaniu `useHomeMix().loaded` i zawsze `'user'` dla `settings`:** W HomeMix `scope: 'user'` i `scope: 'household'` to osobne partycje bazy danych nawet na instalacji konta ([DataAccess.cs](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/HomeMix/HomeMix.Application/Data/DataAccess.cs#L64), [DocumentRepository.cs](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/HomeMix/HomeMix.Infrastructure/Persistence/DocumentRepository.cs#L36-L38)), więc odczyt po załadowaniu kontekstu z pozostawieniem `'user'` dla `target === 'User'` daje 100% wstecznej kompatybilności z 1.0 bez ryzyka podpięcia kolekcji domu pod `'user'`.
3. **Lista członków i właściciel osadzone bezpośrednio w `BoardDoc` (`ownerId` + `members[]`) zamiast osobnej kolekcji:** Zapewnia atomowe przekazanie własności z kontrolą wersji `409` na jednym dokumencie i pozwala filtrować uprawnienia we wszystkich 20 narzędziach bez dodatkowych wywołań `ctx.data` (limit 100 wywołań `ctx` w [ScriptSession.cs](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/HomeMix/HomeMix.Api/Mcp/ScriptSession.cs#L39-L42)).
4. **Brak nowych wpisów w `permissions` manifestu (`"permissions": []`):** Domyślna rola zapisu `storage.household` w HomeMix to `Member` ([DataAccess.cs](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/HomeMix/HomeMix.Application/Data/DataAccess.cs#L24)), co serwerowo blokuje zapisy od roli `Guest` (`403 homemix.read_only`), a role wewnątrz tablicy (`owner`/`admin`/`editor`/`viewer`) egzekwuje logika dodatku.
5. **Wykluczenie `"Wall"` z `widgets[0].places` (`["Household", "Account"]`) + strażnik `isWall` w komponencie:** Uniemożliwia dodanie widżetu na tablet ścienny w HomeApps ([Installation.cs](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/HomeMix/HomeMix.Domain/Installations/Installation.cs#L170)) i chroni podgląd w `homemix dev`.
6. **Rozliczanie byłych domowników i degradacji ról w locie na podstawie `members()` (tylko dla `Member+`) z leniwym czyszczeniem przy zapisie:** Gwarantuje natychmiastowe ukrycie byłych domowników i degradację `Member → Guest` do czytelnika bez błędu u Gościa, dla którego `ctx.members()` zwraca `[]`.
7. **Wysyłka `homemix.push({ userIds })` wyłącznie z otwartej karty autora zmiany (`actorId === me.id`) z przecięciem `board.members` i aktywnych `members()` oraz jednorazowym ponowieniem po `homemix.not_a_recipient`:** Eliminuje duplikaty z kart innych oglądających, blokuje puste `userIds: []` ([PushNotificationValidator.cs](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/HomeMix/HomeMix.Application/Notify/PushNotification/PushNotificationValidator.cs#L13-L15)) i odświeża `liveMembers`, gdy inny domownik opuścił dom podczas otwartej sesji autora ([PushNotificationHandler.cs](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/HomeMix/HomeMix.Application/Notify/PushNotification/PushNotificationHandler.cs#L65-L68)).
8. **Ochrona wspólnego `link_cache` przed nadpisaniem stanu prywatnego repozytorium przez osobę bez tokenu + pruning `link_cache` (>800 → 500):** Zapobiega zamianie stanu `merged`/`open` na `niedostępny` przy `404` bez tokenu oraz chroni kolekcję `link_cache` przed limitem 1000 dokumentów na dom.
9. **Deterministyczny tie-breaker `order` (`order`, potem `updatedAt`, potem `id`) i osobne dokumenty wpisów:** Dwie osoby przenoszące różne wpisy do tej samej kolumny w tym samym ułamku sekundy zapisują osobne klucze `{boardId}_{entryId}` i nigdy nie gubią kart.
10. **Osobne zapytania MCP do konta i domu (`household: "my account"` vs nazwa domu) z jawnymi etykietami `place` w wynikach i `candidates`:** `ToolCatalog` w HomeMix rozstrzyga pojedynczą instalację przed startem skryptu Jint ([ToolCatalog.cs](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/HomeMix/HomeMix.Api/Mcp/ToolCatalog.cs#L84-L90)), więc opisy narzędzi i pole `place` pozwalają JARVIS-owi bezpiecznie odpytać jedno lub oba miejsca bez zmian w rdzeniu.
11. **Obsługa roli `Guest` w oparciu o snapshot `board.members` i sesyjny bufor linków `sessionLinkCache` bez zapisu do `storage.household`:** Serwis `Households` odmawia `Guest` odczytu `members()` (`403` w [Household.cs](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/Households/Households.Domain/Households/Household.cs#L98-L101)), a `DataAccess` blokuje zapisy `Guest` (`403 homemix.read_only`), więc snapshot i cache w pamięci sesji zapewniają pełny podgląd czytelnika przy zerowym zużyciu limitu 1000 dokumentów domu.
12. **Koalescencja powiadomień push w oknie 2,5 s per `boardId`, ciche ignorowanie `429` i jawne udokumentowanie limitu 30 push/h na instalację:** `NotifyLimit` ogranicza całą instalację do 30 wywołań `notify` na godzinę ([NotifyLimit.cs](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/HomeMix/HomeMix.Api/Http/NotifyLimit.cs#L28-L40)), więc grupowanie serii zmian oszczędza wspólny budżet domu, podczas gdy zmiany na otwartych kartach i tak docierają przez `data.changed`.

---

### Rozstrzygnięcia notatek

* **Frontend #1 — Stan klienta ([useDevBoard.ts](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/composables/useDevBoard.ts)):** **applied** — dodano nasłuch `homemix.on('permissions.changed')` dla `role: null` (`MemberLeft` odbiera `canView`), reaktywny `watch(myHouseholdRole)` dla `liveMembers` oraz zerowanie `filters.column/tags/author` przy zmianie `boardId`.
* **Frontend #2 — Role i Członkowie ([EntryDrawer.vue](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/features/board/EntryDrawer.vue), [BoardSettingsModal.vue](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/features/board/BoardSettingsModal.vue), [MoveEntryDialog.vue](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/features/board/MoveEntryDialog.vue), [BoardMembersPanel.vue](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/features/board/BoardMembersPanel.vue)):** **applied** — dodano odświeżanie lokalnych `ref`-ów gdy `!dirty`, sprzątanie po utracie `canEdit`/`canManage` (z przełączeniem na zakładkę `Członkowie` w domu zgodnie z UI/UX #3), blokadę usunięcia `ownerId` i wybór nowego właściciela z pełnego `liveMembers` (`Member+` z upsertem) przy `ownerDeparted`.
* **Frontend #3 — Na żywo i push ([SettingsModal.vue](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/features/board/SettingsModal.vue), [liveWatch.ts](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/services/liveWatch.ts)):** **applied** — ukryto martwy przełącznik `pushNotifications` w domu (pozostawiając informację o wyciszaniu w HomeApps z Q1a), dodano zbiorczy licznik przy >1 zmianie w oknie 2,5 s oraz podpis `JARVIS (<Imię>)…`.
* **Frontend #4 — Widżet ([DevBoardWidget.vue](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/features/widget/DevBoardWidget.vue), [useDevBoard.ts](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/composables/useDevBoard.ts)):** **applied** — dodano `:clickable="Boolean(board) && !isWall"`, wliczono `householdSettings.loading` i `membersLoading` do `loading` oraz ujednolicono łańcuch wyboru tablicy z zastrzeżeniem `canView` dla `defaultBoardId` (rozstrzygnięcie z UI/UX #2).
* **Frontend #5 — Stany, telefon, a11y ([DevBoardPage.vue](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/features/board/DevBoardPage.vue), [BoardListModal.vue](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/features/board/BoardListModal.vue), [Modal.vue](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/features/board/Modal.vue), [EntryCard.vue](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/features/board/EntryCard.vue)):** **applied** — uwzględniono `collection.error` z ponowieniem, ukrycie CTA w `HmEmpty` dla `Guest`, „Brak dostępu do tej tablicy” dla `#/?board=<id>` bez `canView`, `<optgroup>`, menu `⋯` na `<768px`, `overflow-x: auto; flex-wrap: nowrap` na `.hm-tabs`, focus-trap w `Modal.vue`, wyjęcie `⇄` z klikalnego elementu i `cursor: pointer` bez `canEdit`, `role="tabpanel"` oraz `aria-pressed` dla kolorów.
* **UI/UX #1 — Wybór tablicy widżetu dla `editor`/`viewer` ([BoardListModal.vue](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/features/board/BoardListModal.vue)):** **applied** — udostępniono osobistą akcję „Pokaż w moim widżecie” (`selectedWidgetBoardId`) bezpośrednio na kartach tablic w `BoardListModal.vue`, bo zakładka `Ustawienia` jest ukryta bez `canManage`.
* **UI/UX #2 — Fallback widżetu przy niedostępnym `defaultBoardId` ([DevBoardWidget.vue](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/features/widget/DevBoardWidget.vue)):** **applied** (nadrzędne wobec bezwarunkowego blokowania na `defaultBoardId`) — niedostępne `householdWidget.defaultBoardId` przechodzi do pierwszej aktywnej tablicy `isMember` użytkownika zgodnie ze Spec 2.10 („każda osoba widzi widżet tylko z tablicą, do której należy”), a „Brak dostępu do tej tablicy” pojawia się tylko dla niedostępnego osobistego `selectedWidgetBoardId` lub braku jakichkolwiek widocznych tablic przy istniejących tablicach domu.
* **UI/UX #3 — Sprzątanie stanu przy zmianie roli na żywo (`data.changed`):** **applied** — spadek `canEdit` resetuje edycję komentarza i zamyka `MoveEntryDialog.vue`, spadek `canManage` przełącza `BoardSettingsModal.vue` na zakładkę `Członkowie`, a spadek `canView` wyświetla toast „Utracono dostęp do tablicy” wraz z `selectBoard(null)`.
* **UI/UX #4 — Błędy ładowania z ponowieniem ([DevBoardPage.vue](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/features/board/DevBoardPage.vue), [BoardMembersPanel.vue](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/features/board/BoardMembersPanel.vue)):** **applied** — dodano banery `role="alert"` z przyciskiem „Ponów” dla błędów kolekcji oraz `homemix.members()`.
* **UI/UX #5 — Dostępność zakładek/potwierdzeń i układ mobilny (`<768px`):** **applied** — dodano `role="tablist"`/`role="tab"`/`aria-selected`, `aria-live="polite"` dla potwierdzeń inline oraz `flex-wrap: wrap` na wierszach członków i kontenerze paska (połączone z menu `⋯` dla drugorzędnych akcji z Frontend #5, aby pasek nie puchł w pionie na telefonie).


## 2. Kontrakt, model danych, stany UI i Developer Implementation Blueprint

### 2.1 Partycjonowanie danych i kompatybilność z 1.0

| Kolekcja | Klucz | Scope (`target: 'Household'`) | Scope (`target: 'User'`, 1.0 compat) | Przeznaczenie i limity |
|---|---|---|---|---|
| `boards` | `{boardId}` | `household` | `user` | Tablice, kolumny, tagi, `ownerId`, `members[]`. Limit 1000/instalację. |
| `entries` | `{boardId}_{entryId}` | `household` | `user` | Karty z `authorId`, `authorName`, `history[]`. Limit 1000/instalację. |
| `comments` | `{entryId}_{commentId}` | `household` | `user` | Komentarze z `authorId`, `authorName`, `isAssistant`. Limit 1000/instalację. |
| `activities` | `{yyyyMMddHHmmss}_{hex6}` | `household` | `user` | Dziennik zmian z `actorId`, `by`, `isAssistant`. Pruning >800 → 500. |
| `link_cache` | `{sha256(url)}` | `household` | `user` | Wspólny bufor statusów GitHuba (`checkedAt`, TTL 10 min). Pruning >800 → 500. |
| `settings` | `config` | **`user`** (prywatne per osoba) | **`user`** | `githubToken`, `pushNotifications`, `authorName`, `selectedWidgetBoardId`, `githubBackoffUntil`. |
| `settings` | `widget` | `household` (opcjonalny domyślny widżet domu) | nieużywane | `{ defaultBoardId?: string }` — domyślna tablica widżetu domu ustawiana przez zarządcę, gdy osoba nie wybrała własnej w `storage.user`. |

*Uwaga dot. sandboxa:* Ramka HomeMix działa z nieprzezroczystym originem (`Content-Security-Policy: sandbox allow-scripts allow-forms allow-popups`, bez `allow-same-origin` — [homemix.md](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/docs/homemix.md#L217-L229)); kod nigdzie nie może używać `localStorage` ani `sessionStorage`.

### 2.2 Schematy dokumentów JSON (`src/types.ts` & `tools-src/lib.js`)

```ts
export type BoardMemberRole = 'editor' | 'viewer'
export type EffectiveRole = 'owner' | 'admin' | 'editor' | 'viewer'

export interface BoardMember {
  userId: string
  role: BoardMemberRole // dla właściciela również 'editor'; o własności decyduje BoardDoc.ownerId
  name: string         // snapshot imienia domownika (widoczny też dla Gościa i po wyjściu autora we wpisach)
  avatarUrl?: string | null
  addedAt: string      // ISO
}

export interface BoardDoc {
  id: string
  name: string         // max 80
  description?: string // max 2000
  repo?: string
  archived: boolean
  entryColumnId: string
  columns: Column[]
  tags: Tag[]
  /** Tylko w instalacji Household (na koncie osobistym pomijane — właściciel konta ma pełne prawa). */
  ownerId?: string
  members?: BoardMember[]
  createdAt: string
  updatedAt: string
}

export interface HistoryItem {
  fromColumn: string
  toColumn: string
  at: string
  by: string           // np. "Ania" lub "JARVIS · w imieniu Ania"
  byUserId?: string
}

export interface EntryDoc {
  id: string
  boardId: string
  columnId: string
  order: number
  title: string        // max 120
  description?: string // max 2000
  tags: string[]
  links: EntryLink[]
  history: HistoryItem[]
  authorId?: string    // userId twórcy (lub osoby, w imieniu której działał JARVIS)
  authorName?: string  // imię autora (snapshot)
  createdByAssistant?: boolean
  createdAt: string
  updatedAt: string
}

export interface CommentDoc {
  id: string
  boardId: string
  entryId: string
  authorId?: string    // userId osoby (także gdy pisał jej JARVIS) — do egzekwowania edycji/usuwania w 2.5
  authorName: string   // imię osoby (np. "Ania") lub FALLBACK_AUTHOR na koncie bez imienia
  isAssistant: boolean // true => commentLabel zwraca "JARVIS · w imieniu <authorName>"
  text: string         // max 2000
  createdAt: string
  updatedAt: string
}

export interface ActivityDoc {
  id: string
  boardId: string
  type: 'entry_created' | 'entry_moved' | 'comment_added'
  entryId: string
  title: string
  details: string
  actorId?: string     // userId osoby wywołującej (człowiek lub jej JARVIS)
  by: string           // czytelna nazwa autora
  isAssistant: boolean
  at: string
}

export interface SettingsDoc {
  githubToken?: string
  pushNotifications: boolean
  selectedWidgetBoardId?: string
  githubBackoffUntil?: string
  authorName?: string
}

export interface HouseholdWidgetDoc {
  defaultBoardId?: string
}
```

### 2.3 Reguły autoryzacji i ról (`effectiveRole` wspólne dla UI i narzędzi Jint)

Wejście z `context()` ([ScriptBridge.cs](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/HomeMix/HomeMix.Api/Mcp/ScriptBridge.cs#L33-L44), [useMixHost.ts](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/Web/src/features/homemix/useMixHost.ts#L124-L138)):
* `target`: `'Household' | 'User'`
* `me`: `{ id: string, name: string }`
* `myHouseholdRole`: `'Guest' | 'Member' | 'Admin' | 'Owner' | null` (w kliencie Vue nadpisywane również na `null`, gdy z `homemix.on('permissions.changed')` nadejdzie `role: null` po opuszczeniu/usunięciu z domu — `@home-apps/vue` pomija `null` w reaktywnym `context.household.myRole`).
* `liveMembers`: `Member[] | null` — pobierane z `members()` **wyłącznie wtedy, gdy `target === 'Household' && myHouseholdRole !== null && myHouseholdRole !== 'Guest'`**. Gdy `myHouseholdRole === 'Guest'` lub `null`, `liveMembers = null` (nie wolno wołać `members()`).

Algorytm `resolveBoardAccess(board, meId, myHouseholdRole, liveMembers)`:
1. Jeśli `target === 'User'`: zwraca `{ effectiveRole: 'owner', canView: true, canEdit: true, canManage: true, isMember: true, ownerDeparted: false }`.
2. Jeśli `!myHouseholdRole` (np. `MemberLeft` z `role: null` w instalacji domowej): brak dostępu (`{ effectiveRole: 'viewer', canView: false, canEdit: false, canManage: false, isMember: false, ownerDeparted: false }`).
3. Jeśli `myHouseholdRole === 'Guest'`:
   * Sprawdź `inBoard = (board.members ?? []).some(m => m.userId === meId)`.
   * Jeśli `!inBoard`: brak dostępu (`canView: false`).
   * Jeśli `inBoard`: zawsze `{ effectiveRole: 'viewer', canView: true, canEdit: false, canManage: false, isMember: true }` (nawet gdyby stary wpis w `board.members` miał `'editor'` po degradacji `Member → Guest` w domu!).
4. Dla `myHouseholdRole` w `['Member', 'Admin', 'Owner']`:
   * Aktywni członkowie tablicy: `activeBoardMembers = (board.members ?? []).filter(m => !liveMembers || liveMembers.some(lm => lm.id === m.userId))`, gdzie dla każdego członka z rolą domową `'Guest'` w `liveMembers` efektywna rola na tablicy jest obcięta do `'viewer'`.
   * `ownerActive = !!board.ownerId && (!liveMembers || liveMembers.some(lm => lm.id === board.ownerId && lm.role !== 'Guest'))`.
   * `ownerDeparted = !ownerActive`.
   * `ownMember = activeBoardMembers.find(m => m.userId === meId)`.
   * `isOwner = ownerActive && board.ownerId === meId`.
   * `isHouseholdAdmin = myHouseholdRole === 'Admin' || myHouseholdRole === 'Owner'`.
   * Jeśli `isOwner`: `{ effectiveRole: 'owner', canView: true, canEdit: true, canManage: true, isMember: true, ownerDeparted }`.
   * Jeśli `isHouseholdAdmin`: `{ effectiveRole: ownMember ? ownMember.role : 'admin', canView: true, canEdit: true, canManage: true, isMember: !!ownMember, managedAsAdmin: !ownMember, ownerDeparted }`.
   * Jeśli `ownMember`: `{ effectiveRole: ownMember.role, canView: true, canEdit: ownMember.role === 'editor', canManage: false, isMember: true, ownerDeparted }`.
   * W przeciwnym razie: brak dostępu (`canView: false`).

Uprawnienia do komentarza `canModifyComment(comment, boardAccess, meId)`:
* Na koncie osobistym (`target === 'User'`): `true`.
* W domu: `boardAccess.canEdit && (boardAccess.canManage || (!!comment.authorId && comment.authorId === meId))`.

Rozpoznawanie imienia autora (`resolveAuthorName(settings, ctxUser)`):
* `settings?.authorName?.trim() || ctxUser?.name?.trim() || (isHousehold ? 'Domownik' : FALLBACK_AUTHOR)` dla komentarzy/aktywności asystenta (w domu `ScriptBridge.cs:27` dostarcza `ctx.context().user.name` dla każdego `Member+`, więc etykieta przyjmuje postać `JARVIS · w imieniu <imię>` nawet bez ręcznego wpisywania `authorName` w ustawieniach; na koncie bez `authorName` zostaje `JARVIS · w Twoim imieniu`).

### 2.4 Kontrakt wszystkich 20 narzędzi JARVIS-a (`tools-src/*.js`)

Wszystkie 20 narzędzi pozostają w limicie `MaxTools = 20` ([ToolsReader.cs](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/HomeMix/HomeMix.Domain/Manifests/ToolsReader.cs#L16)). Żadne narzędzie nie przyjmuje ani nie zmienia `members` i `ownerId`.

Wspólny kontekst otwierany na początku każdego skryptu (`openToolEnv(ctx)` w [lib.js](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/tools-src/lib.js)):
* Wywołuje `const info = await ctx.context()` (0 wywołań z limitu 100 `ctx`, bo `context()` w `ScriptRunner.cs:34` czyta zamrożony obiekt pamięci).
* Ustala `boardScope = info.installation.target === 'Household' ? 'household' : 'user'`.
* Jeśli `info.installation.target === 'Household' && info.household?.myRole !== 'Guest'`, wywołuje `await ctx.members()` (1 wywołanie z budżetu 100).
* Ustala `placeLabel = info.installation.target === 'Household' ? 'dom ' + info.household.name : 'moje konto'`.

Zachowanie narzędzi:
1. **`boards` (`readOnly: true`):** Zwraca wyłącznie tablice z `canView === true`. Każdy element zawiera `{ id, name, repo, archived, entries, place: placeLabel, target: 'household' | 'user', role: access.effectiveRole, managedAsAdmin: !!access.managedAsAdmin }`.
2. **`board` (`readOnly: true`):** Szuka `args.board` wyłącznie wśród tablic z `canView === true` przez `findBoard(env, args.board)` (tablice cudze zwracają `not_found` z `place` i kandydatami ograniczonymi do `visibleBoards`). Zwraca dodatkowo `place`, `role`, `ownerName`, `members: [{ name, role, isOwner }]` oraz `author` przy każdym wpisie.
3. **`entry` (`readOnly: true`):** Wymaga `canView`. Zwraca `place`, `role`, `author: entry.authorName ?? null`, historię z `by`, komentarze z `commentLabel(c)` oraz do 5 linków ze wspólnego `link_cache` (`boardScope`).
4. **`search` (`readOnly: true`):** Przeszukuje wpisy i komentarze **wyłącznie** na tablicach z `canView === true` (gdy podano `args.board`, rozwiązuje tablicę przez `findBoard(env, args.board)`). Każdy wynik zawiera `place` oraz `author`.
5. **`activity` (`readOnly: true`):** Gdy podano `args.board`, rozwiązuje ją przez `findBoard(env, args.board)`; w przeciwnym razie filtruje dokumenty `activities` po zbiorze `visibleBoardIds` (`canView === true`). Każdy element zawiera `boardName`, `place`, `boardRole`, `by`, `assistant`.
6. **`export` (`readOnly: true`):** Wymaga `canView` przez `findBoard(env, args.board)` (czytelnik może eksportować). Renderuje Markdown z opcjonalną linią `Autor: <authorName>` pod nagłówkiem wpisu i komentarzami `commentLabel(c)`. Nigdy nie czyta `settings`.
7. **`overview` (`readOnly: true`):** Gdy podano `args.board`, rozwiązuje tablicę wyłącznie przez `findBoard(env, args.board)` (filtrowane po `canView === true`, dzięki czemu nazwy niewidocznych tablic nigdy nie wyciekają w `candidates`, a błąd zawiera `place`); bez `args.board` filtruje aktywne tablice z `canView === true`. Każdy rekord zawiera `{ id, name, place, target, role, draft, newFromAssistant }`.
8. **`board_save` (`readOnly: false`):**
   * Tworzenie (`!args.board`): jeśli `myHouseholdRole === 'Guest'`, zwraca `{ error: 'forbidden', message: 'Goście nie zakładają tablic.' }`. W domu ustawia `ownerId = me.id` oraz `members = [{ userId: me.id, role: 'editor', name: personName, avatarUrl: meMember?.avatarUrl ?? null, addedAt: now }]`.
   * Aktualizacja (`args.board`): szuka w `visibleBoards` przez `findBoard(env, args.board)`; jeśli `!access.canManage`, zwraca `{ error: 'forbidden', message: 'Brak uprawnień do tej tablicy.' }`. Zachowuje istniejące `ownerId` oraz `members` (oczyszczając przy zapisie nieaktywnych domowników z `members`, jeśli `liveMembers` jest znane).
9. **`board_delete` (`readOnly: false`):** Wymaga `access.canManage` (w przeciwnym razie `'Brak uprawnień do tej tablicy.'`) oraz zgodności `confirm_name`. Usuwa w przebiegach po `WRITE_BUDGET` komentarze, wpisy i aktywności tej tablicy z `boardScope`, a na końcu dokument `boards/{id}`.
10. **`column_save` (`readOnly: false`):** Wymaga `access.canManage` (edytor i czytelnik dostają `{ error: 'forbidden', message: 'Brak uprawnień do tej tablicy.' }`).
11. **`column_delete` (`readOnly: false`):** Wymaga `access.canManage`. Przenoszone wpisy dostają w `history.by` etykietę `assistantBy` (`JARVIS · w imieniu <imię>`).
12. **`entry_add` (`readOnly: false`):** Wymaga `access.canEdit` (czytelnik dostaje `'Brak uprawnień do tej tablicy.'`). Zapisuje `authorId: me.id`, `authorName: personName`, `createdByAssistant: true` we wpisach oraz `actorId: me.id`, `by: personName`, `isAssistant: true` w `activities`.
13. **`entry_update` (`readOnly: false`):** Wymaga `access.canEdit`. Zachowuje oryginalne `authorId`/`authorName` wpisu; przekazuje `version` (konflikt `409` zwraca `{ error: 'conflict', message: 'Wpis zmienił się w międzyczasie.' }`).
14. **`entry_move` (`readOnly: false`):** Wymaga `access.canEdit`. W `history` dopisuje `{ fromColumn, toColumn, at: now, by: assistantBy, byUserId: me.id }`, a w `activities` zapisuje `actorId: me.id`, `by: personName`, `isAssistant: true`.
15. **`entry_delete` (`readOnly: false`):** Wymaga `access.canEdit`. Usuwa komentarze wpisu i sam wpis z `boardScope`.
16. **`tag_save` (`readOnly: false`):** Wymaga `access.canManage` (edytor/czytelnik -> `'Brak uprawnień do tej tablicy.'`).
17. **`tag_delete` (`readOnly: false`):** Wymaga `access.canManage`.
18. **`comment_add` (`readOnly: false`):** Wymaga `access.canEdit`. Odczytuje `settings/config` ze `scope: 'user'`, ustawia `authorId: me.id`, `authorName: personName`, `isAssistant: true` w `comments` oraz `actorId: me.id`, `by: personName`, `isAssistant: true` w `activities`.
19. **`comment_edit` (`readOnly: false`):** Wymaga `access.canEdit` na tablicy (dla czytelnika: `'Brak uprawnień do tej tablicy.'`), a jeśli `!access.canManage` i `comment.authorId !== me.id`, zwraca `{ error: 'forbidden', message: 'Brak uprawnień do tej tablicy: edytor nie może zmieniać cudzego komentarza.' }`.
20. **`comment_delete` (`readOnly: false`):** Identyczna weryfikacja jak w `comment_edit` (`access.canEdit` oraz `access.canManage || comment.authorId === me.id`).

### 2.5 Stany UI i przepływy w aplikacji

1. **Lista tablic ([BoardListModal.vue](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/features/board/BoardListModal.vue) i selektor na [DevBoardPage.vue](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/features/board/DevBoardPage.vue)):**
   * **Konto osobiste (`target === 'User'`):** Bez zmian względem 1.0 (z osobistą akcją wyboru tablicy widżetu na karcie tablicy).
   * **Dom (`target === 'Household'`):**
     * Pusty stan bez tablic:
       - `Member+`: *„Nie należysz jeszcze do żadnej tablicy. Utwórz własną albo poproś kogoś o dodanie.”* + przycisk **„Nowa tablica”**.
       - `Guest`: *„Nie należysz jeszcze do żadnej tablicy. Poproś domownika o dodanie Cię jako czytelnika.”* (**bez** przycisku CTA w `HmEmpty`).
     * Selektor `<select>` tablicy na pasku grupuje pozycje w `<optgroup label="Moje tablice">` oraz (dla `Admin`/`Owner`, gdy niepuste) `<optgroup label="Inne tablice domu">`.
     * Sekcja **„Moje tablice”**: karty tablic, w których osoba jest właścicielem lub członkiem, z plakietką roli (`właściciel` / `edytor` / `czytelnik`) oraz osobistą akcją **„Pokaż w moim widżecie”** (`selectedWidgetBoardId` w `storage.user`, dostępną także dla `editor` i `viewer`).
     * Sekcja **„Inne tablice domu”** (tylko dla `Admin`/`Owner` domu, gdy istnieją tablice spoza ich członkostwa): karty z plakietką **`Zarządzasz jako admin domu`** i imieniem właściciela (lub ostrzeżeniem `Brak właściciela`, gdy opuścił dom).
     * Formularz **„Nowa tablica”** w domu: zawiera stałą notatkę o prywatności miękkiej z 2.9: *„Tablica jest widoczna w aplikacji i dla JARVIS-a tylko dla jej członków i adminów domu. Dane dodatku są przechowywane wspólnie dla domu, więc nie wpisuj tu haseł ani sekretów.”*
2. **Widok tablicy ([DevBoardPage.vue](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/features/board/DevBoardPage.vue), [ColumnView.vue](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/features/board/ColumnView.vue), [EntryCard.vue](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/features/board/EntryCard.vue), [EntryDrawer.vue](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/features/board/EntryDrawer.vue)):**
   * Pasek tablicy (`flex-wrap: wrap`) pokazuje plakietkę roli osoby na otwartej tablicy, przycisk **„Członkowie”** (dla każdego z dostępem do tablicy w domu — otwiera zakładkę członków z informacją z 2.9) oraz **„Ustawienia tablicy”** (tylko gdy `canManage`). Na ekranach `<768px` drugorzędne akcje paska (`Członkowie`, `Ustawienia tablicy`, `Eksport`, `Odśwież stan`, `⚙ Ustawienia`) zwijane są do kompaktowego menu `⋯`, a pasek zakładek kolumn `.hm-tabs` ma `overflow-x: auto; flex-wrap: nowrap` i powiązany kontener `role="tabpanel"`.
   * **Błędy ładowania i brak dostępu z URL:** przy błędzie kolekcji (`collection.error`) wyświetlany jest baner `role="alert"` z przyciskiem **„Ponów”**. Gdy hash `#/?board=<id>` wskazuje istniejącą tablicę bez `canView`, widok pokazuje `HmEmpty` z tekstem **„Brak dostępu do tej tablicy”** (z możliwością przełączenia na dostępną tablicę, a u `Guest` bez CTA tworzenia).
   * **Sprzątanie stanu przy zmianie roli na żywo (`data.changed` / `permissions.changed`):**
     - spadek `canEdit → false`: resetuje stan edycji komentarza w `EntryDrawer.vue` i zamyka [MoveEntryDialog.vue](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/features/board/MoveEntryDialog.vue);
     - spadek `canManage → false` (przy zachowanym `canView` w domu): przełącza otwarty `BoardSettingsModal.vue` z zakładki `Ustawienia` na `Członkowie`;
     - spadek `canView → false`: wyświetla toast **„Utracono dostęp do tablicy”**, zamyka modale tablicy i wywołuje `selectBoard(null)`.
   * **Filtr „Autor”:** `<select>` obok wyboru kolumny na tablicach domowych (wszyscy autorzy z wpisów/członków tablicy); zmiana `boardId` zeruje `filters.column`, `filters.tags` i `filters.author`. Filtr „z komentarzem JARVIS-a” obejmuje komentarze `isAssistant: true` od JARVIS-a dowolnej osoby.
   * **Tryb czytelnika (`!canEdit`):** brak szybkiego pola dodawania w kolumnie wejściowej, `draggable="false"` i `cursor: pointer` na kartach, ukryty przycisk `⇄` („Przenieś do…”), w `EntryDrawer.vue` tytuł, opis (wyrenderowany przez `renderSafe`), tagi i linki wyłącznie do odczytu, brak pola nowego komentarza i przycisków edycji/usuwania; dostępny przycisk **„Eksport”**.
   * **Tryb edytora (`canEdit && !canManage`):** pełna praca na wpisach i dodawanie komentarzy; przyciski `Popraw`/`Usuń` widoczne wyłącznie przy własnych komentarzach (`c.authorId === me.id`); brak edycji kolumn, tagów tablicy, ustawień i członków.
   * **Ostrzeżenie o limitach instalacji domu:** baner `hm-badge warn` nad tablicą, gdy liczba wpisów lub komentarzy w instalacji przekroczy `800 / 1000` lub łączny rozmiar przekroczy `8 MB / 10 MB`.
3. **Zakładka „Członkowie” ([BoardMembersPanel.vue](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/features/board/BoardMembersPanel.vue) wewnątrz [BoardSettingsModal.vue](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/features/board/BoardSettingsModal.vue)):**
   * Zakładki `BoardSettingsModal.vue` używają `role="tablist"` / `role="tab"` / `aria-selected` i `role="tabpanel"`.
   * Zawsze pokazuje informację o prywatności z 2.9 oraz listę aktywnych członków tablicy (`flex-wrap: wrap` na wierszach członków): inicjały (lub `avatarUrl`), imię, plakietka `Właściciel` / `Edytor` / `Czytelnik` (oraz oznaczenie `Gość domu`). Błąd pobrania `homemix.members()` (tylko u `Member+`) wyświetla inline baner `role="alert"` z przyciskiem **„Ponów”**.
   * Dla zarządcy (`canManage`): formularz „Dodaj osobę” (wybór spoza tablicy z `members()`, wybór roli `Edytor`/`Czytelnik` — dla `Guest` zablokowane na `Czytelnik`), zmiana roli istniejącego członka, usunięcie z tablicy (**zablokowane dla aktywnego `ownerId`** — właściciel musi najpierw przekazać tablicę), sekcja **„Przekaż tablicę”** (lista kandydatów z rolą domową `Member+` **z wykluczeniem bieżącego `board.ownerId`**: spośród aktywnych członków tablicy, a przy `ownerDeparted` z pełnego `liveMembers`; przekazanie zawsze wykonuje upsert nowego właściciela w `board.members` z `role: 'editor'` — także przy awansie dotychczasowego `'viewer'` — oraz utrzymuje poprzedniego aktywnego właściciela jako `'editor'`; potwierdzenia usunięcia i przekazania renderowane inline z `aria-live="polite"`, bez `window.confirm`).
4. **Na żywo i powiadomienia push (`assistantWatch.ts` → [liveWatch.ts](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/services/liveWatch.ts)):**
   * Kropka „nowe” (`fresh[entryId]`): zapalana w pamięci klienta wyłącznie dla tablic z `canView === true`, gdy przez `data.changed` nadejdzie zmiana od innego domownika (`event.by !== me.id` — z klucza `{boardId}_{entryId}` dla `entries` lub `{entryId}_{commentId}` powiązanego z tablicą `canView` dla `comments`) albo nowa aktywność asystenta (`activity.isAssistant === true`, w tym od własnego JARVIS-a).
   * Wysyłka push (wspólny limit HomeMix `NotifyLimit`: **30 powiadomień push na godzinę na instalację**; powyżej limitu odpowiedzi `429` są cicho ignorowane, a zmiany nadal spływają na żywo przez `data.changed`):
     - Przy ręcznym `addEntry` lub `addComment` w domu: otwarta karta autora planuje (debounce 2,5 s na `boardId`) wywołanie `homemix.push({ userIds: recipients, title: board.name, body, tag: 'devboard-' + board.id })`, gdzie `recipients` wyliczane w chwili wysyłki to aktywni domownicy z `board.members` różni od `me.id` (gdy `recipients.length === 0`, `push()` nie jest wołany). Jeśli serwer zwróci `400` z `code === 'homemix.not_a_recipient'` (bo inny domownik opuścił dom w międzyczasie, a `permissions.changed` trafia wyłącznie do osoby opuszczającej), klient wywołuje `reloadMembers()`, ponownie wylicza `recipients` i jednorazowo ponawia `homemix.push` (gdy lista nadal jest niepusta). Pojedyncza zmiana ma treść `"<Imię> dodał(a): <tytuł>"` / `"<Imię> skomentował(a): <tytuł>"`, a przy >1 zmianie w oknie 2,5 s na tej samej tablicy powiadomienia łączą się w zbiorczy licznik (`"<Kto>: <N> zmian na tablicy"`).
     - Przy `data.changed` na `activities` z `isAssistant: true`: push wysyła **wyłącznie** otwarta karta osoby, której `me.id === activity.actorId` (na koncie osobistym bez `userIds` do właściciela, o ile `pushNotifications !== false`; w domu z `userIds: recipients` dla `entry_created` i `comment_added`). Prefiks autora asystenta to `'JARVIS'` dla pustego `activity.by` lub `FALLBACK_AUTHOR` (`"JARVIS dodał: <tytuł>"` / `"JARVIS skomentował: <tytuł>"` / `"JARVIS przeniósł: <tytuł>"` / `"JARVIS: <N> zmian na tablicy"`), natomiast przy znanym imieniu `"JARVIS (<Imię>)"` (`"JARVIS (<Imię>) dodał: <tytuł>"` / `"JARVIS (<Imię>) skomentował: <tytuł>"` / `"JARVIS (<Imię>): <N> zmian na tablicy"`).
5. **Widżet ([DevBoardWidget.vue](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/features/widget/DevBoardWidget.vue)):**
   * `HmWidget` ma `:clickable="Boolean(board) && !isWall"`. Gdy `isWall === true`: renderuje `HmEmpty` (*„Tablice dev nie są wyświetlane na tablecie ściennym.”*).
   * Na stronie domu (`Household`) i koncie (`Account`) wybór tablicy jest spójny z domyślnym wyborem w `useDevBoard.ts`:
     - Jeśli osobiste `settingsValue.selectedWidgetBoardId` wskazuje istniejącą aktywną tablicę bez `canView`, widżet pokazuje nagłówek `Tablica dev` i `HmEmpty` **„Brak dostępu do tej tablicy”** (bez ujawniania nazwy tablicy ani liczników).
     - W przeciwnym razie wybiera kolejno: `selectedWidgetBoardId` (gdy aktywna i `canView`), następnie `householdWidget.defaultBoardId` (**tylko gdy aktywna i `canView`** — niedostępne `defaultBoardId` nie blokuje widżetu osobie mającej własne tablice), dalej pierwszą aktywną tablicę z `isMember`, a wreszcie inną aktywną z `canView`.
     - Gdy użytkownik nie ma żadnej widocznej aktywnej tablicy, ale w instalacji domu istnieją aktywne tablice, widżet pokazuje **„Brak dostępu do tej tablicy”**; gdy w instalacji nie ma żadnych aktywnych tablic — **„Brak tablic”**.

---

#### [MODIFY] Skrypty narzędzi w `tools-src/*.js`
Wszystkie 20 skryptów przechodzi na `const env = await openToolEnv(ctx)` z [lib.js](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/tools-src/lib.js), operuje na `env.boardScope` (`'household' | 'user'`), czyta ustawienia wyłącznie ze `scope: 'user'` (`settingsOf(ctx)`) i egzekwuje `resolveBoardAccess`:
* **Narzędzia odczytu (`readOnly: true`):**
  - [boards.js](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/tools-src/boards.js): filtruje tablice po `access.canView`, dopisuje `place: env.place`, `target: env.isHousehold ? 'household' : 'user'`, `role: access.effectiveRole`, `managedAsAdmin: !!access.managedAsAdmin`.
  - [board.js](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/tools-src/board.js): korzysta z `findBoard(env, args.board)` (niewidoczne tablice dają `not_found`), zwraca `place`, `role`, `ownerName`, `members` (aktywni członkowie z rolą i flagą `isOwner`) oraz `author: e.authorName ?? null` w skrótach wpisów.
  - [entry.js](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/tools-src/entry.js): wymaga `canView`; zwraca `place`, `role`, `author: entry.authorName ?? null`, historię z `by` oraz do 5 linków nałożonych ze wspólnego `link_cache` w `env.boardScope`.
  - [search.js](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/tools-src/search.js): buduje zbiór `visibleBoards` (`canView === true`, a przy `args.board` używa `findBoard(env, args.board)`) i przeszukuje wyłącznie wpisy oraz komentarze tych tablic; zwraca `place` i `author`.
  - [activity.js](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/tools-src/activity.js): przy `args.board` rozwiązuje tablicę przez `findBoard(env, args.board)`, a bez `args.board` ogranicza dziennik `activities` w `env.boardScope` do `visibleBoardIds` (`canView === true`); dołącza `boardName`, `place`, `boardRole`.
  - [export.js](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/tools-src/export.js): wymaga `canView` przez `findBoard(env, args.board)` (dostępny też dla `viewer`); czyta `entries`, `comments` i `link_cache` z `env.boardScope`, nigdy nie czyta `settings`.
  - [overview.js](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/tools-src/overview.js): gdy podano `args.board`, rozwiązuje tablicę przez `findBoard(env, args.board)` (filtrowane po `canView === true`, z `place: env.place` i `candidates` wyłącznie z widocznych tablic zamiast surowej listy `boards`); bez `args.board` filtruje aktywne tablice po `canView`; zwraca `place`, `target`, `role`, `draft`, `newFromAssistant`.
* **Narzędzia zapisu (`readOnly: false`):**
  - [board_save.js](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/tools-src/board_save.js): przy tworzeniu (`!args.board`) blokuje rolę `Guest` (`FORBIDDEN_GUEST_CREATE`) i w domu inicjuje `ownerId = env.me.id` oraz jednoosobową listę `members`; przy edycji wymaga `access.canManage` (`FORBIDDEN_BOARD`), zachowuje `ownerId` i `pruneDepartedMembers(board, env.liveMembers)`.
  - [board_delete.js](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/tools-src/board_delete.js), [column_save.js](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/tools-src/column_save.js), [column_delete.js](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/tools-src/column_delete.js), [tag_save.js](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/tools-src/tag_save.js), [tag_delete.js](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/tools-src/tag_delete.js): wymagają `access.canManage`, inaczej zwracają `FORBIDDEN_BOARD` bez zapisu; `board_delete` usuwa w transzach `WRITE_BUDGET` także powiązane `activities` tablicy; `column_delete` podpisuje historię przeniesień przez `assistantActorLabel(personName)`.
  - [entry_add.js](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/tools-src/entry_add.js), [entry_update.js](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/tools-src/entry_update.js), [entry_move.js](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/tools-src/entry_move.js), [entry_delete.js](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/tools-src/entry_delete.js): wymagają `access.canEdit` (`FORBIDDEN_BOARD`); `entry_add` ustawia `authorId: env.me.id`, `authorName: personName`, `createdByAssistant: true`; `entry_move` zapisuje `by: assistantActorLabel(personName)` i `byUserId: env.me.id` w `history`; wpisy `activities` dostają `actorId: env.me.id`, `by: personName`, `isAssistant: true`.
  - [comment_add.js](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/tools-src/comment_add.js): wymaga `access.canEdit`, sprawdza limit `MAX_DOCS` w `env.boardScope`, zapisuje `authorId: env.me.id`, `authorName: personName`, `isAssistant: true` oraz aktywność z `actorId: env.me.id`.
  - [comment_edit.js](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/tools-src/comment_edit.js) i [comment_delete.js](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/tools-src/comment_delete.js): wymagają `canModifyComment(doc.value, found.access, env.me.id, env.isHousehold)`; dla czytelnika zwracają `FORBIDDEN_BOARD`, a dla edytora przy cudzym komentarzu `{ error: 'forbidden', message: 'Brak uprawnień do tej tablicy: edytor nie może zmieniać cudzego komentarza.' }`.
* Po edycji `tools-src/*.js` przebudować `public/tools/*.js` skryptem [build-tools.mjs](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/scripts/build-tools.mjs) (`npm run tools`).

#### [NEW] [liveWatch.ts](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/services/liveWatch.ts) i [DELETE] [assistantWatch.ts](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/services/assistantWatch.ts)
* Zastąpić `watchAssistant` funkcją `watchLive(deps)` obsługującą oba tryby (`getScope: () => 'household' | 'user'`, `canViewBoard: (boardId: string) => boolean`, `resolveEntryBoardId: (entryId: string) => string | null`, `getRecipients: (boardId: string) => string[]`, `reloadMembers: () => Promise<void>`):
  - Nasłuchuje `homemix.on('data.changed')` i przetwarza wyłącznie zdarzenia o `event.scope === getScope()`.
  - Dla `activities`: pobiera dokument z `getScope()`; ignoruje tablice spoza `canViewBoard(activity.boardId)`. Zapala `markNew(activity.entryId)`, gdy `activity.isAssistant` lub `(isHousehold() && activity.actorId && activity.actorId !== meId())`.
  - Dla `entries` i `comments` w domu (`event.by && event.by !== meId()`): rozparsowuje klucz per kolekcja — dla `entries` (`{boardId}_{entryId}`) wyodrębnia `boardId` i `entryId` i sprawdza `canViewBoard(boardId)`; dla `comments` (`{entryId}_{commentId}`) wyodrębnia `entryId`, ustala `boardId` przez `resolveEntryBoardId(entryId)` (z załadowanych `entries` lub awaryjnie `homemix.data.get('comments', event.key, 'household')`) i wywołuje `markNew(entryId)` wyłącznie gdy `boardId && canViewBoard(boardId)`.
  - Udostępnia `notifyBoardChange({ boardId, boardName, actorLabel, singleBody })` z debounce 2,5 s per `boardId` i tagiem `devboard-${boardId}`:
    * Zlicza zdarzenia w otwartym oknie 2,5 s per `boardId`: dla 1 zdarzenia wysyła `body = singleBody`, a dla `count > 1` wysyła zbiorczy komunikat `${actorLabel}: ${count} zmian na tablicy`.
    * Dla zdarzeń asystenta (`activity.isAssistant`) wyznacza `actorLabel = !activity.by || activity.by === FALLBACK_AUTHOR ? 'JARVIS' : 'JARVIS (' + activity.by + ')'`, a pojedyncze treści mają postać `"${actorLabel} dodał: ${activity.title}"` / `"${actorLabel} skomentował: ${activity.title}"` (oraz na koncie osobistym `"${actorLabel} przeniósł: ${activity.title}"`), unikając podwójnego `"JARVIS (JARVIS · w Twoim imieniu)"` przy `FALLBACK_AUTHOR`.
    * Na koncie (`!isHousehold()`): wysyła `homemix.push({ title: boardName, body, tag })` tylko dla `activity.isAssistant && pushEnabled()`.
    * W domu (`isHousehold()`): wysyła push **wyłącznie** gdy zmiana pochodzi od bieżącej osoby (`actorId === meId()`, z UI lub z jej JARVIS-a dla `entry_created` i `comment_added`). W momencie flushu pobiera świeże `recipients = getRecipients(boardId)`; gdy `recipients.length === 0`, pomija wywołanie. Przy błędzie `err?.code === 'homemix.not_a_recipient'` wywołuje `await reloadMembers()`, przelicza `nextRecipients = getRecipients(boardId)` i jeśli `nextRecipients.length > 0`, ponawia `homemix.push` dokładnie raz. Błędy `429` (limit `NotifyLimit` 30 push/h na instalację) są cicho ignorowane.

#### [MODIFY] [useDevBoard.ts](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/composables/useDevBoard.ts)
* W `useDevData()`:
  - Oprócz bramki `<template v-if="ready">` w [App.vue](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/App.vue), zastąpić bezpośrednie wywołania `useCollection(name, boardScope)` reaktywnym helperem `useScopedCollection<T>(name, resolveScope)`, który czeka na `await useHomeMix().loaded` przed ustaleniem docelowego `scope` (`'household' | 'user'`, albo `null` dla kolekcji nieaktywnej na koncie osobistym), wykonuje pierwszy odczyt `homemix.data.list(name, scope)` i filtruje `homemix.on('data.changed')` po rozwiązanym `scope` — dzięki czemu wywołanie `useDevData()` przed rozwiązaniem `context.value` nigdy nie podepnie instalacji domowej na stałe pod `'user'`.
  - Wyznaczać reaktywnie `isHousehold = computed(() => context.value?.installation.target === 'Household')`, `boardScope = computed(() => (isHousehold.value ? 'household' : 'user'))`, `me = computed(() => context.value?.user)` oraz `myHouseholdRole` łączące `context.value?.household?.myRole ?? null` z nasłuchem `homemix.on('permissions.changed')` (gdy zdarzenie niesie `role: null` dla `MemberLeft`, wymusza `myHouseholdRole = null`, czyści `liveMembers` i odbiera `canView` na wszystkich tablicach domu).
  - Otwierać `useScopedCollection` dla `boards`, `entries`, `comments`, `activities`, `link_cache` ze `() => boardScope.value`, `settings` zawsze ze `() => 'user'`, a `householdSettings` ze `() => (isHousehold.value ? 'household' : null)` (dla `null` od razu ustawia `loading = false` bez żądania sieciowego).
  - Zabezpieczyć samą funkcję `reloadMembers()` twardym strażnikiem na wejściu (`if (!isHousehold.value || !myHouseholdRole.value || myHouseholdRole.value === 'Guest') { liveMembers.value = null; membersError.value = null; membersLoading.value = false; return }`), a w `watch([isHousehold, myHouseholdRole], { immediate: true })` wywoływać `void reloadMembers()`, dzięki czemu ani start aplikacji, ani otwarcie zakładki członków nigdy nie wywoła `homemix.members()` u `Guest` lub po utracie członkostwa.
  - Wliczać `!ready.value`, `(isHousehold.value && householdSettings.loading.value)` oraz `membersLoading.value` do wspólnego `loading`, a błędy kolekcji udostępniać w `collectionsError` z akcją `retryCollections()`.
  - Udostępniać `accessOf(board)`, `visibleBoards` (`canView`), `myBoards` (`isMember`), `otherAdminBoards` (`managedAsAdmin`) oraz wspólną funkcję wyboru domyślnej aktywnej tablicy (`selectedWidgetBoardId` z `canView` → `householdWidget.defaultBoardId` z `canView` → pierwsza `isMember` → pierwsza `canView`).
* W `createDevBoard()`:
  - Ograniczyć `board`, `activeBoards`, `archivedBoards` do `visibleBoards`, używając wspólnego domyślnego wyboru tablicy, gdy w URL nie podano `#/?board=<id>`.
  - Rozróżnić dwa stany braku dostępu: (1) wejście z `#/?board=<id>` wskazującego istniejącą tablicę bez `canView` ustawia `inaccessibleBoardId` (widok pokazuje „Brak dostępu do tej tablicy” bez cichego podmienia tablicy); (2) utrata `canView` na aktualnie otwartej tablicy w trakcie sesji (`data.changed` / `permissions.changed`) pokazuje toast `"Utracono dostęp do tablicy"` i wywołuje `selectBoard(null)`.
  - Przy każdej zmianie `boardId` zerować `filters.column = ''`, `filters.tags = []` i `filters.author = ''`.
  - Dodać `boardAccess`, `canModifyComment(c)`, `canCreateBoard` (`!isHousehold.value || (!!myHouseholdRole.value && myHouseholdRole.value !== 'Guest')`), `boardAuthors` oraz filtr `filters.author`.
  - Dodać `limitWarning`: prawda, gdy `entries.items.value.length >= 800 || comments.items.value.length >= 800 || approxStorageBytes >= 8 * 1024 * 1024`.
  - W `save`/`del`: używać `'user'` dla `settings`, a `boardScope.value` dla pozostałych kolekcji (z osobnym helperem `saveHouseholdWidget` dla `settings/widget` w `household`).
  - Dla `myHouseholdRole.value === 'Guest'` w `refreshBoardLinks`: zapisywać odświeżone wpisy w lokalnym `sessionLinkCache = ref<Record<string, LinkCacheDoc>>({})` bez wywoływania `homemix.data.put` do `storage.household`; scalać `linkCache.items.value` i `sessionLinkCache.value` w `cacheDocs` (wybierając nowsze `checkedAt` dla tego samego klucza), przekazywać `cacheDocs.value` zarówno do `core.overlayLinks` w `linksOf`, jak i do `new Map(cacheDocs.value.map(d => [d.key, d.value]))` w `refreshBoardLinks`, oraz eksportować `cacheDocs` z `createDevBoard()`; dla `Member+` zapisywać do `link_cache` w `boardScope.value` i przycinać kolekcję `link_cache` (>800 → 500 najstarszych po `checkedAt`).
  - Przekazać do `watchLive` callbacki `getRecipients(boardId)` i `reloadMembers` (dla automatycznego ponowienia pusha po `homemix.not_a_recipient`), `canViewBoard(boardId)` oraz `resolveEntryBoardId(entryId)`; rozszerzyć `createBoard` (w domu ustawia `ownerId` i `members`), `addEntry` (`authorId`, `authorName`, planowanie pusha `"<Imię> dodał(a): <tytuł>"`), `moveEntry` (`by`, `byUserId`), `addComment` (`authorId`, `authorName`, planowanie pusha `"<Imię> skomentował(a): <tytuł>"`), `editComment`/`deleteComment` (strażnik `canModifyComment`).
  - Dodać operacje zarządcy tablicy (`canManage`): `addBoardMember(userId, role)`, `setBoardMemberRole(userId, role)` (wymusza `'viewer'` dla `Guest`), `removeBoardMember(userId)` (odrzuca próbę usunięcia aktywnego `board.ownerId`), `transferBoardOwnership(newOwnerId)` (odrzuca `newOwnerId === board.ownerId` oraz osoby spoza `Member+` w `liveMembers`; poprzedniego aktywnego właściciela pozostawia w `board.members` z `role: 'editor'`, a dla `newOwnerId` **zawsze wykonuje upsert** `{ userId: newOwnerId, role: 'editor', name, avatarUrl, addedAt }` w `board.members` — zarówno przy awansie aktywnego członka mającego wcześniej `'viewer'`, jak i przy wyborze z pełnego `liveMembers` dla `ownerDeparted` — i ustawia `ownerId = newOwnerId` jednym atomowym zapisem `boards/{id}` z `version`).

#### [MODIFY] Komponenty widoku tablicy, ustawień i widżetu w `src/features/`
* [App.vue](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/App.vue): zachować bramkę `<template v-if="ready">` przed montowaniem [DevBoardWidget.vue](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/features/widget/DevBoardWidget.vue) i [DevBoardPage.vue](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/features/board/DevBoardPage.vue).
* [Modal.vue](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/features/board/Modal.vue):
  - Dodać focus-trap (`Tab` / `Shift+Tab` wewnątrz `.panel`), ustawienie początkowego fokusu po otwarciu i przywrócenie fokusu do elementu wywołującego po zamknięciu.
* [DevBoardPage.vue](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/features/board/DevBoardPage.vue):
  - W `<select>` tablicy w domu dodać `<optgroup label="Moje tablice">` oraz (dla `Admin`/`Owner`, gdy niepuste) `<optgroup label="Inne tablice domu">`.
  - Na pasku tablicy (`flex-wrap: wrap`): plakietka roli (`właściciel` / `edytor` / `czytelnik` / `admin domu`), przycisk **„Członkowie”** (w domu dla każdego z `canView`, otwiera `BoardSettingsModal` na zakładce `Członkowie`), przycisk **„Ustawienia tablicy”** tylko gdy `canManage`, przycisk **„Nowa tablica”** tylko gdy `canCreateBoard`. Na `<768px` zwinąć drugorzędne akcje paska (`Członkowie`, `Ustawienia tablicy`, `Eksport`, `Odśwież stan`, `⚙ Ustawienia`) do menu `⋯`.
  - Dodać baner błędu `role="alert"` z przyciskiem **„Ponów”** przy `b.collectionsError.value` oraz baner `hm-badge warn` przy `b.limitWarning.value`.
  - Dla `b.inaccessibleBoardId.value` (wejście z `#/?board=<id>` bez `canView`) renderować `HmEmpty` z tekstem **„Brak dostępu do tej tablicy”**; w pozostałych pustych stanach komunikaty z sekcji 2.4 specyfikacji, a dla `!b.canCreateBoard.value` (`Guest`) pominąć slot przycisku CTA w `HmEmpty`.
  - W wierszu filtrów w domu: `<select v-model="b.filters.author" aria-label="Autor">`.
  - Na mobilnym `.hm-tabs` ustawić `overflow-x: auto; flex-wrap: nowrap`, powiązać przyciski `role="tab"` przez `aria-controls` z kontenerem `role="tabpanel"`, a przy spadku `b.boardAccess.value.canEdit` do `false` zamknąć otwarty [MoveEntryDialog.vue](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/features/board/MoveEntryDialog.vue) (`moving = null`).
* [BoardListModal.vue](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/features/board/BoardListModal.vue):
  - W domu podział na sekcję **„Moje tablice”** (z plakietką roli) oraz **„Inne tablice domu”** (dla `Admin`/`Owner`, z plakietką `Zarządzasz jako admin domu` i ostrzeżeniem `Brak właściciela` przy `ownerDeparted`).
  - Na każdej karcie aktywnej tablicy z `canView` dodać osobisty przycisk/przełącznik **„Pokaż w moim widżecie”** / plakietkę **„W widżecie”** (`selectedWidgetBoardId` w `storage.user`), aby także `editor` i `viewer` mogli wybrać tablicę widżetu.
  - Ukrycie formularza i przycisku „Nowa tablica” dla `Guest`; w formularzu tworzenia tablicy w domu stała informacja o prywatności miękkiej z 2.9.
* [BoardSettingsModal.vue](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/features/board/BoardSettingsModal.vue) oraz **[NEW]** [BoardMembersPanel.vue](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/features/board/BoardMembersPanel.vue):
  - Zakładki z `role="tablist"`, przyciskami `role="tab"` (`:aria-selected`) i panelem `role="tabpanel"`: `Ustawienia` (widoczna tylko gdy `canManage`) oraz `Członkowie` (w domu widoczna dla każdego z `canView`; otwierana domyślnie z przycisku „Członkowie”). Gdy `canManage` spadnie do `false` podczas otwartego modala: w domu przełączyć aktywną zakładkę na `Członkowie`, a na koncie lub przy `!canView` zamknąć modal.
  - W `BoardSettingsModal.vue`: synchronizować lokalne `ref`-y (`name`, `description`, `repo`) z `board.value` przy zmianach `data.changed` / `409`, o ile formularz nie jest `dirty`; dodać `:aria-pressed="tagColor === c"` na próbnikach kolorów `TAG_PALETTE`; zastąpić `window.alert` walidacją inline; dla `canManage` w domu dodać przycisk ustawienia domyślnej tablicy widżetu domu (`settings/widget`) obok osobistego „Pokaż w moim widżecie”.
  - W `BoardMembersPanel.vue`: przy montowaniu wywoływać bezpieczne `b.reloadMembers()` (będące no-opem dla `Guest`); wyświetlać notatkę o prywatności z 2.9, baner `role="alert"` z przyciskiem **„Ponów”** przy `b.membersError.value`, listę aktywnych członków (`flex-wrap: wrap` na wierszach) z awatarem (`avatarUrl` lub inicjały `initialsOf(name)`), imieniem i plakietką roli; dla `canManage` formularz dodania domownika z `liveMembers` (dla `Guest` zablokowana rola `Czytelnik`), zmiana roli, usunięcie (**ukryte/zablokowane dla aktywnego `board.ownerId`**) oraz sekcja „Przekaż tablicę” z kandydatami `Member+` **z wykluczeniem `board.ownerId`** (spośród aktywnych członków tablicy albo pełnego `liveMembers` przy `ownerDeparted`); potwierdzenia inline dla usunięcia i przekazania opakować w `aria-live="polite"`.
* [ExportDialog.vue](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/features/board/ExportDialog.vue): przekazywać `b.cacheDocs.value` zamiast surowego `b.linkCache.items.value` do `renderMarkdown`, aby eksport Markdown u Gościa uwzględniał również stany linków odświeżone w `sessionLinkCache`.
* [ColumnView.vue](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/features/board/ColumnView.vue): ukryć szybkie pole dodawania i wyłączyć obsługę `@dragover`/`@drop`, gdy `!b.boardAccess.value.canEdit`.
* [EntryCard.vue](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/features/board/EntryCard.vue): ustawić `:draggable="b.boardAccess.value.canEdit"` oraz styl `cursor: pointer` gdy `!canEdit` (`cursor: grab` tylko dla `canEdit`); wyjąć przycisk `⇄` z wnętrza klikalnego/fokusowalnego elementu otwierającego kartę (brak zagnieżdżonych kontrolek interaktywnych), ukryć `⇄` i skrót `m` dla czytelnika, w domu wyświetlać autora wpisu (`entry.authorName`), zaktualizować `title`/`aria-label` kropki `.dot` na `"Nowa zmiana"`.
* [EntryDrawer.vue](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/features/board/EntryDrawer.vue):
  - Synchronizować lokalne `ref`-y (`title`, `description`, `links`) z `props.entry` po `data.changed` / `409`, gdy formularz wpisu nie jest `dirty`.
  - W `watch(() => b.boardAccess.value.canEdit)`: gdy spadnie do `false`, zresetować stan edycji komentarza (`editing = null`, `editText = ''`).
  - Dla `!b.boardAccess.value.canEdit`: tryb podglądu (tytuł jako tekst, opis przez `renderSafe`, chipy tagów `disabled`, lista linków bez edycji i bez zapisu/usuwania wpisu, brak formularza nowego komentarza).
  - Pokazywać autora wpisu (`Autor: <authorName>`) pod tytułem w domu.
  - Przyciski `Popraw` i `Usuń` przy komentarzu renderować wyłącznie gdy `b.canModifyComment(c)`. Zastąpić `window.confirm` potwierdzeniem inline z `aria-live="polite"`.
* [SettingsModal.vue](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/features/board/SettingsModal.vue): doprecyzować opisy w domu — ustawienia i token GitHuba są prywatne dla bieżącej osoby (`storage.user`); w instalacji domowej (`isHousehold`) ukryć martwy przełącznik `pushNotifications`, zostawiając czytelny opis wyciszania powiadomień dodatku/domu w ustawieniach HomeApps (zgodnie z Q1a) oraz informację o wspólnym limicie instalacji 30 powiadomień push na godzinę; na koncie osobistym zachować przełącznik bez zmian.
* [DevBoardWidget.vue](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/features/widget/DevBoardWidget.vue):
  - Odczytać `{ size, isWall } = useWidget()` i ustawić `:clickable="Boolean(board) && !isWall"` na `HmWidget` (korzystając ze wspólnego `loading` obejmującego `!ready`, `householdSettings.loading` i `membersLoading`). Dla `isWall.value` zwrócić `HmEmpty` (*„Tablice dev nie są wyświetlane na tablecie ściennym.”*).
  - Wybór tablicy oprzeć na regule z 2.5 pkt 5: jeśli `selectedWidgetBoardId` wskazuje istniejącą aktywną tablicę bez `canView`, albo w domu istnieją aktywne tablice przy `visibleActiveBoards.length === 0`, wyświetlić nagłówek `"Tablica dev"` i `HmEmpty` **„Brak dostępu do tej tablicy”**; niedostępne `householdWidget.defaultBoardId` pominąć i przejść do pierwszej aktywnej tablicy `isMember` (potem `canView`), a przy braku jakichkolwiek aktywnych tablic pokazać **„Brak tablic”**.

#### [MODIFY] Testy jednostkowe i integracyjne skryptów w `tests/`
* [ctx.ts](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/tests/ctx.ts): rozbudować `makeCtx` o dwie partycje `store.user` i `store.household` (z kompatybilnym domyślnym seedem dla `'user'`), konfigurowalne `ctx.context()` (`target: 'User' | 'Household'`, `user`, `household: { id, name, myRole }`), `ctx.members()` (rzucające lub zwracające `[]` dla `Guest`), licznik limitu 100 wywołań `ctx` oraz rzucanie błędu z `{ code: 'homemix.conflict' }` przy niezgodnym `version`.
* [lib.test.ts](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/tests/lib.test.ts): testy `resolveBoardAccess` (konto osobiste, właściciel, edytor, czytelnik, `Admin`/`Owner` spoza tablicy, `Guest` w tym po degradacji z `Member`, były domownik, tablica po odejściu właściciela), `canModifyComment`, deterministycznego `byOrder` oraz `renderMarkdown` z polem `Autor:`.
* [tools.test.ts](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/tests/tools.test.ts): testy wszystkich 20 narzędzi w instalacji `Household` (izolacja cudzych tablic w `boards`, `board`, `entry`, `search`, `activity`, `export`, `overview` — w tym brak wycieku nazw niewidocznych tablic w `candidates` dla `overview` z `args.board` oraz w `findBoard`; odmowy `forbidden` dla `Guest`, `viewer` i `editor`; zakaz edycji/usuwania cudzego komentarza przez edytora i zgoda dla zarządcy; podpisy wielu JARVIS-ów `JARVIS · w imieniu Ania` vs `JARVIS · w imieniu Bartek`; regresja instalacji `User` 1.0).
* [services.test.ts](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/tests/services.test.ts): testy `watchLive` (wysyłka `push({ userIds })` tylko z karty autora zmiany, odfiltrowanie autora i byłych domowników, brak wywołania `push` przy `recipients: []`, jednorazowe ponowienie po `homemix.not_a_recipient` z `reloadMembers()` i przeliczeniem `recipients`, formatowanie `FALLBACK_AUTHOR` bez `"JARVIS (JARVIS · w Twoim imieniu)"`, rozparsowanie kluczy `{boardId}_{entryId}` dla `entries` i `{entryId}_{commentId}` dla `comments` z bramką `canView`, koalescencja w oknie 2,5 s, wyciszenie `429`), testy `useDevBoard` / logiki domowej (oczekiwanie `useScopedCollection` na `loaded` przed wyborem `'household'`, blokada `reloadMembers()` dla `Guest`, scalenie `sessionLinkCache` w `cacheDocs`, awans `'viewer' → 'editor'` i wykluczenie `ownerId` w `transferBoardOwnership`) oraz testy `refreshLinks` (ochrona prywatnego PR przed nadpisaniem `404` bez tokenu).

---

### 2.6 Developer Implementation Blueprint (`../HomeApps.DevBoard`)

#### [MODIFY] [homemix.json](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/public/homemix.json)
* Podnieść `"version"` do `"1.1.0"`.
* Zmienić `"targets"` z `["User"]` na `["Household", "User"]`.
* W `"widgets"[0]` zmienić `"places"` z `["Account"]` na `["Household", "Account"]` (bez `"Wall"`).
* W `"capabilities"` dodać `"household.members"`: `["storage.household", "storage.user", "household.members", "notify"]`.
* Zaktualizować `"description"` dodatku oraz opisy narzędzi `boards`, `overview`, `activity`, `search` (wskazówka o parametrze `household`: nazwa domu lub `"my account"` przy instalacji w obu miejscach). Liczba narzędzi pozostaje równa **20**.

#### [MODIFY] [lib.js](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/tools-src/lib.js)
* Zastąpić stałe `SCOPE = 'user'` funkcjami kontekstowymi przyjmującymi `scope` (`'household' | 'user'`):
  - `openToolEnv(ctx)`: pobiera `info = await ctx.context()`, wylicza `isHousehold = info.installation.target === 'Household'`, `boardScope = isHousehold ? 'household' : 'user'`, `myHouseholdRole = info.household?.myRole ?? null`, `me = info.user`, `place = isHousehold ? `dom ${info.household.name}` : 'moje konto'`, a dla `isHousehold && myHouseholdRole !== 'Guest'` pobiera `liveMembers = await ctx.members()`.
  - `resolveBoardAccess(board, meId, myHouseholdRole, liveMembers, isHousehold)` oraz `effectiveMembers(board, liveMembers)` i `pruneDepartedMembers(board, liveMembers)`.
  - `canModifyComment(comment, access, meId, isHousehold)`.
  - `resolvePersonName(settings, ctxUser, isHousehold)` oraz `assistantActorLabel(personName)` (`personName === FALLBACK_AUTHOR ? FALLBACK_AUTHOR : 'JARVIS · w imieniu ' + personName`).
  - `initialsOf(name)`: 1–2 wielkie litery inicjałów dla awatara członka.
  - `listIn(ctx, collection, scope)`, `getIn`, `putIn` (przechwytuje błąd z `code === 'homemix.conflict'` i zwraca `{ error: 'conflict', message: 'Wpis zmienił się w międzyczasie.' }`), `removeIn`.
  - Zaktualizować `findBoard(env, ref)`: filtruje `boards` z `env.boardScope` przez `resolveBoardAccess(...).canView`; przy `ambiguous` lub `not_found` dołącza `place: env.place` i kandydatów wyłącznie z widocznych tablic.
  - Zaktualizować `byOrder`: `(a, b) => a.order - b.order || String(b.updatedAt ?? '').localeCompare(String(a.updatedAt ?? '')) || String(a.id).localeCompare(String(b.id))`.
  - Zaktualizować `createBoardDoc(input, now, owner)`: gdy podano `owner` (w domu), ustawia `ownerId: owner.id` i `members: [{ userId: owner.id, role: 'editor', name: owner.name, avatarUrl: owner.avatarUrl ?? null, addedAt: now }]`.
  - Zaktualizować `createEntryDoc`, `createCommentDoc`, `createActivityDoc` o pola `authorId` / `actorId` / `authorName` / `createdByAssistant`.
  - Zaktualizować `renderMarkdown`: dopisuje `Autor: ${e.authorName}` pod tytułem wpisu, gdy pole istnieje.
  - Dodać komunikaty odmowy: `FORBIDDEN_BOARD = { error: 'forbidden', message: 'Brak uprawnień do tej tablicy.' }`, `FORBIDDEN_GUEST_CREATE = { error: 'forbidden', message: 'Goście nie zakładają tablic.' }`.

#### [MODIFY] Skrypty narzędzi w `tools-src/*.js`
Wszystkie 20 skryptów przechodzi na `const env = await openToolEnv(ctx)` z [lib.js](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/tools-src/lib.js), operuje na `env.boardScope` (`'household' | 'user'`), czyta ustawienia wyłącznie ze `scope: 'user'` (`settingsOf(ctx)`) i egzekwuje `resolveBoardAccess`:
* **Narzędzia odczytu (`readOnly: true`):**
  - [boards.js](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/tools-src/boards.js): filtruje tablice po `access.canView`, dopisuje `place: env.place`, `target: env.isHousehold ? 'household' : 'user'`, `role: access.effectiveRole`, `managedAsAdmin: !!access.managedAsAdmin`.
  - [board.js](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/tools-src/board.js): korzysta z `findBoard(env, args.board)` (niewidoczne tablice dają `not_found`), zwraca `place`, `role`, `ownerName`, `members` (aktywni członkowie z rolą i flagą `isOwner`) oraz `author: e.authorName ?? null` w skrótach wpisów.
  - [entry.js](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/tools-src/entry.js): wymaga `canView`; zwraca `place`, `role`, `author: entry.authorName ?? null`, historię z `by` oraz do 5 linków nałożonych ze wspólnego `link_cache` w `env.boardScope`.
  - [search.js](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/tools-src/search.js): buduje zbiór `visibleBoards` (`canView === true`) i przeszukuje wyłącznie wpisy oraz komentarze tych tablic; zwraca `place` i `author`.
  - [activity.js](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/tools-src/activity.js): ogranicza dziennik `activities` w `env.boardScope` do `visibleBoardIds` (lub wskazanej tablicy z `canView`); dołącza `boardName`, `place`, `boardRole`.
  - [export.js](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/tools-src/export.js): wymaga `canView` (dostępny też dla `viewer`); czyta `entries`, `comments` i `link_cache` z `env.boardScope`, nigdy nie czyta `settings`.
  - [overview.js](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/tools-src/overview.js): filtruje aktywne tablice po `canView`, zwraca `place`, `target`, `role`, `draft`, `newFromAssistant`.
* **Narzędzia zapisu (`readOnly: false`):**
  - [board_save.js](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/tools-src/board_save.js): przy tworzeniu (`!args.board`) blokuje rolę `Guest` (`FORBIDDEN_GUEST_CREATE`) i w domu inicjuje `ownerId = env.me.id` oraz jednoosobową listę `members`; przy edycji wymaga `access.canManage` (`FORBIDDEN_BOARD`), zachowuje `ownerId` i `pruneDepartedMembers(board, env.liveMembers)`.
  - [board_delete.js](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/tools-src/board_delete.js), [column_save.js](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/tools-src/column_save.js), [column_delete.js](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/tools-src/column_delete.js), [tag_save.js](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/tools-src/tag_save.js), [tag_delete.js](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/tools-src/tag_delete.js): wymagają `access.canManage`, inaczej zwracają `FORBIDDEN_BOARD` bez zapisu; `board_delete` usuwa w transzach `WRITE_BUDGET` także powiązane `activities` tablicy; `column_delete` podpisuje historię przeniesień przez `assistantActorLabel(personName)`.
  - [entry_add.js](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/tools-src/entry_add.js), [entry_update.js](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/tools-src/entry_update.js), [entry_move.js](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/tools-src/entry_move.js), [entry_delete.js](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/tools-src/entry_delete.js): wymagają `access.canEdit` (`FORBIDDEN_BOARD`); `entry_add` ustawia `authorId: env.me.id`, `authorName: personName`, `createdByAssistant: true`; `entry_move` zapisuje `by: assistantActorLabel(personName)` i `byUserId: env.me.id` w `history`; wpisy `activities` dostają `actorId: env.me.id`, `by: personName`, `isAssistant: true`.
  - [comment_add.js](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/tools-src/comment_add.js): wymaga `access.canEdit`, sprawdza limit `MAX_DOCS` w `env.boardScope`, zapisuje `authorId: env.me.id`, `authorName: personName`, `isAssistant: true` oraz aktywność z `actorId: env.me.id`.
  - [comment_edit.js](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/tools-src/comment_edit.js) i [comment_delete.js](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/tools-src/comment_delete.js): wymagają `canModifyComment(doc.value, found.access, env.me.id, env.isHousehold)`; dla czytelnika zwracają `FORBIDDEN_BOARD`, a dla edytora przy cudzym komentarzu `{ error: 'forbidden', message: 'Brak uprawnień do tej tablicy: edytor nie może zmieniać cudzego komentarza.' }`.
* Po edycji `tools-src/*.js` przebudować `public/tools/*.js` skryptem [build-tools.mjs](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/scripts/build-tools.mjs) (`npm run tools`).

#### [MODIFY] [types.ts](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/types.ts)
* Dodać typy `BoardMemberRole`, `EffectiveRole`, `BoardMember`, `BoardAccess`, `HouseholdWidgetDoc`, rozszerzyć `BoardDoc`, `HistoryItem`, `EntryDoc`, `CommentDoc`, `ActivityDoc` zgodnie z sekcją 2.2 oraz dodać `author: string` do `Filters`.

#### [MODIFY] [github.ts](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/services/github.ts)
* W `refreshLinks`: jeśli `!input.token && response.status === 404 && known?.state`, pominąć nadpisanie wpisu statusem `niedostępny` (chroni stan prywatnego PR odświeżony wcześniej tokenem innego członka tablicy).

#### [NEW] [liveWatch.ts](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/services/liveWatch.ts) i [DELETE] [assistantWatch.ts](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/services/assistantWatch.ts)
* Zastąpić `watchAssistant` funkcją `watchLive(deps)` obsługującą oba tryby (`boardScope: 'household' | 'user'`):
  - Nasłuchuje `homemix.on('data.changed')` w `boardScope`.
  - Dla `activities`: pobiera dokument z `boardScope`; ignoruje tablice spoza `canView`. Zapala `markNew(activity.entryId)`, gdy `activity.isAssistant` lub `(isHousehold && activity.actorId && activity.actorId !== meId)`.
  - Dla `entries` i `comments` w domu: gdy `event.by && event.by !== meId`, zapala `markNew(entryId)` także dla edycji karty przez innego domownika.
  - Udostępnia `notifyBoardChange({ boardId, boardName, actorLabel, singleBody, recipients })` z debounce 2,5 s per `boardId` i tagiem `devboard-${boardId}`:
    * Zlicza zdarzenia w otwartym oknie 2,5 s per `boardId`: dla 1 zdarzenia wysyła `body = singleBody`, a dla `count > 1` wysyła zbiorczy komunikat `${actorLabel}: ${count} zmian na tablicy`.
    * Dla zdarzeń asystenta (`activity.isAssistant`) w domu `actorLabel = 'JARVIS (' + activity.by + ')'`, a pojedyncze treści mają postać `"JARVIS (<Imię>) dodał: <tytuł>"` / `"JARVIS (<Imię>) skomentował: <tytuł>"`.
    * Na koncie (`!isHousehold`): wysyła `homemix.push({ title: boardName, body, tag })` tylko dla `activity.isAssistant && pushEnabled()`.
    * W domu (`isHousehold`): wysyła `homemix.push({ userIds: recipients, title: boardName, body, tag })` **wyłącznie** gdy zmiana pochodzi od bieżącej osoby (`actorId === meId`, z UI lub z jej JARVIS-a dla `entry_created` i `comment_added`) oraz `recipients.length > 0`. Błędy `429` są wyciszane.

#### [MODIFY] [useDevBoard.ts](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/composables/useDevBoard.ts)
* W `useDevData()`:
  - Wyznaczać `isHousehold = context.value?.installation.target === 'Household'`, `boardScope = isHousehold ? 'household' : 'user'`, `me = context.value?.user` oraz reaktywne `myHouseholdRole` łączące `context.value?.household?.myRole ?? null` z nasłuchem `homemix.on('permissions.changed')` (gdy zdarzenie niesie `role: null` dla `MemberLeft`, wymusza `myHouseholdRole = null`, czyści `liveMembers` i odbiera `canView` na wszystkich tablicach domu).
  - Otwierać `useCollection` dla `boards`, `entries`, `comments`, `activities`, `link_cache` ze `scope: boardScope`, `settings` zawsze ze `scope: 'user'`, a w domu dodatkowo `householdSettings = useCollection<HouseholdWidgetDoc>('settings', 'household')`.
  - W `watch(myHouseholdRole, { immediate: true })`: dla `Guest` lub `null` zerować `liveMembers.value = null` i `membersError.value = null`; dla `Member+` w domu pobierać `homemix.members()` z obsługą `membersLoading` i `membersError` + metodą `reloadMembers()` (wywoływaną też przy otwarciu zakładki członków).
  - Wliczać `(isHousehold && householdSettings.loading.value)` oraz `membersLoading.value` do wspólnego `loading`, a błędy kolekcji udostępniać w `collectionsError` z akcją `retryCollections()`.
  - Udostępniać `accessOf(board)`, `visibleBoards` (`canView`), `myBoards` (`isMember`), `otherAdminBoards` (`managedAsAdmin`) oraz wspólną funkcję wyboru domyślnej aktywnej tablicy (`selectedWidgetBoardId` z `canView` → `householdWidget.defaultBoardId` z `canView` → pierwsza `isMember` → pierwsza `canView`).
* W `createDevBoard()`:
  - Ograniczyć `board`, `activeBoards`, `archivedBoards` do `visibleBoards`, używając wspólnego domyślnego wyboru tablicy, gdy w URL nie podano `#/?board=<id>`.
  - Rozróżnić dwa stany braku dostępu: (1) wejście z `#/?board=<id>` wskazującego istniejącą tablicę bez `canView` ustawia `inaccessibleBoardId` (widok pokazuje „Brak dostępu do tej tablicy” bez cichego podmienia tablicy); (2) utrata `canView` na aktualnie otwartej tablicy w trakcie sesji (`data.changed` / `permissions.changed`) pokazuje toast `"Utracono dostęp do tablicy"` i wywołuje `selectBoard(null)`.
  - Przy każdej zmianie `boardId` zerować `filters.column = ''`, `filters.tags = []` i `filters.author = ''`.
  - Dodać `boardAccess`, `canModifyComment(c)`, `canCreateBoard` (`!isHousehold || (!!myHouseholdRole && myHouseholdRole !== 'Guest')`), `boardAuthors` oraz filtr `filters.author`.
  - Dodać `limitWarning`: prawda, gdy `entries.items.value.length >= 800 || comments.items.value.length >= 800 || approxStorageBytes >= 8 * 1024 * 1024`.
  - W `save`/`del`: używać `'user'` dla `settings`, a `boardScope` dla pozostałych kolekcji (z osobnym helperem `saveHouseholdWidget` dla `settings/widget` w `household`).
  - Dla `myHouseholdRole === 'Guest'` w `refreshBoardLinks`: trzymać odświeżone wpisy `link_cache` w lokalnym `sessionLinkCache = ref<Map<string, LinkCacheDoc>>()` bez wywoływania `homemix.data.put` do `storage.household`; dla `Member+` zapisywać do `link_cache` w `boardScope` i przycinać kolekcję `link_cache` (>800 → 500 najstarszych po `checkedAt`).
  - Rozszerzyć `createBoard` (w domu ustawia `ownerId` i `members`), `addEntry` (`authorId`, `authorName`, planowanie pusha `"<Imię> dodał(a): <tytuł>"`), `moveEntry` (`by`, `byUserId`), `addComment` (`authorId`, `authorName`, planowanie pusha `"<Imię> skomentował(a): <tytuł>"`), `editComment`/`deleteComment` (strażnik `canModifyComment`).
  - Dodać operacje zarządcy tablicy (`canManage`): `addBoardMember(userId, role)`, `setBoardMemberRole(userId, role)` (wymusza `'viewer'` dla `Guest`), `removeBoardMember(userId)` (odrzuca próbę usunięcia aktywnego `board.ownerId`), `transferBoardOwnership(newOwnerId)` (poprzedni aktywny właściciel zostaje w `members` jako `'editor'`, nowy `Member+` z `board.members` — a przy `ownerDeparted` z pełnego `liveMembers` z upsertem rekordu `'editor'` do `board.members` — staje się `ownerId`; wszystko jednym zapisem `boards/{id}` z `version`).

#### [MODIFY] Komponenty widoku tablicy, ustawień i widżetu w `src/features/`
* [Modal.vue](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/features/board/Modal.vue):
  - Dodać focus-trap (`Tab` / `Shift+Tab` wewnątrz `.panel`), ustawienie początkowego fokusu po otwarciu i przywrócenie fokusu do elementu wywołującego po zamknięciu.
* [DevBoardPage.vue](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/features/board/DevBoardPage.vue):
  - W `<select>` tablicy w domu dodać `<optgroup label="Moje tablice">` oraz (dla `Admin`/`Owner`, gdy niepuste) `<optgroup label="Inne tablice domu">`.
  - Na pasku tablicy (`flex-wrap: wrap`): plakietka roli (`właściciel` / `edytor` / `czytelnik` / `admin domu`), przycisk **„Członkowie”** (w domu dla każdego z `canView`, otwiera `BoardSettingsModal` na zakładce `Członkowie`), przycisk **„Ustawienia tablicy”** tylko gdy `canManage`, przycisk **„Nowa tablica”** tylko gdy `canCreateBoard`. Na `<768px` zwinąć drugorzędne akcje paska (`Członkowie`, `Ustawienia tablicy`, `Eksport`, `Odśwież stan`, `⚙ Ustawienia`) do menu `⋯`.
  - Dodać baner błędu `role="alert"` z przyciskiem **„Ponów”** przy `b.collectionsError.value` oraz baner `hm-badge warn` przy `b.limitWarning.value`.
  - Dla `b.inaccessibleBoardId.value` (wejście z `#/?board=<id>` bez `canView`) renderować `HmEmpty` z tekstem **„Brak dostępu do tej tablicy”**; w pozostałych pustych stanach komunikaty z sekcji 2.4 specyfikacji, a dla `!b.canCreateBoard.value` (`Guest`) pominąć slot przycisku CTA w `HmEmpty`.
  - W wierszu filtrów w domu: `<select v-model="b.filters.author" aria-label="Autor">`.
  - Na mobilnym `.hm-tabs` ustawić `overflow-x: auto; flex-wrap: nowrap`, powiązać przyciski `role="tab"` przez `aria-controls` z kontenerem `role="tabpanel"`, a przy spadku `b.boardAccess.value.canEdit` do `false` zamknąć otwarty [MoveEntryDialog.vue](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/features/board/MoveEntryDialog.vue) (`moving = null`).
* [BoardListModal.vue](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/features/board/BoardListModal.vue):
  - W domu podział na sekcję **„Moje tablice”** (z plakietką roli) oraz **„Inne tablice domu”** (dla `Admin`/`Owner`, z plakietką `Zarządzasz jako admin domu` i ostrzeżeniem `Brak właściciela` przy `ownerDeparted`).
  - Na każdej karcie aktywnej tablicy z `canView` dodać osobisty przycisk/przełącznik **„Pokaż w moim widżecie”** / plakietkę **„W widżecie”** (`selectedWidgetBoardId` w `storage.user`), aby także `editor` i `viewer` mogli wybrać tablicę widżetu.
  - Ukrycie formularza i przycisku „Nowa tablica” dla `Guest`; w formularzu tworzenia tablicy w domu stała informacja o prywatności miękkiej z 2.9.
* [BoardSettingsModal.vue](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/features/board/BoardSettingsModal.vue) oraz **[NEW]** [BoardMembersPanel.vue](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/features/board/BoardMembersPanel.vue):
  - Zakładki z `role="tablist"`, przyciskami `role="tab"` (`:aria-selected`) i panelem `role="tabpanel"`: `Ustawienia` (widoczna tylko gdy `canManage`) oraz `Członkowie` (w domu widoczna dla każdego z `canView`; otwierana domyślnie z przycisku „Członkowie”). Gdy `canManage` spadnie do `false` podczas otwartego modala: w domu przełączyć aktywną zakładkę na `Członkowie`, a na koncie lub przy `!canView` zamknąć modal.
  - W `BoardSettingsModal.vue`: synchronizować lokalne `ref`-y (`name`, `description`, `repo`) z `board.value` przy zmianach `data.changed` / `409`, o ile formularz nie jest `dirty`; dodać `:aria-pressed="tagColor === c"` na próbnikach kolorów `TAG_PALETTE`; zastąpić `window.alert` walidacją inline; dla `canManage` w domu dodać przycisk ustawienia domyślnej tablicy widżetu domu (`settings/widget`) obok osobistego „Pokaż w moim widżecie”.
  - W `BoardMembersPanel.vue`: notatka o prywatności z 2.9, baner `role="alert"` z przyciskiem **„Ponów”** przy `b.membersError.value`, lista aktywnych członków (`flex-wrap: wrap` na wierszach) z awatarem (`avatarUrl` lub inicjały `initialsOf(name)`), imieniem i plakietką roli; dla `canManage` formularz dodania domownika z `liveMembers` (dla `Guest` zablokowana rola `Czytelnik`), zmiana roli, usunięcie (**ukryte/zablokowane dla aktywnego `board.ownerId`**) oraz sekcja „Przekaż tablicę” (z aktywnych członków `Member+` tablicy albo pełnego `liveMembers` `Member+` przy `ownerDeparted`); potwierdzenia inline dla usunięcia i przekazania opakować w `aria-live="polite"`.
* [ColumnView.vue](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/features/board/ColumnView.vue): ukryć szybkie pole dodawania i wyłączyć obsługę `@dragover`/`@drop`, gdy `!b.boardAccess.value.canEdit`.
* [EntryCard.vue](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/features/board/EntryCard.vue): ustawić `:draggable="b.boardAccess.value.canEdit"` oraz styl `cursor: pointer` gdy `!canEdit` (`cursor: grab` tylko dla `canEdit`); wyjąć przycisk `⇄` z wnętrza klikalnego/fokusowalnego elementu otwierającego kartę (brak zagnieżdżonych kontrolek interaktywnych), ukryć `⇄` i skrót `m` dla czytelnika, w domu wyświetlać autora wpisu (`entry.authorName`), zaktualizować `title`/`aria-label` kropki `.dot` na `"Nowa zmiana"`.
* [EntryDrawer.vue](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/features/board/EntryDrawer.vue):
  - Synchronizować lokalne `ref`-y (`title`, `description`, `links`) z `props.entry` po `data.changed` / `409`, gdy formularz wpisu nie jest `dirty`.
  - W `watch(() => b.boardAccess.value.canEdit)`: gdy spadnie do `false`, zresetować stan edycji komentarza (`editing = null`, `editText = ''`).
  - Dla `!b.boardAccess.value.canEdit`: tryb podglądu (tytuł jako tekst, opis przez `renderSafe`, chipy tagów `disabled`, lista linków bez edycji i bez zapisu/usuwania wpisu, brak formularza nowego komentarza).
  - Pokazywać autora wpisu (`Autor: <authorName>`) pod tytułem w domu.
  - Przyciski `Popraw` i `Usuń` przy komentarzu renderować wyłącznie gdy `b.canModifyComment(c)`. Zastąpić `window.confirm` potwierdzeniem inline z `aria-live="polite"`.
* [SettingsModal.vue](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/features/board/SettingsModal.vue): doprecyzować opisy w domu — ustawienia i token GitHuba są prywatne dla bieżącej osoby (`storage.user`); w instalacji domowej (`isHousehold`) ukryć martwy przełącznik `pushNotifications` (zostawiając czytelny opis wyciszania powiadomień dodatku/domu w ustawieniach HomeApps zgodnie z Q1a), natomiast na koncie osobistym zachować przełącznik bez zmian.
* [DevBoardWidget.vue](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/src/features/widget/DevBoardWidget.vue):
  - Odczytać `{ size, isWall } = useWidget()` i ustawić `:clickable="Boolean(board) && !isWall"` na `HmWidget` (korzystając ze wspólnego `loading` obejmującego `householdSettings.loading` i `membersLoading`). Dla `isWall.value` zwrócić `HmEmpty` (*„Tablice dev nie są wyświetlane na tablecie ściennym.”*).
  - Wybór tablicy oprzeć na regule z 2.5 pkt 5: jeśli `selectedWidgetBoardId` wskazuje istniejącą aktywną tablicę bez `canView`, albo w domu istnieją aktywne tablice przy `visibleActiveBoards.length === 0`, wyświetlić nagłówek `"Tablica dev"` i `HmEmpty` **„Brak dostępu do tej tablicy”**; niedostępne `householdWidget.defaultBoardId` pominąć i przejść do pierwszej aktywnej tablicy `isMember` (potem `canView`), a przy braku jakichkolwiek aktywnych tablic pokazać **„Brak tablic”**.

#### [MODIFY] Testy jednostkowe i integracyjne skryptów w `tests/`
* [ctx.ts](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/tests/ctx.ts): rozbudować `makeCtx` o dwie partycje `store.user` i `store.household` (z kompatybilnym domyślnym seedem dla `'user'`), konfigurowalne `ctx.context()` (`target: 'User' | 'Household'`, `user`, `household: { id, name, myRole }`), `ctx.members()` (rzucające lub zwracające `[]` dla `Guest`), licznik limitu 100 wywołań `ctx` oraz rzucanie błędu z `{ code: 'homemix.conflict' }` przy niezgodnym `version`.
* [lib.test.ts](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/tests/lib.test.ts): testy `resolveBoardAccess` (konto osobiste, właściciel, edytor, czytelnik, `Admin`/`Owner` spoza tablicy, `Guest` w tym po degradacji z `Member`, były domownik, tablica po odejściu właściciela), `canModifyComment`, deterministycznego `byOrder` oraz `renderMarkdown` z polem `Autor:`.
* [tools.test.ts](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/tests/tools.test.ts): testy wszystkich 20 narzędzi w instalacji `Household` (izolacja cudzych tablic w `boards`, `board`, `entry`, `search`, `activity`, `export`, `overview`, `findBoard` candidates; odmowy `forbidden` dla `Guest`, `viewer` i `editor`; zakaz edycji/usuwania cudzego komentarza przez edytora i zgoda dla zarządcy; podpisy wielu JARVIS-ów `JARVIS · w imieniu Ania` vs `JARVIS · w imieniu Bartek`; regresja instalacji `User` 1.0).
* [services.test.ts](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.DevBoard/tests/services.test.ts): testy `watchLive` (wysyłka `push({ userIds })` tylko z karty autora zmiany, odfiltrowanie autora i byłych domowników, brak wywołania `push` przy `recipients: []`, koalescencja w oknie 2,5 s, wyciszenie `429`, kropka „nowe” przy zmianach domownika i asystenta) oraz testy `refreshLinks` (ochrona prywatnego PR przed nadpisaniem `404` bez tokenu).

---

## 3. Ryzyka i scenariusze testowe

### 3.1 Główne ryzyka techniczne i mitygacje
1. **Przedwczesny wybór `scope` przed załadowaniem kontekstu oraz awaria `members()` / zapisów u Gościa domu (`403`):** Synchroniczny odczyt `context.value` przed `useHomeMix().loaded` podpiąłby kolekcje domu pod `'user'`, a wywołanie `homemix.members()` lub zapis `link_cache` z konta `Guest` kończy się błędem `403` w HomeMix. *Mitygacja:* `useScopedCollection` czeka na `loaded` przed rozwiązaniem `boardScope`, `reloadMembers()` ma wewnętrzną bramkę `myHouseholdRole !== 'Guest'`, `board.members` przechowuje snapshot imion/awatarów, a Gość korzysta z `sessionLinkCache` scalanego w `cacheDocs`.
2. **Lawina powiadomień push, nieaktualne `liveMembers` (`400`) i limit instalacji (`429`):** Kilka otwartych kart mogłoby wysłać zduplikowane pushe, były domownik w pamięci otwartej karty autora wywołałby `400 homemix.not_a_recipient` (bo `permissions.changed` trafia wyłącznie do osoby opuszczającej dom), pusta tablica `userIds: []` odrzuciłaby żądanie, a cała instalacja dzieli limit `NotifyLimit = 30` push/h. *Mitygacja:* push wysyła tylko karta `actorId === me.id`, odbiorcy to `(board.members ∩ liveMembers) \ {me.id}` (przy `length === 0` brak wywołania), przy `homemix.not_a_recipient` klient wywołuje `reloadMembers()`, przelicza odbiorców i ponawia `push` raz, zmiany łączone są w oknie 2,5 s per `boardId`, a błędy `429` powyżej limitu 30/h są cicho ignorowane.
3. **Nadpisanie stanu prywatnego repozytorium GitHuba we wspólnym `link_cache`:** Domownik bez tokenu dostaje `404` dla prywatnego PR innego członka. *Mitygacja:* `refreshLinks` bez tokenu nie nadpisuje istniejącego rekordu `link_cache` posiadającego rozpoznany `state`.
4. **Wyczerpanie wspólnego limitu 1000 dokumentów w kolekcji domu:** Wszystkie tablice domu dzielą limit 1000 wpisów, 1000 komentarzy, `activities` i `link_cache`. *Mitygacja:* automatyczny pruning `activities` i `link_cache` (>800 → 500), czyszczenie kaskadowe przy `board_delete` i baner ostrzegawczy od 800 dokumentów / 8 MB.
5. **Wyścigi przy równoczesnej pracy kilku domowników:** Edycja tej samej karty lub tablicy z dwóch przeglądarek/JARVIS-ów. *Mitygacja:* optymistyczne wersjonowanie `version` (`409` → toast *„Wpis zmienił się w międzyczasie.”* + re-fetch) oraz osobne dokumenty wpisów z deterministycznym sortowaniem `byOrder`.

### 3.2 Scenariusze testowe dla testera (kryteria akceptacji)
1. **Separacja instalacji `User` i `Household` + kompatybilność 1.0 (Spec 2.1):**
   - Istniejące tablice z 1.0 na koncie (`scope: 'user'`) otwierają się bez zmian po aktualizacji do `1.1.0`; utworzenie tablicy w domu (`scope: 'household'`) nie pojawia się na koncie osobistym i odwrotnie.
   - `Member` i `Guest` nie mogą zainstalować dodatku w domu (blokada HomeMix), `Admin`/`Owner` instaluje poprawnie.
2. **Tworzenie tablicy, własność i zarządcy domu (Spec 2.2):**
   - `Member` tworzy tablicę w domu → zostaje `ownerId` i jedynym elementem `members`; `Guest` nie widzi przycisku „Nowa tablica”, a `devboard_board_save` zwraca `Goście nie zakładają tablic.`.
   - `Admin` domu niedodany do tablicy Ani widzi ją w sekcji „Inne tablice domu” z oznaczeniem `Zarządzasz jako admin domu` i może zarządzać jej kolumnami, tagami i członkami.
   - Przekazanie tablicy Bartkowi (`Member`) czyni Bartka właścicielem, a Anię pozostawia na liście jako `editor`.
3. **Izolacja widoczności i role członków (Spec 2.3, 2.4, 2.11):**
   - Domownik `Member` spoza tablicy nie widzi jej na liście tablic, w selektorze, widżecie ani w wynikach `devboard_boards`, `devboard_board` (także w `candidates` przy błędzie), `devboard_search`, `devboard_activity`, `devboard_overview`, `devboard_export`.
   - Dodanie Gościa domu pozwala wybrać wyłącznie rolę `Czytelnik`; jako czytelnik widzi wpisy, komentarze, stan linków i może eksportować Markdown, ale nie ma pola szybkiego dodawania, przeciągania kart, przycisku `⇄`, edycji wpisu ani dodawania komentarzy.
   - Edytor dodaje/edytuje/przenosi/usuwa wpisy i dodaje komentarze, ale nie widzi ustawień kolumn, tagów, członków ani usuwania tablicy; zmiana jego roli na czytelnika lub usunięcie z tablicy natychmiast odbiera dostęp w otwartej karcie (`data.changed`) i w jego narzędziach JARVIS-a, pozostawiając imię autora na wcześniejszych wpisach i komentarzach.
4. **Zmiany członkostwa i ról w samym domu (Spec 2.2, 2.3, 4):**
   - Osoba usunięta z domu znika z listy członków wszystkich tablic domu i nie trafia do `userIds` w powiadomieniach push.
   - Gdy właściciel tablicy opuści dom, tablica zostaje z oznaczeniem braku właściciela, a `Admin`/`Owner` domu może wskazać nowego właściciela (`Member+`).
   - Degradacja domownika `Member → Guest` w domu natychmiast obniża jego efektywną rolę z `editor` do `viewer` (bez błędu `403` na `members()`); degradacja `Admin → Member` odbiera wgląd w cudze tablice domu.
5. **Autorzy wpisów, komentarzy i wielu JARVIS-ów (Spec 2.5, 2.8):**
   - Wpisy i komentarze pokazują imię autora, historia wpisu pokazuje kto go przeniósł, a komentarze asystenta mają podpis `JARVIS · w imieniu Ania` / `JARVIS · w imieniu Bartek` odpowiednio do osoby wywołującej narzędzie.
   - Edytor może poprawić i usunąć własny komentarz (oraz komentarz swojego JARVIS-a, `authorId === me.id`), ale nie widzi przycisków edycji/usuwania przy komentarzu innego członka i dostaje odmowę z `devboard_comment_edit` / `devboard_comment_delete`; właściciel tablicy i `Admin`/`Owner` domu mogą usunąć/poprawić każdy komentarz na tablicy.
   - Filtr „Autor” zawęża karty do wybranego autora, a chip „z komentarzem JARVIS-a” uwzględnia komentarze JARVIS-a dowolnej osoby.
6. **Wszystkie 20 narzędzi JARVIS-a i rozróżnianie miejsca (Spec 2.8, 2.11):**
   - Próba wywołania dowolnego z 13 narzędzi modyfikujących przez JARVIS-a czytelnika oraz narzędzi strukturalnych (`board_save`, `board_delete`, `column_save`, `column_delete`, `tag_save`, `tag_delete`) przez JARVIS-a edytora zwraca `"Brak uprawnień do tej tablicy"` bez modyfikacji storage.
   - Odpowiedzi `boards`, `overview`, `activity` oraz komunikaty niejednoznaczności zawierają `place` (`"dom <nazwa>"` vs `"moje konto"`) i `role`. Żadne narzędzie nie pozwala zmienić `members`, `ownerId` ani `settings`.
7. **Token GitHuba i wspólny `link_cache` (Spec 2.6, 2.9, 2.11):**
   - Ania zapisuje prywatny token GitHuba w `SettingsModal` → Bartek (i jego narzędzia JARVIS-a oraz eksport Markdown) nie ma dostępu do tokenu Ani, ale po otwarciu tablicy przez Anię widzi odświeżony stan linku PR z datą sprawdzenia.
   - Gdy Bartek (bez tokenu) otworzy tablicę po 10 minutach i GitHub zwróci `404` dla prywatnego PR Ani, stan `merged`/`open` w `link_cache` nie zostaje zastąpiony przez `niedostępny`. Otwarcie tablicy przez Gościa nie wywołuje zapisu `PUT` do `storage.household`.
8. **Na żywo, powiadomienia push, współbieżność i limity (Spec 2.7, 4):**
   - Gdy Ania i Bartek mają otwartą tę samą tablicę i Ania (lub jej JARVIS) dodaje wpis albo komentarz, u Bartka karta pojawia się bez przeładowania z kropką „nowe”, a push (`tag: devboard-{boardId}`) wychodzi dokładnie raz wyłącznie do pozostałych aktywnych członków tablicy (nie do Ani i nie do domowników spoza tablicy).
   - Wsadowe dodanie 10 wpisów (`entry_add` z `batch_json`) wysyła dzięki debounce 1 powiadomienie push zamiast 10.
   - Równoczesna edycja tej samej karty przez Anię i Bartka zwraca u drugiej osoby toast `Wpis zmienił się w międzyczasie.` i odświeża stan; równoczesne przeciągnięcie dwóch różnych kart do tej samej kolumny zachowuje obie karty w spójnej kolejności.
   - Przekroczenie 800 wpisów lub komentarzy w instalacji domu wyświetla ostrzeżenie o zbliżaniu się do limitu 1000.
9. **Widżety w domu, tablet ścienny i informacja o prywatności (Spec 2.9, 2.10):**
   - Widżet `Small` i `Medium` na stronie domu wyświetla wybraną tablicę członkowi tej tablicy, a osobie spoza tablicy pokazuje pusty stan `Brak dostępu do tej tablicy` bez nazwy tablicy i zadań.
   - Widżet nie jest dostępny do dodania na `Wall` (`places: ["Household", "Account"]`), a przy wymuszonym `isWall === true` nie wyświetla żadnych tablic.
   - Formularz nowej tablicy w domu oraz zakładka „Członkowie” wyświetlają pełny tekst informacji o prywatności z sekcji 2.9.

---

## 4. Odrzucony i odłożony zakres

### 4.1 Odrzucone alternatywy architektoniczne
* **Osobna kolekcja `board_members` w `storage.household`:** odrzucona — uniemożliwiałaby atomowe przekazanie własności z kontrolą `version` i podwajała liczbę odczytów w budżecie 100 wywołań `ctx` skryptów Jint.
* **Zapisywanie preferencji wyciszenia pusha lub `link_cache` przez Gościa w `storage.household` (`permissions` z `minRole: "Guest"`):** odrzucone — dawałoby roli `Guest` prawo zapisu do wspólnej puli 1000 dokumentów domu i rozmywało granicę prywatności `storage.user` z sekcji 2.9.
* **Przebudowa na pełny plugin backendowy .NET (`../HomeApps.DevBoard` z własnym API i bazą SQL):** odrzucona decyzją Właściciela (zasada *HomeMix first*, miękka prywatność egzekwowana w dodatku, jeden etap bez zmian w rdzeniu).

### 4.2 Zakres odłożony / poza zakresem wersji 1.1 (zgodnie z sekcją 5 specyfikacji)
* Twarda, serwerowa kontrola dostępu ACL per dokument/tablica w `storage.household` (wymaga zmian w rdzeniu HomeMix lub migracji do osobnego pluginu).
* Automatyczne przenoszenie lub synchronizacja tablic między kontem osobistym a domem (wystarcza eksport Markdown).
* Tablice publiczne widoczne dla całego domu bez dodawania członków oraz wyświetlanie tablic dev na tablecie ściennym (`Wall`).
* Uprawnienia per kolumna lub per wpis oraz zapraszanie osób spoza domu.
* Wysyłka powiadomień push oraz odświeżanie stanu GitHuba przy zamkniętej karcie przeglądarki autora zmiany.
* Pojedyncze, łączone wywołanie narzędzia MCP agregujące dane z wielu instalacji naraz bez parametru `household` (ograniczenie `ToolCatalog` w rdzeniu HomeMix).
