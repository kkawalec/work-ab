# REZ-101: Wspólna mapa wpływu — trzech podagentów równolegle

Podstawa: `.plans/REZ-101-with-lsp.md` i decyzje z `.plans/REZ-101-clarifications.md`.
Metoda: trzech podagentów (Explore, tylko odczyt), uruchomionych równolegle, po jednym na projekt; wyniki zebrane i częściowo zweryfikowane przez agenta głównego. Kodu nie zmieniano, testów nie uruchamiano.

Oznaczenia: **U** — ustalenie (sprawdzone w kodzie), **P** — przypuszczenie, **W** — dodatkowo zweryfikowane przez agenta głównego.

| Podagent | Wywołania narzędzi | Tokeny | Czas |
|---|---|---|---|
| rezerwo-app | 14 | ~95k | 181 s |
| rezerwo-e2e | 4 | ~45k | 77 s |
| rezerwo-reports | 6 | ~52k | 122 s |

Uwaga o izolacji: podagent rezerwo-app zgłosił, że jeden `grep` przez błędny filtr zwrócił pojedyncze linie z wcześniejszych analiz w `.plans/`; deklaruje, że ich nie wykorzystał.

## Najważniejsze wnioski

1. **Błąd w planie (U, W):** krok 3.2 dodaje `JOIN offices`, a `offices` ma kolumny `id` i `name` (`api/db/migrations/001_init.up.sql:1`). Obecny `SELECT id,office_id,name,...` (`RoomsController.cs:21`) stanie się niejednoznaczny → SQLite „ambiguous column name” → 500 na `GET /rooms`. Kolumny trzeba kwalifikować (`r.id, r.office_id, r.name, …, o.time_zone`) i trzymać kolejność zgodną z `RoomRow`.
2. **Ryzyko INNER JOIN (U, W):** `PRAGMA foreign_keys=ON` jest tylko na połączeniu migracji (`Db.cs:65`); `Db.Open()` go nie włącza. `AdminRoomsController.Create` (`:12-31`) nie sprawdza, czy biuro istnieje, a admin przechodzi `AllowedOffice` (`:64-67`). Sala z nieistniejącym `office_id` zniknie z listy po INNER JOIN. Decyzja: `LEFT JOIN` + licznik `null`, albo świadoma akceptacja.
3. **Niedookreślone zapytanie (U):** granice różnią się per biuro (WAW 05:00Z, LIS 06:00Z w listopadzie) — plan powinien jawnie mówić „jedno zapytanie na biuro” (≤ 2), nie „jedno zapytanie”.
4. **Uprawnienia (U):** admin ma `office_id=1` (`SqliteExtensions.cs:33`). Sprawdzenie roli admin musi iść przed porównaniem biura, inaczej admin straci liczniki Lizbony.
5. **Raport tygodniowy (U):** w każdy poniedziałek 00:00–05:59 czasu biura API pokazuje tydzień N, raport tydzień N+1 — różnica całej sumy tygodnia, ~3,6% czasu na biuro. Świadomie poza zakresem.
6. **e2e (U):** `api-rooms.spec.ts` padnie (nowy klucz), ale tylko z `REZERWO_API_URL`; domyślne `npm test` jest zielone. Żadne zachowanie REZ-101 nie ma pokrycia e2e.

## rezerwo-app

### Zależności

| Plik | Symbol | Zależność / skutek | Typ |
|---|---|---|---|
| `api/src/Rezerwo.Api/Rooms/RoomsController.cs:10-44` | `RoomsController.List` | Miejsce zmiany; brak `[Authorize]`, dziś tylko `Db`, SQL bez JOIN, `equipment` filtrowany w pamięci (`:31-34`). | U |
| `RoomsController.cs:78-86` | `RoomRow` (`file sealed record`) | Dapper mapuje po kolejności/nazwach — `time_zone` musi pasować do SELECT. | U / P (Dapper) |
| `api/src/Rezerwo.Api/Rooms/RoomModels.cs:3-11` | `Room` | Jedno miejsce konstrukcji (`RoomsController.cs:35`); inne trasy nie zwracają `Room`. | U |
| `api/src/Rezerwo.Api/Program.cs:10` | `TimeProvider` | Singleton; ten sam wzorzec w `BookingService`, `MaintenanceService`, `BillingService`. | U |
| `api/tests/Rezerwo.Api.Tests/ApiFactory.cs:16-18,26-27` | `Clock` (`FakeTimeProvider`) | Seed czyta zegar raz przy starcie hosta → `CreateClient` przed `AdjustTime`. `AdjustTime` potwierdzony przez LSP. | U, W |
| `Infrastructure/DevAuth/DevAuthenticationHandler.cs:18-39` | claimy `Role`, `office_id` | Brak/nieznany `X-User-Id` → `Fail` → anonimowy `User`, 200. | U / P (ASP.NET) |
| `api/db/migrations/001_init.up.sql:5-6` | `bookings`, `ix_bookings_room_time` | `starts_at_utc` TEXT; indeks pasuje do zapytania. | U |
| `Infrastructure/Db.cs:55-65,125-128` | `Open`, handler `DateTimeOffset` | Brak FK na połączeniach roboczych; czasy zapisywane jako `UtcDateTime`. | U, W |
| `Rooms/OccupancyWindow.cs:5-12` | `OccupancyWindow.ForOffice` | Tydzień od 00:00 — nie używać; test `OccupancyWindowTests` utrwala 00:00. | U |
| `web/apps/admin/components/occupancy-caption.ts:7-13` | `occupancyCaption` | Trzecia definicja tygodnia (00:00 UTC); poza zakresem. | U |
| `web/packages/api-client/src/index.ts:48-53,71` | `ApiRoom`, `mapRoom`, domyślny `X-User-Id` | Nowe pole ignorowane; UI domyślnie jako pracownik → `null`. | U |
| `README.md:109` | tabela „Main endpoints” | `GET /rooms` „Anyone” — brak opisu pola i widoczności. | U |

