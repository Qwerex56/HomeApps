# Automatyzacje i sceny 2.0 (plan)

Status: **decyzje A1–A16 podjęte (2026-12-07), gotowy do spec biznesowej**. Bazuje na master 9988c2f (PR #99, tylko build/wydania, bez wpływu
na automatyzacje). Rozwija `household-events.md` (decyzje E1–E13 zostają w mocy), korzysta z `events-mcp-fill.md`
(zdarzenia i narzędzia w pluginach), `jarvis-v1.md` (bramka MCP, delegowane tokeny, potwierdzenia D11), `homemix-2.md`
(manifest dodatków) i `jarvis-model-per-scope.md` (który model odpowiada w bloku „Zapytaj Jarvisa”).
Spec biznesowa: `specs/automation/automations.md` (2026-12-07) → `/spec-debate`.

## 0. Cel (właściciel, 2026-12-07)

1. Automatyzacje reagują na zdarzenia domu lub konta, przetwarzają dane, wysyłają je dalej (powiadomienia, Jarvis) i
   sterują urządzeniami oraz aplikacjami domu lub konta.
2. **Bez wykonywania kodu.** Żadnej piaskownicy JS/Python. Siła bierze się z **odkrywania**: HomeApps zna strukturę danych
   każdego zdarzenia i każdego narzędzia MCP, więc edytor podpowiada pola, a wartości można porównywać, filtrować i
   osadzać w tekście.
3. **Sceny** spinają wiele automatyzacji w jeden przebieg.
4. Edytor node w stylu n8n, ale przyjazny domownikowi („ustaw grzejnik w salonie, gdy temperatura < 19°C”).
5. **n8n zostaje opcjonalnym rozszerzeniem** dla deweloperów (webhooki EV-2 + bramka MCP już działają), nie wymaganą
   częścią smart home.

Poza zakresem: wykonywanie kodu, pętle i rekurencja w grafie, publiczne (międzydomowe) automatyzacje, zdalne źródła MCP
(E13: później).

## 1. Stan dziś (master 9988c2f)

Silnik już jest (household-events EV-3/EV-5, wydanie 3.1.x), w serwisie **Jarvis**:

| Element | Dziś |
|---|---|
| Model | `Automation` (dom albo konto), `AutomationRun` (unikalna para automatyzacja + zdarzenie) |
| Przepływ | **liniowy**: 1 wyzwalacz → opcjonalny warunek (I/LUB, ≤ 10 reguł) → akcje `then` / `else` (≤ 10) |
| Wyzwalacz | zdarzenie z busa (`source`, `eventType`, opcjonalnie urządzenie), zbocze (`changed`, `roseTo`, `fellTo`), okno godzin |
| Porównania | `lt, lte, gt, gte, eq, neq, contains`; pole z danych zdarzenia (ścieżka z kropkami) |
| Akcje | `mcp_tool` (przez bramkę jako aktor `automation:{id}`), `notify`, `webhook` |
| Katalog | `CatalogTrigger` (pola zdarzeń: **płaskie**, `string/integer/number/boolean`), `CatalogAction` (narzędzia z `inputSchema`) |
| Uprawnienia | E9 (Admin+ dla domu, Member dla siebie albo prośba o zgodę), E12 przełącznik „Automatyzacje mogą zmieniać”, potwierdzenie akcji przy zapisie (hash akcji) |
| Bezpieczeństwo | 5 przebiegów/min na automatyzację, głębokość łańcucha 3, guard „ta sama automatyzacja”, limit 15 s, wyłączenie po 5 błędach |
| UI | strona listy + formularz `FlowEditor.vue` / `ActionEditor.vue` (bez kanwy) |

Czego brakuje względem celu: wyzwalacza ręcznego i czasowego, przekazywania **wyników** akcji do kolejnych kroków (dziś
wynik narzędzia ginie), wartości osadzanych w tekście, filtrowania list, schematów danych z list/obiektów oraz schematów
**wyjścia** narzędzi (bramka przepuszcza `outputSchema`, ale żadne źródło go nie deklaruje), bloku Jarvisa, scen i edytora
node.

