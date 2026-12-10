# Automatyzacje i sceny 2.0: edytor node, nowe wyzwalacze, przekazywanie danych

Autor: Qwerex56 (spisane przez Claude) · Data: 2026-12-07 · Wersja docelowa: ustala właściciel po etapach · Status: gotowa do debaty

Plan i decyzje A1–A16: `specs/automation/automations-plan.md`. Rozwija `specs/household-events.md` (decyzje E1–E13
zostają w mocy: jeden silnik, akcje przez bramkę MCP jako aktor automatyzacji, przełącznik „Automatyzacje mogą zmieniać”,
zgoda adminów dla automatyzacji domowych od Membera).

## 1. Cel biznesowy (CO ma powstać)

Dzisiejsze automatyzacje (3.1.x) reagują tylko na zdarzenia z magistrali, mają jeden warunek i listę akcji, a wynik akcji
nigdzie dalej nie trafia. Domownik nie zrobi „codziennie o 7:00 przeczytaj pogodę i wyślij mi ją w powiadomieniu”, nie
uruchomi kilku akcji jednym przyciskiem, a Jarvis nie pomoże w środku przepływu. Chcemy, żeby automatyzacje i sceny
pozwalały na takie rzeczy **bez wykonywania kodu**: HomeApps zna kształt danych każdego zdarzenia i każdego narzędzia
(odkrywanie), więc edytor podpowiada pola, które można porównywać, filtrować i wstawiać do tekstu.

**Dla kogo:** domownicy (Admin+ dla całego domu, Member dla siebie lub przez prośbę o zgodę, Guest tylko uruchamia
wybrane), właściciele kont (automatyzacje konta), autorzy dodatków i pluginów (opisują dane swoich zdarzeń i narzędzi).
**Problem:** brak wyzwalacza ręcznego i czasowego, brak przekazywania danych między krokami, brak filtrowania list,
brak Jarvisa w przepływie, brak scen; edytor to formularz, w którym trudno zobaczyć cały przepływ.
**Efekt:** domownik w edytorze node układa przepływ „wyzwalacz → bloki → akcje”, widzi dostępne dane z poprzednich
kroków, sprawdza go próbą bez skutków i łączy kilka automatyzacji w scenę. n8n zostaje opcjonalnym rozszerzeniem dla
deweloperów, nie jest potrzebne do działania smart home.

## 2. Wymagania funkcjonalne i kryteria akceptacji (Given / When / Then)

### A. Przepływ

#### 2.1 Przepływ to drzewo bloków z jednym wyzwalaczem

- **Given** osoba tworzy automatyzację
- **When** układa bloki
- **Then** automatyzacja ma dokładnie jeden wyzwalacz; każdy kolejny blok ma najwyżej jedno wejście; z jednego bloku może wychodzić kilka ścieżek do różnych bloków
- **And** zapis z dwoma wyzwalaczami, blokiem z dwoma wejściami albo cyklem jest odrzucony z komunikatem przy bloku, którego dotyczy

#### 2.2 Kolejność wykonania

- **Given** automatyzacja, w której z jednego bloku wychodzą dwie ścieżki
- **When** automatyzacja się wykonuje
- **Then** bloki wykonują się po kolei, poziomami: najpierw wszystkie bloki na danej głębokości (w kolejności z góry na dół na kanwie), potem następna głębokość; nic nie wykonuje się równolegle w tym samym czasie

#### 2.3 Błąd w jednej ścieżce

- **Given** automatyzacja z dwiema ścieżkami
- **When** blok w jednej ścieżce kończy się błędem
- **Then** dalsze bloki tej ścieżki nie wykonują się, druga ścieżka działa do końca, a przebieg ma status „częściowy błąd” z nazwą bloku i powodem

#### 2.4 Dotychczasowe automatyzacje działają dalej

- **Given** automatyzacje zapisane przed tą wersją (wyzwalacz, warunek, akcje „tak” i „nie”)
- **When** serwer zostanie zaktualizowany
- **Then** każda działa tak samo jak przed aktualizacją, otwiera się w nowym edytorze jako przepływ „wyzwalacz → Jeżeli → akcje” i nie wymaga ponownego potwierdzania akcji ani ponownej zgody admina

