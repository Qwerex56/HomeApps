# Komponent `homeapps-device`: przewodnik (stacja pogodowa na DHT11)

Przewodnik po publicznym API komponentu ESP-IDF z `firmware/homeapps-device` (stan: master `6b9e61e`, 3.2.0) i kompletny
przykład własnej stacji pogodowej z czujnikiem DHT11.

Zasada tego dokumentu: wszystko, co nie jest oznaczone, wynika wprost z kodu
(`include/homeapps_device.h`, `src/homeapps_device.c`, `src/homeapps_descriptor.c`, `src/homeapps_setup.c`) albo z
`docs/devices-protocol.md`. Miejsca oznaczone **[wniosek]** to moje wnioski, a nie coś, co kod gwarantuje.
Przykład DHT11 na końcu **nie był kompilowany ani wgrany na płytkę** (w chmurze nie ma ESP-IDF).

Powiązane: [devices-protocol.md](devices-protocol.md) (protokół), [device-capabilities.md](device-capabilities.md)
(capabilities i role), [c3-power-lab.md](c3-power-lab.md) (pomiary trybów zasilania na C3 SuperMini),
`firmware/homeapps-device/README.md`, `firmware/tests/c3-power-lab/main/main.c` (jedyna aplikacja sprawdzona na sprzęcie).

---

## 1. Jak to działa w skrócie

```
app_main
  └─ homeapps_start(&cfg)
       ├─ brak konfiguracji?  → portal setupu (AP "HomeApps-XXXX", http://192.168.4.1) → restart
       ├─ Wi-Fi (STA, tylko 2.4 GHz, WPA2)
       ├─ SNTP (zegar do pola "at" w eventach)
       ├─ parowanie: POST /devices/pair {code, descriptor} → deviceId + secret w NVS
       └─ urządzenie zasilane z sieci: zadanie "ha_link" (WebSocket /devices/link)
          urządzenie "sleepy":        nic więcej, ramki czekają na homeapps_flush()
  └─ homeapps_send_state / send_event / send_status   (ramki)
  └─ homeapps_flush()                                  (tylko sleepy: POST /devices/report)
```

Dwa tryby pracy wybierasz polem `descriptor.sleepy`:

| | `sleepy = false` (zasilanie z sieci / USB) | `sleepy = true` (bateria, deep sleep) |
|---|---|---|
| Połączenie | stały WebSocket `wss://<adres>/devices/link` | brak; jedno `POST /devices/report` na wybudzenie |
| `homeapps_send_*` | wysyła od razu (gdy link gotowy), inaczej kolejkuje | zawsze kolejkuje |
| Heartbeat (`status`) | komponent wysyła sam co `heartbeat_s` | musisz wysłać `homeapps_send_status` w każdym cyklu |
| Zmiana ustawienia z aplikacji (`on_set`) | od razu, przez link | w odpowiedzi na `/devices/report` (przy następnym wybudzeniu) |
| `homeapps_start` gdy brak Wi-Fi | czeka w nieskończoność | po 30 s zwraca `ESP_ERR_TIMEOUT` |

