# Tablica dev (dodatek HomeMix „devboard”)

Autor: Qwerex56 · Data: 2026-11-29 · Wersja docelowa: devboard 1.0.0 (dodatek) + HomeApps 3.x (JARVIS, 2.13) · Status: gotowa do debaty

Powstało z planu `plans/features/devboard-addon.md` (decyzje D1-D11 rozstrzygnięte 2026-11-29; D1 wg rekomendacji:
mieścimy się w limicie 20 narzędzi HomeMix). **Jeden etap**: dodatek w nowym repo `../HomeApps.DevBoard` plus jedna
mała zmiana w JARVIS-ie w HomeApps (2.13), budowane i oddawane razem.

## 1. Cel biznesowy (CO ma powstać)

Deweloper potrzebuje jednego miejsca na szybkie myśli i notatki do projektu, które jego asystent AI umie czytać,
porządkować i zamieniać w specyfikację. Tablica dev to osobisty kanban: każda tablica to projekt z kolumnami, wpisami,
tagami, komentarzami i linkami do repozytorium. Asystent (JARVIS albo Claude Code / Claude Desktop połączony przez
`/jarvis/mcp`, który jest klientem JARVIS-a) ma pełny zestaw narzędzi, a eksport tablicy nadaje się na bazę
specyfikacji biznesowej kolejnego etapu.

**Dla kogo:** każda osoba z kontem HomeApps, na swoim koncie (dodatek osobisty, nie domowy). Jej JARVIS działa w jej imieniu.
**Problem:** notatki dewelopera giną w różnych miejscach, a asystent nie ma do nich dostępu ani nie może ich skomentować.
**Efekt:** w kilka sekund dopisuję myśl do DRAFT; asystent widzi tablicę, komentuje, przenosi wpisy, zna stan PR-ów i
oddaje gotowy Markdown pod speckę.

## 2. Wymagania funkcjonalne i kryteria akceptacji (Given / When / Then)

### 2.1 Dodatek na koncie
- **Given** osoba zalogowana **When** dodaje „Tablica dev” ze sklepu lub z linku do repo **Then** dodatek instaluje się tylko na jej koncie; w domu nie da się go zainstalować.
- **Given** dodatek na koncie osoby A **When** osoba B (także z tego samego domu) przegląda HomeApps **Then** nie widzi tablic A ani w aplikacji, ani przez swojego JARVIS-a.

### 2.2 Tablice
- **Given** brak tablic **When** tworzę tablicę z nazwą (wymagana, do 80 znaków), opcjonalnym opisem i linkiem do repo **Then** tablica powstaje z kolumnami `DRAFT · READY · WORKING ON · DONE`, a DRAFT jest kolumną wejściową.
- **When** zmieniam nazwę, opis lub repo tablicy **Then** zmiana jest widoczna od razu.
- **When** archiwizuję tablicę **Then** znika z listy głównej, jest w „Archiwum” i da się ją przywrócić.
- **When** usuwam tablicę **Then** muszę wpisać jej nazwę; po potwierdzeniu znikają jej wpisy i komentarze.

### 2.3 Kolumny
- **When** dodaję, zmieniam nazwę lub przestawiam kolumnę **Then** tablica pokazuje nowy układ.
- **When** ustawiam inną kolumnę jako wejściową **Then** nowe wpisy trafiają do niej.
- **When** usuwam kolumnę z wpisami **Then** muszę wskazać kolumnę, do której przejdą wpisy; nie da się usunąć ostatniej kolumny.

### 2.4 Wpisy
- **When** wpisuję tytuł (wymagany, do 120 znaków) i Enter w szybkim polu **Then** wpis pojawia się na górze kolumny wejściowej.
- **When** dodaję wpis z opisem (do 2000 znaków, Markdown bez HTML i obrazków), tagami i linkami **Then** wszystko zapisuje się we wpisie.
- **When** przeciągam kartę do innej kolumny albo na inne miejsce w kolumnie (na telefonie: „Przenieś do…”) **Then** wpis zostaje tam po odświeżeniu, a historia wpisu zapisuje przeniesienie.
- **When** usuwam wpis **Then** po potwierdzeniu znika razem z komentarzami.

### 2.5 Tagi
- **Given** nowa tablica **Then** ma gotowe tagi: `pomysł`, `feature`, `bug`, `dług-tech`, `pytanie`, `ui-ux`, `wydajność`, `docs`, `research`, `blokada`.
- **When** dodaję tag własny tablicy (nazwa do 24 znaków, kolor z palety) **Then** mogę nim oznaczać wpisy tej tablicy.
- **When** usuwam tag własny **Then** znika ze wszystkich wpisów tablicy. Gotowych tagów nie da się usunąć, można je ukryć na tablicy.

