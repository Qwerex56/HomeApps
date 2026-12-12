# BMW E87: urządzenie K-CAN, JARVIS włącza grzanie foteli

Status: **szkic planu (2026-12-11, v2: start od obrotów), bez kodu.** Decyzje K1–K16 na końcu czekają na właściciela.
Wątek: „Zaplanować sterowanie K-CAN BMW E87”. Przegląd master: 6b9e61e (3.2.0, 2026-12-10).

## 0. Skąd startujemy

**Nowe commity na master od c4bb8af (97 szt.):** automatyzacje 2.0 i sceny (AU-0..AU-7, graf, blok „Zapytaj Jarvisa”,
wyzwalacze ręczne/czasowe/zdarzenia), wydanie 3.2.0, łatki pakietów (Bcl.Cryptography, Identity.Core), README + licencja MIT.
Dla urządzeń tylko f2919d1 (schematy wyjścia narzędzi `_state`/`_events`). Ważne dla tego planu: **automatyzacja może
reagować na wartość urządzenia** (docs/automations.md), więc „zapłon włączony + mróz → grzej fotel” działa bez nowego kodu.

**Co już mamy i czego używamy bez zmian:**

| Klocek | Gdzie | Użycie tutaj |
|---|---|---|
| Komponent ESP-IDF `homeapps-device` (Wi-Fi, TLS bundle/pinned/TOFU, WS link, `/devices/report`, setup AP) | `firmware/homeapps-device` | łączność urządzenia w aucie |
| C3 SuperMini sparowany i zmierzony (E-1b, PR #100/#101) | `firmware/tests/c3-power-lab` | wiemy, że płytka + komponent działają |
| Capability `heating` (control `level`) i **rola `seat_heater`** | `docs/device-capabilities.md` | fotel kierowcy i pasażera jako 2 instancje |
| Własna capability z przestrzenią nazw (D14) | j.w. | `qwerex56/vehicle`: zapłon, prędkość, stan magistrali |
| Narzędzia MCP z deskryptora (`<slug>_set`, `_state`, `_events`) + przełączniki JARVIS-a (`mayControl`, `asks`) | `docs/devices.md` | „Jarvis, grzej fotel” = `device_bmw-e87_set` |
| `set` → `set_result {ok:false, text}` w 20 s | `docs/devices-protocol.md` | urządzenie odmawia, gdy zapłon wyłączony |
| Specyfikacja mostu BLE (telefon = niezaufana rura, TLS end-to-end) | `docs/ble-bridge.md` | ścieżka 1; dziś tylko stub w firmware |
| Scenariusz P8 „telefon jako hotspot” | `plans/features/esp32-c3-test.md` | ścieżka 2 |

Reguła gałęzi smart-devices (nie ruszać master) dotyczyła planu H-0..H-9, który jest już na master; tutaj obowiązuje
zwykły tryb: etap = własna gałąź + PR do właściciela, nigdy merge samemu.

## 1. Cele

1. **Test całego systemu na prawdziwym, ruchomym urządzeniu:** parowanie, deskryptor, capabilities, MCP, JARVIS,
   potwierdzenia, zdarzenia, automatyzacje, urządzenie, które regularnie znika (auto zgaszone).
2. **Pierwsza funkcja (v2, patrz 1a): odczyt obrotów + automatyzacja > 3500.** Druga: „Jarvis, włącz grzanie fotela (kierowcy, poziom 3)” → fotel grzeje, stan wraca do aplikacji.
3. **Porównanie dwóch ścieżek łączności:** (1) most BLE przez telefon, (2) hotspot z telefonu. Opóźnienie komendy,
   czas do „online” po przekręceniu kluczyka, stabilność, wygoda na co dzień (Android LG G6 vs iPhone 13 mini).
4. **Bezpieczne podejście do magistrali:** najpierw tylko słuchanie, zapis wyłącznie whitelisty i za jawną zgodą.

**Poza zakresem:** zdalne grzanie przy zgaszonym aucie (patrz 3.3), cokolwiek na PT-CAN/F-CAN/D-CAN, zamki, szyby,
immobilizer/CAS, kodowanie modułów. To wszystko zostaje na horyzont (sekcja 9) albo nigdy.

## 1a. Pierwsza funkcja: obroty silnika (zmiana właściciela, 2026-12-11)

Właściciel zmienił start: **najpierw tylko odczyt obrotów i zdarzenie na serwer, a na serwerze automatyzacja „obroty > 3500”.**
Grzanie foteli (zapis na magistralę) przesuwa się na etap K-3. Plusy: pierwszy etap w ogóle nie nadaje na K-CAN
(listen-only), a i tak testuje całą drogę: urządzenie → Devices → szyna zdarzeń → automatyzacja → akcja.

**Auto:** E87 LCI 2007, silnik N47 (diesel, bieg jałowy ok. 800 obr/min).

**Ramka obrotów (do potwierdzenia w aucie):** `0x0AA` na K-CAN, 8 bajtów, obroty = `(bajt5 << 8 | bajt4) / 4`.
Źródła: emulacja obrotomierza E90 na K-CAN 100 kbit/s (gist jakka351) i lista E87/E90 K-CAN (llilakoblock, „Engine RPM
and throttle position”). Przykładowa ramka `5F 59 FF 00 34 0D 80 99` daje `0x0D34 / 4 = 845` obr/min, czyli bieg jałowy.
Częstotliwość ramki nieznana (zmierzymy; zwykle dziesiątki ms). Potwierdzenie w K-1: jałowy ok. 800, przegazówka na postoju
do ok. 2500 i porównanie z obrotomierzem.

**Ile wysyłać na serwer.** Ramka przychodzi wiele razy na sekundę, a link pozwala na 120 ramek/min. Urządzenie:
- liczy obroty z każdej `0x0AA` (filtr akceptacji TWAI tylko na `0x0AA` i `0x130`, reszta nie budzi CPU),
- wysyła sensor `rpm` jako `state` najwyżej raz na 2 s i tylko przy zmianie o ≥ 100 obr/min (podgląd w aplikacji, JARVIS),
- wysyła **zdarzenie `rpm_high` `{rpm}`** raz, gdy obroty przekroczą próg; uzbraja się ponownie dopiero po spadku
  300 obr/min poniżej progu (histereza) i wtedy wysyła `rpm_normal` `{max, seconds}` (szczyt i czas powyżej progu).

**Dlaczego próg także w urządzeniu.** Wyzwalacz automatyzacji porównuje wartość z poprzednią (`changed`, `roseTo`, `fellTo`,
`FlowDefinition.Edge`), ale nie ma „przekroczenia progu”. Sam sensor `rpm` + warunek `> 3500` uruchamiałby automatyzację
przy każdej zmianie powyżej 3500 (kilka razy na sekundę jazdy w wysokich obrotach). Dlatego urządzenie zgłasza
przekroczenie raz, a automatyzacja ma swój warunek `rpm > 3500` (próg w urządzeniu to control `rpm_threshold`,
domyślnie 3500, zmienialny z aplikacji). Decyzja K15.

**Co robi automatyzacja (K16):** np. powiadomienie „Wysokie obroty: 3720” albo wiadomość w czacie domu. Akcja jest
dowolna; test dotyczy drogi zdarzenia.

**Sprzęt tego etapu (K2):** C3 SuperMini + **SN65HVD230** na wbudowanym TWAI (2 piny, 3,3 V, bez dzielnika, bez
dodatkowej biblioteki; zdjąć 120 Ω). MCP2515 działa też, ale to osobny kontroler na SPI (4 piny + INT), moduł zwykle 5 V
z TJA1050 (wymaga dopasowania poziomów SPI), a ESP-IDF nie ma do niego oficjalnego sterownika, czyli nowa zależność.
Zostaje jako zapas.

## 2. Architektura

```mermaid
flowchart LR
  U[Właściciel: czat/głos JARVIS] --> J[Jarvis]
  J -- MCP device_bmw-e87_set --> D[Devices]
  D -- WS link: set --> P{Telefon}
  P -- "ścieżka 2: hotspot Wi-Fi (IP)" --> E[ESP32-C3 w aucie]
  P -- "ścieżka 1: BLE, tunel TLS" --> E
  E -- TWAI 100 kbit/s --> T[Transceiver K-CAN]
  T --- K[(K-CAN E87)]
  K --- SZM[SZM: przyciski foteli] & JBE[JBE: steruje grzaniem]
```

Urządzenie zawsze mówi **tym samym protokołem** (`homeapps.device/1`, TLS do home-apps.dev). Telefon w obu ścieżkach
tylko przenosi bajty; serwer nie wie, którędy przyszły.

### 2.1 Ścieżka 2: hotspot (najpierw, zero nowego kodu łączności)

- W setup urządzenia wpisany hotspot telefonu (2,4 GHz). Urządzenie = zwykłe urządzenie „connected” (WS, nie sleepy),
  heartbeat 30 s, więc `set` dochodzi od razu.
- **iPhone 13 mini:** ESP32 widzi tylko 2,4 GHz, więc trzeba włączyć **„Maksymalizuj zgodność”** (Ustawienia →
  Hotspot osobisty); Apple: urządzenia obce są **rozłączane po 90 s bez ruchu** (heartbeat/ping WS < 90 s, dlatego 30 s);
  hotspot iPhone'a bywa niewidoczny, gdy nikt nie jest podłączony i nie jest otwarty ekran hotspotu („Pozwalaj innym
  dołączać” włączone). Do sprawdzenia w praktyce: czy po wejściu do auta urządzenie samo się podłączy bez ruszania telefonu
  (to główne ryzyko wygody tej ścieżki na iOS).