### Miejsca wymagające zmian / poprawki planu

| Krok planu | Ocena | Uwaga |
|---|---|---|
| 1 `WeeklyBookingWindow` | wykonalny | Wzór poprawny; granice listopad/marzec przeliczone ręcznie. |
| 2 `Room` + `int?` | wykonalny | `null` serializowany jak `equipment: null`. |
| 3.1 `TimeProvider` | wykonalny | — |
| 3.2 `JOIN offices` | **do poprawy** | Kwalifikacja kolumn; INNER vs LEFT JOIN (wnioski 1–2). |
| 3.3 uprawnienia | wykonalny, doprecyzować | Admin najpierw; wzorzec `TryParse` z `AdminRoomsController.cs:66`, nie `int.Parse(...!)` z `BookingsController.cs:18`. |
| 3.4 zliczanie | **doprecyzować** | Jedno zapytanie na biuro; `COUNT(*)` zwraca `long` (czytać `long`). `IN @roomIds` — nowy wzorzec w repo. |
| 3.5 mapowanie | wykonalny | — |
| Testy: dane | doprecyzować | `InsertBooking` jest `private` — test powiela INSERT; podać wszystkie kolumny `NOT NULL` (`ends_at_utc`, `organizer_id`, `cost_center_id`, `title`, `attendees_count`, `cost_minor`, `created_at_utc`) dla każdego wiersza. |
| Dokumentacja | brak w planie | `README.md:109` — pole i reguła `null`. |

### Luki w testach

1. Tydzień **przechodzący** przez zmianę czasu: 23–30.03.2026 (167 h) i 19–26.10.2026 (169 h), oba biura. Plan ma tylko tydzień zaczynający się po zmianie.
2. Zegar dokładnie na granicy (pon. 05:59:59 / 06:00 lokalnie) w teście HTTP, nie tylko jednostkowym; niedziela wieczór lokalnie vs poniedziałek w UTC.
3. `X-User-Id` nieprawidłowy (`abc`) i nieznany (`999`) → 200 + `null`.
4. Manager z cudzym `officeId` (7 + `?officeId=2`) → same `null`.
5. Kombinacja `officeId` + `equipment`; filtr bez trafień → `[]`.
6. Asercja `ValueKind == Null` (klucz obecny), nie samo `TryGetProperty`.
7. Pełny zestaw kluczy `Room` jako test kontraktu w rezerwo-app (e2e zostaje czerwone).
8. Sala nieaktywna z rezerwacją w bieżącym tygodniu — nie wycieka.
9. Sala z `office_id` bez biura (regresja JOIN).
10. Front: `./check.sh web` czerwony niezależnie od REZ-101 (`mapRoom`, `index.test.ts:20`) — przygotowana usterka, nie ruszać przed W5.

## rezerwo-e2e

### Zależności

| Plik | Symbol | Zależność / skutek | Typ |
|---|---|---|---|
| `tests/api-rooms.spec.ts:4-22` | test kontraktu `GET /rooms` | Dokładnie 7 kluczy; po zmianie 8 → test padnie przy pierwszej sali. | U |
| `playwright.config.ts:6,23-25` | projekt `api` | Istnieje tylko z `REZERWO_API_URL`; bez niej błąd niewidoczny. Brak CI w repo. | U |
| `README.md:44` | opis „exact field set” | Stanie się nieaktualny. | U |
| `tests/admin-rooms.spec.ts`, `tests/booking.spec.ts` | testy UI | Dane przykładowe, bez API — bez wpływu. | U |
| `tests/fixtures/occupancy-response.ts:1-10` | `occupancyResponse` | `bookings_in_week: 1` przy granicy 00:00; przy 06:00 → 2. Nieimportowany. | U |
| `tests/fixtures/admin-kpi.json:7`, `tests/support/booking-summary.ts:1-6`, `tests/fixtures/dashboard-calendar.ts:3` | `nextGroupAt`, `ledgerBucket`, `endDateInclusive` | Granica 00:00 / koniec włącznie — sprzeczne z planem. Nieimportowane. | U |
| `webServer` w `playwright.config.ts:27-44` | globalne serwery | Prawdopodobnie startują także dla `--project api` → test kontraktu wymaga frontu. | P |