### 2.6 Linki do repozytorium ze stanem
- **When** dodaję do wpisu link (do 10) **Then** dodatek rozpoznaje rodzaj z adresu GitHuba: repo, PR, issue, commit; inne adresy to „link”.
- **Given** link do PR/issue/commitu w GitHubie **When** otwieram wpis lub tablicę, a stan sprawdzano ponad 10 minut temu **Then** widzę plakietkę ze stanem: PR otwarty / szkic / scalony / zamknięty, issue otwarte / zamknięte, commit z pierwszą linią opisu, oraz datę sprawdzenia.
- **When** klikam „Odśwież stan” **Then** stan linków tablicy pobiera się od nowa.
- **Given** GitHub odmawia (limit, brak dostępu) **Then** widzę ostatni znany stan z datą i komunikat „GitHub chwilowo nie odpowiada”, bez ponownych prób przez 15 minut.
- **Given** wklejony w ustawieniach osobisty token GitHuba (opcjonalny, z ostrzeżeniem „daj mu tylko odczyt”) **Then** działa też stan linków z prywatnych repo; bez tokenu tylko publiczne.

### 2.7 Komentarze
- **When** dodaję komentarz pod wpisem (do 2000 znaków) **Then** widać go z moim imieniem i czasem.
- **Given** komentarz dodany przez asystenta **Then** ma etykietę „JARVIS · w imieniu <osoba>”, wyraźnie inną niż komentarz osoby.
- **When** poprawiam lub usuwam komentarz **Then** zmiana jest widoczna od razu (usunięcie z potwierdzeniem).

### 2.8 Szukanie i filtry
- **When** wpisuję tekst albo wybieram tagi, kolumnę, „z linkami”, „otwarte PR-y” lub „z komentarzem JARVIS-a” **Then** tablica pokazuje tylko pasujące wpisy (tekst szuka w tytule, opisie i komentarzach).

### 2.9 Eksport pod specyfikację
- **When** klikam „Eksport” **Then** dostaję Markdown do skopiowania lub pobrania (.md): nazwa i opis projektu, repo, potem kolumny (albo grupowanie po tagach) z wpisami: tytuł, opis, tagi, linki ze stanem, komentarze z autorem.
- **When** wybieram kolumny (np. bez DONE) i „bez komentarzy” **Then** eksport zawiera tylko to.

### 2.10 JARVIS: narzędzia
- **Given** osoba zgodziła się przy instalacji na JARVIS-a **Then** jej JARVIS (i Claude przez `/jarvis/mcp`) widzi narzędzia `devboard_*` dla jej konta: odczyt (`boards`, `board`, `entry`, `search`, `activity`, `export`, `summary`) i zmiany (`board_save`, `board_delete`, `column_save`, `column_delete`, `entry_add`, `entry_update`, `entry_move`, `entry_delete`, `tag_save`, `tag_delete`, `comment_add`, `comment_edit`, `comment_delete`). Razem najwyżej 20 narzędzi (limit HomeMix).
- **When** asystent wskazuje tablicę, kolumnę lub wpis nazwą zamiast klucza i pasuje kilka **Then** odpowiedź podaje kandydatów i nic nie zmienia.
- **When** asystent woła `entry_add` lub `entry_move` z listą do 10 wpisów **Then** wszystkie zapisują się w jednym wywołaniu.
- **When** asystent woła `board_delete` **Then** musi podać nazwę tablicy jako potwierdzenie.
- **When** asystent woła `export` dla dużej tablicy **Then** dostaje ją w częściach po najwyżej 4000 znaków („część 1/4, wywołaj z part=2”) i z kompletem danych po złożeniu.
- **When** asystent woła `activity` z `since` **Then** dostaje nowe wpisy, przeniesienia i komentarze od tej chwili z autorami oraz znacznik `now` na następny raz; bez `since`: ostatnie 7 dni.
- **When** asystent woła `entry` **Then** dostaje cały wpis z komentarzami, a stan do 5 linków GitHuba jest odświeżany.
- Opisy narzędzi mówią asystentowi: „na początku pracy z projektem wywołaj `devboard_activity`”, „do specyfikacji użyj `devboard_export`”.

### 2.11 Na żywo i powiadomienia
- **Given** otwarta tablica **When** asystent doda wpis lub komentarz **Then** tablica pokazuje go bez odświeżania strony, z kropką „nowe”.
- **When** asystent skomentuje lub doda wpis **Then** właściciel dostaje jeden push na tablicę („JARVIS skomentował: <tytuł>”; kolejne zastępują poprzedni), chyba że wyłączył to w ustawieniach dodatku.