- **LG G6 (Android 8/9):** hotspot działa stabilnie w tle; wyłączyć „wyłącz hotspot, gdy bezczynny” w ustawieniach LG.
- Firmware komponentu trzyma **jedną** sieć Wi-Fi. Zmiana telefonu = ponowny setup. Druga sieć (np. dom w garażu)
  to decyzja K9.

### 2.2 Ścieżka 1: most BLE (właściwy cel, więcej pracy)

- Kontrakt już jest: `docs/ble-bridge.md` (GATT `Info/Up/Down/Control`, TLS przez telefon, telefon nie widzi treści).
- **Luka:** spec mówi „WebSocket przez BLE poza zakresem, tylko tryb report”. Dla auta to złe: w trybie report komenda
  czeka do następnego raportu (+ pełny handshake TLS co raport). Auto ma zasilanie, gdy działa, a telefon jest obok
  kierowcy, więc proponuję **„tryb połączony przez BLE”**: telefon trzyma jedno połączenie TCP, urządzenie trzyma przez
  nie link WS. Serwer bez zmian; zmienia się tylko dokument i aplikacja telefonu (decyzja K6).
- **Aplikacja testowa Android (LG G6):** skan, bond (LE Secure Connections), `SETUP`, przekaźnik TCP↔GATT z `CREDIT`,
  usługa pierwszoplanowa. Android 8/9 wymaga do skanu BLE **zgody na lokalizację i włączonej lokalizacji** (przed Androidem 12
  tak działa skanowanie). Technologia: decyzja K7.