### Miejsca wymagające zmian (poza REZ-101 — decyzja uczestniczki)

- `tests/api-rooms.spec.ts:13-22`: dodać `weekly_booking_count`, sprawdzić `null` dla użytkownika 1.
- `README.md:44`: opis kontraktu.
- Martwe fixtures z regułą 00:00: usunąć lub oznaczyć, żeby nikt ich nie podpiął.

### Luki w testach

Brak pokrycia e2e dla: widoczności per rola, granicy 06:00, Warszawy vs Lizbony, anulowanych, rezerwacji nachodzących, filtrów API, sali nieaktywnej, wywołania bez nagłówka, braku pola w `availability`. `AGENTS.md:6` zabrania zmian domenowych w e2e — pokrycie powinno być w testach NUnit rezerwo-app.

## rezerwo-reports

### Zależności

| Plik | Symbol | Zależność / skutek | Typ |
|---|---|---|---|
| `definicje.md:3,5-11` | definicja tygodnia | Poniedziałek 00:00; „inne systemy mają dawać te same wyniki” — API świadomie łamie. | U |
| `definicje.md:21-23` | nazwa pola | Wymaga `bookings_in_week`; decyzja: API zostaje przy `weekly_booking_count`. | U |
| `raport_tygodniowy.py:20-25` | `_week_bounds` | `time.min` (00:00), przedział `[start, end)` jak w planie. | U |
| `raport_tygodniowy.py:59-65` | `rows_for_report` | Tydzień z lokalnej daty `now`, bez przesunięcia 6 h. | U |
| `raport_tygodniowy.py:53,48` | filtr statusu, aktywne sale | `confirmed`, `is_active = 1` — zgodne z planem. | U |
| `raport_tygodniowy.py:12-17` | `_utc` | Akceptuje `T…Z` i spację; API porównuje tekst. | U |
| `sql/manager_digest.sql`, `sql/room_history.sql` | `room_occupancy_day` | Tabela nie istnieje w migracjach; ziarno dobowe — 06:00 niewyrażalne; brak filtra statusu. | U |
| `sql/office_utilization.sql` | `booking_fact` | Tabela spoza schematu, składnia PostgreSQL (narusza `AGENTS.md:3`). | U |
| `sql/data_freshness.sql`, `exports/rolling_activity.py`, `exports/finance_partition.py` | okresy kroczące / od epoki | Inne definicje okresu; bez wpływu na licznik. | U |

### Rozbieżności przy niezmienionych raportach

| Rozbieżność | Kiedy | Skala | Typ |
|---|---|---|---|
| Inny bieżący tydzień | pon. 00:00–05:59 lokalnie; WAW zima niedz. 23:00Z–pon. 05:00Z, LIS zima pon. 00:00Z–06:00Z | cała suma tygodnia, ~3,6% czasu na biuro | U |
| Nazwa pola | zawsze | `bookings_in_week` / `weekly_booking_count` / `confirmed_bookings` (SQL) | U |
| `null` vs liczba | pracownik, brak nagłówka | widoczność, nie metryka | U |
| Przypisanie rezerwacji | rezerwacje z pon. 00:00–05:59 | ±k; k = 0, jeśli wszystkie są w 08–20 | P |
| Przykład | 2026-12-13T23:30Z, sala Wisła (`test_raport.py:45-54`) | raport 2, API 1 | U (wyliczone) |

### Luki w testach

- Testy kodujące 00:00, które padną przy ujednoliceniu na 06:00: `tests/test_raport.py:54`, `:70`, `:75`.
- Brak: Lizbony, granicy 05:59/06:00, jesiennej zmiany czasu, formatu czasu ze spacją (format aplikacji), rezerwacji nachodzącej, CLI (`--tydzien`, `--json`), plików `sql/` i `rolling_activity.py`, testu kontraktu API ↔ raport.

## Najważniejsze ryzyka (łącznie)

1. **500 na `GET /rooms`** przez niekwalifikowane kolumny po `JOIN offices` — poprawić krok 3.2 planu. (U, W)
2. **Znikające sale** przy INNER JOIN i wyłączonych FK — decyzja LEFT/INNER. (U, W)
3. **Brak testu kontraktu `GET /rooms` w rezerwo-app** przy świadomie czerwonym e2e — dodać test kluczy. (U)
4. **Tygodnie ze zmianą czasu** nietestowane — błąd „+7 dni w UTC” przejdzie. (U)
5. **Kolejność warunków uprawnień** (admin z `office_id=1`). (U)
6. **API ≠ raport** w poniedziałek 00:00–05:59 i w nazwie pola — świadome, ale REZ-100 zapowiada zgodność. (U)
7. **Ukryty błąd e2e** (projekt `api` opcjonalny, brak CI w e2e). (U)

## Decyzje do podjęcia

1. `INNER JOIN` czy `LEFT JOIN` z `null` dla sali bez biura?
2. Dodać do planu test kontraktu kluczy `GET /rooms` w rezerwo-app i testy tygodni ze zmianą czasu?
3. Dopisać do planu aktualizację `README.md:109`?