### B. Wyzwalacze

#### 2.5 Ręczny: przycisk w aplikacji

- **Given** automatyzacja z wyzwalaczem „Ręczny”
- **When** uprawniona osoba wciska „Wykonaj” na karcie automatyzacji
- **Then** automatyzacja wykonuje się od razu, a osoba widzi wynik przebiegu (sukces, częściowy błąd, błąd) bez przechodzenia do historii

#### 2.6 Ręczny: parametry

- **Given** automatyzacja ręczna z zadeklarowanymi parametrami (do 5; tekst, liczba, tak/nie, wybór z listy; z wartością domyślną)
- **When** osoba wciska „Wykonaj”
- **Then** aplikacja pyta o parametry i przekazuje je do przepływu; pominięty parametr dostaje wartość domyślną; parametr bez wartości domyślnej jest wymagany

#### 2.7 Ręczny: przez Jarvisa

- **Given** osoba rozmawia z Jarvisem i może uruchomić daną automatyzację
- **When** prosi „wykonaj automatyzację Wieczór” (z parametrami lub bez)
- **Then** Jarvis uruchamia ją w imieniu tej osoby i podaje wynik; gdy osoba nie może jej uruchomić, Jarvis odmawia z powodem

#### 2.8 Kto może uruchomić ręcznie (negatywne)

- **Given** automatyzacja domowa z wyzwalaczem ręcznym
- **When** uruchomić ją próbuje Member, który ją widzi, Guest albo osoba spoza domu
- **Then** Member może (chyba że admin zaznaczył „uruchamiają tylko admini”), Guest tylko gdy automatyzacja jest oznaczona „dla gości” (domyślnie nie), osoba spoza domu nigdy
- **And** uruchomienie przez Membera wykonuje akcje z prawami, z którymi automatyzacja została zapisana lub zatwierdzona (jak przycisk sceny), a w historii widać, kto ją uruchomił

#### 2.9 Akcja z aplikacji

- **Given** automatyzacja z wyzwalaczem „Akcja z aplikacji” (źródło i typ zdarzenia z katalogu, opcjonalnie konkretne urządzenie, zmiana wartości pola, okno godzin)
- **When** na magistrali pojawia się pasujące zdarzenie
- **Then** automatyzacja zachowuje się jak dziś (2.19–2.21 z `household-events.md`), a dane zdarzenia są dostępne dla kolejnych bloków

#### 2.10 Czasowy

- **Given** automatyzacja z wyzwalaczem „Czasowy” w jednym z trybów: codziennie o godzinie, w wybrane dni tygodnia o godzinie, co N minut/godzin
- **When** nadchodzi ustalony czas
- **Then** automatyzacja wykonuje się raz na ten termin, w strefie czasowej domu (automatyzacja domowa) albo konta (automatyzacja konta)
- **And** odstęp krótszy niż 5 minut jest odrzucony przy zapisie

#### 2.11 Czasowy po przerwie serwera

- **Given** serwer był wyłączony w czasie kilku terminów
- **When** wraca
- **Then** nie nadrabia wszystkich terminów; wykonuje tylko ostatni przegapiony, jeśli minęło od niego mniej niż 15 minut; żaden termin nie wykonuje się dwa razy (także po restarcie w trakcie)

#### 2.12 Zmiana czasu

- **Given** automatyzacja „codziennie o 2:30” w strefie z przejściem na czas letni/zimowy
- **When** nadchodzi dzień zmiany czasu
- **Then** automatyzacja wykonuje się dokładnie raz tego dnia (godzina nieistniejąca = najbliższa następna, powtórzona = pierwsza)

### C. Bloki przepływu

#### 2.13 Jeżeli

