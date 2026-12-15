# REZ-101: Porównanie analiz wpływu — solo vs równolegle

Porównywane pliki:
- **Solo:** `.plans/REZ-101-impact.md` — jeden agent, bez subagentów (plik `impact-solo.md` nie istnieje; to jest analiza solo).
- **Równolegle:** `.plans/impact-parallel.md` — trzech podagentów, po jednym na projekt.

Zastrzeżenie: analizy odpowiadały na różne pytania. Solo — „gdzie zmiana początku tygodnia (00:00 → 06:00) wpłynie na system i testy”. Równolegle — „wpływ planu, miejsca do zmiany, luki w testach”. Część różnic wynika z zakresu pytania, nie z metody.

## Werdykt

Przed implementacją bardziej przydatna jest **analiza równoległa**: znajduje błąd planu, który dałby 500 na `GET /rooms`, oraz konkretne luki testowe do wpisania w plan. Analiza solo jest lepsza w semantyce reguły tygodnia, która jest już rozstrzygnięta decyzją uczestniczki.

## Znalezione przez oba podejścia

1. Rozjazd API ↔ raport w poniedziałek 00:00–06:00 (`raport_tygodniowy.py:20-25`, `definicje.md:3,5-11`).
2. Konflikt nazwy pola: `bookings_in_week` (`definicje.md:21-23`) vs `weekly_booking_count`.
3. Testy raportu kodujące 00:00: `tests/test_raport.py:54` i `:70`; równoległa wymienia też `:75` (marzec, DST).
4. `rezerwo-e2e/tests/api-rooms.spec.ts` padnie przez nowe pole; projekt `api` uruchamia się tylko z `REZERWO_API_URL` (`playwright.config.ts:23-25`).
5. Martwe fixtures e2e z regułą 00:00 (`occupancy-response.ts`, `admin-kpi.json`, `booking-summary.ts`, `dashboard-calendar.ts`).
6. `OccupancyWindow` + `OccupancyWindowTests` (00:00); `occupancyCaption` (00:00 UTC).
7. Godziny pracy 08:00–20:00 (`BookingService.cs:40-44`) → dane graniczne w testach wstawiane SQL-em.
8. `sql/*.sql` w reports korzystają z tabel spoza schematu aplikacji; `office_utilization.sql` w składni PostgreSQL.

## Tylko w analizie równoległej

| Ustalenie | Miejsce | Waga |
|---|---|---|
| `JOIN offices` z niekwalifikowanymi `id`/`name` → „ambiguous column name” → 500 | `RoomsController.cs:21`, `001_init.up.sql:1` | blokuje implementację |
| INNER JOIN ukrywa sale z nieistniejącym biurem; FK wyłączone na połączeniach roboczych | `Db.cs:55-65`, `AdminRoomsController.cs:12-31` | wysoka |
| Kolejność uprawnień: admin ma `office_id=1` | `SqliteExtensions.cs:33` | wysoka |
| Luki testowe: tydzień przez DST (167/169 h), zegar na granicy w teście HTTP, nieprawidłowy `X-User-Id`, manager z cudzym `officeId`, test kluczy `Room` w rezerwo-app | — | średnia |
| `COUNT(*)` jako `long`, wszystkie kolumny `NOT NULL` w INSERT testowym, `IN @roomIds` jako nowy wzorzec | `Db.cs:131-138`, `001_init.up.sql:5` | niska |
| Dokumentacja kontraktu | `README.md:109` | niska |
| Trzecia nazwa pola `confirmed_bookings` | `sql/*.sql` | niska |
| Okna rozjazdu w UTC per biuro i sezon, ~3,6% czasu | — | informacyjna |

## Tylko w analizie solo

| Ustalenie | Miejsce | Waga |
|---|---|---|
| Rzeczywista semantyka `FinanceWeek.Bounds` (lokalne 06:00, `Unspecified`, w pon. 00:00–05:59 już nowy tydzień) — sprawdzona LSP i uruchomieniem | `api/lib/Rezerwo.Finance.Weeks.dll` | wysoka (pułapka) |
| Dzięki godzinom 08–20 różnica to tylko moment przełączenia tygodnia, nie przypisanie rezerwacji (równoległa: przypuszczenie „±k”) | `BookingService.cs:40-44` | średnia |
| Nieużywane helpery jako pułapki: `OccupancyCacheKey`, `BookingExportKey`, `RecurrenceSlot`, `AuditRetention`, `toOfficeDate` | `api/src/...`, `web/packages/date-utils` | średnia |
| Seed przy domyślnym zegarze daje identyczne liczniki przy obu regułach → `HttpSmokeTests` bez zmian | `SqliteExtensions.cs:122-148` | niska |
| Związek `admin-kpi.json` (`RRRR-Pnn`) z `BookingExportKey` | — | przypuszczenie |

## Pominięte przez oba podejścia

- Żadna analiza nie uruchomiła testów (`./check.sh api`, `pytest`, Playwright) — wszystkie skutki dla testów są wyliczone ręcznie.
- Brak sprawdzenia rzeczywistych danych (czy istnieją rezerwacje w pon. 00:00–05:59) — `*.db` wyłączone z odczytu.

## Metoda

| | Solo | Równolegle |
|---|---|---|
| Koszt | niezmierzony (praca w głównym kontekście) | ~192k tokenów, ~3 min (równolegle) |
| Mocne strony | spójność między repo, weryfikacja binarnej biblioteki | głębokość per projekt, błędy implementacyjne planu |
| Słabe strony | węższe pytanie, brak przeglądu planu krok po kroku | zwiadowcy nie widzą kontekstu sąsiednich repo; wynik trzeba scalać ręcznie |
| Niezależność | **niepełna** — autor miał w kontekście wcześniejsze raporty fan-out | prawie pełna — podagent rezerwo-app przez błędny filtr `grep` zobaczył pojedyncze linie wcześniejszych analiz |

## Następny krok

Wpisać do `REZ-101-with-lsp.md` poprawki z analizy równoległej po decyzjach uczestniczki: INNER vs LEFT JOIN, dodatkowe testy (kontrakt kluczy, DST), aktualizacja `README.md:109`.
