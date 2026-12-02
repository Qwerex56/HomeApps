# Zdarzenia domu: wspólna magistrala zdarzeń i pierwsze automatyzacje

Autor: Qwerex56 (spisane przez Claude) · Data: 2026-12-01 · Wersja docelowa: ustala właściciel po etapach · Status: gotowa do debaty

Plan i decyzje E1–E13: `plans/features/household-events.md` (na dysku projektu).

## 1. Cel biznesowy (CO ma powstać)

Dziś HomeApps ma kilka osobnych dróg „na żywo” (odświeżanie dodatków HomeMix tylko przy otwartej stronie, strumień
urządzeń, czat, powiadomienia push), każdą z innymi zasadami. Dodatek nie może ogłosić, że coś się u niego stało, reakcje
na serwerze działają tylko dla urządzeń, a zewnętrzna aplikacja (skrypt na komputerze, Claude Code, inny dostawca) może
jedynie co jakiś czas odpytywać narzędzia. Chcemy jednej wspólnej magistrali zdarzeń domu i konta, do której podłącza się
wszystko: rdzeń, pluginy, dodatki HomeMix, urządzenia i (przez bramę) aplikacje zewnętrzne. Na niej budujemy pierwsze
automatyzacje w aplikacji.

**Cele:**
1. Uproszczenie komunikacji: jedna szyna w dwie strony zamiast osobnych dróg; wszystko komunikuje się ze wszystkim po niej.
2. Pierwsze kroki w automatyzacje i reakcje na zdarzenia w aplikacji.
3. Lepszy dostęp i integracja z aplikacjami zewnętrznymi, zawsze przez konto użytkownika i ekran zgody.
4. Magistrala nie zastępuje powiadomień, ale staje się ich kanałem.

**Dla kogo:** domownicy (Owner/Admin/Member domu; Guest tylko to, co i dziś może czytać), właściciele kont z dodatkami
konta, autorzy dodatków i pluginów, osoby łączące własne aplikacje i agentów.
**Efekt:** zdarzenie z dowolnego źródła (urządzenie, plugin, dodatek, rdzeń) dociera do każdego uprawnionego odbiorcy:
innych dodatków, automatyzacji, powiadomień, aplikacji w przeglądarce i aplikacji zewnętrznych; automatyzacja ułożona z
klocków działa na serwerze bez otwartej strony.

## 2. Wymagania funkcjonalne i kryteria akceptacji (Given / When / Then)

### A. Zdarzenia i zakresy

#### 2.1 Zdarzenie to fakt, który już się stał

- **Given** w domu lub na koncie coś się zmieniło (urządzenie zgłosiło temperaturę, w dodatku dodano wpis, ktoś dołączył do domu, termostat potwierdził grzanie)
- **When** źródło zapisało tę zmianę
- **Then** na magistralę trafia jedno zdarzenie z: zakresem (dom albo konto), źródłem, typem, krótkim opisem, widocznością i czasem; zdarzenie nazywa zmianę, a nie niesie pełnych danych (szczegóły odbiorca pobiera swoimi prawami)

#### 2.2 Dwa zakresy: dom i konto

- **Given** dodatek zainstalowany na koncie osoby (np. tablica dev) i dodatek zainstalowany w domu
- **When** każdy z nich ogłasza zdarzenie
- **Then** zdarzenie dodatku konta widzi tylko właściciel konta i jego połączone aplikacje; zdarzenie domu widzą uprawnieni członkowie tego domu; zakres ustala serwer z instalacji, nie dodatek

#### 2.3 Widoczność i role (negatywne)

- **Given** zdarzenie domu oznaczone jako dla członków albo dla adminów, oraz zdarzenie lokalizacji
- **When** odbiorcą jest gość domu, osoba spoza domu albo ktoś, kto właśnie opuścił dom
- **Then** gość dostaje tylko zdarzenia oznaczone dla gości; osoba spoza domu nic; po odejściu z domu zdarzenia tego domu przestają płynąć od razu, bez czekania na wygaśnięcie tokena; zdarzenia lokalizacji nigdy nie trafiają do gości ani do aplikacji bez osobnej zgody