- **Given** blok „Jeżeli” z warunkami (do 10) połączonymi przez „i” albo „lub”; porównania: równe, różne, mniejsze, mniejsze lub równe, większe, większe lub równe, zawiera, nie zawiera, zaczyna się od, jest puste, jest na liście
- **When** przepływ dochodzi do bloku
- **Then** przepływ idzie ścieżką „tak” albo „nie”; dane przechodzą dalej bez zmian; blok nie zmienia danych, tylko przepuszcza lub zatrzymuje ścieżkę
- **And** porównanie liczby z tekstem, który nie jest liczbą, daje „nie”, a w historii widać dlaczego

#### 2.14 Filtr

- **Given** blok „Filtr” wskazujący listę z wcześniejszych danych i warunki na polach elementu (jak w „Jeżeli”)
- **When** przepływ dochodzi do bloku
- **Then** blok oddaje listę pasujących elementów i ich liczbę; **nigdy nie zatrzymuje przepływu**, nawet gdy lista jest pusta (do zatrzymania służy kolejny „Jeżeli”, np. „liczba > 0”)
- **And** lista wejściowa ponad 500 elementów kończy blok błędem z jasnym komunikatem; wynik ponad 100 elementów jest obcięty do 100 z widoczną informacją w historii

#### 2.15 MCP Tool Call

- **Given** blok „MCP Tool Call” z narzędziem wybranym z katalogu i argumentami (każde pole może zawierać wartości z wcześniejszych kroków)
- **When** przepływ dochodzi do bloku
- **Then** narzędzie wykonuje się tak jak dziś akcja automatyzacji (przez bramkę, z prawami automatyzacji), a jego wynik jest dostępny dla kolejnych bloków pod nazwą bloku

#### 2.16 Zapytaj Jarvisa

- **Given** blok „Zapytaj Jarvisa” z poleceniem (z wartościami z wcześniejszych kroków), opcjonalnie z listą narzędzi i z prostym opisem oczekiwanej odpowiedzi (np. „decyzja: tak/nie, powód: tekst”)
- **When** przepływ dochodzi do bloku
- **Then** Jarvis odpowiada modelem wybranym tak jak w rozmowie (dom → konto → serwer); odpowiedź tekstowa jest zawsze dostępna dla kolejnych bloków, a przy opisie odpowiedzi także jej pola
- **And** odpowiedź, która nie pasuje do opisu, kończy blok błędem (bez zgadywania pól)

#### 2.17 Narzędzia Jarvisa w automatyzacji

- **Given** blok „Zapytaj Jarvisa”
- **When** autor nie wybrał żadnych narzędzi
- **Then** Jarvis może używać tylko narzędzi odczytu dostępnych dla automatyzacji
- **And** narzędzia zmieniające dane Jarvis może użyć tylko wtedy, gdy autor wybrał je z listy na bloku; samo wybranie jest zgodą (bez osobnego potwierdzenia, jak w innych aplikacjach z automatyzacjami); zmiana listy działa jak zmiana akcji (2.29, 2.30)
- **And** Jarvis w automatyzacji nigdy nie pyta o potwierdzenie i nie pisze do czatów osób; rozmowa jest widoczna tylko w historii przebiegu

#### 2.18 Limity Jarvisa

- **Given** limity bloków Jarvisa ustawione przez Ownera serwera (na start 50 wywołań dziennie na dom i 20 na konto)
- **When** limit zostaje wyczerpany
- **Then** kolejne bloki Jarvisa tego dnia kończą się błędem „wyczerpany dzienny limit Jarvisa w automatyzacjach”, który nie liczy się do automatycznego wyłączenia po 5 błędach; wywołania modelu serwera liczą się do jego dziennego budżetu, a własnych modeli domu/konta nie
- **Note** liczby limitów i limit czasu bloku zostaną ustalone pomiarem na modelu serwera (lokalny 8B)

#### 2.19 Powiadomienie i webhook

- **Given** bloki „Powiadomienie” i „Wyślij webhook” (są już dziś)
- **When** przepływ do nich dochodzi
- **Then** działają jak dziś, a tytuł, treść powiadomienia i treść webhooka mogą zawierać wartości z wcześniejszych kroków

