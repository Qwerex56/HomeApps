# Tablica dev w domu (devboard 1.1)

Autor: Qwerex56 · Data: 2026-12-01 · Wersja docelowa: devboard 1.1.0 (dodatek, repo `../HomeApps.DevBoard`) · Status: szkic

Rozszerza `specs/devboard.md` (1.0, tylko konto osobiste). Wszystko z 1.0 działa dalej bez zmian na koncie; ta
specyfikacja opisuje tylko instalację w domu i wspólne tablice. **Jeden etap**, bez zmian w rdzeniu HomeApps/HomeMix.

Decyzje właściciela (2026-12-01):
- **Prywatność miękka:** dostęp do tablic pilnuje dodatek (aplikacja i narzędzia JARVIS-a), nie serwer. HomeMix w domu
  nie ma uprawnień per dokument: każdy domownik technicznie może odczytać wspólne dane dodatku przez API. Dodatek mówi
  o tym uczciwie (2.9).
- **Dwie role na tablicy:** edytor i czytelnik.
- **Goście domu** mogą być dodani do tablicy, tylko jako czytelnicy.

## 1. Cel biznesowy (CO ma powstać)

Kilka osób z jednego domu pracuje nad wspólnym projektem i chce mieć jedną tablicę dev: wspólne wpisy, komentarze,
stan PR-ów i eksport pod specyfikację, z JARVIS-em każdej z tych osób. Tablica należy do osoby, która ją założyła;
inni domownicy widzą ją dopiero, gdy zostaną do niej dodani.

**Dla kogo:** domownicy z rolą Member i wyżej zakładają tablice; Admin i Owner domu zarządzają wszystkimi tablicami
domu; osoby dodane do tablicy (także goście jako czytelnicy) z niej korzystają.
**Problem:** tablica 1.0 jest prywatna; nie da się nad nią pracować we dwoje ani w rodzinnym projekcie.
**Efekt:** dodaję domownika do tablicy jako edytora; on widzi tablicę u siebie i przez swojego JARVIS-a, dopisuje
wpisy i komentarze; osoby niedodane jej nie widzą.

## 2. Wymagania funkcjonalne i kryteria akceptacji (Given / When / Then)

### 2.1 Instalacja w domu
- **Given** Admin lub Owner domu **When** dodaje „Tablica dev” do domu (sklep albo link do repo) **Then** dodatek instaluje się w tym domu; instalacja na koncie osobistym działa jak w 1.0 i jest od niej niezależna.
- **Given** Member lub gość **When** próbuje zainstalować dodatek w domu **Then** nie może (zasady HomeMix).
- **Given** dodatek w domu i na moim koncie **Then** widzę go w obu miejscach osobno; tablice z konta nie pojawiają się w domu i odwrotnie.

### 2.2 Kto zarządza tablicą
- **Given** domownik z rolą Member lub wyżej **When** tworzy tablicę **Then** staje się jej **właścicielem** i jedyną osobą na liście członków.
- **Given** gość domu **When** próbuje utworzyć tablicę **Then** nie może („Goście nie zakładają tablic”).
- **Zarządzać tablicą** (nazwa, opis, repo, kolumny, tagi, członkowie, archiwizacja, usunięcie) może jej właściciel albo Admin/Owner domu.
- **Given** Admin/Owner domu **Then** widzi wszystkie tablice domu (także te, do których nie jest dodany) i może nimi zarządzać; na liście tablic jest to oznaczone („Zarządzasz jako admin domu”).
- **When** zarządzający przekazuje tablicę innemu członkowi tablicy (Member+) **Then** ten staje się właścicielem, a poprzedni zostaje edytorem.
- **Given** właściciel tablicy opuścił dom lub usunął konto **Then** tablica zostaje; zarządza nią Admin/Owner domu, który może wskazać nowego właściciela.

### 2.3 Członkowie tablicy i role
- **When** zarządzający dodaje domownika do tablicy **Then** wybiera rolę **edytor** albo **czytelnik**; gościa domu można dodać tylko jako czytelnika.
- **Edytor:** dodaje, poprawia, przenosi i usuwa wpisy, komentuje, przypina tagi i linki do wpisów. Nie zmienia kolumn, tagów tablicy, członków ani ustawień tablicy.
- **Czytelnik:** widzi tablicę, wpisy, komentarze i stan linków, może eksportować; niczego nie zmienia i nie komentuje.
- **When** zarządzający zmienia rolę lub usuwa osobę z tablicy **Then** od razu traci ona dostęp (u niej w aplikacji i przez jej JARVIS-a); jej dotychczasowe wpisy i komentarze zostają z jej imieniem.
- **Given** osoba przestała być domownikiem **Then** znika z członków wszystkich tablic tego domu.
- Lista członków pokazuje imię, awatar (inicjały) i rolę; właściciel jest oznaczony.