**Kierunek: rozwinąć to, co jest, nie budować obok.** Ten sam agregat, ten sam silnik, te same zasady uprawnień; liniowy
przepływ staje się szczególnym przypadkiem grafu.

## 2. Model danych

```mermaid
erDiagram
    AUTOMATION ||--o{ AUTOMATION_RUN : "przebiegi"
    AUTOMATION_RUN ||--o{ RUN_STEP : "kroki (w JSON)"
    SCENE ||--o{ AUTOMATION : "węzły automatyzacji"
    SCENE ||--o{ AUTOMATION_RUN : "przebieg sceny = rodzic"
    AUTOMATION {
        guid id
        scope dom_lub_konto
        guid householdId
        guid authorUserId
        guid effectiveUserId
        string name
        int graphVersion
        json graph
        string confirmedActionsHash
        datetime nextRunAt
    }
    AUTOMATION_RUN {
        guid id
        guid automationId
        guid triggerEventId
        guid parentRunId
        status status
        json steps
    }
```

### 2.1 Automatyzacja

- Zostaje `Automation` (zakres dom/konto, autor, prawa efektywne, zgoda, włączona, licznik błędów). Pola
  `TriggerJson` / `ConditionJson` / `ActionsJson` zastępuje **jeden** `GraphJson` + `GraphVersion = 2`.
- Graf = `nodes` + `edges`. Węzeł: `id` (krótki, nadany przez edytor, np. `pogoda`), `type` (z katalogu bloków, 3),
  `config`, pozycja na kanwie. Krawędź: `from` (węzeł + port, np. `jezeli.tak`) → `to` (węzeł).
- **Dokładnie jeden wyzwalacz** na automatyzację (A2). Kilka wyzwalaczy = scena.
- **Tylko drzewo**: bez pętli i „dla każdego” (A3), każdy węzeł ma najwyżej jedno wejście, a wyjście może prowadzić do
  kilku równoległych bloków (A11); bloków łączących gałęzie nie ma. Listy obsługuje blok Filtr i funkcje wyrażeń.
- Migracja: każda dzisiejsza automatyzacja to graf `wyzwalacz → Jeżeli → (tak: akcje) / (nie: akcje)`; konwersja w
  migracji danych, zachowuje hash potwierdzonych akcji (liczony z akcji grafu), więc nic nie wymaga ponownej zgody.

Przykład (szkic formatu, nie kod):
```
wyzwalacz:  zdarzenie devices / state.changed, urządzenie „Stacja salon”, pole temperature, zbocze fellTo
jezeli:     {{trigger.data.temperature}} < 19
  tak →  mcp:  devices_set { device: „Grzejnik salon”, control: target, value: 21 }
         powiadom: „Zimno w salonie ({{trigger.data.temperature | round 1}}°C), ustawiłem grzejnik na 21°C”
```

### 2.2 Scena

Scena (A1) = **graf, w którym węzłami są automatyzacje** (czarne skrzynki) plus bloki przepływu (Jeżeli, Filtr).
- Ma własne wyzwalacze (jeden lub więcej: ręczny, czasowy, zdarzenie). To odpowiedź na „kilka wyzwalaczy, jeden przebieg”.
- Węzeł „Automatyzacja X” uruchamia automatyzację, która ma wyzwalacz **Ręczny** (tylko takie da się wołać), z jej
  parametrami wejściowymi (2.3); wynik automatyzacji (jej blok „Wynik”, 3.4) jest dostępny dla kolejnych węzłów sceny.
- Przebieg sceny to przebieg-rodzic; przebiegi automatyzacji dostają `parentRunId`. Historia sceny pokazuje oba poziomy.
- Scena nie zawiera scen (A15). Ten sam silnik i ten sam format grafu; scena to `Automation` z `kind = scene`, nie nowy
  serwis ani nowy agregat (lean).
- Zgoda i prawa: scena działa z prawami swojego właściciela; każda wołana automatyzacja i tak działa ze **swoimi**
  prawami efektywnymi i swoimi potwierdzeniami (scena nie podnosi uprawnień). Scena domowa od Membera = prośba o zgodę (E9).