- **iPhone 13 mini (później, osobny etap):** CoreBluetooth w tle działa tylko z trybem `bluetooth-central` i jest
  ograniczone: aplikacja zamknięta przez użytkownika (force quit) **nie jest wznawiana** zdarzeniem BLE; od iOS 26
  wznowienie po wyłączeniu BT z Centrum sterowania/force quit tylko dla aplikacji używających AccessorySetupKit
  (Apple TN3115). Długie połączenie TCP w tle, gdy ekran zgaszony, jest niepewne. Instalacja wymaga konta deweloperskiego
  (darmowe = podpis na 7 dni). Wniosek: iOS przez BLE tylko jako eksperyment po Androidzie; na co dzień na iPhonie
  realniejszy jest hotspot.

## 3. Sprzęt

### 3.1 Płytka: C3 SuperMini w aucie, S3 na stole

| | ESP32-C3 SuperMini | ESP32-S3 |
|---|---|---|
| Kontroler CAN | TWAI ×1 (CAN 2.0, piny przez GPIO matrix) | TWAI ×1 |
| Radio | Wi-Fi 2,4 + BLE 5 | Wi-Fi 2,4 + BLE 5 |
| Zasoby | 1 rdzeń RISC-V 160 MHz, ~400 KB SRAM | 2 rdzenie, często PSRAM, USB OTG |
| Za | już działa z komponentem i parowaniem, mały, tani | zapas RAM na bufor ramek, USB do logów, karta SD |
| Przeciw | ciasno w RAM przy NimBLE + mbedTLS + WS naraz (do zmierzenia w K-4) | większy |

**Rekomendacja (K1):** C3 SuperMini jako urządzenie w aucie; **S3 jako „emulator auta” na biurku** (odtwarza nagrane
ramki, odbiera wstrzyknięte), a później baza sniffera z horyzontu. Dwie płytki = test magistrali bez auta.
Piny TWAI na C3: dowolne wolne GPIO poza strapping (2, 8, 9) i USB (18, 19), np. GPIO4 = TX, GPIO5 = RX (do potwierdzenia).
ESP32 nie ma wbudowanego transceivera (dokumentacja TWAI).

### 3.2 Transceiver: K-CAN to nie zwykły CAN

- K-CAN w E8x/E9x: **100 kbit/s, low-speed fault-tolerant CAN (ISO 11898-3)**, nie high-speed. Potwierdzone na E87:
  autor z mups.co.zw najpierw ustawił 500 kbit/s (błędy), przy 100 kbit/s czyta; użył MCP2551 i sam pisze, że to zły typ.