#### 2.4 Historia do nadrabiania

- **Given** odbiorca był rozłączony
- **When** wraca i prosi o zdarzenia od ostatnio widzianego
- **Then** dostaje brakujące zdarzenia z historii; historia domu trzyma domyślnie 7 dni, ustawialne w karcie JARVIS domu (1–30 dni, górny limit ustala Owner serwera); historia konta zawsze 7 dni; historia magistrali nie zastępuje historii zdarzeń urządzeń (ta zostaje bez zmian)

#### 2.5 Stan urządzeń bez historii

- **Given** urządzenie często zmienia stan (np. co kilka sekund)
- **When** zmiany trafiają na magistralę
- **Then** odbiorcy na żywo dostają każdą zmianę, ale do historii magistrali trafiają tylko zdarzenia (np. „wciśnięto przycisk”), nie każda zmiana stanu

### B. Źródła

#### 2.6 Urządzenia bez zmian po stronie urządzenia

- **Given** urządzenie z komponentem ESP-IDF mówiące dzisiejszym protokołem
- **When** zgłasza stan lub zdarzenie
- **Then** zdarzenie pojawia się na magistrali bez żadnej zmiany w firmware; urządzenia nie łączą się z magistralą bezpośrednio

#### 2.7 Rdzeń i pluginy bez przepisywania

- **Given** rdzeń (Households, Accounts, Auth, JARVIS) i pluginy już wysyłają swoje wiadomości
- **When** magistrala zostanie uruchomiona
- **Then** te wiadomości pojawiają się na niej jako zdarzenia bez zmian w tych serwisach; dotychczasowe wiadomości nadal działają dla dotychczasowych odbiorców

#### 2.8 Dodatek ogłasza zdarzenie

- **Given** dodatek HomeMix deklaruje w manifeście typy zdarzeń, które ogłasza (z opisem danych), a osoba instalująca zobaczyła to na ekranie zgody
- **When** dodatek (na stronie, w narzędziu albo w triggerze) ogłasza zdarzenie zadeklarowanego typu
- **Then** zdarzenie trafia na magistralę w zakresie tej instalacji
- **And** zdarzenie niezadeklarowanego typu jest odrzucone, a ponad limit ogłoszeń na instalację odbiorca dostaje odmowę z informacją, kiedy spróbować ponownie

#### 2.9 Nowa zgoda przy nowych zdarzeniach

- **Given** zainstalowany dodatek
- **When** jego aktualizacja dodaje nowe typy ogłaszanych lub słuchanych zdarzeń
- **Then** instalacja prosi o zgodę ponownie (jak dziś przy nowej możliwości); dodatki bez deklaracji zdarzeń działają jak dotąd

### C. Odbiorcy w aplikacji

#### 2.10 Dodatki słyszą inne źródła

- **Given** dodatek deklaruje, jakich zdarzeń słucha (innych dodatków, pluginów, urządzeń), a instalujący na to się zgodził
- **When** takie zdarzenie pojawi się w zakresie instalacji
- **Then** dostaje je strona dodatku (gdy jest otwarta) i jego triggery na serwerze (gdy nikt nie ma otwartej strony), w granicach roli osoby i widoczności zdarzenia

#### 2.11 Jedna droga na żywo w aplikacji

- **Given** osoba ma otwartą aplikację web
- **When** w jej domu lub na jej koncie pojawia się zdarzenie, które może zobaczyć
- **Then** aplikacja dostaje je jedną wspólną drogą na żywo; dotychczasowe zachowanie dodatków (odświeżanie danych, zmiana uprawnień, aktualizacja instalacji, powiadomienie) działa bez zmian

#### 2.12 Powiadomienia jako odbiorca

- **Given** źródło dziś prosi o powiadomienie (czat, dodatek przez `notify.push`, urządzenia, JARVIS)
- **When** magistrala działa
- **Then** powiadomienia push i toasty przychodzą jak dotąd (te same wyciszenia, ten sam limit dla dodatków), a prośba o powiadomienie jest jednym z typów zdarzeń na magistrali