Uwaga do E8: wtedy „scena” znaczyła „zapisany zestaw stanów urządzeń”. Właściciel definiuje ją teraz jako złożenie
automatyzacji. Zestaw stanów („Wieczór”: światła 30%, rolety w dół) to po prostu automatyzacja z wyzwalaczem Ręcznym i
kilkoma akcjami, więc osobny byt nie jest potrzebny.

### 2.3 Parametry wejściowe automatyzacji ręcznej

Automatyzacja z wyzwalaczem Ręcznym może zadeklarować do 5 parametrów (`nazwa`, typ `string/number/boolean/wybór`,
domyślna wartość). Przycisk „Wykonaj” pyta o nie, Jarvis podaje je z rozmowy, scena z wcześniejszych węzłów. W wyrażeniach:
`{{input.pokoj}}`.

## 3. Katalog bloków

### 3.1 Wyzwalacze

| Blok | Konfiguracja | Dane dla kolejnych węzłów | Uwagi |
|---|---|---|---|
| **Ręczny** | parametry wejściowe (2.3), kto może uruchomić (A6) | `input.*`, `trigger.by` (osoba), `trigger.via` (`app` / `jarvis` / `scene`) | przycisk w aplikacji, narzędzie bramki `automations_run`, węzeł sceny |
| **Akcja z aplikacji** | źródło + typ zdarzenia z katalogu, opcjonalnie urządzenie, zbocze, okno godzin (jak dziś) | `trigger.data.*` wg schematu zdarzenia, `trigger.source`, `trigger.at` | dowolne źródło: urządzenia, rdzeń, pluginy, dodatki |
| **Czasowy** | „codziennie o 17:00”, „w dni tygodnia o …”, „co N minut/godzin” (min. A9) | `trigger.at`, `trigger.slot` | strefa czasowa domu lub konta (A10) |

Czasowy nie wymaga cron-a w UI: trzy proste tryby. Pod spodem `nextRunAt` liczone przy zapisie i po każdym przebiegu.

### 3.2 Przepływ

| Blok | Co robi | Porty | Domyślnie |
|---|---|---|---|
| **Jeżeli** | warunki I/LUB (≤ 10): `==, !=, <, <=, >, >=`, „zawiera”, „nie zawiera”, „zaczyna się od”, „jest puste”, „pasuje do listy” | `tak`, `nie` | dane płyną dalej bez zmian; blok tylko **przepuszcza albo zatrzymuje** gałąź |
| **Filtr** | z listy (ścieżka, np. `{{nodes.zadania.result.items}}`) zostawia elementy spełniające warunek na polach elementu | jedno wyjście | **nie blokuje**: zwraca `items` (może być pusta) i `count`; zatrzymanie robi kolejny Jeżeli (`count > 0`) |

### 3.3 Akcje i zapytania

| Blok | Co robi | Wynik w kontekście |
|---|---|---|
| **MCP Tool Call** | woła wybrane narzędzie przez bramkę (aktor `automation:{id}`), argumenty z formularza wg `inputSchema`, każde pole może zawierać wyrażenia | `nodes.<id>.result` (zgodnie z `outputSchema`, 4) |
| **Zapytaj Jarvisa** | prompt z osadzonymi wartościami; Jarvis odpowiada modelem wg kolejności dom → konto → serwer; może używać tylko narzędzi dozwolonych na węźle (A7) | `nodes.<id>.text`; opcjonalnie `nodes.<id>.json`, gdy autor poda prosty schemat odpowiedzi (np. `{ decyzja: boolean, powod: string }`) |
| **Powiadomienie** (jest) | push/toast do wybranych osób; tytuł i treść z wyrażeniami | `nodes.<id>.sent` |
| **Wyślij webhook** (jest) | POST z HMAC (EV-2) z treścią z wyrażeń; droga do n8n i aplikacji trzecich | `nodes.<id>.status` |
| **Automatyzacja** (tylko w scenie) | uruchamia automatyzację ręczną z parametrami | `nodes.<id>.result` (jej blok Wynik) |

### 3.4 Wynik

