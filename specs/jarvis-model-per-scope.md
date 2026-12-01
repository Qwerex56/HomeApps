# Własny model JARVIS-a dla domu i konta

Autor: Qwerex56 (spisane przez Claude) · Data: 2026-12-01 · Wersja docelowa: ustala właściciel po etapach · Status: gotowa do debaty

Plan i decyzje M1–M7: `plans/features/jarvis-model-per-scope.md` (na dysku projektu).

## 1. Cel biznesowy (CO ma powstać)

Dziś cały serwer ma jeden model JARVIS-a (lokalny albo u dostawcy po kluczu), ustawiany przez admina serwera w panelu.
Chcemy, żeby każdy dom i każde konto mogło podpiąć własny model: u zewnętrznego dostawcy albo na własnym komputerze,
także w publicznej instancji HomeApps, gdzie serwer nie widzi komputerów użytkowników. Model serwera zostaje ostatnią
deską ratunku.

**Dla kogo:** Owner i Admin domu (model domu), każdy użytkownik (model konta), Owner serwera (zasady i model serwera).
**Problem:** jeden model i jeden budżet na całą instancję; brak możliwości użycia własnego klucza czy własnego komputera.
**Efekt:** JARVIS odpowiada modelem właściwym dla miejsca rozmowy (dom albo konto), a gdy ten nie jest ustawiony lub nie
działa, przechodzi do następnego, z widoczną informacją, który model odpowiedział.

## 2. Wymagania funkcjonalne i kryteria akceptacji (Given / When / Then)

### A. Kolejność modeli

#### 2.1 Rozmowa prywatna

- **Given** osoba rozmawia z JARVIS-em prywatnie (jej czat z JARVIS-em, aplikacja desktop bez wybranego domu, dodatek zainstalowany na jej koncie)
- **When** JARVIS zaczyna odpowiedź
- **Then** używa modelu konta tej osoby; gdy go nie ma lub nie działa, modelu serwera

#### 2.2 Rozmowa w domu

- **Given** rozmowa dotyczy domu (czat domu, satelita domu, rozmowa z wybranym domem)
- **When** JARVIS zaczyna odpowiedź
- **Then** używa modelu domu; gdy go nie ma lub nie działa, modelu konta osoby, która rozmawia; na końcu modelu serwera

#### 2.3 Satelita bez rozpoznanej osoby

- **Given** satelita domu, przy której nie rozpoznano osoby (brak PIN-u ani rozpoznanego głosu)
- **When** JARVIS odpowiada
- **Then** używa modelu domu, a potem modelu serwera; nigdy modelu czyjegoś konta

#### 2.4 Jeden model na całą odpowiedź

- **Given** odpowiedź JARVIS-a wymaga kilku narzędzi, także w innym domu niż rozmowa
- **When** JARVIS wywołuje kolejne narzędzia
- **Then** cała odpowiedź powstaje w modelu wybranym na jej początku; ograniczenia domu (poziom JARVIS-a, dozwolone źródła) nadal obowiązują przy każdym narzędziu

#### 2.5 Zapas, gdy model nie działa

- **Given** model wyższy w kolejności jest ustawiony, ale nie odpowiada w czasie albo zwraca błąd
- **When** JARVIS zaczyna odpowiedź
- **Then** przechodzi do następnego modelu w kolejności, a w rozmowie widać krótką informację, który model odpowiedział (np. „Odpowiada model serwera, model domu jest niedostępny”); gdy żaden nie działa, JARVIS mówi, że jest chwilowo niedostępny (jak dziś)

#### 2.6 Dom może zabronić modeli kont

- **Given** Admin domu włączył w karcie JARVIS „W tym domu tylko model domu i serwera”
- **When** model domu nie działa
- **Then** JARVIS przechodzi od razu do modelu serwera, z pominięciem modelu konta rozmawiającej osoby

### B. Ustawienia

#### 2.7 Model domu

- **Given** Owner lub Admin domu
- **When** w karcie JARVIS domu ustawia „Model JARVIS-a” (adres dostawcy zgodnego z OpenAI, nazwa modelu, klucz, limit czasu) albo wybiera komputer członka domu (2.12) i klika „Testuj”
- **Then** test sprawdza, że model odpowiada i obsługuje wywoływanie narzędzi; po zapisie kolejne odpowiedzi w domu używają tego modelu bez restartu
- **And** Member i Guest nie widzą ani nie zmieniają tych ustawień (widzą tylko nazwę używanego modelu)

#### 2.8 Model konta

- **Given** dowolny użytkownik
- **When** w ustawieniach konta ustawia swój model lub wybiera „Mój komputer” i klika „Testuj”
- **Then** jak w 2.7, dla jego rozmów prywatnych i jako zapas w domach (o ile dom nie zabronił, 2.6)

#### 2.9 Klucz nigdy nie wraca

- **Given** zapisany klucz modelu domu lub konta
- **When** ktokolwiek otwiera ustawienia
- **Then** widzi tylko „klucz ustawiony”, nigdy jego treść; zmiana adresu na innego dostawcę wymaga ponownego wpisania klucza (klucz nie jest wysyłany do nowego adresu), jak dziś dla modelu serwera

#### 2.10 Owner serwera może wyłączyć własne modele

- **Given** Owner serwera w panelu admina
- **When** wyłączy „Pozwól domom i kontom używać własnych modeli”
- **Then** wszystkie rozmowy używają modelu serwera, a ustawienia domów i kont są nieaktywne (zachowane, z informacją, że Owner serwera je wyłączył); domyślnie przełącznik jest włączony