### 2.12 Widżety
- **Then** dodatek ma widżety na konto: Small „DRAFT: 7 · nowe od JARVIS-a: 2” dla wybranej tablicy, Medium z 3 najnowszymi wpisami DRAFT; klik otwiera tablicę.

### 2.13 JARVIS pamięta decyzję potwierdzenia (zmiana w HomeApps)
- **Given** JARVIS w czacie lub głosem chce wywołać narzędzie, które wymaga potwierdzenia **When** osoba klika „Tak, nie pytaj więcej” **Then** narzędzie się wykonuje, a kolejne wywołania tego narzędzia przez JARVIS-a tej osoby idą bez pytania, na stałe.
- **When** osoba otwiera ustawienia JARVIS-a **Then** widzi listę „Narzędzia bez pytania” i może z niej usunąć narzędzie; od tej chwili JARVIS znów pyta.
- Działa dla każdego narzędzia (dodatki, pluginy, urządzenia), dotyczy tylko tej osoby; inne osoby i domy bez zmian. Przełącznik „Pytaj / Nie pytaj” urządzeń działa jak dotąd.

### 2.14 Czego NIE wolno
- Nikt poza właścicielem konta (także admin serwera w aplikacji) nie widzi tablic ani tokenu GitHuba.
- Dodatek łączy się wyłącznie z `api.github.com`; token nigdy nie trafia do eksportu ani do odpowiedzi narzędzi.
- Asystent nie może zmienić ustawień dodatku (token, push) ani listy „Narzędzia bez pytania”.

## 3. Przepływ użytkownika i oczekiwany UX

1. Lista tablic: karty z nazwą, licznikami per kolumna, repo; „Nowa tablica”; pusty stan „Nie masz jeszcze tablic. Utwórz pierwszą dla swojego projektu.”
2. Tablica: kolumny obok siebie (telefon: jedna kolumna + przełącznik kolumn), szybkie pole na górze kolumny wejściowej, filtry nad kolumnami, przycisk „Eksport”, „Odśwież stan”.
3. Karta: tytuł, tagi (kolorowe chipy), plakietki linków, liczba komentarzy, kropka „nowe”.
4. Wpis w panelu bocznym: tytuł, opis (Markdown), tagi, linki ze stanem, historia przeniesień, komentarze, pole komentarza.
5. Ustawienia tablicy: kolumny, tagi, repo, archiwizacja, usunięcie. Ustawienia dodatku: token GitHuba, push.

**Komunikaty i teksty:** po polsku, wygląd `@home-apps/css` / bloki `@home-apps/vue`, jasny i ciemny motyw.
**JARVIS:** pełny CRUD jak w 2.10, w imieniu właściciela konta; komentarze oznaczone jako JARVIS.

## 4. Na co trzeba uważać

- **Uprawnienia:** tylko właściciel konta; zmiany asystenta wymagają zgody na JARVIS-a przy instalacji.
- **Edge-case'y:** równoczesna zmiana tego samego wpisu w aplikacji i przez asystenta (konflikt wersji: ponów albo komunikat „Wpis zmienił się w międzyczasie”); usunięcie kolumny wejściowej (wejściową staje się pierwsza); link do usuniętego repo/PR (stan „niedostępny”); duplikaty nazw tablic (dozwolone, asystent dostaje kandydatów).
- **Prywatność i dane:** odinstalowanie zostawia dane 30 dni (zasady HomeMix); token GitHuba w danych konta, widoczny tylko dla właściciela.
- **Wydajność / skala:** do 1000 wpisów i 1000 komentarzy na osobę (limit HomeMix, do podniesienia w konfiguracji przez Ownera); limit GitHuba 60 zapytań/h bez tokenu, 5000/h z tokenem.
- **Integracje:** HomeMix (dane, realtime, push, narzędzia-skrypty, `fetch` do api.github.com), JARVIS (2.13), sklep HomeMix.

## 5. Poza zakresem

- Tablice domowe i wspólne tablice kilku osób (później, osobna wersja).
- GitLab/Bitbucket ze stanem (tylko adres).
- Zmiany limitów HomeMix (20 narzędzi, 4000 znaków odpowiedzi, `destructive` dla skryptów).
- Odróżnianie JARVIS-a od Claude łączącego się przez bramkę.
- Powiadomienia wysyłane do klienta MCP (Claude widzi zmiany przez `activity`).
- Załączniki i obrazki we wpisach.