Opcjonalny blok końcowy automatyzacji ręcznej: mapa `nazwa → wyrażenie`. To widzi scena i Jarvis („wykonałem, wynik: …”).

### 3.5 Czego świadomie nie ma

Kod (JS/Python), pętle, „dla każdego elementu wykonaj”, zmienne globalne, czekanie/opóźnienie (później, jako zapisany
stan przebiegu wznawiany przez harmonogram, zgodnie z E10), równoległość asynchroniczna i łączenie gałęzi (A11).

## 4. Odkrywanie schematów (indeks)

Edytor podpowiada pola tylko wtedy, gdy zna kształt danych. Indeks to rozszerzony dzisiejszy katalog
(`/jarvis/api/v1/automations/catalog?scope=…`), przefiltrowany rolą i zgodami jak dziś.

| Skąd | Dziś | Zmiana |
|---|---|---|
| Zdarzenia urządzeń | deskryptor `homeapps.device/1` | bez zmian, mapowane na schemat |
| Zdarzenia dodatków (`homemix.json` → `events.publishes[].data`) | pola płaskie | + `array` (z `items`) i `object` (z `properties`), głębokość ≤ 3 |
| Zdarzenia pluginów (manifest) i rdzenia (adaptery Events) | pola płaskie | jak wyżej; tytuły po polsku przy polach (zaległy follow-up z events-mcp-fill) |
| Narzędzia: wejście | `inputSchema` | bez zmian |
| Narzędzia: **wyjście** | brak | `outputSchema` + `structuredContent` (standard MCP): kit pluginów, Devices, rdzeń, manifest HomeMix (`tools[].output`) |
| Narzędzia bez `outputSchema` | brak | **próbka** (A5): w edytorze „Pobierz przykład” woła narzędzie tylko-do-odczytu teraz, z prawami edytującego; schemat wywnioskowany z odpowiedzi, zapisany w indeksie z wersją źródła |
| Jarvis | brak | `text` zawsze; `json` wg schematu podanego na węźle |

Zasady:
- Schemat ma wersję (hash źródła + wersja dodatku/pluginu). Gdy źródło zmieni schemat, automatyzacje używające
  nieistniejących pól dostają ostrzeżenie w edytorze i na karcie („pole `temp` zniknęło w Pogoda 1.3.0”); przebieg z
  brakującym polem kończy się błędem kroku, a nie cichym `null`.
- Próbka nigdy nie woła narzędzi zmieniających dane. Odpowiedź próbki nie jest zapisywana (tylko schemat), żeby indeks
  nie trzymał danych domu.
- Indeks jest liczony na żądanie i trzymany w pamięci krótko (np. 5 min) per zakres; unieważnia go instalacja/aktualizacja
  dodatku i zmiana urządzeń (zdarzenia z busa).

## 5. Wartości i wyrażenia w tekście

Jedna składnia wszędzie (argumenty narzędzi, warunki, powiadomienia, prompt Jarvisa, webhook): `{{ ścieżka | funkcja arg }}`.

- **Ścieżki:** `trigger.*`, `input.*`, `nodes.<id>.*`, `now`, `household.name`, `me.name`; indeksy list `items[0]`,
  `items[-1]`.
- **Funkcje (biała lista, bez kodu, A4):** tekst `upper, lower, trim, truncate n, default x`; liczby `round n, add x,
  sub x, mul x, div x, abs`; listy `count, first, last, join ", ", pluck pole, sum, min, max, avg, sort pole`;
  czas `date "HH:mm"`, `ago`, `plusMinutes n`.
- Cały argument będący jednym wyrażeniem zachowuje typ (`{{trigger.data.temperature}}` → liczba); wyrażenie wewnątrz
  tekstu daje tekst.
- Edytor: drzewo „Dane” (z indeksu, tylko węzły wcześniejsze w grafie); kliknięcie/przeciągnięcie pola wstawia
  `{{…}}`; podgląd wartości z ostatniego przebiegu lub próby. Błędna ścieżka = czerwone podkreślenie już przy zapisie.
- Parser własny, mały (ścieżka + łańcuch funkcji), bez silnika szablonów z pętlami i bez `eval`. Limit długości
  wyniku per pole (powiadomienie 500 znaków, prompt 4000, argument 2000).