#### 2.20 Wynik automatyzacji ręcznej

- **Given** automatyzacja ręczna z blokiem „Wynik” (nazwy i wartości)
- **When** kończy się
- **Then** wynik widzi osoba, która ją uruchomiła, Jarvis (który podaje go w odpowiedzi) i scena, która ją wywołała

### D. Wartości w tekście i wyrażenia

#### 2.21 Wstawianie wartości

- **Given** pole tekstowe dowolnego bloku (argument narzędzia, warunek, treść powiadomienia, polecenie dla Jarvisa, webhook)
- **When** osoba wybiera pole z listy „Dane” (dane wyzwalacza, parametry, wyniki wcześniejszych bloków, bieżący czas, nazwa domu, imię osoby)
- **Then** w polu pojawia się wstawka wartości, a podgląd pokazuje wartość z ostatniej próby lub przebiegu
- **And** lista „Dane” pokazuje tylko bloki wcześniejsze w tej samej ścieżce

#### 2.22 Funkcje na wartościach

- **Given** wstawka wartości
- **When** osoba dodaje do niej funkcję z listy: tekst (wielkie/małe litery, przycięcie, skrócenie, wartość domyślna), liczby (zaokrąglenie, dodaj, odejmij, pomnóż, podziel, wartość bezwzględna), listy (liczba elementów, pierwszy, ostatni, złącz, wybierz pole, suma, minimum, maksimum, średnia, sortuj), czas (format, „temu”, plus minuty)
- **Then** wynik funkcji trafia do pola; funkcje można łączyć jedna po drugiej
- **And** nie ma działań w stylu „a + b * c”, pętli, zmiennych ani własnego kodu; nieznana funkcja albo zły typ argumentu jest błędem przy zapisie

#### 2.23 Typ wartości

- **Given** pole argumentu, które zawiera tylko jedną wstawkę (np. temperatura)
- **When** blok się wykonuje
- **Then** narzędzie dostaje wartość w jej typie (liczba jako liczba); wstawka wewnątrz dłuższego tekstu daje tekst

#### 2.24 Brakująca wartość

- **Given** wstawka wskazuje pole, którego w danych przebiegu nie ma (i nie ma wartości domyślnej)
- **When** blok się wykonuje
- **Then** blok kończy się błędem z nazwą brakującego pola; nic nie jest wysyłane z pustą wartością

#### 2.25 Długość wyniku

- **Given** wstawka daje bardzo długi tekst
- **When** blok się wykonuje
- **Then** obowiązują limity pól: tytuł powiadomienia 100 i treść 500 znaków, polecenie dla Jarvisa 4000, argument narzędzia 2000; przekroczenie jest błędem bloku, nie cichym obcięciem

### E. Odkrywanie danych (katalog)

#### 2.26 Katalog zna dane zdarzeń i wyniki narzędzi

- **Given** urządzenia, pluginy, dodatki i rdzeń opisują dane swoich zdarzeń oraz wyniki swoich narzędzi (także listy i obiekty, do 3 poziomów)
- **When** osoba wybiera zdarzenie albo narzędzie w edytorze
- **Then** lista „Dane” pokazuje jego pola z polskimi nazwami i typami; katalog jest przefiltrowany rolą osoby i zgodami dodatków jak dziś

#### 2.27 Próbka dla narzędzi bez opisu wyniku

- **Given** narzędzie tylko do odczytu, które nie opisuje swojego wyniku
- **When** osoba w edytorze wybiera „Pobierz przykład”
- **Then** narzędzie wykonuje się teraz z prawami tej osoby, a z odpowiedzi powstaje opis pól, który edytor zapamiętuje dla tej wersji źródła; samej odpowiedzi serwer nie przechowuje
- **And** dla narzędzia zmieniającego dane „Pobierz przykład” jest niedostępne (negatywne)

#### 2.28 Zmiana danych źródła