- **Sprostowanie właściciela (2026-12-11): TJA1050 (high-speed) sterował już K-CAN w jego wcześniejszych testach.**
  Przyjmujemy go jako transceiver główny, także do zapisu. Wyjaśnienie, czemu to działa: odbiornik HS widzi recesyw FT
  (ok. −5 V różnicowo) jako recesyw, a dominant nadajnika HS (ok. +2 V) moduły FT odbierają jako dominant. Nie jest to
  zgodne z normą ISO 11898-3 (inna terminacja, gorsza odporność na przerwę jednego przewodu), więc w K-1 i tak mierzymy
  napięcia CAN_H/CAN_L i liczbę błędów magistrali (TEC/REC z TWAI) przy nadawaniu.
- **TJA1050 to układ 5 V:** zasilanie 5 V (z USB płytki), wejście TXD przyjmuje 3,3 V z ESP (próg HIGH ok. 2 V, sprawdzić
  w karcie katalogowej), **wyjście RXD ma 5 V: dzielnik (np. 10k/20k) przed GPIO ESP**, bo ESP32 nie toleruje 5 V.
- TJA1055T/3 (fault-tolerant, zgodny z normą, 3 V) zostaje jako opcja przy montażu na stałe, jeśli pomiary pokażą błędy.
  SN65HVD230 (3,3 V, bez dzielnika) to zamiennik TJA1050, gdy będzie pod ręką.
- **Zdjąć rezystor 120 Ω** z taniego modułu (FT CAN ma terminację rozproszoną w modułach).
- Wspólna masa auta i płytki obowiązkowo.

### 3.3 Zasilanie i podłączenie

- **Najprościej: gniazdo 12 V + ładowarka USB → USB-C płytki.** Brak lutowania zasilania, filtracja i ochrona przed
  przepięciami (load dump) są w ładowarce. Docelowo, przy montażu na stałe: przetwornica samochodowa z zabezpieczeniem
  przed odwrotną polaryzacją i bezpiecznikiem (K3).
- Grzanie foteli działa **od zacisku 15 (zapłon)** (BMW SBT E81/E87/E90). Urządzenie zasilane razem z zapłonem
  niczego nie rozładuje. **Słuchające urządzenie nie budzi magistrali**; wysłanie ramki do uśpionego K-CAN obudziłoby
  całą sieć auta i rozładowywało akumulator, więc zapis tylko przy zapłonie (patrz 5).
- Wpięcie w K-CAN: za radiem (wtyczka Quadlock: CAN_H zielono-pomarańczowy, CAN_L zielony; mups.co.zw dla E87 118i
  2009). **Złącze OBD milczy** (JBE nie przepuszcza K-CAN na D-CAN). Do potwierdzenia na schemacie dla roku i wersji
  auta właściciela (K4), np. ISTA/ETK.

## 4. Grzanie foteli na K-CAN: co wiemy, a co wyjdzie ze sniffingu

**Jak to działa w E87 (BMW SBT):** przełączniki w konsoli środkowej (**SZM**), sterowanie grzaniem przez **JBE**
(PWM do modułu grzania fotela, który pilnuje temperatury), trzy diody = aktualny stopień, działa od zacisku 15.
Wersja z pamięcią fotela: grzaniem kierowcy steruje moduł fotela (SM) na K-CAN.

**Identyfikatory (z listy E90 K-CAN, gist MorGuux; E87 ma tę samą architekturę, ale to NIE jest pewne dla E87):**

| ID | Nazwa | Nadawca | Pewność |
|---|---|---|---|
| `0x1E7` | Obsługa grzania/klimatyzacji fotela, kierowca | SZM | średnia, potwierdzić sniffingiem |
| `0x1E8` | j.w., pasażer | SZM | średnia |
| `0x23C` / `0x23F` | Status komfortu fotela kierowcy/pasażera | SM_FA / SM_BF (tylko z modułem fotela) | niska dla wersji bez pamięci |
| `0x130` | Status zacisków (KL15 itd.) | CAS | wysoka co do ID, układ bajtów do ustalenia |
| `0x1A0` | Prędkość (K-CAN) | DSC | wysoka co do ID, skala do ustalenia |

**Nie znalazłem rzetelnego źródła z bajtami ramek przycisku fotela.** Zakładam (do sprawdzenia): SZM wysyła ramkę
przy naciśnięciu (może z licznikiem/sumą kontrolną), każde naciśnięcie zmienia stopień w cyklu 3 → 2 → 1 → 0,
a stan stopnia da się odczytać z ramki JBE albo z diod. Wszystko to ustala etap K-1.

**Procedura identyfikacji (K-1, listen-only):**
1. Nagrywanie całej magistrali przy zapłonie, bez dotykania niczego (tło, ok. 400 ramek/s według mups.co.zw).
2. 10× przycisk kierowcy, przerwy 5 s, potem 10× pasażera; znacznik czasu każdego naciśnięcia (przycisk BOOT na płytce
   wstawia znacznik do logu).