## 6. Uprawnienia i delegowane tokeny

Bez zmian w zasadach, rozszerzone o nowe bloki:

1. **Prawa efektywne** (E9): automatyzacja działa z prawami autora albo zatwierdzającego admina; sprawdzane przy każdym
   przebiegu (utrata roli = błąd kroku, po 5 błędach wyłączenie).
2. **Akcje przez bramkę** (E11) z delegowanym tokenem osoby efektywnej, aktor `automation:{id}` (scena: `scene:{id}` +
   `automation:{id}` przy wołanych). Bramka sprawdza rolę, zgody dodatków, przełącznik „Automatyzacje mogą zmieniać” (E12).
3. **Potwierdzenia przy zapisie** (2.24): lista akcji zmieniających dane do zatwierdzenia; zmiana akcji (także argumentów)
   = nowe potwierdzenie. Akcji „nigdy” (konta, domy) nie ma w katalogu.
4. **Zapytaj Jarvisa** (A7): Jarvis w automatyzacji nie może poprosić o potwierdzenie, więc domyślnie dostaje tylko
   narzędzia tylko-do-odczytu; narzędzia zmieniające dane wyłącznie z listy wybranej na węźle, a samo wybranie narzędzia
   jest zgodą (A7; zmiana listy = nowy hash potwierdzeń, a w domu od Membera nowa prośba o zgodę admina).
   Rozmowa nie trafia do czatów osób; zapis w historii przebiegu.
5. **Ręczne uruchomienie** (A6): przycisk widzą osoby, które widzą automatyzację; uruchomienie automatyzacji domowej przez
   Membera wykonuje ją z prawami efektywnymi (tak działa „przycisk sceny”), dlatego admin może zawęzić „kto może
   uruchomić” do adminów. Jarvis woła `automations_run` w imieniu osoby z rozmowy i podlega tej samej regule.
6. **Próbka schematu** (4) zawsze z prawami osoby edytującej, nie efektywnymi.
7. **Gość** domu: nie tworzy, nie edytuje; uruchamia tylko automatyzacje oznaczone „dla gości” (domyślnie żadne).

## 7. Limity i bezpieczeństwo

| Ryzyko | Ograniczenie |
|---|---|
| Pętle zdarzeń (automatyzacja → zdarzenie → ta sama) | zostaje: guard korelacji, głębokość łańcucha ≤ 3, 5 przebiegów/min; graf bez cykli (walidacja przy zapisie) |
| Scena woła scenę / automatyzacja woła scenę | zakazane (A15); głębokość scena → automatyzacja = 1 |
| Zbyt duży graf | ≤ 30 węzłów, ≤ 10 warunków w Jeżeli/Filtrze, graf ≤ 32 KB JSON |
| Długie przebiegi | 15 s na krok, 60 s na przebieg (dziś 15 s na całość); scena 120 s |
| Wielkie listy | Filtr przyjmuje ≤ 500 elementów, oddaje ≤ 100; kontekst przebiegu ≤ 64 KB (nadmiar = błąd kroku, nie obcinanie po cichu) |
| Koszt modelu | węzeł Jarvisa liczy się do `DailyBudgetUsd` (gdy model serwera), limit np. 50 wywołań/dzień na dom i 20 na konto (A8) |
| Wyzwalacz czasowy co minutę | minimalny odstęp (A9); harmonogram rozkłada start w obrębie minuty |
| Zalew ręcznych uruchomień | 5/min na automatyzację (ten sam licznik) |
| Wyciek danych przez webhook/Jarvisa | webhook tylko na zarejestrowane adresy (EV-2, SSRF), model wg M4/M6 |
| Zmiana schematu źródła | ostrzeżenie + błąd kroku (4) |
| Błędy powtarzalne | zostaje: wyłączenie po 5 kolejnych błędach + powiadomienie adminów |

## 8. Wykonywanie i historia

- **Jeden silnik w Jarvisie** (E10): wyzwolenie → przejście grafu od wyzwalacza poziomami głębokości, synchronicznie
  (A11) → wynik
  na bus (`automation.run.completed` / `failed`, już są).
