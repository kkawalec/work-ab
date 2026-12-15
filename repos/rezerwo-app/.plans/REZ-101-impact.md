# REZ-101: Mapa wpływu zmiany początku tygodnia (00:00 → 06:00)

Wariant: jeden agent, bez subagentów. Kod przeczytany bezpośrednio; kodu nie zmieniano, testów nie uruchamiano.
Podstawa: `.plans/REZ-101-with-lsp.md` (tydzień biura: poniedziałek 06:00 lokalnie włącznie → następny poniedziałek 06:00 wyłącznie; źródło OpenWiki `finance-week`).

Oznaczenia: **U** — ustalenie (sprawdzone w kodzie albo wyliczone z kodu), **P** — przypuszczenie (wymaga potwierdzenia).

## Najważniejsze wnioski

1. **U** — Dziś cały system liczy tydzień od poniedziałku 00:00. Granica 06:00 nie występuje w żadnym z trzech repozytoriów.
2. **U** — Rezerwacje przez API muszą mieścić się w godzinach pracy biura 08:00–20:00 (złota reguła 3, `BookingService.cs:40-44`). Zatem rezerwacja potwierdzona nie zaczyna się w poniedziałek 00:00–05:59. Przypisanie rezerwacji do tygodnia jest więc takie samo przy obu regułach.
3. **U** — Jedyna różnica w wynikach to **moment przełączenia „bieżącego tygodnia”**. W poniedziałek między 00:00 a 06:00 czasu biura licznik API (06:00) pokazuje jeszcze poprzedni tydzień, a raport tygodniowy (00:00) już nowy. Wynik różni się przez 6 godzin co tydzień, osobno dla każdej strefy.
4. **U** — Testy, które dziś przechodzą i padną, jeśli ktoś przestawi istniejące definicje na 06:00:
   - `OccupancyWindowTests` (API),
   - `test_raport.py` — 2 testy (reports).

   Testy, które REZ-101 łamie z innego powodu — nowe pole w kontrakcie, nie zmiana tygodnia:
   - `api-rooms.spec.ts` (e2e).
5. **P** — Rezerwacje sprzed reguły godzin pracy (dane historyczne, import, `tools/DbAdmin`) mogłyby zaczynać się w poniedziałek przed 06:00. Wtedy różnica obejmie też przypisanie rezerwacji, nie tylko moment przełączenia. Nie sprawdzałam danych (`*.db` są wyłączone z odczytu).

## rezerwo-app

| Plik | Symbol | Skutek zmiany na 06:00 | Typ |
|---|---|---|---|
| `api/src/Rezerwo.Api/Rooms/RoomsController.cs:13-44` | `RoomsController.List` | Miejsce nowego licznika; dziś nie zna tygodnia ani strefy (brak `JOIN offices`, brak `TimeProvider`). | U |
| `api/src/Rezerwo.Api/Rooms/OccupancyWindow.cs:5-12` | `OccupancyWindow.ForOffice` | Liczy od poniedziałku 00:00. Użyty w REZ-101 daje złą granicę. Zmieniony na 06:00 łamie swój test. Poza testem nieużywany. | U |
| `api/tests/Rezerwo.Api.Tests/OccupancyWindowTests.cs:10-17` | `Office_local_midnight_rotates_the_bucket` | Przy 06:00 chwile `2026-12-13T22:59:59Z` i `23:00:00Z` leżą w tym samym tygodniu. Obie asercje (`previous.End == current.Start`, `current.Start == 23:00Z`) padną. | U |
| `api/lib/Rezerwo.Finance.Weeks.dll` | `FinanceWeek.Bounds` | Zwraca lokalne 06:00 (`DateTimeKind.Unspecified`), nie UTC. Dla poniedziałku 00:00–05:59 wskazuje już nowy tydzień. Porównanie z `starts_at_utc` bez konwersji przesuwa granicę o offset strefy. | U (LSP i uruchomienie) |
| `api/lib/Rezerwo.Finance.Weeks.dll` | `FinanceWeek.LocalDay`, `FollowingMidnightUtc` | Dzień kalendarzowy i północ. Granicy 06:00 nie wyrażają. `Availability` (`RoomsController.cs:46-75`) nie zmienia się. | U |
| `api/src/Rezerwo.Api/Maintenance/OccupancyCacheKey.cs:7-12` | `OccupancyCacheKey.ForOffice` | Kubełek tygodniowy liczony z daty (od 2025-01-06, poniedziałek) z granicą o północy. Dziś nieużywany. Użyty jako cache licznika rozjedzie się z 06:00 w poniedziałek rano. | U |
| `api/src/Rezerwo.Api/Billing/BookingExportKey.cs:7-11` | `BookingExportKey.Build` | Tydzień ISO z lokalnej daty, granica o północy. Dziś nieużywany. Moduł `Billing` nie zmienia się bez testów (`api/AGENTS.md`). | U |
| `api/src/Rezerwo.Api/Bookings/RecurrenceSlot.cs:5`, `Maintenance/AuditRetention.cs:5` | `NextWeeklyOccurrence`, `CanDelete` | Operują na „+7 dni”, a nie na tygodniu kalendarzowym. Zmiana ich nie dotyczy. | U |
| `api/src/Rezerwo.Api/Infrastructure/SqliteExtensions.cs:122-148` | `SeedAsync` (nadchodzące) | Rezerwacje o 09–15 UTC od dnia następnego po zegarze. Przy domyślnym zegarze testów (wtorek `2026-12-01T09:00Z`) liczniki są identyczne przy obu regułach. `HttpSmokeTests` bez zmian. | U |
| `api/src/Rezerwo.Api/Bookings/BookingService.cs:40-44` | `Create` (godziny pracy) | Blokuje rezerwacje przed 08:00. Testy granicy 06:00 muszą wstawiać wiersze SQL-em. | U |
| `web/apps/admin/components/occupancy-caption.ts:7-13` | `occupancyCaption` | Podpis „pon–niedz” liczony po dacie w UTC. Dziś nieużywany. Przy pokazaniu licznika w panelu (osobne zadanie) podpis nie odda granicy 06:00 i w poniedziałek rano pokaże nowy tydzień. | U (nieużywany) / P (skutek w UI) |
| `web/packages/date-utils/src/index.ts:12-14` | `toOfficeDate` | Zwraca tylko datę w strefie biura. Do wyznaczenia tygodnia 06:00 wymaga przesunięcia o 6 h. Test `date-utils.test.ts:8` bez zmian. | U |
| `web/packages/api-client/src/index.ts:48-52` | `ApiRoom`, `mapRoom` | Nadmiarowe pola są ignorowane, więc zmiana tygodnia nie ma tu skutku. | U |