3. Różnica: ID, które pojawiają się/zmieniają tylko po naciśnięciu → kandydat „przycisk”; ID, które po naciśnięciu
   zmieniają się trwale → kandydat „stan stopnia”.
4. To samo dla zapłonu (kluczyk 0/R/15/start) i jazdy powolnej (prędkość) dla `0x130` i `0x1A0`.
5. Wynik: `docs/bmw-e87-kcan.md` z ramkami **auta właściciela** (z VIN-em/datą produkcji tylko lokalnie, nie w repo).

Narzędzie: firmware wypisuje ramki w formacie GVRET/SavvyCAN przez USB (laptop w aucie) albo w prostym CSV
(decyzja K5). SavvyCAN robi porównania i wykresy bitów, nie piszemy własnego narzędzia.

## 5. Model bezpieczeństwa

**Na magistrali (urządzenie), od najsilniejszego:**
1. **Domyślnie listen-only** (TWAI `enable_listen_only`: nie nadaje nawet ACK ani ramek błędu; `transmit` zwraca błąd).
2. **Zapis wymaga dwóch zgód naraz, obu poza zasięgiem sieci:** flaga kompilacji `KCAN_TX_ENABLED` (domyślnie
   wyłączona) i fizyczny przełącznik na linii TX albo pinie trybu transceivera. Stan widać w sensorze `bus`
   (`listen_only`/`armed`). Zdalnie nie da się „uzbroić” zapisu (K10).
3. **Whitelista**: nadajemy tylko ID i treści nagrane w K-1 dla przycisków foteli. Żadnego innego ID; filtr w
   kodzie wysyłki, nie tylko w akceptacji odbioru.
4. **Warunki przed każdym naciśnięciem:** świeży `0x130` z KL15 = on (max 1 s), magistrala bez błędów (TWAI nie w
   bus-off/error-passive), limit 1 naciśnięcie/300 ms i max 6 naciśnięć na komendę, potem pętla zamknięta: czekamy na
   ramkę stanu. Bez potwierdzenia stanu w 3 s: stop, `set_result ok:false`.
5. **Wyłącznik awaryjny:** przytrzymanie BOOT 2 s = powrót do listen-only do następnego restartu; bus-off = koniec
   zapisu do restartu.
6. **Tylko K-CAN.** Nigdy PT-CAN, F-CAN, D-CAN, nigdy diagnostyka/kodowanie, nigdy CAS i zamki.

**Po stronie HomeApps (bez zmian w kodzie):**
- Komenda przychodzi tokenem delegowanym JARVIS-a (`act`), Devices sprawdza D6 (Member+) i `JarvisMayControl`.
- `JarvisAsks` = **włączone** dla auta: JARVIS pyta „tak/nie” przed `set` (decyzja K11).
- Kto może sterować: urządzenie jest domowe (`smart_home`). Żeby tylko właściciel sterował bez zmian w serwerze:
  **osobne gospodarstwo „Auto”, w którym jest tylko on** (K8).
- Telefon jest niezaufany: TLS kończy się na ESP; sekret i token nie wychodzą z urządzenia.
- Kradzież urządzenia/auta: ktoś z płytką ma tylko tożsamość tego urządzenia; admin usuwa urządzenie. NVS bez
  szyfrowania (E7 z testu C3), więc sekret da się wyczytać z flasha: akceptowalne dla testu, do decyzji przy montażu
  na stałe.

**„Tylko gdy auto stoi”:** dla grzania foteli to zbędne (przycisk w aucie działa w czasie jazdy i nie wpływa na
prowadzenie). Proponuję: grzanie dozwolone przy KL15 bez względu na prędkość; warunek „prędkość = 0” wprowadzamy
od razu w firmware jako mechanizm (z `0x1A0`), ale włączamy go dla przyszłych funkcji (K12).

**Kierowca i telefon:** w czasie jazdy tylko głos bez trzymania telefonu (art. 45 ust. 2 pkt 1 Prawa o ruchu drogowym
zakazuje korzystania z telefonu trzymanego w ręku). Potwierdzenie „tak” głosem działa w trybie z wake word, ekran nie
jest potrzebny; jazdowe scenariusze testujemy dopiero po teście na postoju.

## 6. Integracja z Devices i capabilities

Deskryptor (szkic, `homeapps.device/1`):