### D. Aplikacje zewnętrzne (brama zdarzeń)

#### 2.13 Połączenie tylko przez konto i zgodę

- **Given** aplikacja zewnętrzna łączy się jak dziś Claude przez bramkę MCP albo aplikacja desktop (logowanie kontem, ekran zgody)
- **When** prosi o dostęp do zdarzeń
- **Then** ekran zgody pokazuje „czytanie zdarzeń” i (osobno) „wysyłanie zdarzeń na adres …”, a osoba wybiera zakres: konto i/lub konkretne domy; bez zgody aplikacja nie dostaje żadnych zdarzeń

#### 2.14 Odbiór zdarzeń na żywo i nadrabianie

- **Given** aplikacja ma zgodę na czytanie zdarzeń
- **When** utrzymuje połączenie albo prosi o zdarzenia od ostatnio widzianego
- **Then** dostaje zdarzenia z wybranych zakresów na żywo, a po przerwie brakujące z historii (2.4)

#### 2.15 Webhook budzi zewnętrznego agenta

- **Given** aplikacja ma zgodę na webhooki i zarejestrowała adres odbiorczy
- **When** pojawia się zdarzenie z jej zakresu (opcjonalnie wybranego typu)
- **Then** serwer wysyła na ten adres podpisane żądanie, po którym odbiorca może sprawdzić, że pochodzi z tej instancji; przy błędach odbiorcy serwer ponawia z rosnącymi przerwami, a po serii błędów wyłącza webhook i powiadamia właściciela konta
- **And** adresy wewnętrzne serwera (usługi instancji, sieć Dockera, localhost, metadane chmury) są odrzucane

#### 2.16 Tylko odczyt w tej wersji (negatywne)

- **Given** aplikacja zewnętrzna z dostępem do zdarzeń
- **When** próbuje ogłosić zdarzenie na magistralę
- **Then** dostaje odmowę; odpowiadać może wyłącznie przez narzędzia MCP bramki (przez LLM albo zwykłym wywołaniem narzędzia ze skryptu)

#### 2.17 Odwołanie zgody

- **Given** aplikacja odbiera zdarzenia lub ma webhook
- **When** osoba odwołuje ją w „Połączonych aplikacjach”
- **Then** połączenie na żywo zostaje zamknięte, webhooki przestają być wysyłane, a ponowne połączenie wymaga nowej zgody

### E. Automatyzacje

#### 2.18 Katalog: co można wybrać

- **Given** dom z urządzeniami, pluginami i dodatkami, które zadeklarowały zdarzenia (z danymi) i narzędzia
- **When** Admin domu otwiera panel „Automatyzacje”
- **Then** widzi do wyboru: źródło → typ zdarzenia → pole danych (np. „Stacja pogody → zmiana stanu → temperatura”) i listę akcji, przefiltrowane jego rolą i zgodami dodatków

#### 2.19 Klocki na start

- **Given** panel automatyzacji
- **When** osoba układa przepływ
- **Then** ma do dyspozycji: wyzwalacz (zdarzenie z katalogu), porównanie (`<`, `<=`, `>`, `>=`, `=`, `≠`, „zawiera”) pola zdarzenia z wartością, warunek jeśli / w przeciwnym razie (z łączeniem I / LUB), akcję (ustaw kontrolkę urządzenia, wywołaj narzędzie dodatku lub pluginu, wyślij powiadomienie, wyślij webhook); przepływ zapisuje się i od razu działa na serwerze

#### 2.20 Przykład: temperatura → grzanie

- **Given** automatyzacja „gdy temperatura stacji pogody < 19 → włącz grzanie termostatu”
- **When** stacja zgłosi 13 °C
- **Then** termostat dostaje polecenie włączenia grzania; dopiero gdy termostat potwierdzi zmianę, aplikacja, widżety i powiadomienie „Grzanie włączone” pokazują nowy stan (tak samo, jakby grzanie włączył ktoś ręcznie albo JARVIS); historia automatyzacji pokazuje udany przebieg