## rezerwo-e2e

Żaden plik z `tests/fixtures/` ani `tests/support/` nie jest importowany przez testy (jedyny import: `@playwright/test`). **U**

| Plik | Symbol | Skutek zmiany na 06:00 | Typ |
|---|---|---|---|
| `tests/api-rooms.spec.ts:13-22` | test „GET /rooms zwraca uzgodniony zestaw pól sali” | Granica tygodnia nie ma tu skutku. Test padnie przez nowe pole `weekly_booking_count`. Uruchamia się tylko z `REZERWO_API_URL` (`playwright.config.ts:23-25`). Decyzja: e2e poza REZ-101. | U |
| `tests/admin-rooms.spec.ts`, `tests/booking.spec.ts` | testy UI | Działają na danych przykładowych i nie zależą od tygodnia. Bez wpływu. | U |
| `tests/fixtures/occupancy-response.ts:1-10` | `occupancyResponse` | Zakłada granicę o północy: `bookings_in_week: 1` dla rezerwacji 22:59:59Z i 23:00Z (13.12). Przy 06:00 obie należą do tygodnia 7–14.12, więc wynik to 2. Nieużywany, więc żaden test dziś nie padnie. | U |
| `tests/support/booking-summary.ts:1-6` | `ledgerBucket` | Poniedziałek z samej daty, bez godziny. Dzień „poniedziałek” trafia do nowego tygodnia także przed 06:00. Nieużywany. | U |
| `tests/fixtures/admin-kpi.json:7` | `nextGroupAt` | `2027-01-04T00:00:00+01:00`: nowy okres o północy. Przy 06:00 byłoby `06:00:00+01:00`. Nieużywany. | U |
| `tests/fixtures/admin-kpi.json:4-6` | `summaryGroups`, `nextGroup` | Format `RRRR-Pnn` przypomina klucz z `BookingExportKey` (tydzień ISO). | P |
| `tests/fixtures/dashboard-calendar.ts:3-4` | `dashboardCalendar` | `firstDayOfWeek: 1` zgodne; `endDateInclusive: true` opisuje dni, nie godziny. Nieużywany. | U |
| `tests/fixtures/finance-csv.ts` | `financeCsv` | Wiersze oznaczone datą poniedziałku, bez godziny. Nieużywany. | U |
| `tests/fixtures/recurring-booking.ts` | `weeklySeries` | Seria środowa. Zmiana jej nie dotyczy. | U |

## rezerwo-reports