```json
{ "proto": "homeapps.device/1", "model": "qwerex56/bmw-e87-kcan-v1", "purpose": "smart_home",
  "roles": ["seat_heater"], "heartbeat": 30,
  "capabilities": [
    { "type": "heating", "id": "kierowca" }, { "type": "heating", "id": "pasazer" },
    { "type": "qwerex56/vehicle", "definition": { "version": 1, "fields": [
      { "kind": "sensor", "name": "ignition", "value": { "type": "string", "enum": ["off","radio","on","engine"] } },
      { "kind": "sensor", "name": "speed", "value": { "type": "number" }, "required": false },
      { "kind": "sensor", "name": "bus", "value": { "type": "string", "enum": ["listen_only","armed","error","bus_off"] } } ] } } ],
  "controls": [
    { "name": "kierowca.level", "value": { "type": "integer", "minimum": 0, "maximum": 3 } },
    { "name": "pasazer.level",  "value": { "type": "integer", "minimum": 0, "maximum": 3 } } ],
  "sensors": [ "ignition", "speed", "bus" ],
  "jarvis": "BMW E87 właściciela. Grzanie foteli 0-3 (0 = wyłączone) działa tylko przy włączonym zapłonie. Zapis na magistralę włącza tylko właściciel fizycznym przełącznikiem." }
```

(Dokładne nazwy pól deskryptora wg `docs/devices-protocol.md` przy implementacji; to szkic znaczenia.)

- JARVIS dostaje `device_bmw-e87_set {control: "kierowca.level", value: 3}`; urządzenie naciska wirtualny przycisk
  aż stan = 3 i wysyła `set_result ok` + `state`. Przy KL15 off: `ok:false, "zapłon wyłączony"`. Auto zgaszone:
  `409 devices.offline`, JARVIS mówi „auto jest wyłączone”.
- `kierowca.level` jest też **sensorem prawdy**: naciśnięcie przycisku w aucie ręką zmienia stan w aplikacji.
- **Zdarzenia** (`ignition_changed`) trafiają na szynę zdarzeń domu, więc automatyzacja: „zapłon `on`, a prognoza
  (`pogoda_forecast`) < 3 °C → grzej kierowcę na 3” testuje AU-* bez kodu.
- Dlaczego „uzbrojenie” nie jest controlem: przy `JarvisMayControl` JARVIS widzi w `_set` wszystkie controle, a
  **firmware nie wie, kto wysłał `set`** (protokół nie niesie nadawcy). Więc zgoda na zapis zostaje fizyczna (K10).

**Jedyna potrzebna zmiana serwera: urządzenie, które znika codziennie.** Po każdej jeździe auto milknie, a po 2,5 okresu
heartbeat Devices ogłasza `DeviceWentSilent` i powiadamia adminów; potem „urządzenie znów raportuje”. Przy dwóch jazdach
dziennie to 4 powiadomienia/dzień. Propozycja (K13): flaga deskryptora `"intermittent": true` = brak alarmu ciszy
i brak powiadomień, tylko `offline`, plus status `parked` wysyłany przed zgaśnięciem, jeśli zdążymy (KL15 off → ostatni
`status`). To mała zmiana w Devices, ale zmienia kontrakt: spec + `/spec-debate`.

## 7. Etapy

| Etap | Co | Gdzie | Zależy od |
|---|---|---|---|
| **K-0** | Sprzęt na biurku: 2× SN65HVD230, S3 ↔ C3 przy 100 kbit/s; S3 odtwarza `0x0AA` z rosnącymi obrotami i `0x130`; C3 liczy obroty, histereza, limity wysyłki | firmware (K14) | brak (masz płytki) |
| **K-1** | Listen-only w aucie: napięcia CAN_H/CAN_L, nagranie, potwierdzenie `0x0AA` (wzór, częstotliwość) i `0x130`; przy okazji nagranie przycisków foteli na później; `docs/bmw-e87-kcan.md` | auto + laptop | K-0 |
| **K-2** | **Pierwsza funkcja:** urządzenie przez **hotspot** (LG G6, potem iPhone): deskryptor (`rpm`, `ignition`, `rpm_high`/`rpm_normal`, `rpm_threshold`), automatyzacja „rpm_high i rpm > 3500 → powiadomienie” | firmware + istniejący serwer | K-1 |
| **K-2s** | Spec `intermittent` (K13) → `/spec-debate` → `/run-feature` w Devices | HomeApps `src/Devices` | równolegle z K-2 |
| **K-3** | Grzanie foteli, czyli zapis: identyfikacja przycisków (K-1), whitelista, zgody, pętla zamknięta; najpierw na emulatorze S3, potem w aucie **na postoju z silnikiem** | firmware | K-2 |
| **K-4** | Most BLE: transport BLE w komponencie (dzisiejszy stub), tryb połączony przez BLE (K6), aplikacja testowa Android na LG G6 | `firmware/homeapps-device` + aplikacja (K7) | K-3 |
| **K-5** | Pomiary obu ścieżek (tabela jak E-4): czas od kluczyka do online, opóźnienie `set`, zerwania przez 1 tydzień jazd | docs | K-4 |
| **K-6** | (opcja) iOS: BLE eksperymentalnie, wnioski | aplikacja | K-5 |