### 2.4 Kto co widzi
- **Given** domownik niedodany do tablicy (i nie Admin/Owner) **Then** nie widzi jej na liście tablic, w wyszukiwaniu, eksporcie, widżetach ani przez swojego JARVIS-a.
- **Given** domownik bez żadnej tablicy **Then** widzi pusty stan „Nie należysz jeszcze do żadnej tablicy. Utwórz własną albo poproś kogoś o dodanie.” (gość: bez przycisku „Nowa tablica”).

### 2.5 Wpisy, komentarze, autorzy
- Wszystko z 1.0 (kolumny, wpisy, tagi, linki, filtry, eksport) działa na tablicy domowej w granicach roli.
- **Then** każdy wpis i komentarz pokazuje autora (imię domownika); komentarz asystenta ma etykietę „JARVIS · w imieniu <osoba>” z imieniem osoby, której JARVIS działał.
- Poprawić lub usunąć komentarz może jego autor oraz zarządzający tablicą; cudzego komentarza edytor nie zmienia.
- Historia wpisu pokazuje, kto go przeniósł.
- Filtr „autor” obok istniejących filtrów; filtr „z komentarzem JARVIS-a” działa dla JARVIS-a każdej osoby.

### 2.6 Stan linków GitHuba w domu
- Token GitHuba jest osobisty: każda osoba wkleja własny w ustawieniach dodatku (w tym domu) i nikt inny go nie widzi ani nie używa.
- **When** otwieram tablicę **Then** stan linków odświeża się moim tokenem (albo bez tokenu tylko publiczne repo); odświeżony stan widzą wszyscy członkowie tablicy (z datą sprawdzenia).
- Zasady z 1.0 (10 minut, „GitHub chwilowo nie odpowiada”, 15 minut przerwy, JARVIS dostaje stan z pamięci) bez zmian.

### 2.7 Na żywo i powiadomienia
- **Given** otwarta tablica **When** inny członek albo czyjś JARVIS doda lub zmieni wpis albo komentarz **Then** widzę zmianę bez odświeżania, z kropką „nowe”.
- **When** członek tablicy doda wpis lub komentarz **Then** pozostali członkowie tablicy dostają push („Ania dodała: <tytuł>” / „JARVIS Ani skomentował: <tytuł>”), jeden na tablicę na osobę (kolejne zastępują poprzedni), chyba że ktoś wyciszył „Tablicę dev” w tym domu w ustawieniach powiadomień HomeApps (decyzja właściciela 2026-12-01, ADR 1.2; dodatek nie ma własnego przełącznika dla domu). Push nie trafia do osób spoza tablicy ani do autora zmiany.
- Ograniczenie z 1.0 zostaje: push wysyła się z otwartej aplikacji osoby, która zmianę zrobiła (albo w imieniu której działał JARVIS); jeśli jej aplikacja jest zamknięta, push nie wyjdzie, a zmiana będzie widoczna przy otwarciu tablicy.

### 2.8 JARVIS w domu
- **Given** dodatek w domu ze zgodą na JARVIS-a **Then** JARVIS każdego domownika ma te same narzędzia `devboard_*` co w 1.0 (najwyżej 20), działające tylko na tablicach, które ta osoba widzi (2.4), i tylko w granicach jej roli (2.3).
- **When** JARVIS czytelnika albo edytora próbuje zmiany ponad jego rolę **Then** dostaje odmowę „Brak uprawnień do tej tablicy” i nic się nie zmienia.
- Narzędzia odczytu (`boards`, `overview`, `activity`) mówią przy każdej tablicy, czy jest z domu czy z konta, i jaką rolę ma osoba.
- Asystent **nie** zmienia członków tablicy, ich ról ani właściciela (to robi tylko człowiek w aplikacji).
- Gdy osoba ma dodatek i na koncie, i w domu, JARVIS widzi oba zestawy tablic; nazwy niejednoznaczne zwracają kandydatów z miejscem („dom Kowalskich” / „moje konto”).