- Kontekst przebiegu: `trigger`, `input`, `nodes.<id>` (wyniki kolejnych kroków), tylko w pamięci przebiegu.
- **Ręczny:** `POST /automations/{id}/run` (z parametrami) i narzędzie bramki `automations_run`; sygnał z nowym `eventId`.
- **Czasowy:** usługa w tle w Jarvisie co minutę bierze automatyzacje z `nextRunAt <= teraz`; `triggerEventId` liczony z
  (automatyzacja, slot czasu), więc dzisiejsza unikalność przebiegów chroni przed podwójnym startem po restarcie.
  Przebiegi przegapione (serwer wyłączony) nie są nadrabiane, poza ostatnim, jeśli minęło < 15 min.
- **Próba w edytorze** (A12): „Wykonaj próbę” na przykładowym zdarzeniu (ostatnie prawdziwe z busa lub próbka); akcje
  zmieniające dane są **pomijane** i pokazane jako „pominięto (próba)”, odczyty i Jarvis działają naprawdę.
- **Historia:** `AutomationRun` dostaje `Steps` (JSON): węzeł, status (ok / pominięto / zatrzymano / błąd), czas, skrót
  wyniku ≤ 1 KB, błąd. Retencja (A14): ostatnie 50 przebiegów lub 7 dni na automatyzację. Skróty wyników widzą tylko osoby,
  które mogą edytować automatyzację (mogą zawierać dane domu).
- Widok przebiegu na kanwie: ścieżka podświetlona, przy węźle status i skrót danych (jak „Executions” w n8n).

## 9. Układ UI edytora

Strona „Automatyzacje” (karta domu i „Moje automatyzacje” konta) zostaje jako lista kart z przełącznikiem, „Wykonaj”,
historią i statusem zgody. Nowy jest edytor (zastępuje formularz `FlowEditor.vue`).

```
┌──────────────────────────────────────────────────────────────────────────────────┐
│ ← Grzanie w salonie    [Dom: Akademik ▾]  ● Włączona   [Próba] [Historia] [Zapisz] │
├──────────────┬───────────────────────────────────────────────┬───────────────────┤
│ BLOKI        │                                               │ USTAWIENIA WĘZŁA  │
│ Wyzwalacze   │   (Stacja salon:      ──▶ ( Jeżeli    ) ─tak─▶ │ Jeżeli            │
│  ▸ Ręczny    │    temperatura spada)      temp < 19          │ I / LUB           │
│  ▸ Z aplikacji│                              │nie             │ [pole] [<] [19]   │
│  ▸ Czasowy   │                    (MCP: Grzejnik = 21) ──▶ (Powiadom) │ + warunek    │
│ Przepływ     │                                               ├───────────────────┤
│  ▸ Jeżeli    │                                               │ DANE              │
│  ▸ Filtr     │                                               │ ▾ trigger.data    │
│ Akcje        │                                               │    temperature 18.2│
│  ▸ MCP Tool  │                                               │    humidity    41 │
│  ▸ Jarvis    │                                               │ ▾ nodes.pogoda    │
│  ▸ Powiadom  │                                               │    result.items[] │
│  ▸ Webhook   │   [minimapa]                   [− 100% +]     │ (klik = {{…}})    │
└──────────────┴───────────────────────────────────────────────┴───────────────────┘
```

- Kanwa: biblioteka **Vue Flow** (A13: zgoda właściciela na instalację). Węzły w kolorach grup, porty `tak/nie`.
- Panel ustawień generowany ze schematów (`inputSchema` → formularz PrimeVue), każde pole tekstowe przyjmuje `{{…}}`.
- Drzewo „Dane” z indeksu z wartościami z ostatniej próby/przebiegu.
- Błędy walidacji przy węźle (czerwona obwódka) i lista nad przyciskiem Zapisz.
- **Telefon** (A16): ten sam graf jako pionowa lista kart (jak Skróty na iPhonie), gałęzie „tak/nie” i równoległe
  wcięte pod blokiem, „+ dodaj krok” pod kartą, ustawienia karty na pełnym ekranie, drzewo „Dane” jak na komputerze;
  kanwa tylko do podglądu.