#### 2.21 Przykład: obecność → światło (zmiana, nie stan)

- **Given** automatyzacja „gdy satelita w pokoju wykryje obecność, a wcześniej jej nie było, w oknie godzinowym → włącz światło”
- **When** satelita zgłasza obecność drugi raz z rzędu bez przerwy
- **Then** automatyzacja nie uruchamia się ponownie (warunek „dopiero wykryto” dotyczy zmiany wartości)

#### 2.22 Skutki wynikają z faktów

- **Given** automatyzacja wysłała polecenie do urządzenia, dodatku lub pluginu
- **When** właściciel zasobu je wykonał
- **Then** stan w aplikacji, widżety i powiadomienia o zmianie biorą się ze zdarzenia właściciela zasobu, a nie z samej automatyzacji; automatyzacja na końcu zgłasza tylko „przebieg udany / nieudany”

#### 2.23 Akcje przez tę samą bramkę co JARVIS

- **Given** automatyzacja z akcją na narzędziu dodatku, pluginu lub urządzenia
- **When** się uruchamia
- **Then** akcja przechodzi przez te same sprawdzenia co akcje JARVIS-a (rola, zgody dodatku, źródła dozwolone w domu, lista działań „nigdy”), bez udziału modelu językowego, i jest widoczna w tym samym zapisie akcji z oznaczeniem, że wykonała ją automatyzacja (która)

#### 2.24 Potwierdzenia zatwierdzane przy zapisie

- **Given** akcja, która przy JARVIS-ie wymaga potwierdzenia
- **When** osoba zapisuje automatyzację z tą akcją
- **Then** musi ją zatwierdzić na ekranie zapisu; zmiana akcji wymaga ponownego zatwierdzenia; działania z listy „nigdy” (zmiany kont i domów) nie są dostępne w automatyzacjach

#### 2.25 Przełącznik domu

- **Given** karta JARVIS domu
- **When** Admin wyłączy „Automatyzacje mogą zmieniać”
- **Then** automatyzacje tego domu wykonują tylko akcje do odczytu i powiadomienia, a pozostałe akcje są pomijane z wpisem w historii; przełącznik jest niezależny od poziomu JARVIS-a domu

#### 2.26 Kto tworzy automatyzacje

- **Given** dom i jego członkowie
- **When** tworzą automatyzacje
- **Then** Admin i Owner domu tworzą automatyzacje dla całego domu i dla siebie; Member tworzy od razu działające automatyzacje tylko „dla siebie” (akcje dotyczą wyłącznie jego: jego powiadomienia, jego dane, jego dodatki konta); Guest nie tworzy automatyzacji

#### 2.27 Automatyzacja domowa od Membera wymaga zgody

- **Given** Member zapisuje automatyzację, której akcje dotyczą domu (np. światło, termostat)
- **When** ją zapisuje
- **Then** automatyzacja jest nieaktywna, a admini domu dostają prośbę o zgodę (karta „Zatwierdź / Odrzuć” w czacie domu i powiadomienie); po zatwierdzeniu działa z prawami zatwierdzającego admina; każda późniejsza zmiana to nowa prośba; odrzucenie zostawia ją nieaktywną z informacją dla autora

#### 2.28 Uprawnienia sprawdzane przy każdym uruchomieniu

- **Given** automatyzacja działająca z prawami autora (lub zatwierdzającego admina)
- **When** ta osoba straci rolę w domu albo opuści dom
- **Then** kolejne uruchomienia są odrzucane, automatyzacja się wyłącza, a admini domu dostają powiadomienie

#### 2.29 Zabezpieczenia

- **Given** automatyzacja
- **When** wywoła zdarzenie, które ponownie by ją uruchomiło, przekroczy limity czasu albo zawiedzie 5 razy z rzędu
- **Then** nie uruchamia się w pętli; po 5 błędach z rzędu wyłącza się i powiadamia adminów domu (jak dziś triggery dodatków); panel pokazuje ostatnie przebiegi z wynikiem i błędem