- **Given** automatyzacja używa pola, które po aktualizacji dodatku, pluginu lub urządzenia zniknęło
- **When** osoba otwiera listę automatyzacji lub edytor
- **Then** widzi ostrzeżenie „pole X zniknęło w <źródło wersja>” przy automatyzacji i przy bloku; przebieg, który go potrzebuje, kończy blok błędem (2.24)

### F. Uprawnienia

#### 2.29 Zasady z household-events bez zmian

- **Given** dzisiejsze zasady: Admin+ tworzy dla domu i siebie, Member dla siebie albo z prośbą o zgodę adminów, automatyzacja działa z prawami autora lub zatwierdzającego admina, akcje przez bramkę jako aktor automatyzacji, przełącznik „Automatyzacje mogą zmieniać”
- **When** automatyzacja używa nowych bloków
- **Then** te same zasady obowiązują dla każdego bloku: MCP Tool Call, narzędzi Jarvisa, powiadomień i webhooków; nowe bloki nie omijają żadnego sprawdzenia

#### 2.30 Potwierdzenie akcji przy zapisie

- **Given** automatyzacja z akcjami zmieniającymi dane
- **When** autor ją zapisuje
- **Then** zatwierdza listę tych akcji (jak dziś), a narzędzia wybrane dla Jarvisa są zatwierdzone samym wyborem (2.17); każda zmiana akcji, ich argumentów lub listy narzędzi Jarvisa wymaga ponownego zatwierdzenia, a w automatyzacji domowej Membera nowej zgody admina

#### 2.31 Próbka i katalog z prawami edytującego

- **Given** Member edytuje automatyzację zatwierdzoną wcześniej przez admina
- **When** pobiera przykład narzędzia albo otwiera katalog
- **Then** widzi i wywołuje tylko to, do czego ma prawa on sam, nie prawa automatyzacji

#### 2.32 Guest (negatywne)

- **Given** Guest domu
- **When** otwiera automatyzacje
- **Then** nie tworzy ani nie edytuje; widzi i uruchamia tylko automatyzacje oznaczone „dla gości”; nie widzi historii przebiegów

### G. Limity i bezpieczeństwo

#### 2.33 Pętle i łańcuchy

- **Given** automatyzacja, której akcja wywołuje zdarzenie uruchamiające ją samą lub inną automatyzację
- **When** zdarzenia płyną
- **Then** obowiązują dzisiejsze zabezpieczenia: automatyzacja nie uruchamia samej siebie, łańcuch ma najwyżej 3 poziomy, najwyżej 5 przebiegów na minutę na automatyzację (także ręcznych i czasowych), wyłączenie po 5 kolejnych błędach z powiadomieniem adminów

#### 2.34 Rozmiar i czas

- **Given** automatyzacja
- **When** jest zapisywana lub wykonywana
- **Then** obowiązują limity: najwyżej 30 bloków, najwyżej 10 warunków w bloku, 15 s na blok (blok Jarvisa: wg pomiaru, 2.18), 60 s na cały przebieg, 120 s na scenę; dane przebiegu najwyżej 64 KB; przekroczenie przy zapisie jest odrzuceniem z komunikatem, a w trakcie przebiegu błędem bloku

### H. Próba, wykonanie i historia

#### 2.35 Próba bez skutków

- **Given** osoba edytuje automatyzację
- **When** wybiera „Próba” (na ostatnim prawdziwym zdarzeniu albo na przykładowych danych)
- **Then** bloki odczytu, Filtr, Jeżeli i Jarvis (tylko z narzędziami odczytu) wykonują się naprawdę, a akcje zmieniające dane, powiadomienia i webhooki są pominięte i oznaczone „pominięto (próba)”
- **And** osobny przycisk „Wykonaj naprawdę” wykonuje zapisaną automatyzację ze wszystkimi skutkami (tylko gdy jest zapisana, zatwierdzona i włączona)

#### 2.36 Historia przebiegów

- **Given** automatyzacja wykonała się
- **When** osoba otwiera jej historię
- **Then** widzi przebiegi (kto lub co uruchomił, kiedy, status) i dla każdego bloku: status (ok, pominięto, zatrzymano, błąd), czas i skrót danych (do 1 KB)
- **And** historia trzyma 50 ostatnich przebiegów albo 7 dni na automatyzację (co da więcej); skróty danych widzą tylko osoby, które mogą edytować automatyzację