- Scena: ta sama kanwa, w palecie zamiast akcji grupa „Twoje automatyzacje” (tylko ręczne).
- Edycja przez Jarvisa („zrób automatyzację: gdy …”) później: Jarvis składa graf, osoba zatwierdza go w edytorze.

## 10. n8n jako rozszerzenie

Bez nowej pracy po stronie HomeApps poza dokumentacją:
- n8n słyszy zdarzenia przez webhooki EV-2 (działa u właściciela od 2026-12-04) i woła narzędzia przez `/jarvis/mcp`.
- Automatyzacja może przekazać pracę do n8n blokiem „Wyślij webhook” (np. gdy potrzebny kod lub zewnętrzne API).
- `docs/`: krótki przewodnik „HomeApps + n8n” z gotchami (Webhook POST, Authentication None, „Using JSON”, zgoda na
  events + host webhooka).

## 11. Etapy

| Etap | Zakres | Daje |
|---|---|---|
| AU-0 | Graf v2 w `Automation` + migracja liniowych przepływów, silnik przechodzi graf (te same bloki co dziś), kroki w historii, stary formularz zapisuje graf | fundament bez zmiany dla użytkownika |
| AU-1 | Wyzwalacze Ręczny (przycisk, parametry, `automations_run` w bramce) i Czasowy (harmonogram, strefy) | dwa nowe wyzwalacze |
| AU-2 | Wyrażenia `{{…}}`, wyniki MCP Tool Call w kontekście, blok Filtr, blok Wynik | przekazywanie danych |
| AU-3 | Indeks schematów: `array/object` w zdarzeniach, `outputSchema` w kicie, Devices, rdzeniu i manifeście HomeMix, próbka, ostrzeżenia o zmianach schematu | podpowiedzi pól |
| AU-4 | Edytor node (Vue Flow), drzewo Dane, próba, widok przebiegu na kanwie, widok listy na telefonie | nowy edytor |
| AU-5 | Blok Zapytaj Jarvisa (narzędzia z listy węzła, odpowiedź `text/json`, limity i budżet); pomiar na modelu serwera 8B: czas odpowiedzi z narzędziami, obciążenie, wiarygodność `json` → liczby limitów i limit czasu kroku (A8) | Jarvis w przepływie |
| AU-6 | Sceny (węzły automatyzacji, wiele wyzwalaczy, przebieg-rodzic) | sceny |
| AU-7 | Dokumentacja (użytkownik: automatyzacje i sceny; deweloper: schematy wyjścia, n8n) | docs |

AU-0..AU-2 można wydać bez nowego edytora (formularz dostaje pola ręczny/czasowy i podpowiedź `{{…}}`). Pluginy
(Todo, Chat, Notes, Pogoda, Pomodoro) dostają `outputSchema` w AU-3 osobnymi gałęziami w swoich repozytoriach.

## 12. Ryzyka

| Ryzyko | Skutek | Ograniczenie |
|---|---|---|
| Edytor node za trudny dla domownika | nikt poza właścicielem nie tworzy automatyzacji | szablony („gdy temperatura < X, ustaw …”), widok listy, próba z podglądem |
| Wyrażenia rosną w „język programowania” | kod tylnymi drzwiami | biała lista funkcji, bez pętli i zmiennych, większe rzeczy → n8n |
| Brak `outputSchema` u źródeł | puste podpowiedzi | próbka + ostrzeżenie w katalogu |
| Jarvis w automatyzacji niedeterministyczny | różne wyniki, koszt | tylko odczyt domyślnie, schemat `json`, limity dzienne |
| Migracja psuje działające automatyzacje | ciche wyłączenie | migracja z testem równoważności na kopiach dzisiejszych przepływów, hash potwierdzeń zachowany |
| Zakres prac | duży (Jarvis, kit, HomeMix, Devices, Web, pluginy) | etapy dają wartość osobno; AU-4 można zacząć równolegle z AU-2 na grafie z AU-0 |

## 13. Decyzje do podjęcia