#### 2.11 Adresy wewnętrzne serwera są zablokowane (negatywne)

- **Given** dom lub konto wpisuje adres modelu
- **When** adres wskazuje (bezpośrednio, przez nazwę, alias albo inny zapis IP) usługi tej instancji, sieć Dockera serwera, localhost, adresy prywatne lub adres metadanych chmury, albo używa zwykłego `http`
- **Then** zapis i test są odrzucone z komunikatem „Ten adres jest niedostępny dla modeli domu i konta”; blokada obowiązuje też, gdy adres zmieni się po zapisie (np. przez DNS), w chwili każdego połączenia; przekierowania nie są wykonywane; model serwera ustawiany przez Ownera serwera działa jak dziś

### C. Model na własnym komputerze

#### 2.12 „Mój komputer” przez aplikację desktop

- **Given** użytkownik ma na swoim komputerze lokalny model (np. Ollama, LM Studio) i zalogowaną aplikację HomeApps.Desktop, a serwer nie widzi tego komputera (publiczna instancja, NAT)
- **When** włączy w aplikacji desktop „Udostępniaj mój model JARVIS-owi” i wybierze w ustawieniach konta „Mój komputer”
- **Then** jego rozmowy z JARVIS-em są obsługiwane przez model na jego komputerze; to komputer łączy się z serwerem, serwer nie łączy się z komputerem i użytkownik nie wpisuje żadnego adresu

#### 2.13 Komputer członka dla domu

- **Given** Admin domu chce użyć komputera członka domu jako modelu domu
- **When** wybiera go w karcie JARVIS
- **Then** właściciel komputera dostaje prośbę o zgodę i dopiero po jej przyjęciu komputer obsługuje rozmowy domu; właściciel może zgodę cofnąć w każdej chwili

#### 2.14 Komputer wyłączony

- **Given** model „mój komputer” albo komputer członka
- **When** komputer jest wyłączony lub aplikacja desktop zamknięta
- **Then** działa zapas jak w 2.5

### D. Koszty

#### 2.15 Budżet serwera

- **Given** dzienny budżet JARVIS-a ustawiony na serwerze
- **When** rozmowy idą przez modele domów i kont
- **Then** budżet serwera liczy tylko odpowiedzi modelu serwera; własne modele to koszt ich właścicieli

## 3. Przepływ użytkownika i oczekiwany UX

1. **Karta domu → JARVIS (Admin+):** sekcja „Model JARVIS-a”: „Model serwera (domyślnie)” / „Własny dostawca” (adres, model, klucz, limit czasu) / „Komputer członka domu”; „Testuj”; przełącznik „W tym domu tylko model domu i serwera”.
2. **Ustawienia konta → JARVIS:** „Model JARVIS-a”: „Model serwera” / „Własny dostawca” / „Mój komputer” (z informacją, czy aplikacja desktop jest teraz połączona); „Testuj”.
3. **Aplikacja desktop:** przełącznik „Udostępniaj mój model JARVIS-owi” + adres lokalnego modelu (np. `http://localhost:11434/v1`), stan połączenia, prośby domów o użycie komputera.
4. **Panel admina serwera:** przełącznik „Pozwól domom i kontom używać własnych modeli”; model serwera bez zmian.
5. **Rozmowa:** krótka adnotacja, gdy odpowiada model zapasowy.

**Komunikaty i teksty:** „Model działa i obsługuje narzędzia”, „Model nie obsługuje wywoływania narzędzi”, „Ten adres jest niedostępny dla modeli domu i konta”, „Odpowiada model serwera, model domu jest niedostępny”, „Owner serwera wyłączył własne modele”.
**JARVIS:** nie zmienia ustawień modeli (to ustawienia, nie narzędzia).

## 4. Na co trzeba uważać

- **Uprawnienia:** model domu: Owner/Admin domu; model konta: tylko właściciel konta; przełącznik globalny: Owner serwera; komputer członka tylko za jego zgodą.
- **Edge-case'y:** osoba opuszcza dom, którego model był jej komputerem; dom usunięty; zmiana modelu w trakcie odpowiedzi (obowiązuje od następnej); słaby model lokalny bez obsługi narzędzi; długi łańcuch zapasów (czas oczekiwania: wcześniejsze modele krótszy limit czasu).
- **Prywatność i dane:** treść rozmów domu trafia do modelu domu, a w zapasie do modelu konta rozmawiającej osoby (2.6 pozwala tego zabronić); klucze chronione jak dziś.
- **Bezpieczeństwo:** 2.11 (SSRF), brak przekierowań, połączenie komputera tylko wychodzące i uwierzytelnione kontem.
- **Integracje:** JARVIS (wybór modelu, zapis kosztów), Households (karta JARVIS), Accounts/ustawienia konta, HomeApps.Desktop (osobne repo), mowa (STT/TTS bez zmian).

## 5. Poza zakresem (Out of scope)

- Własne silniki mowy (STT/TTS) dla domu i konta: zostają na poziomie serwera.
- Rejestr wielu modeli lokalnych Ownera serwera (model obok serwera to dzisiejszy model serwera).
- Limity kosztów per dom/konto.
- Wybór modelu per narzędzie lub zmiana modelu w trakcie odpowiedzi.
- Aplikacja mobilna jako dostawca modelu.