Każdy etap: osobna gałąź, PR do właściciela. Zasady lean: bez nowych abstrakcji, bez nowych pakietów w serwerze;
w firmware tylko sterownik TWAI z ESP-IDF (nowe API `esp_twai_onchip.h` w v6, IDF 6.0.2 jak w power lab).

## 8. Ryzyka

| Ryzyko | Co robimy |
|---|---|
| Zły transceiver uszkadza/zakłóca K-CAN | listen-only do K-3; TJA1050 sprawdzony przez właściciela, ale pomiar napięć i liczników błędów TWAI przed zapisem; bez 120 Ω; TJA1055/3 jako zapas |
| Wstrzyknięta ramka koliduje z SZM (ta sama ID, inne dane naraz) | wysyłka tylko jednorazowo jak przycisk, nie cyklicznie; pętla zamknięta; bus-off = koniec |
| Ramki E87 inne niż z listy E90 | sniffing K-1 przed jakimkolwiek zapisem |
| Licznik/suma kontrolna w ramce przycisku | odtwarzamy dokładnie nagrany ciąg; jeśli licznik zależy od SZM, rozpracowanie w K-1 albo etap staje (K-3 bez gwarancji) |
| Budzenie magistrali i rozładowanie akumulatora | zasilanie od KL15, brak nadawania bez KL15 |
| Przepięcia 12 V | ładowarka USB/przetwornica samochodowa, bezpiecznik |
| Bezpieczeństwo jazdy | tylko K-CAN komfort, nic z napędu/hamulców/poduszek; telefon bez rąk |
| Gwarancja/ubezpieczenie | auto ponad gwarancją; wpięcie odwracalne (bez cięcia kabli, złączki), dokumentacja wpięcia; przy szkodzie elektrycznej modyfikacja może być argumentem ubezpieczyciela: montaż do zdjęcia |
| Prawo | sterowanie komfortem nie zmienia homologacji; obsługa telefonu w ręku w czasie jazdy zakazana (5) |
| iPhone hotspot/BLE w tle zawodne | Android jako referencja; iPhone jako pomiar wygody, nie warunek sukcesu |
| Kradzież płytki z sekretem | usunięcie urządzenia w aplikacji; NVS bez szyfrowania świadomie |

## 9. Horyzont (tylko zaznaczone): sniffer CAN ze sterowaniem

Po udanym teście: S3 z PSRAM i kartą SD jako stały sniffer K-CAN, w HomeApps podgląd ruchu (ID, częstotliwość,
zmiany bitów), nagrywanie i opisywanie ramek (własny DBC), odtwarzanie z whitelistą i tymi samymi zgodami, kolejne
funkcje (np. lusterka, oświetlenie, czytanie temperatury zewn., spalania, przebiegu do JARVIS-a). Osobny plan; tam też
decyzja, czy widok ruchu to dodatek HomeMix, czy część Devices.

## 10. Decyzje do właściciela