#### 2.37 Przebieg na kanwie

- **Given** otwarty przebieg z historii
- **When** osoba wybiera „Pokaż na kanwie”
- **Then** edytor podświetla ścieżkę przebiegu, a przy każdym bloku pokazuje jego status i skrót danych

#### 2.38 Wynik na magistralę

- **Given** przebieg się zakończył
- **When** zakończył się sukcesem, częściowym błędem lub błędem
- **Then** na magistrali pojawia się zdarzenie o wyniku (jak dziś), z którego mogą korzystać powiadomienia, aplikacje zewnętrzne i inne automatyzacje

### I. Sceny

#### 2.39 Scena łączy automatyzacje

- **Given** osoba z prawem tworzenia automatyzacji w danym zakresie
- **When** tworzy scenę
- **Then** układa ją w tym samym edytorze z bloków: wyzwalacze (jeden lub więcej: ręczny, czasowy, akcja z aplikacji), automatyzacje ręczne (z parametrami), Jeżeli i Filtr; wynik automatyzacji jest dostępny dla kolejnych bloków sceny

#### 2.40 Scena nie podnosi uprawnień

- **Given** scena wywołuje automatyzacje
- **When** scena się wykonuje
- **Then** każda wywołana automatyzacja działa ze swoimi prawami i swoimi zatwierdzeniami; scena domowa od Membera wymaga zgody admina jak automatyzacja; wyłączona albo niezatwierdzona automatyzacja w scenie kończy jej blok błędem

#### 2.41 Zagnieżdżanie (negatywne)

- **Given** scena lub automatyzacja
- **When** ktoś próbuje dodać scenę do sceny albo wywołać scenę z automatyzacji
- **Then** edytor tego nie oferuje, a zapis jest odrzucony

#### 2.42 Historia sceny

- **Given** scena się wykonała
- **When** osoba otwiera jej historię
- **Then** widzi przebieg sceny, a w nim przebiegi wywołanych automatyzacji (z możliwością przejścia do nich); przebiegi automatyzacji wywołanych przez scenę pokazują, z której sceny pochodzą

#### 2.43 Zestaw stanów to automatyzacja

- **Given** osoba chce „Wieczór: światła 30%, rolety w dół”
- **When** tworzy go
- **Then** robi to jako automatyzację ręczną z kilkoma akcjami (nie ma osobnego bytu „zestaw stanów”); może ją uruchomić przyciskiem, głosem przez Jarvisa albo w scenie

## 3. Przepływ użytkownika i oczekiwany UX

1. **Lista** (karta domu „Automatyzacje” i „Moje automatyzacje” na koncie): zakładki „Automatyzacje” i „Sceny”; karta
   z nazwą, rodzajem wyzwalacza (ikona: ręczny, czasowy, zdarzenie), przełącznikiem, przyciskiem „Wykonaj” (dla ręcznych),
   statusem zgody, ostatnim przebiegiem i ostrzeżeniami (2.28). Stan pusty: „Brak automatyzacji” + szablony (np. „Gdy
   temperatura spadnie poniżej …”, „Codziennie o … wyślij mi …”, „Przycisk: kilka akcji naraz”).
2. **Edytor na komputerze/tablecie (kanwa node w stylu n8n):** po lewej paleta bloków (Wyzwalacze, Przepływ, Akcje; w
   scenie „Twoje automatyzacje”), w środku kanwa z minimapą i powiększeniem, po prawej ustawienia wybranego bloku (formularz
   z opisu wejścia narzędzia) i lista „Dane” (klik = wstawka). U góry: nazwa, zakres (dom/konto), włączona, „Próba”,
   „Historia”, „Zapisz”. Błędy przy blokach (czerwona obwódka) i lista błędów przy „Zapisz”. Ścieżki „tak/nie” bloku
   Jeżeli opisane na kanwie.
