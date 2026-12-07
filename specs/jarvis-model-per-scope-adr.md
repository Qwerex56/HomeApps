# ADR: Własny model JARVIS-a dla domu i konta (`jarvis-model-per-scope`)

**Spec:** [specs/jarvis-model-per-scope.md](jarvis-model-per-scope.md) · **Date:** 2026-12-07 · **Status:** accepted
**Repos:** `HomeApps` (Jarvis, `src/Web`) and `../HomeApps.Desktop` (stage 5). Stages: see section 7.

## 1. Resolved questions

| # | Question | Answer | Effect |
|---|---|---|---|
| Q1 | Owner switch off (2.10) vs open desktop links | Keep idle | WebSocket stays; save/test return `403 jarvis.scoped_models_disabled`; routing uses server model only |
| Q2 | Who can be the member computer (2.13) | Any active member | Consent request sent; works once the member enables sharing in Desktop |
| Q3 | Admin "Test" checks tool calling for the server model | Yes | `OpenAiModelHealthCheck` unified for all scopes |
| Q4 | Fallback note spoken by TTS (2.5) | Text only | Note stored in the conversation, not read aloud |

## 2. Decisions made

1. **Własność komponentu — wyłącznie serwis `Jarvis` (bez zmian w `Households` ani `Devices`):**  
   *Powód:* `Jarvis` posiada już `JarvisLlmSettings`, `OpenAiChatBrain`, `SsrfGuard`, ochronę kluczy `IDataProtectionProvider` oraz cache ról domowych `HouseholdsRoles` ([HouseholdsRoles.cs:19](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/Jarvis/Jarvis.Infrastructure/Gateway/HouseholdsRoles.cs#L19)). Umieszczenie ustawień modeli domu, konta, flagi „tylko model domu i serwera” (2.6) oraz wyłącznika Ownera serwera (2.10) w `Jarvis` eliminuje sprzężenie schematów między serwisami i zamyka cały temat w jednej bazie `homeapps_jarvis`.
2. **Wybór modelu raz na początku runu w `Agent.RunAsync` (2.1–2.6):**  
   *Powód:* `Agent.RunAsync` ([Agent.cs:33-81](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/Jarvis/Jarvis.Application/Runs/Agent.cs#L33-L81)) jest wspólnym punktem wejścia dla `/ask`, czatu, kanałów (`InvocationWorker`) i głosu (`VoiceTurnHandler`). Buduje uporządkowany łańcuch kandydatów (`IModelChainResolver`) i przekazuje go do `IAssistantBrain`. Fallback następuje wyłącznie w turze 0, zanim zostanie wyemitowany pierwszy fragment tekstu `BrainText` lub wykonane jakiekolwiek narzędzie — po pierwszym sukcesie model jest zablokowany na cały run (2.4).
3. **Krótsze limity czasu dla nieostatnich ogniw łańcucha zapasów (spec §4):**  
   *Powód:* Przy łańcuchu 3-elementowym (`Dom → Konto → Serwer`) czekanie po 15–120 s na każdym etapie zablokowałoby odpowiedź. Dla każdego ogniwa przed ostatnim (`Server`) obowiązuje `effectiveTimeout = min(configuredTimeoutSeconds, 10s)` (domyślny timeout dla domu/konta = 10 s, max 120 s w ustawieniach, ale nieostatni hop jest twardo przycinany do 10 s przy starcie runu). Ostatni hop (`Server`) zachowuje swój pełny timeout.
4. **Dedykowany WebSocket `/jarvis/model-link` w `Jarvis.Api` zamiast tunelowania przez `/devices/link` (2.12–2.14):**  
   *Powód:* `/devices/link` należy do serwisu `Devices` (`Devices.Api`), który nie obsługuje strumieniowania LLM. Osobny lekki WebSocket `/jarvis/model-link` w `Jarvis.Api` (obok `/jarvis/voice`) uwierzytelniany istniejącym tokenem desktopowym (`aud == "homeapps"`, `homeapps-desktop`) pozwala `Jarvis` bezpośrednio strumieniować żądania `chat/completions` do `HomeApps.Desktop` i znać stan `desktopConnected` w czasie rzeczywistym bez pośrednictwa `Devices` ani RabbitMQ.
5. **Reużycie `SsrfGuard` z przypięciem DNS per połączenie i bez przekierowań (2.11):**  
   *Powód:* `SsrfGuard` ([SsrfGuard.cs:11-69](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/Jarvis/Jarvis.Infrastructure/Events/SsrfGuard.cs#L11-L69)) wymusza już wyłącznie `https`, odrzuca `localhost`, sieci prywatne, link-local / metadane chmury (`169.254.169.254`) oraz posiada `ConnectAsync` dla `SocketsHttpHandler`. Rejestrujemy osobny nazwany `HttpClient` `"jarvis-scoped-model"` z `AllowAutoRedirect = false`, `UseProxy = false`, `UseCookies = false`, `ConnectCallback = SsrfGuard.ConnectAsync`. Model serwera (`"jarvis-model"`) pozostaje bez `SsrfGuard`, aby lokalna Ollama na serwerze działała jak dotychczas.
6. **Budżet dzienny serwera liczy wyłącznie odpowiedzi modelu serwera (2.15):**  
   *Powód:* `AssistantRun` dostaje pole `ModelSource` (`Server`, `Household`, `Account`, `HouseholdDesktop`, `AccountDesktop`). `RunRepository.CostSinceAsync` ([RunRepository.cs:12-13](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/Jarvis/Jarvis.Infrastructure/Persistence/RunRepository.cs#L12-L13)) sumuje `CostUsd` wyłącznie dla wierszy, gdzie `ModelSource == null || ModelSource == "Server"`.
7. **Brak nowych paczek NuGet i npm:**  
   *Powód:* Wszystko opiera się na istniejącym `System.Net.WebSockets`, `SocketsHttpHandler`, `IDataProtectionProvider`, `IMemoryCache`, PrimeVue 4.5 i TanStack Query.
8. **`POST .../test` obsługuje zapisany klucz (`SameOrigin`), tryby Desktop oraz zwraca `200 LlmCheckResult` dla `toolsSupported == false`:**  
   *Powód:* Umożliwia testowanie zapisanego dostawcy bez ponownego wpisywania klucza oraz testowanie tunelu `MemberDesktop`/`MyDesktop` bez `baseUrl`, a wynik `toolsSupported: false` wyświetla spójny inline `Message` w UI (jak w `JarvisSettingsPage.vue`) bez dublowania toastem.
9. **Rozszerzenie widoków o `desktopModelName` i `desktopUserDisplayName`; lista członków z `GET /households/v1/{id}/members`:**  
   *Powód:* `AccountLlmSettingsView` eksponuje `desktopModelName` z ramki `hello`, a `HouseholdLlmSettingsView` eksponuje `desktopUserDisplayName`, podczas gdy selektor członków w UI korzysta z istniejącego endpointu `Households` bez duplikowania listy w `Jarvis`.
10. **Poprawione ścieżki UI (`src/Web` i `HomeApps.Desktop`) z jawnym `x:DataType`:**  
    *Powód:* Utrzymanie zgodności z rzeczywistą strukturą komponentów (`AssistantCard.vue` w `features/devices/components/`, `JarvisPage.vue` bez `MessageBubble`, `/account/jarvis` w `AccountPage.vue`) oraz z `AvaloniaUseCompiledBindingsByDefault=true` w `HomeApps.Desktop.csproj`.
11. **[DA-1] Weryfikacja członkostwa w domu przed użyciem `HouseholdLlmSettings`:** `IModelChainResolver` sprawdza `IHouseholdRoles.GetRoleAsync(householdId, userId) is not null` (chyba że `AnonymousSatellite == true`) przed zastosowaniem ustawień domu i `OnlyHouseholdOrServer`.
12. **[DA-2] Pełna ochrona SSRF na nazwach DNS i własnej instancji:** `PUT` oraz `POST .../test` wykonują walidację DNS z odrzuceniem niepublicznych IP i własnego hosta/IP (`JwtOptions.Authority`), a `SsrfGuard.ConnectAsync` rzuca dedykowany wyjątek SSRF mapowany na `400 jarvis.llm_ssrf_blocked`.
13. **[DA-3] Budżet dzienny serwera nie blokuje modeli domu i konta:** `DailyBudgetUsd` jest egzekwowane wyłącznie na hopie `ScopeKind.Server` (odrzuca/pomija `Server`, zwracając `Answers.BudgetSpent` dopiero gdy brak skonfigurowanego modelu domu/konta lub wszystkie zawiodły).
14. **[DA-4] Zachowanie fallbacku `.env` przy przełączaniu `AllowScopedModels`:** `LlmSettingsStore.CurrentAsync` zachowuje fallback `.env` przy pustym `row.BaseUrl` (oraz `env.ApiKey` przy pierwszym zapisie bez nowego klucza), Owner może przełączać `AllowScopedModels` bez podawania URL modelu w bazie, a `403` dla non-Owner `Admin` pada tylko przy faktycznej zmianie wartości.
15. **[DA-5] Poprawne przekazywanie `AnonymousSatellite`, `Model` i `FallbackNote` w ścieżce głosowej i `Agent`:** `AnonymousSatellite` trafia do `SendMessageCommand` -> `SendMessageHandler`, a `Model` i `FallbackNote` są przekazywane w `Agent.cs:80`, `MessageView.From` oraz `VoiceTurnHandler.Said`.
16. **[DA-6] Autoryzacja tunelu Desktopu i cykl życia zgód/gości:** Desktop łączy się z `/jarvis/model-link` wyłącznie tokenem osoby (`OAuthLogin`, nigdy `SatelliteLogin`) i tylko przy włączonym udostępnianiu; `MemberDesktop` wymaga `Role >= HouseholdRole.Member` i jest czyszczone również na `MemberRoleChanged` (do `Guest`) oraz `UserDisabled` z jednoczesnym usuwaniem/compare-remove gniazda w `DesktopModelRegistry`.
17. **[DA-7] Blokada `GET` dla tokenów asystenta/satelity i poprawki ścieżek blueprintu:** wszystkie trasy `/llm-settings` dostają `.DenyAssistant()`, `Settings/JarvisErrors.cs` jest oznaczone jako `[NEW]`, czyszczenie po usunięciu konta trafia do `ForgetUserHandler.cs`, a `/jarvis/model-link` zostaje dopisane do `VersioningTests.cs`.

---

## 3. Contract + Data Model

### 3.1 Kontrakt HTTP API (serwis `Jarvis`, prefiks `/jarvis/api/v1`)

Wszystkie endpointy wymagają `RequireFirstParty()` (`aud == JwtOptions.Audience`, bez aplikacji zewnętrznych) oraz `.DenyAssistant()` (`!user.IsDelegated && !HasClaim(ClaimNames.Household)`, aby zablokować także `GET` z tokenów asystenta i satelity).

| Metoda i trasa | Kto | Request | Response (`200`) | Kody błędów |
|---|---|---|---|---|
| `GET /jarvis/api/v1/admin/llm-settings` | Server Admin+ | — | `LlmSettingsView` (+ `allowScopedModels: bool`) | `403 jarvis.forbidden` |
| `PUT /jarvis/api/v1/admin/llm-settings` | Server Admin+ (zmiana wartości `allowScopedModels`: **tylko Server Owner**; Owner może zmienić sam przełącznik bez URL w DB) | `SaveLlmSettingsRequest` (+ `bool? AllowScopedModels`) | `LlmSettingsView` | `403 jarvis.forbidden`, `400 jarvis.llm_*` |
| `POST /jarvis/api/v1/admin/llm-settings/test` | Server Admin+ | — | `LlmCheckResult` (`{ ok, toolsSupported, error }`) | `403 jarvis.forbidden` |
| `GET /jarvis/api/v1/households/{householdId:guid}/llm-settings` | Członek domu (Guest+ widzi tylko `effectiveMode`, `effectiveModel`, `allowScopedModels`; Admin+ pełny widok) | — | `HouseholdLlmSettingsView` (`desktopUserDisplayName`, `desktopConnected`, `consentStatus`, `onlyHouseholdOrServer`, `allowScopedModels`, `apiKeySet`, ...) | `404 jarvis.household_not_found`, `403 jarvis.forbidden` |
| `PUT /jarvis/api/v1/households/{householdId:guid}/llm-settings` | Household Admin / Owner | `SaveHouseholdLlmSettingsRequest` | `HouseholdLlmSettingsView` | `404 jarvis.household_not_found`, `403 jarvis.forbidden`, `403 jarvis.scoped_models_disabled`, `400 jarvis.llm_ssrf_blocked`, `400 jarvis.llm_key_required`, `400 jarvis.llm_desktop_member_invalid` |
| `POST /jarvis/api/v1/households/{householdId:guid}/llm-settings/test` | Household Admin / Owner | `TestLlmSettingsRequest?` (draft lub zapisany; dla `ExternalProvider` bez `apiKey` reużywa zapisany klucz przy `SameOrigin`; dla `MemberDesktop` testuje tunel bez `baseUrl`) | `LlmCheckResult` (`{ ok, toolsSupported, error }`; przy braku narzędzi `200` z `ok: false, toolsSupported: false`) | `404`, `403`, `400 jarvis.llm_ssrf_blocked`, `400 jarvis.llm_key_required`, `400 jarvis.llm_desktop_member_invalid` |
| `GET /jarvis/api/v1/account/llm-settings` | Zalogowany użytkownik (własne) | — | `AccountLlmSettingsView` (`desktopConnected: bool`, `desktopModelName: string?`, `allowScopedModels: bool`, `apiKeySet: bool`, ...) | `401` |
| `PUT /jarvis/api/v1/account/llm-settings` | Zalogowany użytkownik | `SaveAccountLlmSettingsRequest` | `AccountLlmSettingsView` | `403 jarvis.scoped_models_disabled`, `400 jarvis.llm_ssrf_blocked`, `400 jarvis.llm_key_required`, `400 jarvis.llm_*` |
| `POST /jarvis/api/v1/account/llm-settings/test` | Zalogowany użytkownik | `TestLlmSettingsRequest?` (reużycie zapisanego klucza przy `SameOrigin`; dla `MyDesktop` test tunelu bez `baseUrl`) | `LlmCheckResult` (`{ ok, toolsSupported, error }`) | `403`, `400 jarvis.llm_ssrf_blocked`, `400 jarvis.llm_key_required` |
| `GET /jarvis/api/v1/account/llm-settings/desktop-consents` | Zalogowany użytkownik | — | `IReadOnlyList<DesktopConsentView>` | `401` |
| `POST /jarvis/api/v1/account/llm-settings/desktop-consents/{householdId:guid}` | Właściciel komputera (`DesktopUserId`) | `DecideDesktopConsentRequest` (`{ approve: bool }`) | `DesktopConsentView` | `404 jarvis.consent_not_found` |
| `DELETE /jarvis/api/v1/account/llm-settings/desktop-consents/{householdId:guid}` | Właściciel komputera (`DesktopUserId`) | — | `204 No Content` (cofnięcie zgody, 2.13) | `404 jarvis.consent_not_found` |

**Kluczowe kody błędów (`AppError`):**
- `jarvis.llm_ssrf_blocked` (`ErrorKind.Validation`, 400): *„Ten adres jest niedostępny dla modeli domu i konta”* (2.11) — zwracane zarówno przy zapisie (`PUT`), jak i w `POST .../test` przy blokadzie hosta, DNS lub własnej instancji.
- `jarvis.scoped_models_disabled` (`ErrorKind.Forbidden`, 403): *„Owner serwera wyłączył własne modele”* (2.10).
- `jarvis.llm_desktop_member_invalid` (`ErrorKind.Validation`, 400): wskazany użytkownik nie jest członkiem domu (`Role >= HouseholdRole.Member`).
- `jarvis.llm_key_required` (`ErrorKind.Validation`, 400): zmiana originu URL bez ponownego podania klucza (2.9).
- `jarvis.consent_not_found` (`ErrorKind.NotFound`, 404): brak oczekującej/aktywnej zgody na użycie komputera w tym domu.

### 3.2 Rozszerzenia istniejących DTO odpowiedzi rozmów

- `AnswerView` ([AnswerView.cs:4](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/Jarvis/Jarvis.Application/Common/AnswerView.cs#L4)):  
  `public sealed record AnswerView(Guid RunId, string Text, IReadOnlyList<ActionView> Actions, string? Model = null, string? FallbackNote = null);`
- `MessageView` ([MessageView.cs:7](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/Jarvis/Jarvis.Application/Common/MessageView.cs#L7)):  
  `public sealed record MessageView(Guid Id, MessageRole Role, string Text, DateTimeOffset SentAt, IReadOnlyList<ActionView> Actions, string Channel = "app", string? Model = null, string? FallbackNote = null);`
- `VoiceSession` ([VoiceSession.cs:220-227](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/Jarvis/Jarvis.Api/Voice/VoiceSession.cs#L220-L227)): ramka `reply` dostaje opcjonalne pola `model` i `fallbackNote`.

### 3.3 Model danych i migracje EF Core (`homeapps_jarvis`)

Jedna migracja w `Jarvis.Infrastructure`: `AddScopedLlmSettings`.

1. **`JarvisLlmSettings`** ([JarvisLlmSettings.cs:7](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/Jarvis/Jarvis.Domain/Settings/JarvisLlmSettings.cs#L7)):
   - `AllowScopedModels` (`bool`, `DEFAULT true`) — przełącznik Ownera serwera (2.10).
2. **`HouseholdLlmSettings`** (nowa tabela, PK `HouseholdId` `uuid`):
   - `Mode` (`string`, max 32): `ServerDefault` | `ExternalProvider` | `MemberDesktop`
   - `OnlyHouseholdOrServer` (`bool`, `DEFAULT false`) — przełącznik 2.6
   - `BaseUrl` (`string?`, max 500), `Model` (`string?`, max 200), `ApiKeyProtected` (`string?`, max 2000), `TimeoutSeconds` (`int`, `DEFAULT 10`)
   - `DesktopUserId` (`uuid?`), `ConsentStatus` (`string`, max 16: `None` | `Pending` | `Approved` | `Revoked`), `ConsentRequestedBy` (`uuid?`), `ConsentRequestedAt` (`timestamptz?`), `ConsentDecidedAt` (`timestamptz?`)
   - `UpdatedAt` (`timestamptz`)
   - Indeks: `(DesktopUserId)` filtered `WHERE DesktopUserId IS NOT NULL` (szybka lista próśb o zgodę dla użytkownika).
3. **`AccountLlmSettings`** (nowa tabela, PK `UserId` `uuid`):
   - `Mode` (`string`, max 32): `ServerDefault` | `ExternalProvider` | `MyDesktop`
   - `BaseUrl` (`string?`, max 500), `Model` (`string?`, max 200), `ApiKeyProtected` (`string?`, max 2000), `TimeoutSeconds` (`int`, `DEFAULT 10`)
   - `UpdatedAt` (`timestamptz`)
   - Usuwane w `ForgetUserHandler` ([ForgetUserHandler.cs:8-31](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/Jarvis/Jarvis.Application/Accounts/ForgetUser/ForgetUserHandler.cs#L8-L31)), wywoływanym przez `UserErasedConsumer` ([UserErasedConsumer.cs:9-16](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/Jarvis/Jarvis.Infrastructure/Messaging/UserErasedConsumer.cs#L9-L16)).
4. **`AssistantRun`** ([AssistantRun.cs:36](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/Jarvis/Jarvis.Domain/Runs/AssistantRun.cs#L36)):
   - `ModelSource` (`string?`, max 32) — `Server` / `Household` / `Account` / `HouseholdDesktop` / `AccountDesktop`
   - `FallbackNote` (`string?`, max 300)
5. **`ConversationMessage`** ([ConversationMessage.cs:18](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/Jarvis/Jarvis.Domain/Conversations/ConversationMessage.cs#L18)):
   - `Model` (`string?`, max 100), `FallbackNote` (`string?`, max 300) — żeby historia rozmowy po odświeżeniu nadal wyświetlała adnotację.

Istniejące wiersze: `JarvisLlmSettings.AllowScopedModels = true`, `AssistantRun.ModelSource = NULL` (traktowane jako `Server` w `CostSinceAsync`).

### 3.4 Stany UI (`src/Web` i `HomeApps.Desktop`)

- **Karta domu → zakładka Urządzenia / JARVIS** ([AssistantCard.vue](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/Web/src/features/devices/components/AssistantCard.vue) w [HouseholdDevicesTab.vue](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/Web/src/features/devices/pages/HouseholdDevicesTab.vue), trasa `/homes/:id/devices`, nowy komponent `HouseholdModelSection.vue`):
  - Stany ładowania/błędu: `Skeleton` przy pobieraniu, `Message severity="error"` przy błędzie pobrania.
  - Role `Guest` / `Member`: widzą wyłącznie nazwę aktywnego modelu (np. *„Model serwera”* lub nazwę modelu domu), bez formularza i bez przełączników.
  - Role `Admin` / `Owner`: tryb (`SelectButton` z jawnym `label`: `Model serwera (domyślnie)` / `Własny dostawca` / `Komputer członka domu`), pola dostawcy (`FormField` + `useSubmit`: URL, model, `Password` z `apiKeySet`, `InputNumber` timeout 1–120s), selektor członka domu (źródło: `GET /households/v1/{id}/members`, filtrując `role !== 'Guest'`) + status zgody (`Oczekuje na zgodę` / `Zaakceptowano` / `Odrzucono` / `Cofnięto`, z `desktopUserDisplayName`), `ToggleSwitch` *„W tym domu tylko model domu i serwera”*, przycisk *„Testuj”* (przy `toolsSupported == false` inline `Message` *„Model nie obsługuje wywoływania narzędzi”* bez dublowania toastem), walidacja HTTPS + mapowanie `jarvis.llm_ssrf_blocked`, `jarvis.llm_key_required`, `jarvis.llm_desktop_member_invalid` w `useSubmit` na `fieldErrors` oraz klucze `errors.jarvis.*` w [pl.json](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/Web/src/shared/i18n/pl.json).
  - Gdy `allowScopedModels == false`: baner `Message severity="warn"` *„Owner serwera wyłączył własne modele”*, formularz zablokowany (`disabled`), zachowane wartości widoczne tylko do podglądu.
- **Ustawienia konta → nowa zakładka „JARVIS”** (trasa `account-jarvis` `/account/jarvis` w [router.ts](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/Web/src/app/router.ts), zakładka w [AccountPage.vue](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/Web/src/features/account/pages/AccountPage.vue), widok `AccountJarvisPage.vue`):
  - Tryb (`Model serwera` / `Własny dostawca` / `Mój komputer` z badge `Połączono` / `Offline` i `desktopModelName`), przycisk *„Testuj”* (inline `Message` przy `toolsSupported == false`), baner `severity="warn"` i `disabled` przy `allowScopedModels == false`.
  - Sekcja *„Prośby domów o Twój komputer”*: pusty stan *„Brak próśb o Twój komputer”*, akcje `Akceptuj` / `Odrzuć` / `Cofnij zgodę` (z potwierdzeniem `useConfirm`).
- **Panel admina → JARVIS** ([llmSettings.ts](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/Web/src/features/admin/llmSettings.ts) i [JarvisSettingsPage.vue](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/Web/src/features/admin/pages/JarvisSettingsPage.vue)):
  - Przełącznik *„Pozwól domom i kontom używać własnych modeli”* edytowalny tylko dla `session.isOwner` (`Admin` widzi status read-only); obsługa `LlmCheck.toolsSupported`.
- **Rozmowa JARVIS** ([api.ts](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/Web/src/features/jarvis/api.ts) i [JarvisPage.vue](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/Web/src/features/jarvis/JarvisPage.vue)):
  - Rozszerzenie `ChatMessage` o `model?` i `fallbackNote?` (do czasu regeneracji [jarvis.ts](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/Web/src/api/types/jarvis.ts) przez `npm run api:types`).
  - Stopka `text-xs text-muted-color` z `aria-live="polite"` pod odpowiedzią asystenta z `message.fallbackNote` (po evencie SSE `message` i w historii), używająca tokenów `tailwindcss-primeui` (light/dark).
- **Aplikacja desktopowa (`../HomeApps.Desktop`):**
  - Nowe okno `ModelSettingsWindow.axaml` z jawnym `x:DataType` (wymagane przez `AvaloniaUseCompiledBindingsByDefault=true` w [HomeApps.Desktop.csproj](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.Desktop/src/HomeApps.Desktop/HomeApps.Desktop.csproj)) + pozycja w menu tray w [App.axaml.cs](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps.Desktop/src/HomeApps.Desktop/App.axaml.cs): przełącznik *„Udostępniaj mój model JARVIS-owi”*, lokalny URL i nazwa modelu, status połączenia, lista próśb domów (ramki `consent_request` przekazywane przez `Dispatcher.UIThread`).

---

## 4. Developer Implementation Blueprint

### 4.1 Rozwiązywanie zakresu i pętla zapasów (`Jarvis`)

1. **Nowe typy domenowe (`src/Jarvis/Jarvis.Domain/Settings/`):**
   - `LlmMode.cs` (`ServerDefault`, `ExternalProvider`, `Desktop`), `DesktopConsentStatus.cs` (`None`, `Pending`, `Approved`, `Revoked`).
   - `HouseholdLlmSettings.cs`, `AccountLlmSettings.cs` (z metodami fabrykującymi, walidacją timeoutu `1..120`, `RequestDesktopConsent`, `DecideDesktopConsent`, `RevokeDesktopConsent`).
   - `JarvisLlmSettings.cs` ([JarvisLlmSettings.cs:11-28](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/Jarvis/Jarvis.Domain/Settings/JarvisLlmSettings.cs#L11-L28)): dodać `AllowScopedModels` + `SetAllowScopedModels(bool)`.
   - `[NEW] Settings/JarvisErrors.cs`: dodać `ScopedModelsDisabled`, `SsrfBlocked`, `DesktopMemberInvalid`, `ConsentNotFound`.
2. **Warstwa `Jarvis.Application`:**
   - Nowy port `Abstractions/IModelChainResolver.cs` zwracający `IReadOnlyList<ResolvedModelTarget>` (`ScopeKind`: `Server | Household | Account | HouseholdDesktop | AccountDesktop`, `BaseUrl`, `Model`, `ApiKey`, `Timeout`, `DesktopUserId`, `IsFinalHop`).
   - **Izolacja między domami (DA-1):** `IModelChainResolver` przed użyciem `HouseholdLlmSettings` lub flagi `OnlyHouseholdOrServer` dla podanego `householdId` weryfikuje `IHouseholdRoles.GetRoleAsync(householdId, userId) is not null` (z wyjątkiem `AnonymousSatellite == true`, gdzie autoryzacja pochodzi z tokenu satelity dla tego `householdId`). Gdy użytkownik nie należy do domu, gałąź domu jest pomijana.
   - Rozszerzyć `BrainRequest` ([BrainRequest.cs:4](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/Jarvis/Jarvis.Application/Abstractions/BrainRequest.cs#L4)) o `IReadOnlyList<ResolvedModelTarget> Chain`.
   - Rozszerzyć `BrainFinished` o `string? ModelSource = null, string? FallbackNote = null`.
   - `Agent.RunAsync` ([Agent.cs:36-80](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/Jarvis/Jarvis.Application/Runs/Agent.cs#L36-L80)):
     - W `RefusalAsync` ([Agent.cs:119-132](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/Jarvis/Jarvis.Application/Runs/Agent.cs#L119-L132)): sprawdza `IModelChainResolver.ResolveAsync(...)`; budżet dzienny serwera (`DailyBudgetUsd` vs `runs.CostSinceAsync(midnight)`) dotyczy **wyłącznie** hopa `ScopeKind.Server` — gdy budżet serwera jest wyczerpany, hop `Server` jest usuwany z łańcucha, a `Answers.BudgetSpent` zwracane jest tylko wtedy, gdy łańcuch po odfiltrowaniu jest pusty (lub gdy wszystkie własne hopy zawiodły, a `Server` był zablokowany budżetem). Gdy łańcuch jest pusty z powodu braku konfiguracji, zwraca `Answers.SwitchedOff`.
     - W `RunAsync` ([Agent.cs:54-80](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/Jarvis/Jarvis.Application/Runs/Agent.cs#L54-L80)): przekazuje `chain` w `BrainRequest`; po `BrainFinished` zapisuje `run.Finish(finished.Text, finished.Model, finished.CostUsd, finished.ModelSource, finished.FallbackNote, time)` i zwraca `AnswerView` z `Model: run.Model, FallbackNote: run.FallbackNote` (również w linii 80).
     - Rozpoznanie osoby z satelity (2.2 vs 2.3): dodać `bool AnonymousSatellite = false` do `SendMessageCommand` ([SendMessageCommand.cs:10](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/Jarvis/Jarvis.Application/Conversations/SendMessage/SendMessageCommand.cs#L10)) i `AskCommand` ([AskCommand.cs:10-17](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/Jarvis/Jarvis.Application/Runs/Ask/AskCommand.cs#L10-L17)); `VoiceTurnHandler.Handle` ([VoiceTurnHandler.cs:75-77](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/Jarvis/Jarvis.Application/Voice/VoiceTurn/VoiceTurnHandler.cs#L75-L77)) dla nierozpoznanej satelity przekazuje `AnonymousSatellite: command.Satellite` w `SendMessageCommand`, a `AsSpeakerAsync` ([VoiceTurnHandler.cs:119-121](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/Jarvis/Jarvis.Application/Voice/VoiceTurn/VoiceTurnHandler.cs#L119-L121)) przekazuje `Satellite: true, AnonymousSatellite: false`; `VoiceTurnHandler.Said` ([VoiceTurnHandler.cs:126](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/Jarvis/Jarvis.Application/Voice/VoiceTurn/VoiceTurnHandler.cs#L126)) przekazuje `Model` i `FallbackNote` do ramki `reply`.
   - `SendMessageHandler.cs` ([SendMessageHandler.cs:34-41](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/Jarvis/Jarvis.Application/Conversations/SendMessage/SendMessageHandler.cs#L34-L41)): przekazuje `AnonymousSatellite` do `Agent`, a `answer.Model` i `answer.FallbackNote` do `conversation.Answer(...)` oraz `MessageView.From` ([MessageView.cs:9-13](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/Jarvis/Jarvis.Application/Common/MessageView.cs#L9-L13)).
   - `InvocationWorker.cs` ([InvocationWorker.cs:38-51](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/Jarvis/Jarvis.Infrastructure/Messaging/InvocationWorker.cs#L38-L51)): jeśli `answer.Value.FallbackNote` nie jest `null`, dokleja krótką stopkę `"\n_(" + fallbackNote + ")"` bez łamania kontraktu `AssistantResponded`.
3. **Warstwa `Jarvis.Infrastructure`:**
   - `DependencyInjection.cs` ([DependencyInjection.cs:60-93](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/Jarvis/Jarvis.Infrastructure/DependencyInjection.cs#L60-L93)):
     - Dodać `services.AddHttpClient("jarvis-scoped-model")` z `SocketsHttpHandler { AllowAutoRedirect = false, UseProxy = false, UseCookies = false, ConnectCallback = SsrfGuard.ConnectAsync }` (wzorzec identyczny z `WebhookSender.HttpClientName` w liniach 86–93).
     - Dodać `DesktopModelRegistry` (Singleton, przechowuje też `desktopModelName` z ramki `hello`; `Remove` weryfikuje `connectionId` przy rozłączaniu i eksponuje `Evict(Guid userId)`) oraz `IDesktopModelTunnel`.
   - `SsrfGuard.cs` ([SsrfGuard.cs:13-55](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/Jarvis/Jarvis.Infrastructure/Events/SsrfGuard.cs#L13-L55)):
     - Dodać metodę asynchroniczną `AllowsWithDnsAsync(Uri uri, IReadOnlySet<string> selfHosts, IReadOnlySet<IPAddress> selfIps, CancellationToken ct)` używaną na `PUT` i `POST .../test`: rozwiązuje DNS, odrzuca niepubliczne IP oraz własny host/IP instancji (z `JwtOptions.Authority` / publicznego hosta).
     - `SsrfGuard.ConnectAsync` przy blokadzie IP lub własnej instancji rzuca dedykowany wyjątek `SsrfBlockedException`, który w `POST .../test` mapuje się na `400 jarvis.llm_ssrf_blocked` (zamiast `200 { ok: false }`).
   - `LlmSettingsStore.cs` ([LlmSettingsStore.cs:27-64](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/Jarvis/Jarvis.Infrastructure/Brain/LlmSettingsStore.cs#L27-L64)) i `LlmSettingsEndpoints.cs` ([LlmSettingsEndpoints.cs:51-78](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/Jarvis/Jarvis.Api/Endpoints/LlmSettingsEndpoints.cs#L51-L78)):
     - `CurrentAsync` zachowuje fallback na zmienne `JARVIS_MODEL_*` (`.env`), gdy `row.BaseUrl` jest pusty; przy pierwszym zapisie bez podanego `apiKey` i z `SameOrigin` zachowuje `env.ApiKey`; Owner może przełączyć samo `AllowScopedModels` bez podawania URL modelu w DB, a nie-Owner `Admin` dostaje `403` tylko wtedy, gdy wartość `AllowScopedModels` faktycznie się zmienia.
   - `OpenAiChatBrain.cs` ([OpenAiChatBrain.cs:32-172](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/Jarvis/Jarvis.Infrastructure/Brain/OpenAiChatBrain.cs#L32-L172)):
     - Iteruje po `request.Chain`. Dla każdego kandydata próbuje turę 0 (`StreamAsync` dla HTTP lub `IDesktopModelTunnel.StreamAsync` dla desktopowego).
     - **Inwariant 2.4:** jeśli w turze 0 przed pierwszym wyemitowanym `BrainText` i przed `calls.Count > 0` wystąpi błąd / timeout / rozłączenie desktopu, zapisuje powód i przechodzi do następnego kandydata w `Chain`. Jeśli wystąpi w turze >= 1 lub po wyemitowaniu `BrainText`, przerywa z `Unavailable` bez zmiany modelu.
     - Gdy odpowie kandydat o indeksie > 0 (a wcześniejszy kandydat był skonfigurowany i zawiódł), buduje `FallbackNote`, np. *„Odpowiada model serwera, model domu jest niedostępny”*.
     - `CostUsd` ustawia wyłącznie dla `ScopeKind.Server` (2.15).
   - `OpenAiModelHealthCheck.cs` ([OpenAiModelHealthCheck.cs:24-58](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/Jarvis/Jarvis.Infrastructure/Brain/OpenAiModelHealthCheck.cs#L24-L58)):
     - Rozszerzyć `CheckAsync(...)` o minimalny `POST /chat/completions` z 1 definicją narzędzia (`ping`), `max_tokens: 8`, sprawdzając HTTP 200 i obsługę narzędzi (zwraca `LlmCheckResult(bool Ok, bool ToolsSupported, string? Error)`). Dla modeli domu/konta używa `HttpClient` `"jarvis-scoped-model"` (przepuszczając `SsrfBlockedException` jako `400 jarvis.llm_ssrf_blocked`); dla trybów `MemberDesktop`/`MyDesktop` wykonuje test przez `IDesktopModelTunnel`.
   - `ScopedModelAccessConsumer.cs` (w `Jarvis.Infrastructure/Messaging/`):
     - Konsumuje `MemberLeft`, `MemberRoleChanged`, `HouseholdArchived` i `UserDisabled`: czyści `MemberDesktop` w `HouseholdLlmSettings`, gdy właściciel komputera opuszcza dom, spada do roli `Guest`, dom jest archiwizowany lub konto jest dezaktywowane; przy `UserDisabled` wywołuje także `DesktopModelRegistry.Evict(userId)`.
     - `ForgetUserHandler.cs` ([ForgetUserHandler.cs:8-31](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/Jarvis/Jarvis.Application/Accounts/ForgetUser/ForgetUserHandler.cs#L8-L31)) (wywoływany przez `UserErasedConsumer`): usuwa `AccountLlmSettings` użytkownika, czyści `HouseholdLlmSettings` wskazujące na `DesktopUserId == userId` i wywołuje `DesktopModelRegistry.Evict(userId)`.

### 4.2 Protokół `/jarvis/model-link` (`Jarvis.Api` ↔ `HomeApps.Desktop`)

- **Endpoint:** `Jarvis.Api/ModelLink/ModelLinkEndpoint.cs` -> `app.MapGet("/jarvis/model-link", ...)` (bez wersji, jak `/jarvis/voice` w [VoiceEndpoint.cs:21](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/Jarvis/Jarvis.Api/Voice/VoiceEndpoint.cs#L21); dopisać do [VersioningTests.cs:9-17](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/tests/Jarvis/Jarvis.Api.Tests/VersioningTests.cs#L9-L17)).
- **Auth i połączenie po stronie Desktopu:** wymaga tokenu osoby (`!user.IsDelegated`, `!HasClaim(ClaimNames.Household)`, `aud == jwt.Audience`, czyli `homeapps-desktop` z `resource=homeapps`). Token satelity (`household_id`) jest odrzucany (`403`). W `HomeApps.Desktop` połączenie `/jarvis/model-link` otwiera się **wyłącznie** przy użyciu `OAuthLogin` (nigdy `SatelliteLogin`, nawet gdy urządzenie jest sparowane jako satelita) i **wyłącznie** wtedy, gdy przełącznik *„Udostępniaj mój model JARVIS-owi”* jest włączony.
- **Traefik:** dodać `Path('/jarvis/model-link')` do reguły `jarvis-host` w [dynamic/dev-routes.yaml:43](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/dynamic/dev-routes.yaml#L43), `compose.dev.yaml` i `compose.prod.yaml`.
- **Ramki JSON (Text WebSocket frames):**
  - **Desktop → Serwer:**
    - `{"type":"hello","model":"llama3.2"}` (opcjonalnie nazwa modelu lokalnego do podglądu jako `desktopModelName`)
    - `{"type":"chunk","requestId":"<guid>","delta":"..."}` / `{"type":"chunk","requestId":"<guid>","toolCalls":[...]}` (przekazane surowo lub w formacie OpenAI `choices[0].delta`)
    - `{"type":"done","requestId":"<guid>"}`
    - `{"type":"error","requestId":"<guid>","code":"...","detail":"..."}`
  - **Serwer → Desktop:**
    - `{"type":"ready"}`
    - `{"type":"consent_request","householdId":"<guid>","householdName":"..."}` (powiadomienie na żywo do aplikacji tray; w UI Desktopu przekazywane na `Dispatcher.UIThread`)
    - `{"type":"completion_request","requestId":"<guid>","payload":{...}}` (pełny JSON body `/v1/chat/completions` bez klucza; Desktop podstawia swój lokalny `model` jeśli użytkownik skonfigurował go lokalnie, wysyła do `http://localhost:11434/v1/chat/completions` i strumieniuje SSE z powrotem jako ramki `chunk` + `done`).
    - `{"type":"completion_cancel","requestId":"<guid>"}` (gdy upłynie timeout po stronie serwera lub klient przerwie SSE).

### 4.3 Niezmienniki współbieżności, timeoutów i awarii

- **Wiele żądań przez jedno połączenie `/jarvis/model-link`:** każde żądanie ma unikalne `requestId` (`Guid`), a `DesktopModelConnection` używa `SemaphoreSlim` do zapisu na WebSocket i `ConcurrentDictionary<Guid, Channel<ModelTunnelFrame>>` do demultipleksowania odpowiedzi. `DesktopModelRegistry` przy zamykaniu połączenia usuwa wpis tylko wtedy, gdy `connectionId` się zgadza (compare-remove przy szybkim reconnectcie).
- **Rozłączenie Desktopu w trakcie tury:** `ReceiveLoop` zamyka wszystkie oczekujące kanały z błędem `desktop_disconnected`; w turze 0 uruchamia to natychmiastowy fallback (2.14), a w turze >= 1 kończy run `Answers.Broken`.
- **Wyścig zgody członka (2.13):** Admin zmienia `DesktopUserId` w trakcie gdy poprzedni członek klika `Approve` -> `DecideDesktopConsent` sprawdza `settings.DesktopUserId == currentUser.RequiredUserId && settings.ConsentStatus == Pending`; w przeciwnym razie `404 jarvis.consent_not_found`.

---

## 5. Risks + Test Scenarios

### Ryzyka
1. **DNS Rebinding / SSRF / własna instancja (2.11):** zapis domeny wskazującej na adres lokalny/wewnętrzny (`host.docker.internal`, `nip.io`), publiczny adres własnej instancji lub zmiana DNS po zapisie. *Mitygacja:* walidacja DNS na `PUT` i `POST .../test` z odrzuceniem własnej instancji (`JwtOptions.Authority`), `"jarvis-scoped-model"` z `SsrfGuard.ConnectAsync` przy **każdym** połączeniu TCP (`AllowAutoRedirect = false`) i `SsrfBlockedException` -> `400 jarvis.llm_ssrf_blocked`.
2. **Wyciek klucza API przy zmianie adresu (2.9):** *Mitygacja:* zarówno `HouseholdLlmSettings` jak i `AccountLlmSettings` kopiują warunek `SameOrigin` z [LlmSettingsEndpoints.cs:73-76](file:///Users/adrianczubaty/Documents/RiderProjects/HomeApps/src/Jarvis/Jarvis.Api/Endpoints/LlmSettingsEndpoints.cs#L73-L76), wymagając ponownego podania klucza przy zmianie hosta/portu/schematu (również w `POST .../test`).
3. **Przekroczenie limitu czasu przy 3-stopniowym fallbacku:** *Mitygacja:* twardy cap 10 s dla nieostatnich hopów i natychmiastowy fail-fast (< 5 ms), gdy Desktop jest offline.
4. **Słaby lokalny model bez obsługi narzędzi:** *Mitygacja:* test `POST /chat/completions` z narzędziem w „Testuj” (2.7, 2.8) + czytelny inline `Message` w UI (bez dublowania toastem) + fallback na `Server` w runtime.
5. **Błędy kompilacji bindowań Avalonia:** *Mitygacja:* wszystkie nowe widoki `.axaml` w `HomeApps.Desktop` deklarują jawne `x:DataType`.

### Wymagane scenariusze testowe
- **Unit (`Jarvis.Domain.Tests`, `Jarvis.Application.Tests`):**
  - `ModelChainResolver`: prywatna (2.1), domowa (2.2), brak członkostwa w podanym `HouseholdId` ignoruje `HouseholdLlmSettings` i `OnlyHouseholdOrServer` (chyba że `AnonymousSatellite == true`), satelita bez osoby nigdy nie bierze konta (2.3), flaga `OnlyHouseholdOrServer` pomija konto (2.6), wyłącznik globalny `AllowScopedModels = false` wymusza `[Server]` (2.10), brak zgody `MemberDesktop` pomija model domu (2.13).
  - `Agent` / `OpenAiChatBrain`: wyczerpany `DailyBudgetUsd` usuwa wyłącznie `ScopeKind.Server` i pozwala działać modelom domu/konta (`Answers.BudgetSpent` tylko gdy brak działającego modelu własnego); fallback w turze 0 przy błędzie/timeoucie i ustawienie `FallbackNote`; **brak** zmiany modelu po rozpoczęciu tury >= 1 lub po pierwszym `BrainText` (2.4); budżet liczony tylko dla `ModelSource == "Server"` (2.15).
  - `SsrfGuard`: blokada `http://`, `localhost`, `127.0.0.1`, `10.0.0.1`, `172.16.0.1`, `192.168.1.1`, `169.254.169.254`, przekierowań 302, nazw DNS (`host.docker.internal`, `169.254.169.254.nip.io`) oraz własnego hosta/IP instancji.
- **Integration / API (`Jarvis.Api.Tests`):**
  - Uprawnienia: `.DenyAssistant()` blokuje `GET`/`PUT`/`POST` dla tokenów asystenta i satelity; Member/Guest `403` na `PUT` ustawień domu; nie-członek `404`; Admin (nie-Owner) `403` tylko przy zmianie `AllowScopedModels`; przełączenie `AllowScopedModels` przez Ownera nie kasuje konfiguracji `.env`; klucz nigdy nie wraca w JSON (`apiKeySet` tylko); zmiana originu bez klucza -> `400 jarvis.llm_key_required`; `POST .../test` z pominiętym `apiKey` przy `SameOrigin`, dla trybów Desktop oraz zwracający `400 jarvis.llm_ssrf_blocked` przy SSRF.
  - Zgoda na komputer członka: Admin nie może wskazać `Guest` (`400 jarvis.llm_desktop_member_invalid`); Admin wybiera `Member` -> `Pending` -> powiadomienie -> członek akceptuje -> model działa -> członek cofa zgodę -> natychmiastowy fallback -> `MemberLeft` / `MemberRoleChanged` (na `Guest`) / `UserDisabled` czyści wiązanie i ewakuuje gniazdo z `DesktopModelRegistry`; `ForgetUserHandler` usuwa `AccountLlmSettings`.
  - WebSocket `/jarvis/model-link`: połączenie tokenem osoby (`homeapps-desktop`), odrzucenie tokenu satelity, ramka `hello` (`desktopModelName`), symulacja `completion_request` -> `chunk` -> `done`, rozłączenie -> fallback, oraz wpis w `VersioningTests.cs`.
- **Web (`src/Web`, Vitest):**
  - `HouseholdModelSection.vue` w `AssistantCard.vue` (widoczność per rola `Guest/Member` vs `Admin+`, zablokowany stan przy `allowScopedModels=false`, selektor członków z `GET /households/v1/{id}/members` bez `Guest`, inline `Message` dla `toolsSupported == false`), `AccountJarvisPage.vue` (status `desktopConnected`, `desktopModelName`, lista zgód + `useConfirm`), `JarvisSettingsPage.vue` (`isOwner` dla przełącznika globalnego), `JarvisPage.vue` (stopka `fallbackNote`), mapowanie `fieldErrors` w `useSubmit` oraz klucze `errors.jarvis.*` w `pl.json`.
- **Desktop (`../HomeApps.Desktop`):**
  - Testy integracyjne klienta `/jarvis/model-link` (wyłącznie `OAuthLogin` i tylko przy włączonym udostępnianiu) z lokalnym mockiem Ollama SSE (`/v1/chat/completions`), obsługa `completion_cancel`, `consent_request` na `Dispatcher.UIThread` i reconnect.

---

## 6. Rejected / Deferred scope

- Własne silniki STT/TTS dla domu lub konta (zostają na poziomie serwera).
- Rejestr wielu modeli lokalnych Ownera serwera.
- Limity kosztów per dom lub per konto.
- Wybór modelu per narzędzie lub zmiana modelu w trakcie odpowiedzi.
- Aplikacja mobilna jako dostawca modelu.
- Zmiany w serwisach `Households` i `Devices` (wszystko mieści się w `Jarvis` + `src/Web` + `HomeApps.Desktop`).

---

## 7. Stage Table

| Etap | Zakres | Repo | Zależności | Równoległość |
|---|---|---|---|---|
| **Stage 1: Domain, Data & Core Brain** | Encje `HouseholdLlmSettings`, `AccountLlmSettings`, `[NEW] Settings/JarvisErrors.cs`, rozszerzenie `JarvisLlmSettings`, `AssistantRun`, `ConversationMessage`, migracja `AddScopedLlmSettings`, `IModelChainResolver` (z weryfikacją członkostwa), `Agent`/`VoiceTurnHandler`/`SendMessageCommand` (`AnonymousSatellite`, `DailyBudgetUsd` tylko dla `Server`, `Model`/`FallbackNote`), pętla fallback w `OpenAiChatBrain`, budżet 2.15, `SsrfGuard` (DNS + self-host + `SsrfBlockedException`), zachowanie `.env` w `LlmSettingsStore`, tool-calling check w `OpenAiModelHealthCheck`. | `HomeApps` | — | Startowy |
| **Stage 2: Scoped Settings API & Consent** | Endpointy `/jarvis/api/v1/{households/{id}/llm-settings, account/llm-settings, admin/llm-settings}` z `.DenyAssistant()`, `POST .../test` (zapisany klucz + Desktop + `400` SSRF), `desktopModelName` i `desktopUserDisplayName`, zgoda 2.13 + `NotificationRequested`, konsumenci `MemberLeft`/`MemberRoleChanged`/`HouseholdArchived`/`UserDisabled` oraz czyszczenie w `ForgetUserHandler`. | `HomeApps` | Stage 1 | Równoległy z Stage 3 |
| **Stage 3: Server Desktop Tunnel (`/jarvis/model-link`)** | Endpoint WebSocket `/jarvis/model-link` (+ `VersioningTests.cs`), `DesktopModelRegistry` (`desktopModelName`, `Evict`, compare-remove), `IDesktopModelTunnel` (streaming SSE + `completion_cancel`), reguły Traefika (`compose.*.yaml`, `dynamic/dev-routes.yaml`). | `HomeApps` | Stage 1 | Równoległy z Stage 2 |
| **Stage 4: Web UI (`src/Web`)** | `HouseholdModelSection.vue` w `features/devices/components/AssistantCard.vue`, `AccountJarvisPage.vue` (`/account/jarvis` w `AccountPage.vue` i `router.ts`), przełącznik Ownera w `JarvisSettingsPage.vue`, stopka `fallbackNote` w `JarvisPage.vue`, typy OpenAPI (`jarvis.ts` + tymczasowo `api.ts`), `pl.json` (`errors.jarvis.*`), testy Vitest. | `HomeApps` | Stage 2 | Równoległy z Stage 5 |
| **Stage 5: Desktop Model Proxy** | Połączenie `/jarvis/model-link` w `Jarvis.VoiceBridge.Core` (wyłącznie `OAuthLogin` i przy włączonym udostępnianiu), lokalne proxy do Ollama/LM Studio (`/v1/chat/completions`), `ModelSettingsWindow.axaml` (`x:DataType`) + tray w `App.axaml.cs` (przełącznik, adres lokalny, status, akceptacja próśb domów przez `Dispatcher.UIThread`). | `../HomeApps.Desktop` | Stage 3 | Równoległy z Stage 4 |