| # | Pytanie | Opcje | Rekomendacja |
|---|---|---|---|
| K1 ✅ | Płytka w aucie | **C3 SuperMini** (właściciel, 2026-12-11); S3 jako emulator auta na biurku | rozstrzygnięte |
| K2 | Transceiver (właściciel: MCP2515 albo SN65HVD230; TJA1050 sprawdzony u Ciebie w aucie) | a) **SN65HVD230 + wbudowany TWAI**; b) moduł MCP2515 (SPI, z TJA1050) | **a**: 2 piny, 3,3 V, listen-only sprzętowo, bez nowej biblioteki |
| K3 | Zasilanie | a) **ładowarka USB w gnieździe 12 V (KL15/R)** na test; b) przetwornica na stałe od razu | **a**, b przy montażu na stałe |
| K4 | Twoje auto | ✅ E87 LCI 2007, N47. Zostaje do K-3: grzanie foteli fabryczne z przyciskami w konsoli? pamięć fotela? radio z Quadlockiem (miejsce wpięcia)? | Quadlock potrzebny już w K-1 |
| K5 | Narzędzie do analizy | a) **GVRET + SavvyCAN** przez USB; b) własny CSV + skrypt | **a** |
| K6 | BLE: tryb połączony (WS przez tunel) dla zasilanych urządzeń | a) **tak, rozszerzyć `ble-bridge.md`**; b) tylko report jak w specu | **a** (komenda od razu, bez handshake co raport) |
| K7 | Aplikacja testowa Android | a) **Kotlin, minimalna** (BLE + TCP, ~1 ekran); b) .NET Android/Avalonia na rdzeniu z planu desktopu (R1); c) MAUI | **a** na test (najmniej ryzyka z BLE na Android 8/9), b gdy rdzeń R-1 będzie gotowy |
| K8 | Kto steruje autem | a) **osobne gospodarstwo „Auto” tylko z Tobą**; b) wspólne gospodarstwo (Member+ steruje) | **a** (zero zmian w serwerze) |
| K9 | Druga sieć Wi-Fi w firmware (np. dom w garażu) | a) **nie, tylko hotspot**; b) dwie sieci w setup | **a** |
| K10 | Jak „uzbroić” zapis na magistralę | a) **tylko fizyczny przełącznik + flaga kompilacji**; b) control `tx_armed` w aplikacji + tekst dla JARVIS-a; c) zmiana serwera: controle „tylko człowiek” | **a** (najprostsze i bez dziury) |
| K11 | JARVIS pyta przed grzaniem | a) **tak (`JarvisAsks` on)**; b) „nie pytaj” po pierwszych testach | **a** na start |
| K12 | Warunek prędkości | a) **grzanie przy KL15 w każdej prędkości, warunek 0 km/h gotowy dla przyszłych funkcji**; b) tylko na postoju | **a** |
| K13 | Urządzenie „intermittent” bez alarmu ciszy | a) **flaga w deskryptorze + spec**; b) żyć z powiadomieniami; c) wyciszyć powiadomienia ręcznie | **a** |
| K14 | Gdzie kod firmware auta | a) **`firmware/examples/bmw-e87-kcan` w HomeApps** (jak inne przykłady); b) osobne repo `HomeApps.Car`; c) piszesz sam logikę (D7), ja daję komponent + emulator | **a** na test, horyzont sniffera wtedy osobno |

| K15 | Gdzie próg obrotów | a) **urządzenie zgłasza przekroczenie raz (`rpm_threshold` z aplikacji, histereza 300), automatyzacja ma warunek > 3500**; b) tylko sensor `rpm`, cały próg w automatyzacji (wiele uruchomień); c) nowy wyzwalacz „przekroczenie progu” w automatyzacjach (zmiana serwera, spec) | **a** teraz, c jako mała poprawka AU później |
| K16 | Co robi automatyzacja przy > 3500 | powiadomienie / wiadomość w czacie / zapis zdarzenia / coś innego | powiadomienie |

## Źródła

- `0x0AA` obroty na K-CAN 100 kbit/s, wzór `/4` z bajtów 4–5: https://gist.github.com/jakka351/4c8b7daee9bb17f03a04137743e27c45
- Lista ramek K-CAN E87/E90 (0x0AA, 0x130, 0x1A6, 0x1B4): https://github.com/llilakoblock/bmw-e87-e90-can-bt

- K-CAN E87, 100 kbit/s, Quadlock, OBD milczy, HS vs FT, listen-only: https://mups.co.zw/blog/esp32-can-bus-bmw/
- Lista ID K-CAN E90 (0x1E7/0x1E8 SZM, 0x130 CAS, 0x1A0, 0x23C/0x23F): https://gist.github.com/MorGuux/1f93228d5dde65fc7f81d78ddf405f99
- Grzanie foteli E81/E87/E90 (SZM, JBE, PWM, KL15, 3 diody): https://workshop-manuals.com/bmw/3_series_e90/320i_n43_sal/6_si_techniques/61__general_electrical_system/5_sbt__electrically_adjustable_seats_e81_e87_e90_e91_e92_e93/page_4204
- IHKA i grzanie foteli (redukcja przez energy management): https://workshop-manuals.com/bmw/1_series_e87/120d_m47t2_5-door/6_si_techniques/64__heating_and_air_conditioning/2_sbt__integrated_heating_control_and_air-conditioning_system_e70_e81_e82_e87_e90_/page_4091
- TJA1055 (FT CAN, 125 kBd, /3 dla 3 V): https://www.nxp.com/products/interfaces/can-transceivers/legacy-can/fault-tolerant-can-transceiver:TJA1055T
- TWAI ESP-IDF v6 (listen-only, filtry, brak transceivera, 1 kontroler): https://docs.espressif.com/projects/esp-idf/en/v6.0/esp32s3/api-reference/peripherals/twai.html , C3: https://docs.espressif.com/projects/esp-idf/en/v6.0/esp32c3/api-reference/peripherals/twai.html
- Hotspot iPhone (Maksymalizuj zgodność 2,4 GHz, rozłączanie po 90 s): https://support.apple.com/guide/platform-support/sup025284ac0
- BLE w tle iOS, wznawianie (TN3115): https://developer.apple.com/documentation/technotes/tn3115-bluetooth-state-restoration-app-relaunch-rules
