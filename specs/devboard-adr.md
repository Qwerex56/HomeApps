# ADR: Tablica dev (HomeApps.DevBoard) & JARVIS Pamięć Potwierdzeń (HomeApps 2.13)

Specyfikacja: [`specs/devboard.md`](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/specs/devboard.md) · Data: 2026-11-29 · Status: `accepted`  
**Target repo:** `../HomeApps.DevBoard` (nowy dodatek HomeMix, Vue 3 + TypeScript + `@home-apps/*`, wzorzec `../HomeApps.Notes`) + modyfikacja rdzenia w `../HomeApps` dla sekcji 2.13 (JARVIS pamięta decyzję „Tak, nie pytaj więcej”: .NET 10 + Vue 3 w `/Users/adrianczubaty/Documents/RiderProjects/HomeApps`).  
**Etap:** Jeden etap, budowane i oddawane razem.

---

### Rozstrzygnięcia konfliktów i integracji notatek (Lead Architect Decisions)
1. **Konwencja nazewnicza flagi asystenta (`isAssistant` vs `isJarvis`):**
   * *Rozstrzygnięcie:* Ujednolicono na `isAssistant: boolean` we wszystkich kontraktach, modelach i testach, ponieważ taka konwencja obowiązuje w rdzeniu HomeMix i zapobiega mieszaniu pojęć przy integracji z innymi klientami MCP.
2. **Przechowywanie i cykl życia flagi „nowe” (`isNew`):**
   * *Rozstrzygnięcie:* Flaga `isNew` przechowywana jest wyłącznie w reaktywnym stanie pamięci klienta (composable), wyzwalana zdarzeniem SignalR `data.changed` i kasowana natychmiast przy otwarciu szuflady `EntryDrawer`, co eliminuje zbędne zapisy do bazy i wyklucza błędy współbieżności 409 przy samym przeglądaniu.
3. **Drag & Drop a ekrany dotykowe i dostępność (A11y):**
   * *Rozstrzygnięcie:* Przyjęto natywny HTML5 Drag & Drop bez zewnętrznych bibliotek (zasada Lean), uzupełniony o dedykowany dialog/menu akcji „Przenieś do…” na kartach dla urządzeń mobilnych oraz nawigacji klawiaturą (WCAG).
4. **Rozstrzygnięcia uwag Devil's Advocate (Punkty 1, 3, 4, 5, 6):**
   * *Narzędzie `summary` i walidacja manifestu HomeMix (Uwaga 1):* W `homemix.json` usunięto deklarację narzędzia o nazwie `summary` w sekcji `tools` (zakazana przez `ToolsReader.cs:114-116`) oraz usunięto sekcję najwyższego poziomu `"summary"` (która generowała automatyczne narzędzie `devboard_summary` przesłaniające logikę skryptu). Wprowadzono narzędzie skryptowe `overview` (`public/tools/overview.js`), zachowując limit dokładnie 20 narzędzi. Specyfikacyjne wywołanie `devboard_summary` mapuje się jednoznacznie na `devboard_overview`.
   * *Walidacja parametrów dla operacji wsadowych (Uwaga 3):* W `public/homemix.json` zniesiono wymóg `"required": true` dla pól `title` (w `entry_add`) oraz `entry` i `target_column` (w `entry_move`), ponieważ `ToolCatalog.cs:125-128` weryfikuje obecność pól wymaganych przed uruchomieniem silnika Jint, co blokowało operacje wsadowe przyjmujące wyłącznie `batch_json`. Walidację warunkową (pojedynczy wpis vs `batch_json`) przeniesiono w całości do skryptów narzędzi `entry_add.js` i `entry_move.js`.
   * *Rozpoznawanie wielowyrazowych fraz potwierdzenia głosem (Uwaga 4):* Zgodnie ze scenariuszem testowym B.3, w module głosowym JARVIS (`Consent.cs`) wprowadzono ewaluację fraz wielowyrazowych („tak, nie pytaj więcej”, „zawsze tak”, „zrób i nie pytaj”) przed wykonaniem jednosłownej analizy negacji, aby zapobiec fałszywym odrzuceniom wywoływanym przez słowo „nie”.
   * *Zapewnienie persystencji w `PreApprovedToolStore` (Uwaga 5):* Metody `AddAsync`, `RemoveAsync` oraz `ForgetAsync` w `PreApprovedToolStore` wywołują jawnie `await db.SaveChangesAsync(cancellationToken)` oraz unieważniają pamięć podręczną `IMemoryCache`, gwarantując trwałość decyzji użytkownika niezależnie od zachowania `DecideHandler`.
   * *Wskazówki promptowe w opisach narzędzi (Uwaga 6):* Do opisów narzędzi `activity` oraz `export` w `public/homemix.json` wprowadzono bezpośrednie instrukcje dla LLM/asystenta, zgodnie z wymogiem sekcji 2.10 specyfikacji.

---

## 1. Resolved Questions & Decisions Made

### 1.1 Rozstrzygnięte pytania Właściciela (Resolved Questions)

#### Pytanie 1: Nagłówki `User-Agent` i `Authorization` w serwerowym `ctx.fetch()` w HomeMix dla GitHub API
* **Pytanie:** Czy rozszerzamy serwerowe `ScriptSession.Fetch` w rdzeniu HomeMix o przekazywanie nagłówków autoryzacyjnych do GitHub API, czy zachowujemy HomeMix bez zmian?
* **Odpowiedź Właściciela:** **BEZ ZMIAN w HomeMix.** Serwerowe narzędzia `devboard_entry` i `devboard_export` serwują stan linków wyłącznie z lokalnej pamięci podręcznej `link_cache` (z datą ostatniego sprawdzenia `checkedAt`). Odświeżanie stanu linków odbywa się wyłącznie z poziomu otwartej tablicy w przeglądarce (`window.fetch` do `api.github.com` z opcjonalnym tokenem z ustawień, po czym wynik zapisywany jest do kolekcji `link_cache`).
* **Skutek architektoniczny:**
  - Usunięto `ctx.fetch` z nagłówkami autoryzacyjnymi ze wszystkich blueprintów skryptów narzędzi serwerowych.
  - Zgodnie ze specyfikacją (sekcja 2.10), asystenckie „odświeżanie stanu do 5 linków” w narzędziu `devboard_entry` jest serwowane wyłącznie w oparciu o stan zbuforowany (`link_cache`), bez wywoływania zapytań sieciowych w trakcie wywołania narzędzia MCP.
  - Wyeliminowano ryzyko błędu 403 z powodu braku `User-Agent` po stronie serwera HomeMix.

#### Pytanie 2: Powiadomienia push z poziomu skryptu narzędzia JARVIS-a
* **Pytanie:** Czy dodajemy metodę `ctx.notify.push` do serwerowego środowiska Jint w HomeMix, czy obsługujemy powiadomienia po stronie klienta?
* **Odpowiedź Właściciela:** **BEZ ZMIAN w HomeMix.** Powiadomienie push o treści `'JARVIS skomentował: <tytuł>'` (ze stałym tagiem per tablica podmieniającym poprzednie) jest wysyłane z poziomu otwartej strony tablicy w przeglądarce przy nadejściu zdarzenia `data.changed` od asystenta (`homemix.push()`), z uwzględnieniem flagi włączenia powiadomień w ustawieniach.
* **Skutek architektoniczny:**
  - Zero modyfikacji w `ScriptSession.cs` i rdzeniu HomeMix API.
  - Jawne ograniczenie architektoniczne (znany limit): powiadomienia push o akcjach asystenta są dostarczane tylko wtedy, gdy aplikacja tablicy jest otwarta w przeglądarce. Gdy aplikacja jest zamknięta, powiadomienie push nie zostanie wygenerowane (zmiany pozostają widoczne w dzienniku aktywności i kropce „nowe” po otwarciu tablicy).