| Plik | Symbol | Skutek zmiany na 06:00 | Typ |
|---|---|---|---|
| `definicje.md:3,5-11` | definicja „Week”, „Bookings in a week” | Tydzień od poniedziałku 00:00, a „inne systemy mają dawać te same wyniki”. API z granicą 06:00 łamie tę zasadę w poniedziałek 00:00–06:00. | U |
| `definicje.md:21-23` | „Field name in other systems” | Wymaga nazwy `bookings_in_week` w API. Plan używa `weekly_booking_count`. Konflikt niezależny od godziny; decyzja: zostaje `weekly_booking_count`. | U |
| `raport_tygodniowy.py:20-25` | `_week_bounds` | `time.min` (00:00). Bez zmiany raport i API różnią się w poniedziałek 00:00–06:00. Ze zmianą trzeba przesunąć wyznaczanie dnia o 6 h i zmienić testy. | U |
| `raport_tygodniowy.py:59-65` | `rows_for_report` | Bieżący tydzień to `now` → data lokalna → `_week_bounds`. W poniedziałek o 00:30 raport pokazuje nowy tydzień, a API stary. | U |
| `raport_tygodniowy.py:63` | `rows_for_report` (`--tydzien`) | Z jawnym dniem wynik się nie zmienia, bo rezerwacje są w 08–20. | P (zależy od danych, zob. wniosek 5) |
| `tests/test_raport.py:43-54` | `test_report_shows_new_week_at_0030_on_monday_office_time` | Przy 06:00 o 00:30 w poniedziałek trwa jeszcze tydzień 7–14.12, więc wynik to 1. Asercja `== 2` (wiersz 54) padnie. | U |
| `tests/test_raport.py:65-75` | `test_boundary_and_dst_week_end_are_local_boundaries` | Niedziela 23:59:59 i poniedziałek 00:00 trafiają do jednego tygodnia (dla grudnia i marca z DST). Wynik to 2 zamiast 1, więc test padnie w wierszu 70. | U |
| `tests/test_raport.py:57-62` | `test_report_uses_starts_not_created_at` | Rezerwacja 14.12 o 10:00 lokalnie należy do tygodnia 14.12 przy obu regułach. Przejdzie, jeśli `--tydzien` dalej oznacza „tydzień zawierający ten dzień w ciągu dnia”. | P |
| `tests/test_raport.py:36-40`, `:78-98` | anulowane, brak sal, JSON | Rezerwacje w środku tygodnia. Bez wpływu. | U |
| `sql/manager_digest.sql`, `sql/room_history.sql` | `cutoff`, `strftime('%Y-P%W')` | Dzienna rozdzielczość (`booking_day_local`). Granicy 06:00 nie da się wyrazić bez zmiany źródła. Tabela `room_occupancy_day` nie istnieje w migracjach aplikacji. | U (tabela) / P (czy pliki są używane) |
| `sql/office_utilization.sql:3` | `date_trunc('week', …)` | Tydzień ISO od 00:00, składnia PostgreSQL, tabela `booking_fact` spoza schematu SQLite. | U (tabela) / P (czy używany) |
| `sql/data_freshness.sql`, `exports/rolling_activity.py` | `seen_last_week`, `last_week_activity` | Kroczące 7 dni, nie tydzień kalendarzowy. Bez wpływu. | U |
| `exports/finance_partition.py:7-9` + `tests/test_export_contract.py` | `partition_key` | Okresy 7-dniowe z daty od 2025-01-06. Bez godziny, więc bez wpływu. Test bez zmian. | U |

## Przypuszczenia do potwierdzenia

1. Czy w bazie są potwierdzone rezerwacje zaczynające się w poniedziałek 00:00–05:59 czasu biura, np. dane historyczne lub z `tools/DbAdmin`? Od tego zależy, czy różnica API–raport dotyczy też przypisania rezerwacji.
2. Czy pliki `sql/*.sql` w reports i fixtures e2e są gdzieś używane poza tymi repozytoriami? W repozytoriach nie ma żadnego odwołania.
3. Czy `admin-kpi.json` (`RRRR-Pnn`) odpowiada kluczom z `BookingExportKey`?
4. Jak ma działać `--tydzien` w raporcie po ewentualnym przejściu na 06:00 (dzień → tydzień zawierający południe tego dnia?).

## Decyzje potrzebne przed implementacją

- ~~Nazwa pola~~ — rozstrzygnięte 2026-12-15: `weekly_booking_count` (zob. `REZ-101-clarifications.md`).
- Rozbieżność z raportem w poniedziałek 00:00–06:00: akceptujemy w REZ-101 (stan obecny w `REZ-101-clarifications.md`)?