- **A1** ✅ (owner 2026-12-07: tak) Nazwa „Scena” = złożenie wielu automatyzacji (zastępuje znaczenie z E8); zestaw stanów
  urządzeń to automatyzacja ręczna.
- **A2** ✅ (owner 2026-12-07: tak) Jeden wyzwalacz na automatyzację, wiele wyzwalaczy tylko w scenie.
- **A3** ✅ (owner 2026-12-07: tak) Graf bez pętli i bez „dla każdego”; listy tylko przez Filtr i funkcje list.
- **A4** ✅ (owner 2026-12-07: tak) Zakres wyrażeń: ścieżki + biała lista funkcji z 5 (w tym `add/sub/mul/div/round`),
  bez operatorów w stylu `a + b * c`.
- **A5** ✅ (owner 2026-12-07: oba) Schemat wyjścia narzędzi: deklarowany `outputSchema` + próbka dla narzędzi tylko-do-odczytu, gdy go brak.
- **A6** ✅ (owner 2026-12-07: tak) Kto uruchamia automatyzację domową ręcznie: każdy Member, który ją widzi, z opcją „tylko admini” per
  automatyzacja. (rek. tak; alternatywa: tylko Admin+)
- **A7** ✅ (owner 2026-12-07) Narzędzia Jarvisa w bloku „Zapytaj Jarvisa”: bazowo tylko odczyt; jak w innych aplikacjach z
  automatyzacją autor wybiera z listy narzędzia dla Jarvisa i **wybór = zgoda** (bez osobnego kroku potwierdzenia).
- **A8** ✅ (owner 2026-12-07: ok, do pomiaru) Limity węzła Jarvisa: start 50 wywołań/dzień na dom, 20 na konto, do budżetu
  serwera tylko przy modelu serwera (M5). Model serwera to lokalny 8B, więc liczby i limit czasu kroku ustalamy pomiarem w AU-5
  (czas odpowiedzi i obciążenie serwera), a limity są ustawiane przez Ownera serwera.
- **A9** ✅ (owner 2026-12-07: ok) Minimalny odstęp wyzwalacza czasowego: 5 min.
- **A10** ✅ (owner 2026-12-07: ok) Strefa czasowa: dom = strefa domu (R2), konto = strefa konta (`AccountTimeZone`).
- **A11** ✅ (owner 2026-12-07) Brak bloków rozdzielających i łączących dane. Z jednego węzła (wyzwalacz, Filtr, Jeżeli, akcja)
  może wychodzić kilka krawędzi do równoległych bloków; nie wykonujemy ich asynchronicznie, tylko poziomami: najpierw
  wszystkie węzły na danej głębokości grafu, potem następna głębokość (kolejność w poziomie: z góry na dół na kanwie).
  Każdy węzeł ma najwyżej jedno wejście, więc graf jest drzewem. Błąd w jednej gałęzi zatrzymuje tylko jej dalsze węzły;
  pozostałe działają dalej, a przebieg dostaje status „częściowy błąd” (moje założenie, do potwierdzenia w spec).
- **A12** ✅ (owner 2026-12-07: ok) Próba w edytorze pomija akcje zmieniające dane (osobny przycisk „Wykonaj naprawdę”).
- **A13** ✅ (owner 2026-12-07: tak, można instalować) Pakiet **Vue Flow** (MIT) dla kanwy; ADR ma go wymienić jako dozwoloną zależność.
- **A14** ✅ (owner 2026-12-07: ok) Historia: 50 ostatnich przebiegów lub 7 dni na automatyzację; skróty danych widzą tylko edytujący.
- **A15** ✅ (owner 2026-12-07: ok) Scena nie zawiera scen; automatyzacja nie woła sceny.
- **A16** ✅ (owner 2026-12-07: ok) Na telefonie edycja jako pionowa lista kart (jak Skróty na iPhonie): gałęzie wcięte pod
  blokiem, „+ dodaj krok” pod kartą, ustawienia karty na pełnym ekranie; ten sam graf co kanwa, kanwa na telefonie tylko do podglądu.

Wersję wydania ustala właściciel po zbudowaniu etapów (jak E7).