Z pomiarów na Twoim C3 SuperMini (memory/PR #101): przy zasilaniu z sieci najlepiej wypadł **modem sleep**
(`WIFI_PS_MIN_MODEM`), na baterii **deep sleep**. Dlatego przykład w rozdziale 5 to wersja sieciowa, a rozdział 6
pokazuje wariant bateryjny.

---

## 2. Typy

### 2.1 `homeapps_item_t`: jedna kontrolka, sensor, event albo akcja

```c
typedef struct {
    const char *name;        // nazwa pola
    const char *label;       // etykieta w UI (max 60 znaków)
    const char *description; // opis (max 300 znaków)
    const char *schema_json; // JSON Schema wartości
    const char *widget;      // tylko kontrolki: switch, slider, select, button
    const char *unit;        // tylko sensory: np. "C", "%" (max 20 znaków)
    bool notify;             // tylko eventy
    bool location;           // tylko eventy
    bool read_only;          // tylko akcje
    bool confirm;            // tylko akcje
} homeapps_item_t;
```

Niewykorzystane pola zostawiasz `NULL`/`false` (inicjalizacja designatorami `{ .name = ..., ... }`).

Reguły sprawdzane przez `homeapps_validate` (`src/homeapps_descriptor.c`):

- `name` kontrolki/sensora/eventu: `^[a-z][a-z0-9_]{0,29}` (opcjonalnie jedna kropka i drugi taki sam segment, np. `indoor.temperature`);
  nazwa akcji: `^[a-z][a-z0-9_]{0,19}$`.
- `schema_json` jest **wymagane** dla kontrolek i sensorów; musi być poprawnym JSON-em z `type`
  (`boolean`, `integer`, `number`, `string`, `object`, `array`, `null`) albo z `enum`/`const`; max 4000 znaków.
  Dla akcji `type` musi być `object`.
- Ta sama nazwa nie może się powtórzyć w kontrolkach i sensorach razem (to jedna przestrzeń nazw `state`).
- Max 50 pozycji na listę.

Kiedy czego użyć w stacji pogodowej:

- **sensor**: to, co mierzysz i tylko raportujesz (`temperature`, `humidity`). Pojawia się w UI jako odczyt.
- **kontrolka**: to, co członek domu może zmienić z aplikacji (np. `interval_s`, co ile sekund mierzyć). Serwer
  sprawdza wartość ze schematem, zanim trafi do `on_set`.
- **event**: coś, co się wydarzyło i ma trafić do historii (np. `sensor_error`). Przechowywany w historii zdarzeń,
  może włączać automatyzacje.
- **akcja**: **nie używaj**. Komponent je deklaruje w deskryptorze, ale ta wersja nie dostarcza ich do żadnego callbacku
  (README: "Descriptor `actions` are declared but this version does not deliver them to a callback yet").

Przykład:

```c
static const homeapps_item_t sensors[] = {
    { .name = "temperature", .label = "Temperatura", .schema_json = "{\"type\":\"number\"}", .unit = "C" },
    { .name = "humidity", .label = "Wilgotność",
      .schema_json = "{\"type\":\"number\",\"minimum\":0,\"maximum\":100}", .unit = "%" } };
```

### 2.2 `homeapps_descriptor_t`: opis urządzenia

```c
typedef struct {
    const char *model;               // "autor/nazwa", małe litery
    const char *version;             // "1.2.0"
    const char *purpose;             // "smart_home" (dla stacji), "assistant" lub "computer"
    const char *const *roles;        // tablica zakończona NULL, np. { "weather_station", NULL }
    const char *capabilities_json;   // tablica JSON, np. "[{\"type\":\"weather\"}]"; NULL = brak
    const char *jarvis;              // max 500 znaków: co JARVIS ma wiedzieć o urządzeniu
    int heartbeat_s;                 // 0 = domyślnie; 5..86400
    bool sleepy;                     // true = bez linku, używasz homeapps_flush()
    const homeapps_item_t *controls; size_t controls_len;
    const homeapps_item_t *sensors;  size_t sensors_len;
    const homeapps_item_t *events;   size_t events_len;
    const homeapps_item_t *actions;  size_t actions_len;
} homeapps_descriptor_t;
```

Pola:

- `model`: `autor/nazwa`, każdy segment `[a-z0-9][a-z0-9._-]*`, razem max 100 znaków. Np. `"qwerex56/dht11-station"`.
- `version`: `1`, `1.2` albo `1.2.3`, opcjonalnie `-beta.1`. Trafia też do każdej ramki `status` jako `firmware`.
- `purpose`: dla stacji `"smart_home"`.
- `roles`: max 10, każda `^[a-z][a-z0-9_]{0,39}$`. Dla stacji `weather_station` (rola z `device-capabilities.md`).
- `capabilities_json`: mówi serwerowi, jak rozumieć Twoje pola. `weather` oczekuje sensorów `temperature` (°C),
  `humidity` (%), `pressure` (hPa), wymaga co najmniej jednego z nich. `power` to `battery`/`voltage`/`source`.
  Nieznane albo niekompletne capabilities serwer **ignoruje z ostrzeżeniem**, nie blokują parowania.
- `jarvis`: krótki opis dla asystenta, np. "Stacja w salonie, DHT11, dokładność ±2 °C i ±5 %".
- `heartbeat_s`: co ile sekund urządzenie wysyła `status`. Gdy `0`: 60 s, a dla `sleepy` 900 s (po stronie serwera).
  Po **2,5 okresu** bez `status` urządzenie jest „milczące” i admini dostają powiadomienie. Urządzenie sleepy powinno
  ustawić tu swój interwał wybudzania.
- `sleepy`: patrz tabela w rozdziale 1.

Uwaga, kiedy deskryptor dociera do serwera: przy parowaniu (`pair()`), a w trybie sieciowym dodatkowo w ramce `hello`
przy **każdym** połączeniu linku (`process_message`, `@connected`). Urządzenie sleepy wysyła deskryptor **tylko przy
parowaniu**, więc po zmianie listy sensorów w firmware sleepy trzeba sparować je ponownie (to samo wyszło w testach C3:
„sleepy device never resends descriptor”).

### 2.3 `homeapps_set_cb_t`: callback zmiany kontrolki

```c
typedef esp_err_t (*homeapps_set_cb_t)(const char *name, const char *value_json, void *user);
```

- **Co robi:** komponent wywołuje go, gdy członek domu zmienił kontrolkę w aplikacji.
- **Parametry:** `name` to nazwa kontrolki z deskryptora; `value_json` to wartość jako tekst JSON (liczba `"60"`,
  bool `"true"`, napis `"\"auto\""`); `user` to wskaźnik z `homeapps_config_t.user`.
- **Zwraca:** `ESP_OK` gdy przyjąłeś wartość. Każdy inny kod oznacza odmowę: na linku serwer dostaje
  `set_result ok:false` z tekstem `esp_err_to_name(kod)`; w trybie sleepy jest tylko log `Setting ... refused`.
- **Kiedy wołany:** tryb sieciowy: w zadaniu `ha_link` po ramce `set` z serwera; sleepy: wewnątrz
  `homeapps_flush()`, w Twoim zadaniu, dla każdej pozycji z `settings` w odpowiedzi.
- **Obowiązek:** po przyjęciu wartości wyślij `homeapps_send_state` z **zastosowaną** wartością. Serwer kasuje
  oczekujące ustawienie dopiero, gdy zobaczy tę samą wartość w `state`; dla sleepy bez tego `settings` przychodzi
  przy każdym raporcie.
- **Uwaga:** wartość jest już sprawdzona schematem przez serwer, ale i tak waliduj (tak robi power lab). Rób w nim
  mało (ustaw zmienną, obudź swoje zadanie): w trybie sieciowym blokujesz w tym czasie obsługę linku, a serwer czeka na
  `set_result` max 20 s.

```c
static esp_err_t on_set(const char *name, const char *value_json, void *user)
{
    if (strcmp(name, "interval_s") != 0) return ESP_ERR_NOT_SUPPORTED;
    int v = atoi(value_json);
    if (v < 10 || v > 3600) return ESP_ERR_INVALID_ARG;
    interval_s = v;
    char s[32]; snprintf(s, sizeof s, "{\"interval_s\":%d}", v);
    homeapps_send_state(s);          // potwierdzenie zastosowanej wartości
    return ESP_OK;
}
```

### 2.4 `homeapps_config_t`: konfiguracja startu

```c
typedef struct {
    const homeapps_descriptor_t *descriptor;   // wymagane
    homeapps_set_cb_t on_set;                  // NULL = urządzenie bez kontrolek
    void (*on_setup_password)(const char *ssid, const char *password, void *user);
    void *user;                                // przekazywany do on_set i on_setup_password
} homeapps_config_t;
```

- `on_set`: gdy `NULL`, każde `set` dostaje odpowiedź `ESP_ERR_NOT_SUPPORTED`.
- `on_setup_password`: wołany, gdy startuje portal setupu, z nazwą sieci (`HomeApps-XXXX`) i hasłem. Przydatne, jeśli
  masz wyświetlacz; bez niego hasło jest w logu seryjnym.
- Komponent **kopiuje** strukturę (`S.cfg = *config`), ale deskryptor trzyma przez wskaźnik, więc deskryptor musi żyć
  cały czas (`static const`).

### 2.5 Stałe limitów

| Stała | Wartość | Znaczenie |
|---|---|---|
| `HOMEAPPS_MAX_ITEMS` | 50 | pozycji na listę (kontrolki, sensory, eventy, akcje, capabilities) |
| `HOMEAPPS_MAX_DESCRIPTOR_CHARS` | 64000 | znaków całego deskryptora JSON |
| `HOMEAPPS_MAX_FRAMES_PER_MINUTE` | 120 | ramek na minutę na linku |
| `HOMEAPPS_MAX_REPORT_FRAMES` | 50 | ramek w kolejce / w jednym `/devices/report` |
| `HOMEAPPS_MAX_REPORT_BYTES` | 64 KB | bajtów w jednym `/devices/report` |

---

## 3. Funkcje

### 3.1 `homeapps_validate`

```c
esp_err_t homeapps_validate(const homeapps_descriptor_t *d, char *err, size_t err_len);
```

- **Co robi:** sprawdza deskryptor lokalnie według reguł z rozdziału 2 (nazwy, schematy, limity, duplikaty, format
  `model`/`version`, capabilities). Nie łączy się z siecią.
- **Parametry:** `d` deskryptor; `err`/`err_len` bufor na opis **pierwszego** znalezionego błędu (może być `NULL`).
- **Zwraca:** `ESP_OK` albo `ESP_ERR_INVALID_ARG` (opis w `err`, np. `sensor 'Temp': bad name 'Temp'`).
- **Kiedy użyć:** w trakcie pisania firmware, żeby szybko zobaczyć błąd w logu. `homeapps_start` i tak woła ją na
  początku i przy błędzie zwraca `ESP_ERR_INVALID_ARG` z logiem `Descriptor: ...`, więc w gotowym firmware nie musisz.
- **Czego nie sprawdza:** czy capabilities pasują do sensorów (to robi serwer przy parowaniu, ostrzeżeniem).

```c
char err[120];
if (homeapps_validate(&desc, err, sizeof err) != ESP_OK) ESP_LOGE("app", "Deskryptor: %s", err);
```

### 3.2 `homeapps_start`

```c
esp_err_t homeapps_start(const homeapps_config_t *config);
```

- **Co robi** (`src/homeapps_device.c`, `homeapps_start`), po kolei:
  1. `homeapps_validate`; tworzy mutexy i kolejkę.
  2. `nvs_flash_init()` (sam czyści NVS przy `NO_FREE_PAGES`/`NEW_VERSION_FOUND`), `esp_netif_init()`,
     `esp_event_loop_create_default()`. **Nie wołaj ich przed startem** albo licz się z `ESP_ERR_INVALID_STATE` z
     drugiego wywołania (komponent ignoruje te kody).
  3. Zadanie przycisku, jeśli `CONFIG_HOMEAPPS_RESET_BUTTON_GPIO >= 0`.
  4. Jeśli brak Wi-Fi w NVS, albo brak zarówno sekretu jak i kodu parowania, albo zażądano setupu: **portal setupu**,
     potem `esp_restart()`. W tej ścieżce funkcja **nigdy nie wraca**.
  5. Wi-Fi STA. Jeśli przez 30 s nie ma IP **i urządzenie nie jest jeszcze sparowane**: kasuje dane i wraca do setupu
     (restart; zwykle złe hasło albo sieć 5 GHz).
  6. Sleepy: gdy po 30 s nadal brak IP, zwraca `ESP_ERR_TIMEOUT`. Sieciowe: czeka na IP bez limitu.
  7. SNTP (serwer z Kconfig), czeka do 10 s na synchronizację.
  8. Jeśli nie ma sekretu: parowanie. Sleepy: 4 próby, potem `ESP_ERR_TIMEOUT`. Sieciowe: próbuje bez końca (backoff
     2 s, 4 s, ... do 120 s). Kod zły, zużyty lub przeterminowany (4xx poza 429): kasuje kod i restartuje do setupu.
  9. Sieciowe: tworzy zadanie `ha_link` (stos 12 KB) i **wraca od razu**, zanim link jest gotowy.
- **Zwraca:** `ESP_OK` (start się udał), `ESP_ERR_INVALID_ARG` (zły deskryptor), `ESP_ERR_TIMEOUT` (sleepy: brak Wi-Fi
  lub parowania), `ESP_ERR_NO_MEM`, `ESP_ERR_NOT_SUPPORTED` (wybrany transport BLE, to tylko zaślepka).
- **Kiedy użyć:** raz, na początku `app_main`, przed każdym `homeapps_send_*`. Wywoływana w `app_main` robi handshake
  TLS na stosie zadania głównego: ustaw `CONFIG_ESP_MAIN_TASK_STACK_SIZE=12288` (domyślne 3584 B przepełniały się na
  C3 zaraz po połączeniu z Wi-Fi, poprawka z testów sprzętowych w power labie).
- **Po powrocie z `ESP_OK` w trybie sieciowym** ramki wysłane przed odebraniem `ready` trafiają do kolejki (max 50,
  najstarsze wypadają) i wychodzą, gdy link będzie gotowy. Nie musisz czekać.

```c
homeapps_config_t cfg = { .descriptor = &desc, .on_set = on_set };
esp_err_t e = homeapps_start(&cfg);
if (e != ESP_OK) ESP_LOGE("app", "start: %s", esp_err_to_name(e));
```

### 3.3 `homeapps_send_state`

```c
esp_err_t homeapps_send_state(const char *values_json);
```

- **Co robi:** buduje ramkę `{"type":"state","values":<values_json>}` i wysyła ją (link gotowy) albo kolejkuje.
- **Parametry:** `values_json` to **obiekt JSON** `nazwa → wartość`, np. `{"temperature":21.5,"humidity":48}`.
  Każda nazwa musi być sensorem albo kontrolką z deskryptora, a wartość musi pasować do jej schematu, inaczej serwer
  odrzuci całą ramkę (na linku przyjdzie ramka `error`, widoczna w logu jako `Server: ...`; w sleepy jest to wynik
  `ok:false` w odpowiedzi, którego komponent nie zwraca, patrz 3.6). Pola, których nie podasz, zachowują poprzednią
  wartość na serwerze.
- **Zwraca:**
  - `ESP_OK`: wysłana albo zakolejkowana;
  - `ESP_ERR_INVALID_ARG`: `values_json` to nie jest poprawny JSON;
  - `ESP_ERR_NOT_ALLOWED`: przekroczone 120 ramek/min na linku, ramka **wyrzucona** (nie trafia do kolejki);
  - `ESP_FAIL`: wysyłka po WebSocket się nie udała, ramka **wyrzucona**;
  - `ESP_ERR_NO_MEM`.
- **Kiedy użyć:** po każdym nowym pomiarze, po połączeniu i po zastosowaniu ustawienia w `on_set`. Serwer trzyma tylko
  ostatnią wartość (z czasem odbioru), to nie jest historia.
- **Przydatne [wniosek]:** liczby formatuj `snprintf` z `%.1f`; `NAN` dałoby niepoprawny JSON (`nan`) i `ESP_ERR_INVALID_ARG`.

```c
char v[64];
snprintf(v, sizeof v, "{\"temperature\":%.1f,\"humidity\":%.0f}", t, h);
homeapps_send_state(v);
```

### 3.4 `homeapps_send_event`

```c
esp_err_t homeapps_send_event(const char *name, const char *data_json);
```

- **Co robi:** ramka `{"type":"event","name":...,"at":"...Z","data":...}`. Pole `at` (czas UTC) dodaje tylko, gdy zegar
  jest pewny: po synchronizacji SNTP w tym starcie albo po wybudzeniu z deep sleep. Bez `at` serwer bierze czas odbioru.
- **Parametry:** `name`: event zadeklarowany w `events`; `data_json`: obiekt JSON zgodny ze schematem eventu (max 4000
  znaków) albo `NULL`. Niepoprawny `data_json` jest **po cichu pomijany** (event idzie bez `data`).
- **Zwraca:** jak `homeapps_send_state` (bez `ESP_ERR_INVALID_ARG`).
- **Kiedy użyć:** do rzeczy, które mają zostać w historii (30 dni) lub odpalać automatyzacje, np. błąd czujnika,
  przekroczenie progu. Do bieżących odczytów używaj `state`, nie eventów.

```c
homeapps_send_event("sensor_error", "{\"code\":\"ESP_ERR_TIMEOUT\",\"attempts\":3}");
```

### 3.5 `homeapps_send_status`

```c
esp_err_t homeapps_send_status(int battery_percent, float voltage, const char *error);
```

- **Co robi:** ramka `status`, czyli **heartbeat**. Komponent sam dokłada `rssi` (gdy Wi-Fi połączone), `uptime` (s)
  i `firmware` (`descriptor.version`). Zapamiętuje baterię i napięcie, żeby automatyczne heartbeaty linku je powtarzały.
- **Parametry:** `battery_percent` < 0 = pomiń; `voltage` <= 0 = pomiń; `error` = krótki opis problemu albo
  `NULL`/`""`.
- **Zwraca:** jak `homeapps_send_state`.
- **Kiedy użyć:**
  - tryb sieciowy: **nie musisz**. Komponent wysyła `status` po `ready` i potem co `heartbeat_s`. Wołaj ręcznie tylko,
    żeby zgłosić błąd (`error`) albo nową baterię.
  - sleepy: **w każdym cyklu**, bo tylko `status` liczy się jako heartbeat (nie `state` ani `event`). Bez tego po 2,5
    okresu urządzenie będzie „milczące”.
- **[wniosek]** Nie sprawdziłem, czy serwer czyści `error`, gdy kolejny `status` przyjdzie bez niego; automatyczny
  heartbeat linku wysyła `error = NULL`.

```c
homeapps_send_status(-1, 0, "dht11: ESP_ERR_TIMEOUT");   // zasilanie z sieci, zgłoszenie błędu
homeapps_send_status(87, 3.95f, NULL);                   // bateria: 87 %, 3,95 V
```

### 3.6 `homeapps_flush` (tylko sleepy)

```c
esp_err_t homeapps_flush(void);
```

- **Co robi:** skleja zakolejkowane ramki w tablicę JSON (gdy > 64 KB, wyrzuca najstarsze), pobiera **świeży token**
  (`/auth/devices/token`, do 3 prób) i wysyła `POST /devices/report`. Do 4 prób; 429/5xx czeka (z `Retry-After`, max
  30 s dla sleepy); 401 bierze nowy token; inne 4xx **wyrzuca wszystkie ramki**. Po 200 usuwa wysłane ramki i dla
  każdej pozycji `settings` z odpowiedzi woła `on_set`.
- **Zwraca:** `ESP_OK`, gdy serwer przyjął żądanie (200) **albo kolejka była pusta** (wtedy nic nie wysyła, więc też
  nie odbiera `settings`); `ESP_FAIL` w każdym innym przypadku. `ESP_OK` nie znaczy, że każda ramka była poprawna:
  wyniki per ramka (`results`) nie są sprawdzane.
- **Kiedy użyć:** w urządzeniu sleepy, raz na wybudzenie, po wszystkich `homeapps_send_*`, tuż przed deep sleep.
  W trybie sieciowym nie wołaj [wniosek: zadziała tylko, jeśli coś leży w kolejce, i wyśle to drugą drogą].
- **Uwaga:** 3× z rzędu `invalid_credentials` albo `device_unpaired` (urządzenie usunięte z domu albo nowy kod) kasuje
  dane i restartuje do setupu, więc funkcja może nie wrócić.

```c
homeapps_send_state(values);
homeapps_send_status(battery, 0, NULL);
if (homeapps_flush() != ESP_OK) ESP_LOGW("app", "raport nie doszedł, spróbuję przy następnym wybudzeniu");
esp_deep_sleep(interval_s * 1000000ULL);
```

### 3.7 `homeapps_open_setup`

```c
void homeapps_open_setup(void);
```

- **Co robi:** zapisuje w NVS flagę „wymuś setup” i robi `esp_restart()`. Po restarcie startuje portal z
  wypełnionym SSID, adresem i odciskiem certyfikatu; hasło Wi-Fi i sekret zostają, jeśli zostawisz puste pola.
- **Zwraca:** nie wraca (restart).
- **Kiedy użyć:** zmiana sieci Wi-Fi, adresu serwera, nowy kod parowania albo odcisk TOFU po odnowieniu certyfikatu.
  To samo robi przycisk z `CONFIG_HOMEAPPS_RESET_BUTTON_GPIO` przytrzymany 2 s i puszczony.

```c
if (gpio_get_level(BOOT_PIN) == 0) homeapps_open_setup();   // np. przytrzymany BOOT przy starcie
```

### 3.8 `homeapps_factory_reset`

```c
void homeapps_factory_reset(void);
```

- **Co robi:** kasuje cały namespace NVS komponentu (Wi-Fi, adres, sekret, odcisk) i restartuje. Hasło AP setupu
  zostaje (inny namespace).
- **Zwraca:** nie wraca.
- **Kiedy użyć:** oddajesz płytkę albo chcesz zacząć od zera. Przycisk: przytrzymaj 5 s. Na serwerze urządzenie
  dalej istnieje, usuń je w aplikacji.

---

## 4. Konfiguracja (Kconfig, `idf.py menuconfig` → „HomeApps device”)

| Opcja | Domyślnie | Kiedy zmienić |
|---|---|---|
| `HOMEAPPS_SETUP_AP_PASSWORD` | pusta = losowe przy pierwszym starcie | stałe hasło AP setupu (min 8 znaków) |
| `HOMEAPPS_SETUP_TIMEOUT_S` | 600 | portal zamyka się po tym czasie i restartuje |
| `HOMEAPPS_RESET_BUTTON_GPIO` | -1 | przycisk: 2 s = setup, 5 s = reset fabryczny (wejście z pull-upem, aktywny stan niski) |
| `HOMEAPPS_WIFI_MAX_TX_POWER` | 0 | **C3 SuperMini: 34** (8,5 dBm); przy pełnej mocy logowanie do Wi-Fi zawodziło |
| `HOMEAPPS_INSECURE_HTTP` | n | tylko lokalny serwer po `http://`; odpowiedź parowania niesie sekret |
| `HOMEAPPS_TLS_*` | bundle Mozilli | `PINNED_CA` (`pinned_ca.pem`) albo `TOFU` (lokalny dev z własnym certyfikatem) |
| `HOMEAPPS_SNTP_SERVER` | pool.ntp.org | serwer czasu |
| `HOMEAPPS_TRANSPORT` | Wi-Fi | BLE to zaślepka (`ESP_ERR_NOT_SUPPORTED`) |

Inne ustawienia `sdkconfig.defaults`, potrzebne w praktyce (z power laba, sprawdzone na Twoim SuperMini):

```
CONFIG_ESP_MAIN_TASK_STACK_SIZE=12288     # TLS w app_main
CONFIG_WS_BUFFER_SIZE=4096                # handshake WebSocket z tokenem
CONFIG_HOMEAPPS_WIFI_MAX_TX_POWER=34      # SuperMini
CONFIG_PARTITION_TABLE_SINGLE_APP_LARGE=y
CONFIG_ESPTOOLPY_FLASHSIZE_4MB=y
```

**Uwaga na `firmware/examples/weather-station/sdkconfig.defaults`:** włącza `CONFIG_NVS_ENCRYPTION` z kluczem w eFuse
(nieodwracalne wypalenie bloku klucza przy pierwszym flashu) i **nie** ma zwiększonego stosu `app_main`. Nie kopiuj go
na SuperMini; weź ustawienia z power laba (szyfrowanie NVS wyłączone) albo z przykładu niżej.

---

## 5. Kompletny przykład: stacja DHT11 zasilana z USB (WebSocket, modem sleep)

### 5.1 Sprzęt

- ESP32-C3 SuperMini (albo inne ESP32-S3/C3/C6), DHT11 (moduł 3-pinowy albo goły czujnik 4-pinowy).
- Połączenie: DHT11 VCC → 3V3, GND → GND, DATA → **GPIO4**. Goły czujnik potrzebuje rezystora **4,7–10 kΩ** między
  DATA a 3V3; moduły na płytce zwykle go mają.
- **3,3 V bywa za mało** (sprawdzone 2026-12-11 na module DHT11 z SuperMini: przy 3V3 każdy odczyt kończył się
  `Timeout at phase 'B'`, przy 5V działa). Przy zasilaniu z 5V uważaj: moduł z rezystorem podciągającym do VCC wystawia
  na DATA 5 V, a GPIO ESP32-C3 nie są odporne na 5 V. Zmierz DATA w spoczynku; jeśli jest ok. 5 V, usuń rezystor z
  modułu i daj 10 kΩ z DATA do 3V3 (albo dzielnik / konwerter poziomów).
- Na C3 omijaj GPIO2, GPIO8, GPIO9 (piny strappingowe, wpływają na bootowanie) oraz GPIO18/19 (USB) **[wniosek z
  dokumentacji Espressif, nie z repo]**.

### 5.2 Ograniczenia DHT11, które kod uwzględnia

- Zakres 0–50 °C (±2 °C), 20–90 % RH (±5 %), rozdzielczość 1 °C / 1 % (niektóre nowsze egzemplarze dają 0,1 °C).
- **Min. ~1 s między odczytami** (datasheet: 1 Hz); kod robi odstęp 2 s między próbami i nie czyta częściej niż co
  `MIN_INTERVAL_S`.
- Po włączeniu zasilania odczekaj ~1–2 s, zanim zapytasz czujnik.
- Protokół jednoprzewodowy jest wrażliwy na czas: przy aktywnym Wi-Fi zdarzają się `ESP_ERR_TIMEOUT` i
  `ESP_ERR_INVALID_CRC`. Kod robi 3 próby, filtruje wartości spoza zakresu, a po porażce zostawia ostatni dobry stan
  na serwerze i zgłasza błąd w `status` oraz evencie `sensor_error`.
- Czujnik grzeje się od częstych odczytów i od płytki: montuj go z dala od ESP i stabilizatora.

### 5.3 Sterownik DHT11

ESP-IDF nie ma sterownika DHT. Przykład używa komponentu `esp-idf-lib/dht` z rejestru Espressif (wersja 1.3.0, BSD-3).
Jego API (sprawdzone w `dht.h` z repo biblioteki):

```c
esp_err_t dht_read_float_data(dht_sensor_type_t type, gpio_num_t pin, float *humidity, float *temperature);
// type: DHT_TYPE_DHT11; zwraca ESP_OK, ESP_ERR_INVALID_ARG, ESP_ERR_TIMEOUT (brak odpowiedzi), ESP_ERR_INVALID_CRC
```

Biblioteka sama ustawia pin jako open-drain i zakłada zewnętrzny pull-up. Nie sprawdzałem jej z ESP-IDF 6.0.2 (Twoja
wersja); jeśli nie zbuduje się, zgłoś, dopiszę własny odczyt bit-bang.

### 5.4 Pliki projektu

Projekt poza repo, np. `~/Documents/RiderProjects/dht11-station/`:

```
dht11-station/
  CMakeLists.txt
  sdkconfig.defaults
  main/
    CMakeLists.txt
    idf_component.yml
    main.c
```

`CMakeLists.txt`:

```cmake
cmake_minimum_required(VERSION 3.16)
# Ścieżka do komponentu z repo HomeApps (tak samo robią przykłady w firmware/examples).
set(EXTRA_COMPONENT_DIRS "$ENV{HOME}/Documents/RiderProjects/HomeApps/firmware/homeapps-device")
include($ENV{IDF_PATH}/tools/cmake/project.cmake)
project(dht11_station)
```

Jeśli komponent dodałeś w VS Code (rozszerzenie ESP-IDF), wskazując folder `homeapps-device` przy tworzeniu projektu,
pomiń linię `EXTRA_COMPONENT_DIRS` powyżej: rozszerzenie już to załatwiło. Sprawdź tylko, czy wpisało ścieżkę do folderu
w repo HomeApps (`EXTRA_COMPONENT_DIRS` w głównym `CMakeLists.txt`), czy skopiowało folder do `components/` projektu.
Kopia w `components/` to zalecany sposób (decyzja właściciela 2026-12-11): projekt urządzenia nie zależy od plików
repo, a komponent aktualizuje się świadomie, podmieniając folder albo, w przyszłości, z ESP Component Registry
(`idf.py add-dependency` / `idf.py update-dependencies`). Nazwa komponentu to
nazwa folderu, więc w `REQUIRES` zostaje `homeapps-device`.

`main/CMakeLists.txt`:

```cmake
# esp_driver_gpio od IDF 5.3 (starsze: driver). Komponent dht dochodzi z idf_component.yml.
idf_component_register(SRCS "main.c" INCLUDE_DIRS "."
                       REQUIRES homeapps-device esp_driver_gpio esp_wifi nvs_flash)
```

`main/idf_component.yml`:

```yaml
dependencies:
  esp-idf-lib/dht: "^1.3.0"
```

`sdkconfig.defaults`:

```
CONFIG_PARTITION_TABLE_SINGLE_APP_LARGE=y
CONFIG_ESPTOOLPY_FLASHSIZE_4MB=y
CONFIG_COMPILER_OPTIMIZATION_SIZE=y
CONFIG_LOG_DEFAULT_LEVEL_INFO=y
CONFIG_ESP_MAIN_TASK_STACK_SIZE=12288
CONFIG_WS_BUFFER_SIZE=4096
CONFIG_HOMEAPPS_WIFI_MAX_TX_POWER=34
# Szyfrowanie NVS celowo wyłączone (wypala eFuse, nieodwracalne).
```

### 5.5 `main/main.c`

```c
/* DHT11 weather station on mains/USB power: WebSocket link, modem sleep, interval set from the app. */
#include <math.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include "dht.h"
#include "esp_log.h"
#include "esp_wifi.h"
#include "freertos/FreeRTOS.h"
#include "freertos/task.h"
#include "nvs.h"
#include "homeapps_device.h"

#define DHT_PIN GPIO_NUM_4
#define MIN_INTERVAL_S 10        /* DHT11 needs >= 1-2 s; 10 s keeps it from self-heating */
#define MAX_INTERVAL_S 3600
#define DEFAULT_INTERVAL_S 60
#define READ_ATTEMPTS 3

static const char *TAG = "station";
static volatile int interval_s = DEFAULT_INTERVAL_S;
static TaskHandle_t loop_task;

static const char *const roles[] = { "weather_station", NULL };

static const homeapps_item_t controls[] = {
    { .name = "interval_s", .label = "Co ile pomiar", .description = "Sekundy między pomiarami (10-3600)",
      .schema_json = "{\"type\":\"integer\",\"minimum\":10,\"maximum\":3600}", .widget = "slider", .unit = "s" } };

static const homeapps_item_t sensors[] = {
    { .name = "temperature", .label = "Temperatura", .schema_json = "{\"type\":\"number\"}", .unit = "C" },
    { .name = "humidity", .label = "Wilgotność", .schema_json = "{\"type\":\"number\",\"minimum\":0,\"maximum\":100}", .unit = "%" } };

static const homeapps_item_t events[] = {
    { .name = "sensor_error", .label = "Błąd czujnika", .schema_json = "{\"type\":\"object\"}" } };

static const homeapps_descriptor_t desc = {
    .model = "qwerex56/dht11-station", .version = "0.1.0", .purpose = "smart_home", .roles = roles,
    .capabilities_json = "[{\"type\":\"weather\"}]",
    .jarvis = "Indoor weather station with a DHT11: temperature +-2 C, humidity +-5 %, whole numbers.",
    .heartbeat_s = 60, .sleepy = false,
    .controls = controls, .controls_len = 1,
    .sensors = sensors, .sensors_len = 2,
    .events = events, .events_len = 1 };

/* The interval survives a reboot; the server does not resend a control value on reconnect. */
static void save_interval(int v)
{
    nvs_handle_t h;
    if (nvs_open("station", NVS_READWRITE, &h) == ESP_OK) { nvs_set_i32(h, "interval", v); nvs_commit(h); nvs_close(h); }
}

static int load_interval(void)
{
    nvs_handle_t h; int32_t v = DEFAULT_INTERVAL_S;
    if (nvs_open("station", NVS_READONLY, &h) == ESP_OK) { nvs_get_i32(h, "interval", &v); nvs_close(h); }
    return (v < MIN_INTERVAL_S || v > MAX_INTERVAL_S) ? DEFAULT_INTERVAL_S : (int)v;
}

static esp_err_t on_set(const char *name, const char *value_json, void *user)
{
    if (!name || strcmp(name, "interval_s") != 0) return ESP_ERR_NOT_SUPPORTED;
    int v = atoi(value_json);
    if (v < MIN_INTERVAL_S || v > MAX_INTERVAL_S) return ESP_ERR_INVALID_ARG;
    interval_s = v;
    save_interval(v);
    char s[32];
    snprintf(s, sizeof s, "{\"interval_s\":%d}", v);
    homeapps_send_state(s);                      /* report the applied value */
    if (loop_task) xTaskNotifyGive(loop_task);   /* measure now with the new interval */
    return ESP_OK;
}

/* Up to READ_ATTEMPTS reads, 2 s apart; rejects values outside the DHT11 range. */
static esp_err_t read_dht(float *t, float *h)
{
    esp_err_t e = ESP_FAIL;
    for (int i = 0; i < READ_ATTEMPTS; i++) {
        if (i) vTaskDelay(pdMS_TO_TICKS(2000));
        e = dht_read_float_data(DHT_TYPE_DHT11, DHT_PIN, h, t);
        if (e == ESP_OK && !isnan(*t) && !isnan(*h) && *t > -20 && *t < 60 && *h >= 0 && *h <= 100) return ESP_OK;
        if (e == ESP_OK) e = ESP_ERR_INVALID_RESPONSE;   /* read fine, value implausible */
        ESP_LOGW(TAG, "DHT11 attempt %d: %s", i + 1, esp_err_to_name(e));
    }
    return e;
}

void app_main(void)
{
    homeapps_config_t cfg = { .descriptor = &desc, .on_set = on_set };
    esp_err_t e = homeapps_start(&cfg);          /* setup portal / Wi-Fi / pairing; returns before the link is ready */
    if (e != ESP_OK) { ESP_LOGE(TAG, "homeapps_start: %s", esp_err_to_name(e)); return; }

    esp_wifi_set_ps(WIFI_PS_MIN_MODEM);          /* best result on mains in the C3 power lab */
    interval_s = load_interval();
    loop_task = xTaskGetCurrentTaskHandle();
    vTaskDelay(pdMS_TO_TICKS(2000));             /* DHT11 settles after power-up */

    char s[32];
    snprintf(s, sizeof s, "{\"interval_s\":%d}", interval_s);
    homeapps_send_state(s);                      /* queued until the link says ready */

    int failures = 0;
    for (;;) {
        float t, h;
        esp_err_t r = read_dht(&t, &h);
        if (r == ESP_OK) {
            char v[64];
            snprintf(v, sizeof v, "{\"temperature\":%.1f,\"humidity\":%.0f}", t, h);
            esp_err_t se = homeapps_send_state(v);
            ESP_LOGI(TAG, "T=%.1f C H=%.0f %% -> %s", t, h, esp_err_to_name(se));
            if (failures) homeapps_send_status(-1, 0, NULL);   /* clear the error [assumed: server takes the latest status] */
            failures = 0;
        } else if (++failures == 1 || failures % 10 == 0) {     /* report the first failure and then every 10th */
            char err[48], data[96];
            snprintf(err, sizeof err, "dht11: %s", esp_err_to_name(r));
            snprintf(data, sizeof data, "{\"code\":\"%s\",\"failures\":%d}", esp_err_to_name(r), failures);
            homeapps_send_status(-1, 0, err);
            homeapps_send_event("sensor_error", data);
        }
        /* Wait for the interval, or less when on_set changed it. */
        ulTaskNotifyTake(pdTRUE, pdMS_TO_TICKS((uint32_t)interval_s * 1000));
    }
}
```

Dlaczego tak:

- `sleepy = false` i `heartbeat_s = 60`: link wysyła `status` sam co minutę; `state` wysyłasz tylko z pomiarem.
- `interval_s` jest kontrolką, więc w aplikacji dostajesz suwak; `on_set` zapisuje go w NVS i od razu potwierdza
  `state` (wymóg protokołu).
- Odczyt w pętli `app_main`, a nie w `on_set`: callback ma być krótki.
- Przy błędzie odczytu nie wysyłamy `state`, więc w aplikacji zostaje ostatnia dobra wartość z czasem jej odbioru.
- Pętla nie czyta częściej niż co 10 s, a próby w jednym pomiarze dzieli 2 s, więc DHT11 nie jest odpytywany za szybko.

### 5.6 Budowanie i wgrywanie

```bash
. ~/.espressif/v6.0.2/esp-idf/export.sh          # Twoja instalacja IDF (z testów C3)
cd ~/Documents/RiderProjects/dht11-station
idf.py set-target esp32c3
idf.py build
idf.py -p /dev/tty.usbmodem1101 erase-flash flash monitor
```

`erase-flash` przy pierwszym wgraniu czyści stare dane innego firmware (np. power laba). Na SuperMini otwarcie portu
resetuje płytkę; jeśli flash nie startuje, przytrzymaj BOOT i naciśnij RST.

### 5.7 Parowanie i konfiguracja

1. W aplikacji: dom → zakładka **JARVIS** → **Dodaj urządzenie**, podaj nazwę (np. „salon”). Dostaniesz jednorazowy
   kod `ABCD-EFGH`, ważny **10 minut**, działa raz (trzeba być adminem domu).
2. Po wgraniu płytka nie ma konfiguracji, więc otwiera sieć Wi-Fi `HomeApps-XXXX`. Hasło jest w logu seryjnym:
   `Setup network: SSID 'HomeApps-XXXX', password '...', open http://192.168.4.1`.
3. Połącz się z tą siecią telefonem lub Makiem, otwórz `http://192.168.4.1` i wypełnij: sieć Wi-Fi (**tylko 2,4
   GHz**), hasło, adres HomeApps (np. `https://home-apps.dev`), kod parowania (wielkość liter i myślnik bez znaczenia),
   odcisk certyfikatu (tylko w trybie TOFU; puste = przypnij przy pierwszym połączeniu).
4. Płytka restartuje się, łączy z Wi-Fi, paruje i otwiera link. W logu nie ma błędów `Pairing refused`, a w aplikacji
   urządzenie jest online i pokazuje temperaturę oraz wilgotność.

Co może pójść nie tak (z kodu):

- **30 s bez IP przed sparowaniem** → powrót do setupu (złe hasło albo sieć 5 GHz).
- **`Pairing refused (4xx)`** → kod zły, zużyty lub przeterminowany; setup otwiera się ponownie z zachowanym Wi-Fi,
  wygeneruj nowy kod.
- **Lokalny serwer dev** (`app.localhost`, własny certyfikat): domyślny bundle Mozilli go nie zaufa. Zbuduj z
  `HOMEAPPS_TLS_TOFU` (albo `HOMEAPPS_INSECURE_HTTP` dla `http://`). W testach C3 działało to przez proxy TLS na Macu.
- **Usunięcie urządzenia w aplikacji albo nowy kod** → serwer odpowiada `device_unpaired`, płytka sama wraca do setupu.
- Zmiana sieci lub adresu: przycisk (Kconfig `HOMEAPPS_RESET_BUTTON_GPIO`) 2 s albo `homeapps_open_setup()`.

---

## 6. Wariant bateryjny (deep sleep)

Różnice względem 5.5 (wzorowane na `firmware/examples/weather-station` i power labie w trybie deep):

```c
#include "esp_attr.h"
#include "esp_sleep.h"

#define WAKE_S 900
RTC_DATA_ATTR static int interval_s = WAKE_S;   /* przeżywa deep sleep; power-on wraca do domyślnej */

static const homeapps_descriptor_t desc = {
    /* ... jak wyżej ... */
    .sleepy = true, .heartbeat_s = WAKE_S,           /* heartbeat = interwał wybudzania */
    .capabilities_json = "[{\"type\":\"weather\"},{\"type\":\"power\"}]",
    /* dodaj sensor "battery" (0-100, "%"), jeśli mierzysz baterię */ };

void app_main(void)
{
    homeapps_config_t cfg = { .descriptor = &desc, .on_set = on_set };   /* on_set bez xTaskNotifyGive */
    vTaskDelay(pdMS_TO_TICKS(1500));                 /* DHT11 po wybudzeniu, jeśli zasilasz go z pinu */
    float t, h;
    esp_err_t r = read_dht(&t, &h);                  /* najpierw pomiar, potem Wi-Fi: mniej zakłóceń */
    if (homeapps_start(&cfg) == ESP_OK) {            /* ESP_ERR_TIMEOUT = brak Wi-Fi/serwera, śpij dalej */
        char v[96];
        if (r == ESP_OK)
            snprintf(v, sizeof v, "{\"temperature\":%.1f,\"humidity\":%.0f,\"interval_s\":%d}", t, h, interval_s);
        else
            snprintf(v, sizeof v, "{\"interval_s\":%d}", interval_s);
        homeapps_send_state(v);                      /* interval_s w każdym raporcie: potwierdza ustawienie */
        homeapps_send_status(-1, 0, r == ESP_OK ? NULL : "dht11 read failed");   /* heartbeat w każdym cyklu */
        homeapps_flush();                            /* tu może przyjść nowy interval_s przez on_set */
    }
    esp_deep_sleep((uint64_t)interval_s * 1000000ULL);
}
```

Uwagi:

- `homeapps_send_*` w trybie sleepy tylko kolejkują (max 50); bez `homeapps_flush()` nic nie wyjdzie.
- Zmiana `interval_s` w aplikacji dojdzie dopiero przy następnym wybudzeniu, w odpowiedzi na raport (`on_set` woła
  się wewnątrz `homeapps_flush`). Ramka `state` wysłana z `on_set` trafia do kolejki w RAM, a ta **ginie w deep
  sleep** (kolejka nie jest w RTC). Dlatego `interval_s` jest w `state` w każdym raporcie: to potwierdza nową wartość
  w następnym cyklu, tak samo jak w power labie. Do tego czasu serwer dosyła to samo ustawienie (nieszkodliwe).
- Max interwał = `heartbeat_s` (decyzja E3), inaczej urządzenie wyjdzie na „milczące”.
- Zmiana deskryptora wymaga ponownego parowania (sleepy wysyła go tylko przy parowaniu).
- Z pomiarów C3: cykl wybudzenia trwa ok. 4 s (mediana), z czego ok. 2,5 s to dwa połączenia TLS (token i raport).
- Pomiar baterii (ADC i dzielnik) nie jest w komponencie; podajesz wynik w `homeapps_send_status(procent, napięcie, ...)`.

---

## 7. Czego komponent nie robi (stan kodu)

- Akcje z deskryptora nie trafiają do żadnego callbacku.
- Brak publicznej funkcji „czy link jest gotowy”; ramki przed `ready` czekają w kolejce.
- `homeapps_flush` nie zwraca wyników per ramka, tylko powodzenie żądania.
- Transport BLE to zaślepka.
- `docs/devices-protocol.md` w sekcji `set` nadal pisze, że urządzenia sleepy nie da się sterować; nowsza sekcja
  `/devices/report` i kod (`apply_report_settings`) mówią, że ustawienia przychodzą w `settings`. Prawdziwe jest to drugie.