## 3. Przepływ użytkownika i oczekiwany UX

1. **Karta domu → JARVIS:** nowe pola „Historia zdarzeń: N dni” oraz przełącznik „Automatyzacje mogą zmieniać”.
2. **Karta domu → Automatyzacje (Admin+; Member widzi swoje i swoje prośby):** lista automatyzacji (nazwa, wł./wył., ostatni przebieg, wynik), „+ Nowa automatyzacja”, edytor przepływu z klockami (wyzwalacz → porównania / jeśli-inaczej → akcje), ekran zatwierdzenia akcji przy zapisie, historia przebiegów.
3. **Ustawienia konta → Automatyzacje:** automatyzacje „dla siebie” i dla dodatków konta.
4. **Prośba o zgodę na automatyzację:** karta w czacie domu i powiadomienie: „<Imię> prosi o włączenie automatyzacji „<nazwa>”: <opis klocków>. Zatwierdź / Odrzuć.”
5. **Instalacja dodatku:** ekran zgody pokazuje też „Ogłasza zdarzenia: …” i „Słucha zdarzeń: …”.
6. **Połączone aplikacje / ekran zgody (`/connect`):** „Czytanie zdarzeń z: konto, dom X” oraz „Wysyłanie zdarzeń na adres …”; lista połączonych aplikacji pokazuje te zgody i pozwala je odwołać.

**Komunikaty i teksty:** „Automatyzacja wyłączona po 5 błędach z rzędu”, „Czeka na zgodę admina”, „Ta akcja wymaga zatwierdzenia przy zapisie”, „Automatyzacje w tym domu nie mogą zmieniać (ustawienie domu)”.
**JARVIS:** w tej wersji nie tworzy automatyzacji (później, z potwierdzeniem); widzi zdarzenia tak jak dziś przez swoje narzędzia.

## 4. Na co trzeba uważać

- **Uprawnienia:** każde doręczenie = zgoda (dodatku lub aplikacji) ∩ aktualna rola osoby w domu ∩ widoczność zdarzenia; zakres ustala serwer; automatyzacje Membera nie mogą przekroczyć jego roli.
- **Edge-case'y:** zdarzenie bez odbiorców; rozłączenie w połowie i nadrabianie; duplikaty (odbiorca nie wykona akcji dwa razy dla tego samego zdarzenia); kolejność zdarzeń w obrębie jednego domu; usunięcie dodatku, którego zdarzenia są wyzwalaczem automatyzacji (automatyzacja wyłączona z informacją); urządzenie usunięte z domu.
- **Prywatność i dane:** opis zdarzenia krótki i bez danych innych osób; lokalizacja tylko dla członków; dane innych instalacji tego samego dodatku nigdy; historia znika po czasie retencji.
- **Wydajność / skala:** czujniki co kilka sekund, wiele domów na instancji; limity ogłoszeń na dodatek; stany bez historii (2.5).
- **Integracje:** Devices, HomeMix (manifest, zgody, triggery), pluginy (Chat, Todo), Notifications, JARVIS (bramka MCP, zapis akcji, pamiętane decyzje), Auth (ekran zgody, połączone aplikacje), Cloudflare Tunnel (długie połączenia na żywo muszą przetrwać zerwanie dzięki nadrabianiu).

## 5. Poza zakresem (Out of scope)

- Sceny (zapisane zestawy stanów) i klocek „Aktywuj scenę”: późniejsza wersja.
- Wyzwalacz czasowy, opóźnienia, „przez X minut”, zmienne, odczyt stanu innego urządzenia w warunku.
- Tworzenie automatyzacji przez JARVIS-a.
- Ogłaszanie zdarzeń przez aplikacje zewnętrzne; zdalne serwery MCP aplikacji zewnętrznych jako źródła akcji.
- Zdarzenia między domami i publiczne; dostęp bez konta.
- Zastąpienie Web Push.
- Przeniesienie strumienia urządzeń i huba czatu na wspólną drogę (opcjonalne sprzątanie później).