### 2.9 Uczciwa informacja o prywatności
- **When** zakładam tablicę w domu albo otwieram listę członków **Then** widzę krótką informację: „Tablica jest widoczna w aplikacji i dla JARVIS-a tylko dla jej członków i adminów domu. Dane dodatku są przechowywane wspólnie dla domu, więc nie wpisuj tu haseł ani sekretów.”
- Token GitHuba i ustawienia osobiste (push, imię) są prywatne dla każdej osoby także technicznie (dane prywatne osoby w HomeMix).

### 2.10 Widżety w domu
- Widżety z 1.0 (Small „DRAFT: 7 · nowe od JARVIS-a: 2”, Medium z 3 najnowszymi wpisami DRAFT) działają na stronie domu dla wybranej tablicy; każda osoba widzi widżet tylko z tablicą, do której należy. Osoba bez dostępu widzi „Brak dostępu do tej tablicy”.
- Na tablecie ściennym widżet nie pokazuje tablic (tablice dev nie są dla całego domu).

### 2.11 Czego NIE wolno
- Osoba spoza tablicy (nie Admin/Owner) nie widzi jej w aplikacji, widżetach ani przez JARVIS-a.
- Edytor nie zarządza tablicą; czytelnik niczego nie zmienia; gość nie zakłada tablic i nie jest edytorem.
- Nikt nie widzi cudzego tokenu GitHuba; token nie trafia do eksportu ani odpowiedzi narzędzi.
- Asystent nie zmienia członków, ról, właściciela ani ustawień dodatku.

## 3. Przepływ użytkownika i oczekiwany UX

1. Lista tablic w domu: moje tablice (właściciel / edytor / czytelnik jako plakietka), dla admina dodatkowo sekcja „Inne tablice domu”; „Nowa tablica” (Member+).
2. Tablica: jak w 1.0; czytelnik nie widzi szybkiego pola, przeciągania ani pola komentarza (tylko podgląd i „Eksport”).
3. Ustawienia tablicy → zakładka „Członkowie”: lista z rolą, „Dodaj osobę” (wybór z domowników, rola), zmiana roli, usunięcie, „Przekaż tablicę”; informacja z 2.9.
4. Karta i panel wpisu: autor wpisu, autorzy komentarzy, historia przeniesień z osobą.
5. Ustawienia dodatku (osobiste): token GitHuba (push w domu wycisza się w ustawieniach powiadomień HomeApps).

**Komunikaty i teksty:** po polsku, `@home-apps/css` / `@home-apps/vue`, jasny i ciemny motyw, telefon jak w 1.0.
**JARVIS:** jak w 2.8.

## 4. Na co trzeba uważać

- **Limity HomeMix są na instalację, czyli na cały dom:** 1000 dokumentów w kolekcji (np. łącznie 1000 wpisów i 1000 komentarzy na wszystkie tablice domu) i 10 MB danych. Dodatek pokazuje zbliżanie się do limitu.
- **Prywatność miękka:** to decyzja właściciela; testy sprawdzają aplikację i narzędzia, nie API HomeMix.
- **Równoczesne zmiany kilku osób:** konflikt wersji jak w 1.0 („Wpis zmienił się w międzyczasie”); dwie osoby przenoszące wpisy w tej samej kolumnie nie gubią wpisów.
- **Usunięcie właściciela z domu, zmiana roli w domu** (Member → gość: z edytora robi się czytelnik), Admin degradowany do Member (traci dostęp do tablic, do których nie jest dodany).
- **Wielu JARVIS-ów naraz:** aktywność i push rozróżniają, w czyim imieniu działał asystent.
- **Odinstalowanie z domu:** dane zostają 30 dni (zasady HomeMix).

## 5. Poza zakresem

- Prawdziwa, serwerowa kontrola dostępu per tablica (wymagałaby zmian w HomeMix albo pluginu).
- Przenoszenie tablicy między kontem a domem (eksport Markdown wystarczy).
- Tablice widoczne dla całego domu bez dodawania i tablica na tablecie ściennym.
- Uprawnienia per kolumna lub per wpis; zaproszenia osób spoza domu.
- Push przy zamkniętej aplikacji autora zmiany (ograniczenie z 1.0).