3. **Edytor na telefonie:** ten sam przepływ jako pionowa lista kart (jak Skróty na iPhonie): ścieżki „tak/nie” i
   równoległe wcięte pod blokiem, „+ dodaj krok” pod kartą, ustawienia karty na pełnym ekranie, lista „Dane” jak na
   komputerze. Kanwa na telefonie tylko do podglądu. To, co zrobione na telefonie, otwiera się na kanwie i odwrotnie.
4. **Zapis:** gdy są akcje zmieniające dane, okno z ich listą do zatwierdzenia; automatyzacja domowa od Membera →
   „Wysłano prośbę o zgodę do adminów”.
5. **Wykonaj:** okno parametrów (gdy są), potem wynik w toaście z linkiem do przebiegu.

**Komunikaty i teksty:** po polsku; błędy bloków mówią co i gdzie („Blok Pogoda: brak pola temp”, „Przekroczono limit
czasu (15 s)”, „Wyczerpany dzienny limit Jarvisa w automatyzacjach”, „Próba: pominięto 2 akcje”).
**JARVIS:** uruchamia automatyzacje i sceny ręczne na prośbę osoby (2.7) i działa jako blok w przepływie (2.16–2.18).
Tworzenie automatyzacji przez Jarvisa jest poza zakresem.

## 4. Na co trzeba uważać (edge-case'y, uprawnienia, wydajność, integracje)

- **Uprawnienia:** 2.8, 2.17, 2.29–2.32, 2.40; Member uruchamiający automatyzację z prawami admina to świadoma decyzja
  (A6) z opcją „tylko admini”; utrata roli przez osobę, z której prawami działa automatyzacja = błąd bloków (jak dziś).
- **Edge-case'y:** usunięta automatyzacja użyta w scenie (blok sceny w błędzie + ostrzeżenie na liście), zmiana
  parametrów automatyzacji użytej w scenie, odinstalowany dodatek (automatyzacje z jego narzędziami wyłączone z powodem,
  jak dziś), zmiana strefy czasowej domu (terminy liczone od nowa), równoczesna edycja przez dwie osoby (zapis późniejszy
  nie nadpisuje po cichu: ostrzeżenie o zmianie), odejście autora z domu.
- **Prywatność i dane:** skróty danych w historii mogą zawierać dane domu (tylko edytujący, 2.36); odpowiedź próbki nie
  jest przechowywana (2.27); dane domu idą do modelu wg zasad `jarvis-model-per-scope` (przełącznik „tylko model domu i
  serwera”); lokalizacja nigdy w webhookach bez zgody (jak dziś).
- **Wydajność / skala:** serwer domowy (Wyse 5070) i lokalny model 8B: limity 2.18 i 2.34, odstęp czasowy ≥ 5 min,
  przebiegi czasowe rozłożone w obrębie minuty; katalog liczony na żądanie i krótko pamiętany.
- **Integracje:** opisy wyniku narzędzi w kicie pluginów, Devices, rdzeniu i manifeście HomeMix; listy i obiekty w opisach
  zdarzeń dodatków i pluginów; pluginy (Todo, Chat, Notes, Pogoda, Pomodoro) dostają opisy w swoich repozytoriach;
  n8n bez zmian (webhooki i bramka MCP), plus krótki przewodnik w `docs/`.
- **Front end:** kanwa na pakiecie Vue Flow (zgoda właściciela, A13).

## 5. Poza zakresem (Out of scope)

- Wykonywanie kodu (JS/Python) i piaskownice; większe rzeczy → n8n przez webhook.
- Pętle, „dla każdego elementu”, zmienne globalne, bloki łączące ścieżki, równoległe (asynchroniczne) wykonanie.
- Opóźnienie / „przez X minut” / czekanie w środku przebiegu.
- Sceny w scenach i wywoływanie scen z automatyzacji.
- Tworzenie i edycja automatyzacji przez Jarvisa.
- Zdalne źródła MCP aplikacji trzecich (E13: później).
- Automatyzacje między domami i publiczne szablony w sklepie.