#### Pytanie 3: Tożsamość właściciela konta w podpisie `"JARVIS · w imieniu <osoba>"`
* **Pytanie:** Czy modyfikujemy `ScriptBridge.ContextAsync` w HomeMix, aby wyciągać `ClaimTypes.Name` z JWT dla kont osobistych, czy stosujemy rozwiązanie na poziomie dodatku?
* **Odpowiedź Właściciela:** **BEZ ZMIAN w HomeMix.** Etykieta podpisu wykorzystuje imię/nazwisko autora pobierane z konfiguracji dodatku `settings/config` (pole `authorName`). W przypadku braku skonfigurowanej wartości (puste pole) stosowany jest fallback: `'JARVIS · w Twoim imieniu'`. Ekran ustawień dodatku zawiera pole zachęcające do podania imienia użytkownika.
* **Skutek architektoniczny:**
  - Zero modyfikacji w `ScriptBridge.cs`.
  - Skrypty `comment_add.js` i modele komentarzy czytają pole `authorName` z dokumentu `settings/config`, stosując elegancki i spójny fallback.

---

### 1.2 Decyzje architektoniczne podjęte (Decisions Made)

1. **Model architektoniczny dodatku – HomeMix vs Plugin (Spec 1, 2.1):**
   * *Decyzja:* Tablica dev powstaje jako dodatek HomeMix (`../HomeApps.DevBoard`) instalowany wyłącznie w kontekście konta osobistego (`targets: ["User"]` w `homemix.json`), nie w domu.
   * *Uzasadnienie:* Zgodnie z [homemix.md](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/docs/homemix.md#L26-L35) („HomeMix first”) i specyfikacją 1.0, notatki dewelopera są prywatne. Dodatek nie wymaga własnej bazy SQL ani procesów w tle poza wywołaniami JARVIS-a/MCP.
2. **Katalog i limit narzędzi JARVIS-a (Spec 2.10, D1):**
   * *Decyzja:* Definiujemy dokładnie 20 narzędzi typu `"action": "script"` w `public/homemix.json` wskazujących na skrypty w `public/tools/{name}.js`.
     - **7 narzędzi tylko do odczytu (`"readOnly": true`):** `boards`, `board`, `entry`, `search`, `activity`, `export`, `overview`.
     - **13 narzędzi modyfikujących (`"readOnly": false` / brak flagi):** `board_save`, `board_delete`, `column_save`, `column_delete`, `entry_add`, `entry_update`, `entry_move`, `entry_delete`, `tag_save`, `tag_delete`, `comment_add`, `comment_edit`, `comment_delete`.
   * *Uzasadnienie:* HomeMix narzuca twardy limit 20 narzędzi per dodatek ([`homemix.md:358`](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/docs/homemix.md#L358)). Nazwa narzędzia `overview` zastępuje `summary`, co jest zgodne z regułami walidacji manifestu (`ToolsReader.cs`), a specyfikacyjne narzędzie `devboard_summary` mapuje się na `devboard_overview`. Skrypty Jint zapewniają pełną kontrolę nad strukturą odpowiedzi, chunkingiem oraz kodami błędów.
3. **Flaga `Destructive` i automatyczne żądanie potwierdzenia w JARVIS (Spec 2.10, 2.13):**
   * *Decyzja:* Narzędzia modyfikujące ze statusem `readOnly: false` w [HomeMix `ToolCatalog.cs:56-58`](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/HomeMix/HomeMix.Api/Mcp/ToolCatalog.cs#L56-L58) otrzymują automatycznie `DestructiveHint = true`. W bramce JARVIS ([`McpGateway.cs:234-240`](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/Jarvis/Jarvis.Api/Gateway/McpGateway.cs#L234-L240)) wymusza to oczekiwanie na potwierdzenie (`AwaitConfirmationCommand`), chyba że narzędzie znajduje się na liście pre-aprobowanych narzędzi danej osoby (Sekcja 2.13).
4. **Przechowywanie danych i limity kolekcji HomeMix (Spec 2.2–2.5, 4):**
   * *Decyzja:* Dane dodatku są partycjonowane na dedykowane kolekcje JSON w obrębie instalacji użytkownika:
     - `boards`: tablice projektu (klucz: `boardId`, np. 12 znaków hex).
     - `entries`: karty/wpisy (klucz: `{boardId}_{entryId}`).
     - `comments`: komentarze (klucz: `{entryId}_{commentId}`).
     - `activities`: dziennik aktywności (klucz: `{yyyyMMddHHmmss}_{randomHex}`).
     - `settings`: ustawienia dodatku (klucz: `config` z polami `githubToken`, `pushNotifications`, `authorName`, `githubBackoffUntil`).
     - `link_cache`: bufor statusów GitHuba (klucz: SHA-256 z linku).
   * *Uzasadnienie:* HomeMix nakłada limit 1000 dokumentów na kolekcję ([`homemix.md:286`](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/docs/homemix.md#L286)). Rozbicie na kolekcje `entries` i `comments` gwarantuje spełnienie specyfikacji (do 1000 wpisów i 1000 komentarzy na konto).
5. **Obsługa limitów i integracji z GitHubem (Spec 2.6):**
   * *Decyzja:* Wszelkie zapytania sieciowe do `https://api.github.com` wykonuje wyłącznie interfejs webowy w przeglądarce (`window.fetch()`) w oparciu o dozwolony origin w manifeście (`"network": ["https://api.github.com"]`). Opcjonalny Personal Access Token GitHuba przechowywany jest w dokumencie `settings/config`.
   * Pobrane statusy zapytań cache'owane są w kolekcji `link_cache` na 10 minut. Narzędzia serwerowe JARVIS-a (`entry`, `export`) nie wykonują żadnych zapytań HTTP – serwują stan linków wyłącznie z `link_cache`. W razie błędu 403 (Rate Limit) w przeglądarce włączany jest 15-minutowy backoff (flaga `githubBackoffUntil`), a UI prezentuje ostatni znany stan linku z etykietą ostrzegawczą i licznikiem wznowienia. Token GitHuba jest rygorystycznie odfiltrowywany z payloadów narzędzi JARVIS-a oraz eksportu Markdown.
6. **Chunking eksportu specyfikacji (Spec 2.9, 2.10):**
   * *Decyzja:* Narzędzie `export` przyjmuje parametr `board` (nazwa lub ID), filtry oraz `part` (domyślnie 1). Wynik dzielony jest na fragmenty do 3800 znaków (z marginesem pod limit 4000 znaków w MCP). Nagłówek odpowiedzi zawiera informację o stronicowaniu: `Część 1/3 (wywołaj z part=2, aby pobrać kolejną): ...`.
7. **Model danych i cykl życia dla JARVIS 2.13 (Narzędzia bez pytania):**
   * *Decyzja:* W serwisie `Jarvis` dodajemy tabelę `UserPreApprovedTools` w schemacie bazy `homeapps_jarvis`.
   * Klucz główny: `(UserId, ToolName)`.
   * Endpoint `POST /jarvis/api/v1/confirmations/{id}` przyjmuje `{ approve: bool, remember: bool }`. Kliknięcie „Tak, nie pytaj więcej” w UI lub polecenie głosowe zapisuje rekord w `UserPreApprovedTools`.
   * Bramka MCP ([`McpGateway.cs:234`](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/Jarvis/Jarvis.Api/Gateway/McpGateway.cs#L234)) sprawdza pamięć podręczną pre-aprobat użytkownika i pomija potwierdzenie, gdy narzędzie jest na liście.

---

## 2. Contract and Data Model, Developer Implementation Blueprint

### 2.1 Repozytorium docelowe 1: `../HomeApps.DevBoard`

#### 2.1.1 Manifest dodatku: `public/homemix.json`
```json
{
  "homemixVersion": 1,
  "id": "devboard",
  "version": "1.0.0",
  "requires": { "homeApps": "2.4.0" },
  "name": { "pl": "Tablica dev", "en": "Dev Board" },
  "description": {
    "pl": "Osobisty kanban dla dewelopera z integracją GitHuba i narzędziami dla asystenta JARVIS.",
    "en": "Personal kanban for developers with GitHub state tracking and JARVIS tools."
  },
  "icon": "pi-objects-column",
  "entry": "index.html",
  "targets": ["User"],
  "pages": [
    { "path": "", "title": { "pl": "Tablica", "en": "Board" }, "menu": true }
  ],
  "widgets": [
    {
      "id": "board-summary",
      "title": { "pl": "Tablica dev", "en": "Dev Board" },
      "size": "Small",
      "sizes": ["Small", "Medium"],
      "places": ["Account"]
    }
  ],
  "capabilities": ["storage.household", "storage.user", "notify"],
  "network": ["https://api.github.com"],
  "permissions": [],
  "jarvis": true,
  "tools": [
    { "name": "boards", "description": "Lista aktywnych i zarchiwizowanych tablic projektowych.", "action": "script", "readOnly": true },
    { "name": "board", "description": "Szczegóły tablicy: kolumny, tagi oraz wpisy z podziałem na kolumny.", "action": "script", "readOnly": true, "fields": { "board": { "type": "string", "required": true } } },
    { "name": "entry", "description": "Pobiera pełną treść wpisu, historię, komentarze oraz stan do 5 linków GitHub z pamięci podręcznej link_cache.", "action": "script", "readOnly": true, "fields": { "board": { "type": "string", "required": true }, "entry": { "type": "string", "required": true } } },
    { "name": "search", "description": "Wyszukuje wpisy w tytułach, opisach i komentarzach tablic.", "action": "script", "readOnly": true, "fields": { "query": { "type": "string", "required": true }, "board": { "type": "string" }, "tag": { "type": "string" } } },
    { "name": "activity", "description": "Pobiera nowe wpisy, przesunięcia i komentarze od wskazanego czasu (lub 7 dni). Na początku pracy z projektem wywołaj devboard_activity.", "action": "script", "readOnly": true, "fields": { "since": { "type": "string" }, "board": { "type": "string" } } },
    { "name": "export", "description": "Eksportuje zawartość tablicy do formatu Markdown. Do specyfikacji użyj devboard_export.", "action": "script", "readOnly": true, "fields": { "board": { "type": "string", "required": true }, "part": { "type": "integer", "default": 1 }, "exclude_columns": { "type": "string" }, "no_comments": { "type": "boolean", "default": false } } },
    { "name": "overview", "description": "Krótkie podsumowanie liczby zadań w DRAFT i nowości od JARVIS-a (odpowiednik specyfikacyjnego devboard_summary).", "action": "script", "readOnly": true, "fields": { "board": { "type": "string" } } },
    { "name": "board_save", "description": "Tworzy nową tablicę lub aktualizuje istniejącą (nazwa, opis, repo).", "action": "script", "readOnly": false, "fields": { "name": { "type": "string", "required": true }, "description": { "type": "string" }, "repo": { "type": "string" }, "board": { "type": "string" } } },
    { "name": "board_delete", "description": "Trwale usuwa tablicę i wszystkie jej wpisy. Wymaga wpisania nazwy tablicy.", "action": "script", "readOnly": false, "fields": { "board": { "type": "string", "required": true }, "confirm_name": { "type": "string", "required": true } } },
    { "name": "column_save", "description": "Dodaje, zmienia nazwę, przestawia lub ustawia kolumnę jako wejściową.", "action": "script", "readOnly": false, "fields": { "board": { "type": "string", "required": true }, "name": { "type": "string", "required": true }, "column_id": { "type": "string" }, "order": { "type": "integer" }, "is_entry": { "type": "boolean" } } },
    { "name": "column_delete", "description": "Usuwa kolumnę. Jeśli zawiera wpisy, wymaga podania docelowej kolumny.", "action": "script", "readOnly": false, "fields": { "board": { "type": "string", "required": true }, "column_id": { "type": "string", "required": true }, "target_column_id": { "type": "string" } } },
    { "name": "entry_add", "description": "Dodaje 1 lub do 10 wpisów (JSON array w batch_json lub pojedynczy wpis) do kolumny wejściowej.", "action": "script", "readOnly": false, "fields": { "board": { "type": "string", "required": true }, "title": { "type": "string", "required": false }, "description": { "type": "string" }, "tags": { "type": "string" }, "links": { "type": "string" }, "batch_json": { "type": "string" } } },
    { "name": "entry_update", "description": "Aktualizuje tytuł, opis, tagi lub linki wskazanego wpisu.", "action": "script", "readOnly": false, "fields": { "board": { "type": "string", "required": true }, "entry": { "type": "string", "required": true }, "title": { "type": "string" }, "description": { "type": "string" }, "tags": { "type": "string" }, "links": { "type": "string" } } },
    { "name": "entry_move", "description": "Przenosi wpis (lub do 10 wpisów w batch_json) do innej kolumny i/lub na inną pozycję.", "action": "script", "readOnly": false, "fields": { "board": { "type": "string", "required": true }, "entry": { "type": "string", "required": false }, "target_column": { "type": "string", "required": false }, "target_order": { "type": "integer" }, "batch_json": { "type": "string" } } },
    { "name": "entry_delete", "description": "Usuwa wpis wraz z jego komentarzami.", "action": "script", "readOnly": false, "fields": { "board": { "type": "string", "required": true }, "entry": { "type": "string", "required": true } } },
    { "name": "tag_save", "description": "Tworzy nowy tag własny na tablicy lub modyfikuje istniejący.", "action": "script", "readOnly": false, "fields": { "board": { "type": "string", "required": true }, "name": { "type": "string", "required": true }, "color": { "type": "string", "required": true } } },
    { "name": "tag_delete", "description": "Usuwa tag własny z tablicy i ze wszystkich oznaczonych nim wpisów.", "action": "script", "readOnly": false, "fields": { "board": { "type": "string", "required": true }, "name": { "type": "string", "required": true } } },
    { "name": "comment_add", "description": "Dodaje komentarz pod wskazanym wpisem (podpisany jako JARVIS).", "action": "script", "readOnly": false, "fields": { "board": { "type": "string", "required": true }, "entry": { "type": "string", "required": true }, "text": { "type": "string", "required": true } } },
    { "name": "comment_edit", "description": "Modyfikuje treść komentarza.", "action": "script", "readOnly": false, "fields": { "board": { "type": "string", "required": true }, "comment_id": { "type": "string", "required": true }, "text": { "type": "string", "required": true } } },
    { "name": "comment_delete", "description": "Usuwa komentarz.", "action": "script", "readOnly": false, "fields": { "board": { "type": "string", "required": true }, "comment_id": { "type": "string", "required": true } } }
  ]
}
```

#### 2.1.2 Model danych kolekcji JSON (w przestrzeni HomeMix)
1. **Kolekcja `boards` (klucz: `boardId: string`):**
   ```ts
   interface BoardDoc {
     id: string; // 12-char hex
     name: string; // max 80 chars
     description?: string;
     repo?: string; // URL do GitHuba
     archived: boolean;
     entryColumnId: string;
     columns: Array<{ id: string; name: string; order: number }>;
     tags: Array<{ id: string; name: string; color: string; builtin?: boolean; hidden?: boolean }>;
     createdAt: string; // ISO
     updatedAt: string;
   }
   ```
2. **Kolekcja `entries` (klucz: `${boardId}_${entryId}`):**
   ```ts
   interface EntryDoc {
     id: string;
     boardId: string;
     columnId: string;
     order: number;
     title: string; // max 120 chars
     description?: string; // max 2000 chars markdown
     tags: string[];
     links: Array<{
       url: string;
       kind: 'repo' | 'pr' | 'issue' | 'commit' | 'link';
       state?: 'open' | 'closed' | 'merged' | 'draft';
       summary?: string;
       checkedAt?: string;
     }>;
     history: Array<{
       fromColumn: string;
       toColumn: string;
       at: string;
       by: string;
     }>;
     createdAt: string;
     updatedAt: string;
   }
   ```
3. **Kolekcja `comments` (klucz: `${entryId}_${commentId}`):**
   ```ts
   interface CommentDoc {
     id: string;
     boardId: string;
     entryId: string;
     authorName: string; // np. "Adrian" lub "JARVIS · w Twoim imieniu"
     isAssistant: boolean; // true = JARVIS · w imieniu <osoba>
     text: string; // max 2000 chars
     createdAt: string;
     updatedAt: string;
   }
   ```
4. **Kolekcja `activities` (klucz: `${timestampIso}_${randomHex}`):**
   ```ts
   interface ActivityDoc {
     id: string;
     boardId: string;
     type: 'entry_created' | 'entry_moved' | 'comment_added';
     entryId: string;
     title: string;
     details: string;
     by: string;
     isAssistant: boolean;
     at: string; // ISO
   }
   ```
5. **Kolekcja `settings` (klucz: `config`):**
   ```ts
   interface SettingsDoc {
     githubToken?: string;
     pushNotifications: boolean;
     selectedWidgetBoardId?: string;
     githubBackoffUntil?: string; // ISO, w przypadku 403 / rate-limit
     authorName?: string; // imię użytkownika konfigurowane w UI, np. "Adrian"
   }
   ```
6. **Kolekcja `link_cache` (klucz: `SHA-256(url)`):**
   ```ts
   interface LinkCacheDoc {
     url: string;
     kind: 'repo' | 'pr' | 'issue' | 'commit' | 'link';
     state?: 'open' | 'closed' | 'merged' | 'draft';
     summary?: string;
     checkedAt: string; // ISO
   }
   ```

#### 2.1.3 Developer Implementation Blueprint (`HomeApps.DevBoard`)
* **Struktura katalogów i plików (kopiowanie ze wzorca `HomeApps.Notes`):**
  - `package.json`: zależności `@home-apps/css: ^3.0.0`, `@home-apps/vue: ^3.0.0`, `vue: ^3.5.0`, devDeps `@home-apps/homemix: ^3.0.0`.
  - `vite.config.ts`: `base: './'` (krytyczne dla piaskownicy iframe).
  - `public/homemix.json`: manifest z dokładnie 20 narzędziami (w tym `overview`, brak top-level `summary`).
  - `public/tools/*.js`: skrypty Jint (bez wywołań `ctx.fetch` z `Authorization` do GitHuba):
    * `overview.js`: podsumowanie kolumny DRAFT i nowości (odpowiednik `devboard_summary`).
    * `entry.js`: pobiera wpis i do 5 linków, odczytując ich aktualny stan wyłącznie z kolekcji `link_cache` (zwraca pole `checkedAt`).
    * `entry_add.js`: walidacja parametrów: wymaga `title` ALBO poprawnego `batch_json` (tablica do 10 obiektów z polem `title`). Zwraca `{ error: "validation", message: "Either 'title' or 'batch_json' must be provided" }` w razie braku obu.
    * `entry_move.js`: walidacja parametrów: wymaga (`entry` oraz `target_column`) ALBO poprawnego `batch_json` (tablica do 10 obiektów z polami `entry` i `target_column`).
    * `comment_add.js`: dodaje komentarz z flagą `isAssistant: true`. Podpis autora pobierany jest z `settings/config` (`authorName`); w przypadku braku/pustego: `'JARVIS · w Twoim imieniu'`.
    * `board_delete.js`: bezwzględna weryfikacja zgodności `confirm_name` z rzeczywistą nazwą tablicy przed wykonaniem usunięcia.
    * `export.js`: chunking do 3800 znaków z nagłówkiem `Część X/Y`. Odczyt linków wyłącznie z `link_cache`.
    * Narzędzia odczytowe: obsługa wyszukiwania po nazwie i zwracanie `{ error: "ambiguous", candidates: [...] }` przy wielu dopasowaniach.
  - `src/main.ts`: punkt wejścia, import `@home-apps/css`, montowanie `App.vue`.
  - `src/App.vue`: rozgałęzienie na `DevBoardWidget.vue` (dla `context.widget`) i `DevBoardPage.vue` (dla `context.page`).
  - `src/features/board/`:
    * `DevBoardPage.vue`:
      - Pojedynczy widok routingu (`""`), przełączanie stanem lokalnym i hashem `#/?board=<id>`.
      - Responsywność: na desktopie kolumny obok siebie z poziomym scrollem; na mobile (`< 768px`) pojedyncza aktywna kolumna z przełącznikiem zakładek (`hm-tabs` / pills).
      - W nagłówku: wybór tablicy, filtry (szukajka, tagi), przyciski: Eksport, Ustawienia, Nowa tablica.
      - **Obsługa powiadomień push:** w reakcji na zdarzenie SignalR `data.changed` z nowym komentarzem lub przesunięciem oznaczonym `isAssistant: true`, jeżeli w ustawieniach włączono `pushNotifications`, strona wywołuje `homemix.push({ title: 'JARVIS skomentował: ' + entry.title, body: comment.text, tag: 'devboard-' + boardId })`.
    * `BoardListModal.vue`: grid kart tablic (nazwa, repo, liczniki), stan `HmEmpty` przy braku tablic z CTA utworzenia pierwszej.
    * `ColumnView.vue`:
      - Natywny HTML5 Drag & Drop (zdarzenia `dragstart`, `dragover`, `drop`).
      - Pusta kolumna: placeholder drop-target `hm-empty` („Brak zadań”).
      - Pole szybkiego dodawania wpisu z klawiszem Enter w kolumnie wejściowej (`is_entry`).
    * `EntryCard.vue`:
      - Nagłówek, kolorowe chipy tagów, plakietki linków GitHub (kolor + ikona stanu + tooltip z datą/błędem).
      - Wskaźnik „nowe” (kropka z tooltipem „Nowe od asystenta”), sterowany lokalną mapą w `useDevBoard`.
      - Dostępność (A11y) i Mobile: menu akcji karty z opcją „Przenieś do…” (wybór kolumny i pozycji dla ekranów dotykowych i użytkowników klawiatury).
    * `EntryDrawer.vue`:
      - Boczny panel edycji wpisu: tytuł, opis z podglądem Markdown (`SafeMarkdown` ze stylami systemowymi).
      - Sekcja linków z przyciskiem „Odśwież stan” (wywołującym pobranie w przeglądarce i zapis do `link_cache`).
      - Historia przesunięć między kolumnami.
      - Wątek komentarzy z wyraźnym odróżnieniem asystenta (`pi-sparkles` / badge `JARVIS`). Otwarcie szuflady natychmiast czyści flagę `isNew` dla tego wpisu w pamięci.
    * `MoveEntryDialog.vue`: dedykowane okno wyboru docelowej kolumny i pozycji (fallback dla gestu drag na telefonach).
    * `ExportDialog.vue`: modal eksportu do Markdown z wyborem kolumn do wykluczenia i opcją pominięcia komentarzy.
    * `SettingsModal.vue`: formularz konfiguracji:
      - Osobisty token GitHub (`githubToken`).
      - Imię autora dla podpisów JARVIS (`authorName`, z placeholderem np. „Adrian” i informacją o domyślnym podpisie „JARVIS · w Twoim imieniu”).
      - Przełącznik powiadomień push (`pushNotifications`, z wyraźną notatką, że powiadomienia działają, gdy tablica jest otwarta).
  - `src/features/widget/DevBoardWidget.vue`: kafelki `Small` i `Medium` prezentujące podsumowanie kolumny wejściowej i nowości.
  - `src/composables/useDevBoard.ts`:
    - Reaktywna warstwa oparta o `useCollection` z `@home-apps/vue`.
    - Nasłuch `homemix.on('data.changed')` dla kolekcji `entries` i `comments` z detekcją wpisów od `isAssistant` i zapalaniem flagi `isNew` w pamięci klienta.
    - Obsługa konfliktów współbieżności: przechwytywanie błędu 409 (`homemix.conflict`), wyświetlanie komunikatu „Wpis zmienił się w międzyczasie” i automatyczny re-fetch.
  - `src/services/github.ts`:
    - Parsowanie odnośników do PR, Issue, Commit i repozytorium GitHub.
    - Zapytania do `api.github.com` za pośrednictwem `window.fetch` z nagłówkiem `Authorization: Bearer <token>` (jeśli podano) oraz `User-Agent`.
    - Buforowanie odpowiedzi w kolekcji `link_cache` (10 minut).
    - Obsługa błędu 403 (Rate Limit): zapis `githubBackoffUntil = now + 15 min`, wyświetlanie ostrzegawczego bannera z czasem wznowienia i serwowanie danych z bufora bez ponawiania zapytań sieciowych.

---

### 2.2 Repozytorium rdzenia: `../HomeApps` (Sekcja 2.13 – JARVIS Narzędzia bez pytania)

#### 2.2.1 Baza danych i domena w `src/Jarvis`
* **Nowa encja domeny:** `src/Jarvis/Jarvis.Domain/Settings/UserPreApprovedTool.cs`
  ```csharp
  namespace Jarvis.Domain.Settings;

  public sealed class UserPreApprovedTool
  {
      public Guid UserId { get; private set; }
      public string ToolName { get; private set; } = string.Empty;
      public DateTimeOffset CreatedAt { get; private set; }

      private UserPreApprovedTool() { }

      public UserPreApprovedTool(Guid userId, string toolName, DateTimeOffset createdAt)
      {
          UserId = userId;
          ToolName = toolName;
          CreatedAt = createdAt;
      }
  }
  ```
* **Konfiguracja EF Core i rejestracja w DbContext:**
  - `src/Jarvis/Jarvis.Infrastructure/Persistence/Configurations/UserPreApprovedToolConfiguration.cs`:
    Klucz złożony: `builder.HasKey(x => new { x.UserId, x.ToolName });`
    Ograniczenie długości: `builder.Property(x => x.ToolName).HasMaxLength(100).IsRequired();`
  - [`src/Jarvis/Jarvis.Infrastructure/Persistence/JarvisDbContext.cs:24`](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/Jarvis/Jarvis.Infrastructure/Persistence/JarvisDbContext.cs#L24):
    Dodanie `public DbSet<UserPreApprovedTool> PreApprovedTools => Set<UserPreApprovedTool>();`
  - Migracja EF Core: `AddUserPreApprovedTools` w `src/Jarvis/Jarvis.Infrastructure/Persistence/Migrations/`.

#### 2.2.2 Interfejsy i repozytorium
* **Interfejs:** `src/Jarvis/Jarvis.Application/Abstractions/IPreApprovedToolStore.cs`
  ```csharp
  namespace Jarvis.Application.Abstractions;

  public interface IPreApprovedToolStore
  {
      Task<bool> IsPreApprovedAsync(Guid userId, string toolName, CancellationToken cancellationToken);
      Task<IReadOnlyList<UserPreApprovedTool>> ListAsync(Guid userId, CancellationToken cancellationToken);
      Task AddAsync(Guid userId, string toolName, CancellationToken cancellationToken);
      Task RemoveAsync(Guid userId, string toolName, CancellationToken cancellationToken);
      Task ForgetAsync(Guid userId, CancellationToken cancellationToken);
  }
  ```
* **Implementacja repozytorium z pamięcią podręczną i jawną persystencją:**
  - `src/Jarvis/Jarvis.Infrastructure/Persistence/PreApprovedToolStore.cs`:
    Używa `JarvisDbContext` oraz `IMemoryCache`.
    *Metody modyfikujące:*
    - `AddAsync`: dodaje wpis do `db.PreApprovedTools` (idempotentnie, ignorując duplikaty), wywołuje `await db.SaveChangesAsync(cancellationToken)` oraz unieważnia klucz cache `$"preapproved_{userId}_{toolName}"`.
    - `RemoveAsync`: usuwa rekord z `db.PreApprovedTools`, wywołuje `await db.SaveChangesAsync(cancellationToken)` oraz unieważnia wpis w `IMemoryCache`.
    - `ForgetAsync`: usuwa wszystkie rekordy użytkownika za pomocą `ExecuteDeleteAsync` / `SaveChangesAsync` i czyści powiązane klucze w pamięci cache.
  - Wycofanie danych przy usunięciu konta:
    Rozszerzenie [`ForgetUserHandler.cs:11`](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/Jarvis/Jarvis.Application/Accounts/ForgetUser/ForgetUserHandler.cs#L11) o wywołanie `await preApprovedTools.ForgetAsync(command.UserId, cancellationToken);`.

#### 2.2.3 Modyfikacja bramki MCP (`McpGateway.cs`)
* Plik: [`src/Jarvis/Jarvis.Api/Gateway/McpGateway.cs`](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/Jarvis/Jarvis.Api/Gateway/McpGateway.cs#L196-L240)
  Wstrzyknięcie `IPreApprovedToolStore preApprovedStore` w konstruktorze `McpGateway`.
* **W metodzie `CallInRunAsync` ([linia 234](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/Jarvis/Jarvis.Api/Gateway/McpGateway.cs#L234)):**
  ```csharp
  var isPreApproved = await preApprovedStore.IsPreApprovedAsync(userId, request.Name, cancellationToken);
  if (!readOnly && annotations?.DestructiveHint != false && !isPreApproved)
  {
      var waiting = await sender.Send(new AwaitConfirmationCommand(runId, userId, request.Name, arguments), cancellationToken);
      return waiting.IsFailed
          ? Failed(ToolResult.Describe(waiting.Errors))
          : ToolResult.Text($"Not done yet: this waits for the person's confirmation on the action card (action {waiting.Value}).");
  }
  ```
* **W wywołaniu zewnętrznym MCP ([linia 196](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/Jarvis/Jarvis.Api/Gateway/McpGateway.cs#L196)):**
  Analogiczne pominięcie `AwaitExternalConfirmationCommand`, gdy `isPreApproved` jest równe `true`.

#### 2.2.4 Rozszerzenie decyzji i obsługa „Tak, nie pytaj więcej”
* **Kontrakt DTO:**
  `src/Jarvis/Jarvis.Api/Requests/DecisionRequest.cs`:
  ```csharp
  public sealed record DecisionRequest(bool Approve, bool Remember = false);
  ```
* **Komenda MediatR:**
  [`src/Jarvis/Jarvis.Application/Actions/Decide/DecideCommand.cs:7`](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/Jarvis/Jarvis.Application/Actions/Decide/DecideCommand.cs#L7):
  ```csharp
  public sealed record DecideCommand(Guid UserId, Guid ActionId, bool Approve, bool Remember = false) : ICommand<ActionView>;
  ```
* **Handler:**
  [`src/Jarvis/Jarvis.Application/Actions/Decide/DecideHandler.cs:28-36`](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/Jarvis/Jarvis.Application/Actions/Decide/DecideHandler.cs#L28-L36):
  ```csharp
  if (command.Approve)
  {
      if (command.Remember)
      {
          await preApprovedStore.AddAsync(command.UserId, call.Tool, cancellationToken);
      }
      var outcome = await executor.CallAsync(command.UserId, call.Tool, call.Arguments, cancellationToken);
      call.Complete(outcome.Text, outcome.Failed);
  }
  else
  {
      call.Deny();
  }
  ```
* **Endpointy HTTP:**
  [`src/Jarvis/Jarvis.Api/Endpoints/AssistantEndpoints.cs:55`](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/Jarvis/Jarvis.Api/Endpoints/AssistantEndpoints.cs#L55):
  - Aktualizacja trasy decydowania:
    ```csharp
    api.MapPost("/confirmations/{id:guid}", async (Guid id, DecisionRequest body, HttpContext http, ICurrentUser user, ISender sender, IOptions<JwtOptions> jwt, CancellationToken ct) =>
    {
        if (IsConnectedApp(http, jwt.Value)) return Result.Fail(ConnectedAppForbidden).ToHttpResult();
        return (await sender.Send(new DecideCommand(user.RequiredUserId, id, body.Approve, body.Remember), ct)).ToHttpResult();
    }).Produces<ActionView>();
    ```
  - **Nowe endpointy zarządzania listą „Narzędzia bez pytania”:**
    ```csharp
    // GET /jarvis/api/v1/preapproved-tools
    api.MapGet("/preapproved-tools", async (HttpContext http, ICurrentUser user, IPreApprovedToolStore store, IOptions<JwtOptions> jwt, CancellationToken ct) =>
    {
        if (IsConnectedApp(http, jwt.Value)) return Result.Fail(ConnectedAppForbidden).ToHttpResult();
        var list = await store.ListAsync(user.RequiredUserId, ct);
        return HttpResults.Ok(list.Select(x => new PreApprovedToolView(x.ToolName, x.CreatedAt)));
    }).Produces<IReadOnlyList<PreApprovedToolView>>();

    // DELETE /jarvis/api/v1/preapproved-tools/{tool}
    api.MapDelete("/preapproved-tools/{tool}", async (string tool, HttpContext http, ICurrentUser user, IPreApprovedToolStore store, IOptions<JwtOptions> jwt, CancellationToken ct) =>
    {
        if (IsConnectedApp(http, jwt.Value)) return Result.Fail(ConnectedAppForbidden).ToHttpResult();
        await store.RemoveAsync(user.RequiredUserId, tool, ct);
        return HttpResults.NoContent();
    });
    ```
  - *Zabezpieczenie asystenta (Spec 2.14):* Endpointy te **nie mają** `.AllowAssistant()`, co uniemożliwia asystentowi samowolną modyfikację uprawnień.

#### 2.2.5 Rozszerzenie modułu głosowego (`Voice` / `Consent.cs`)
* Plik: [`src/Jarvis/Jarvis.Application/Voice/Consent.cs:14-27`](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/Jarvis/Jarvis.Application/Voice/Consent.cs#L14-L27)
  Rozszerzenie algorytmu rozpoznawania zgody o obsługę zwrotów wielowyrazowych przed ewaluacją pojedynczych słów negujących:
  ```csharp
  public readonly record struct ConsentResult(bool? Approved, bool Remember);

  public static class Consent
  {
      private static readonly string[] RememberAffirmations =
      [
          "tak, nie pytaj więcej",
          "tak nie pytaj więcej",
          "zawsze tak",
          "zrób i nie pytaj",
          "tak, nie pytaj",
          "nie pytaj więcej"
      ];

      public static ConsentResult Evaluate(string transcript)
      {
          if (string.IsNullOrWhiteSpace(transcript))
              return new ConsentResult(null, false);

          var normalized = transcript.Trim().ToLowerInvariant();

          // 1. Sprawdzenie fraz wielowyrazowych zapamiętania potwierdzenia PRZED ewaluacją "nie"
          foreach (var phrase in RememberAffirmations)
          {
              if (normalized.Contains(phrase))
                  return new ConsentResult(true, true);
          }

          // 2. Standardowa ewaluacja słów kluczowych Of(transcript)
          var standard = Of(transcript);
          return new ConsentResult(standard, false);
      }
  }
  ```
* Plik: [`src/Jarvis/Jarvis.Application/Voice/VoiceTurn/VoiceTurnHandler.cs:69-73`](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/Jarvis/Jarvis.Application/Voice/VoiceTurn/VoiceTurnHandler.cs#L69-L73):
  Przekazywanie flagi `Remember` z `ConsentResult` do `DecideCommand`.

#### 2.2.6 Interfejs Web (`src/Web/src/features/jarvis/`)
* **`api.ts` ([`src/Web/src/features/jarvis/api.ts:55`](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/Web/src/features/jarvis/api.ts#L55)):**
  ```ts
  export interface PreApprovedTool {
    toolName: string;
    createdAt: string;
  }

  async decide(actionId: string, approve: boolean, remember: boolean = false) {
    return (await http.post<Action>(`/jarvis/api/v1/confirmations/${actionId}`, { approve, remember })).data
  },
  async preApprovedTools() {
    return (await http.get<PreApprovedTool[]>('/jarvis/api/v1/preapproved-tools')).data
  },
  async removePreApprovedTool(tool: string) {
    await http.delete(`/jarvis/api/v1/preapproved-tools/${encodeURIComponent(tool)}`)
  }
  ```
* **`ActionCard.vue` ([`src/Web/src/features/jarvis/ActionCard.vue:56-64`](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/Web/src/features/jarvis/ActionCard.vue#L56-L64)):**
  Trzeci przycisk akcji:
  ```vue
  <div v-if="statusOf(action) === 'NeedsConfirmation' && !props.readonly" class="flex flex-wrap items-center gap-2 pl-6">
    <Button :label="t('jarvis.confirm')" size="small" :loading="busy === action.id" @click="decide(action, true, false)" />
    <Button :label="t('jarvis.confirmAlways')" size="small" severity="secondary" :disabled="busy === action.id" @click="decide(action, true, true)" />
    <Button :label="t('jarvis.cancel')" size="small" severity="secondary" :disabled="busy === action.id" @click="decide(action, false, false)" />
    <span v-if="action.confirmBy" class="text-xs text-muted-color">{{ t('jarvis.until', { time: d(new Date(action.confirmBy), 'time') }) }}</span>
  </div>
  ```
* **`JarvisSettingsDialog.vue` (Nowy komponent) & `JarvisPage.vue` ([linia 200](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/Web/src/features/jarvis/JarvisPage.vue#L200)):**
  Przycisk `pi pi-cog` w nagłówku strony JARVIS otwierający okno dialogowe z listą „Narzędzia bez pytania” i opcją usunięcia wpisu (przywrócenie wymogu każdorazowego potwierdzenia).
* **Tłumaczenia w `src/Web/src/shared/i18n/pl.json`:**
  Klucze: `jarvis.confirmAlways`: „Tak, nie pytaj więcej”, `jarvis.settings.title`: „Ustawienia JARVIS”, `jarvis.settings.preApproved`: „Narzędzia bez pytania”, `jarvis.settings.emptyPreApproved`: „Brak zapamiętanych narzędzi. JARVIS pyta o potwierdzenie każdej modyfikującej akcji.”.

---

## 3. Risks and Test Scenarios

### 3.1 Główne ryzyka i mitigacje

1. **Współbieżna edycja i kolizja wersji (Optimistic Concurrency Conflict):**
   * *Ryzyko:* Użytkownik edytuje kartę w aplikacji webowej w tym samym momencie, gdy asystent JARVIS przestawia ją do innej kolumny.
   * *Mitigacja:* HomeMix weryfikuje pole `version` w `PUT /data/{collection}/{key}` ([`homemix.md:214`](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/docs/homemix.md#L214)). Przy niezgodności zwraca `409 homemix.conflict`. UI i skrypty przechwytują błąd 409: UI wyświetla powiadomienie toast „Wpis zmienił się w międzyczasie” i wykonuje automatyczny re-fetch, a flaga `isNew` trzymana jest w pamięci klienta, aby sam odczyt nie generował zapisu do storage.
2. **Przekroczenie limitów GitHub API (Rate Limiting) i brak serwerowego fetch:**
   * *Ryzyko:* Tablica z wieloma linkami do PR/issue szybko wyczerpuje darmowy limit 60 req/h przy braku tokena, a narzędzia serwerowe asystenta nie mają bezpośredniego dostępu do sieci.
   * *Mitigacja:* Serwerowe narzędzia asystenta (`entry`, `export`) czytają stan linków wyłącznie z lokalnej pamięci podręcznej `link_cache`. Zapytania sieciowe wykonuje tylko przeglądarka z agresywnym cache'em (10 minut). Przy błędzie 403 / `x-ratelimit-remaining: 0` zapisywany jest znacznik `githubBackoffUntil` na +15 minut. UI prezentuje banner ostrzegawczy z licznikiem do wznowienia oraz stan archiwalny, bez ponawiania zapytań sieciowych.
3. **Dostarczanie powiadomień push tylko przy otwartej aplikacji (Znany limit):**
   * *Ryzyko:* Użytkownik oczekuje powiadomień na telefonie w momencie, gdy asystent dodaje komentarz w tle, lecz karta przeglądarki z tablicą jest zamknięta.
   * *Mitigacja:* Zgodnie z decyzją Właściciela nie modyfikujemy HomeMix. UI w oknie ustawień wprost informuje użytkownika: „Powiadomienia push są generowane, gdy strona tablicy jest otwarta w przeglądarce”. Nowe zmiany po zamknięciu aplikacji są zawsze widoczne po ponownym otwarciu dzięki dziennikowi `activities` oraz wskaźnikowi „nowe”.
4. **Niebezpieczne wywołanie narzędzi destrukcyjnych (np. przypadkowe usunięcie tablicy):**
   * *Ryzyko:* Asystent omyłkowo usuwa tablicę w wyniku halucynacji lub prompt injection.
   * *Mitigacja:* Narzędzie `board_delete` bezwzględnie wymaga podania parametru `confirm_name` identycznego z rzeczywistą nazwą tablicy. W razie braku zgodności operacja jest odrzucana przed dotknięciem danych.
5. **Przeoczenie niejednoznaczności nazw (Ambiguous Name Candidates):**
   * *Ryzyko:* Asystent wskazuje tablicę „Projekt”, podczas gdy istnieją „Projekt A” i „Projekt B”.
   * *Mitigacja:* Skrypty wyszukują po ID lub po nazwie (case-insensitive substring/equality). Przy znalezieniu > 1 dopasowania skrypt natychmiast przerywa działanie i zwraca `{ error: "ambiguous", candidates: [{ id, name }] }`, nie dokonując żadnych zmian.
6. **Naruszenie bezpieczeństwa tokena GitHub:**
   * *Ryzyko:* Osobisty token GitHuba wycieka w eksporcie Markdown lub w odpowiedziach dla asystenta/LLM.
   * *Mitigacja:* Token jest przechowywany wyłącznie w kolekcji `settings/config`. Narzędzia `export`, `boards`, `board`, `activity`, `overview` oraz szablony eksportu Markdown mają twardy filtr blokujący dostęp do kolekcji `settings`.
7. **Naruszenie uprawnień w 2.13:**
   * *Ryzyko:* Podrobienie wywołania `DecisionRequest` przez zewnętrzną połączoną aplikację (Connected App).
   * *Mitigacja:* Strażnik w [`AssistantEndpoints.cs#L57-L60`](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/Jarvis/Jarvis.Api/Endpoints/AssistantEndpoints.cs#L57-L60) rygorystycznie odrzuca connected apps (`403 jarvis.forbidden`). Narzędzia pre-aprobowane zapisywane są ściśle per `user.RequiredUserId`.

---

### 3.2 Scenariusze testowe (Test Scenarios)

#### A. Testy jednostkowe i integracyjne w `../HomeApps.DevBoard`
1. **Walidacja pakietu dodatku (`npm run check`):**
   - Weryfikacja `homemix.json` przez CLI `@home-apps/homemix`: poprawność formatu 20 narzędzi (w tym `overview`, brak zakazanego `summary` i brak auto-generowanego `{id}_summary`), reguł CSP (`network`), deklaracji uprawnień, rozmiaru paczki < 5 MB.
2. **Logika skryptów narzędzi (`homemix tool`):**
   - `entry_add` w trybie pojedynczym (parametr `title`) oraz wsadowym (`batch_json` do 10 wpisów): weryfikacja zapisu w kolekcji `entries` i utworzenia rekordu w `activities`.
   - `entry_add` bez `title` i bez `batch_json` (lub z > 10 wpisami): weryfikacja natychmiastowego zwrotu błędu walidacji.
   - `entry_move` w trybie pojedynczym (`entry` + `target_column`) oraz wsadowym (`batch_json`): poprawne przeniesienie i weryfikacja parametrów.
   - `board_delete` z błędnym `confirm_name`: weryfikacja odmowy usunięcia.
   - `export`: weryfikacja generowania poprawnego Markdowna oraz chunkingu tekstu powyżej 3800 znaków z nagłówkiem stronicowania.
   - Niejednoznaczność nazw: wywołanie `board` z nazwą pasującą do dwóch tablic – asystent otrzymuje listę kandydatów i status błędu.
   - **Odczyt wpisu cache-only (`entry.js`):** weryfikacja, że narzędzie `entry` pobiera stan linków wyłącznie z kolekcji `link_cache` (zwracając pole `checkedAt`), bez wykonywania żadnych zapytań sieciowych `fetch` na serwerze.
   - **Podpis asystenta i fallback `authorName` (`comment_add.js`):**
     * Gdy w `settings/config` ustawiono `authorName: "Adrian"`, komentarz asystenta otrzymuje etykietę `"Adrian"`.
     * Gdy `settings/config` nie zawiera `authorName` lub jest ono puste, komentarz asystenta otrzymuje domyślny podpis `"JARVIS · w Twoim imieniu"`.
3. **Komponenty Vue i interfejs użytkownika (`npm run test:run` / vitest):**
   - Renderowanie kolumn domyślnych (`DRAFT`, `READY`, `WORKING ON`, `DONE`).
   - Szybkie dodawanie wpisu klawiszem Enter w kolumnie wejściowej.
   - Zmiana kolumny wejściowej i automatyczne kierowanie nowych zadań do zaktualizowanej kolumny.
   - Oznaczenie kropką „nowe” przy odebraniu zdarzenia SignalR `data.changed` z komentarzem/aktywnością `isAssistant: true` oraz wyczyszczenie jej przy otwarciu `EntryDrawer`.
   - Poprawne działanie dialogu „Przenieś do…” na urządzeniach dotykowych i przy sterowaniu klawiaturą.
   - Poprawne renderowanie widgetów w rozmiarach `Small` i `Medium` na koncie osobistym.
   - Wyświetlenie bannera ostrzegawczego i blokada zapytań sieciowych przy symulacji rate-limitu GitHuba (403).
   - **Powiadomienia push z otwartej strony (`DevBoardPage.vue`):** symulacja zdarzenia `data.changed` od asystenta przy włączonej fladze `pushNotifications` weryfikuje wywołanie `homemix.push` z poprawnym tytułem i tagiem tablicy. Weryfikacja braku wywołania `homemix.push`, gdy opcja w ustawieniach jest wyłączona.

#### B. Testy jednostkowe i integracyjne w `../HomeApps` (Sekcja 2.13)
1. **`tests/Jarvis/Jarvis.Api.Tests/AssistantEndpointsTests.cs`:**
   - Wywołanie `POST /jarvis/api/v1/confirmations/{id}` z `{ approve: true, remember: true }` powoduje wykonanie narzędzia i idempotentne dodanie wpisu do tabeli `UserPreApprovedTools` (oraz wywołanie `SaveChangesAsync`).
   - Wywołanie `POST /jarvis/api/v1/confirmations/{id}` z `remember: false` wykonuje akcję bez zapisu do bazy.
   - Wywołanie `GET /jarvis/api/v1/preapproved-tools` zwraca zapamiętane narzędzia użytkownika.
   - Wywołanie `DELETE /jarvis/api/v1/preapproved-tools/{tool}` usuwa narzędzie z listy i unieważnia cache.
   - Próba wywołania endpointów zarządzania pre-aprobatami z tokenem asystenta (`act`) kończy się błędem 403 `jarvis.forbidden`.
2. **`tests/Jarvis/Jarvis.Api.Tests/Gateway/McpGatewayConfirmationTests.cs`:**
   - Pierwsze wywołanie narzędzia modyfikującego (np. `devboard_entry_move`): bramka zwraca informację o wstrzymaniu i oczekiwaniu na potwierdzenie (`AwaitConfirmationCommand`).
   - Drugie wywołanie tego samego narzędzia po zapamiętaniu decyzji (`remember: true`): narzędzie wykonuje się bezpośrednio bez generowania akcji oczekującej.
   - Użytkownik B wywołujący to samo narzędzie nadal otrzymuje monit o potwierdzenie (pełna izolacja uprawnień).
3. **`tests/Jarvis/Jarvis.Application.Tests/Voice/VoiceTurnConsentTests.cs`:**
   - Wypowiedzi „tak, nie pytaj więcej”, „zawsze tak” oraz „zrób i nie pytaj” mapują się poprawnie na `ConsentResult(Approved: true, Remember: true)`.
   - Zwykłe „tak” mapuje się na `ConsentResult(Approved: true, Remember: false)`.
   - Zwykłe „nie” mapuje się na `ConsentResult(Approved: false, Remember: false)`.
4. **`tests/Jarvis/Jarvis.Application.Tests/Accounts/ForgetUserTests.cs`:**
   - Zdarzenie `UserErased` trwale usuwa wszystkie rekordy danego użytkownika z tabeli `UserPreApprovedTools`.

---

## 4. Odrzucony i odłożony zakres (Rejected and Deferred Scope)

Zgodnie ze specyfikacją biznesową (Sekcja 5) oraz ograniczeniami architektonicznymi:

1. **Tablice domowe i współdzielone (Household Boards) – Odłożone (Deferred):**
   Tablica dev w wersji 1.0.0 instaluje się wyłącznie na koncie osobistym (`targets: ["User"]`). Współdzielenie tablic w ramach domu wymagałoby uprawnień RBAC dla członków domu i zostanie zrealizowane w osobnej wersji po zebraniu informacji zwrotnych.
2. **Integracje ze stanem repozytoriów GitLab i Bitbucket – Odrzucone (Rejected):**
   Dodatek rozpoznaje wyłącznie schematy linków GitHuba (`api.github.com`). Linki do GitLaba i Bitbucketa są traktowane jako zwykłe odnośniki sieciowe bez pobierania stanu PR/issue/commit.
3. **Zwiększanie globalnych limitów HomeMix i modyfikacje serwerowego `fetch`/`push` – Odrzucone (Rejected):**
   Nie wprowadzamy żadnych zmian w globalnych limitach ani w silniku skryptów HomeMix (`ScriptSession.cs` i `ScriptBridge.cs` bez zmian). Odpytywanie GitHub API i wysyłanie powiadomień push odbywa się wyłącznie w przeglądarce, a serwerowe narzędzia asystenta czytają dane zbuforowane w `link_cache`.
4. **Załączniki binarne i grafiki w kartach zadań – Odrzucone (Rejected):**
   Karty obsługują wyłącznie czysty tekst Markdown (`SafeMarkdown`) bez możliwości przesyłania plików i obrazków, zgodnie z ograniczeniami piaskownicy HomeMix.
5. **Odróżnianie klienta MCP (Claude Desktop / Claude Code) od JARVIS-a – Odrzucone (Rejected):**
   Bramka MCP traktuje wszystkie połączenia z tokenem użytkownika jednolicie jako działanie asystenta.
6. **Powiadomienia zwrotne push bezpośrednio do klienta MCP Claude Code – Odrzucone (Rejected):**
   Klient MCP Claude Code nie nasłuchuje powiadomień asynchronicznych; pobiera zmiany na żądanie za pośrednictwem narzędzia `devboard_activity` z parametrem `since`.
