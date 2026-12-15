# REZ-101: Tygodniowa liczba rezerwacji sal (plan zweryfikowany z kodem i LSP)

Status: plan sprawdzony z kodem aplikacji; `FinanceWeek` sprawdzony przez LSP (`csharp-definition` w kontenerze `dotnet`, zdekompilowany `Rezerwo.Finance.Weeks.FinanceWeek`). Wersja wyjściowa: `.plans/REZ-101.md` (bez zmian). Wersja do porównania: `.plans/REZ-101-without-lsp.md`.

Zwracaj `weekly_booking_count` jako liczbę całkowitą dla każdej sali z `GET /rooms`.
Rozszerz typ `Room` (`api/src/Rezerwo.Api/Rooms/RoomModels.cs`). W kodzie używa go tylko `RoomsController.List`. `AdminRoomsController` zwraca `Ok(new { id })` albo `NoContent()`, więc zmiana `Room` nie dotyka innych tras.
Lista obejmuje tylko aktywne sale (`is_active=1`). Sala bez pasujących rezerwacji ma licznik 0.
Zachowaj filtr `officeId` (SQL) i filtr `equipment` (`StringComparer.OrdinalIgnoreCase`, po stronie aplikacji).
Nie zmieniaj tras administracyjnych, `GET /rooms/{id}/availability` ani `OccupancyWindow`.
Interfejs użytkownika, wykresy i eksporty są poza zakresem.

## Reguła tygodnia

- Tydzień zaczyna się w poniedziałek o 06:00 czasu lokalnego biura (włącznie).
- Kończy się w następny poniedziałek o 06:00 czasu lokalnego (wyłącznie).
- Każde biuro używa własnej strefy (`offices.time_zone`; dane startowe: `Europe/Warsaw`, `Europe/Lisbon`).
- Liczą się rezerwacje `status='confirmed'` z `starts_at_utc` w przedziale `[start, end)`.

Źródło: OpenWiki `workshop`, strona `openwiki/week-policy.md`, sekcja `finance-week`.

Sprzeczność: `rezerwo-reports` (`definicje.md`, `raport_tygodniowy.py`) i `OccupancyWindow` liczą tydzień od poniedziałku 00:00. Szczegóły są w `.plans/REZ-101.md`. Ten plan stosuje 06:00, ale decyzja czeka na potwierdzenie uczestnika.

## Weryfikacja kroków z planu wyjściowego

| Krok | Ocena | Uzasadnienie z kodu |
|---|---|---|
| 1. `TimeProvider` | OK | `Program.cs:10` rejestruje `TimeProvider.System`. `ApiFactory` podmienia go na `FakeTimeProvider` (`Clock`). Kontroler ma dziś tylko `Db`, więc trzeba dodać parametr konstruktora. |
| 2. `FinanceWeek.LocalDay(now, zone)` zwraca chwilę UTC typu `DateTime` | **Błędne (potwierdzone LSP)** | Sygnatura: `public static DateOnly LocalDay(DateTimeOffset instant, TimeZoneInfo zone)`. Metoda zwraca dzień lokalny (`DateOnly`) bez godziny i strefy, więc nie da się od niej liczyć granic UTC. Pozostałe metody klasy: `DateTimeOffset FollowingMidnightUtc(DateOnly day, TimeZoneInfo zone)` (granica o północy, nie o 06:00) oraz `Bounds(DateOnly date, TimeZoneInfo zone)`. |
| 3. „Użyj granic bez dodatkowego przeliczania strefy” | **Błędne** | `LocalDay` zwraca `DateOnly`. Granica tygodnia wyliczona z tego dnia jest czasem lokalnym, więc porównanie z `starts_at_utc` bez konwersji przesunie granice o offset strefy: 1 h w Warszawie zimą, 2 h latem. |
| „Pobierz strefę przez projekcję `RoomRow`” | Wymaga zmiany SQL | `RoomRow` nie ma `time_zone`, a zapytanie czyta tylko z `rooms`. Trzeba dodać `JOIN offices`. |
| 4. Zliczanie po `starts_at_utc` | OK, z zastrzeżeniem | Kolumna ma typ `TEXT`. Cały kod (seed, `BookingService`, `Availability`) przekazuje do Dappera `DateTime` w UTC (`.UtcDateTime`). Granice przekazuj tak samo. Nie przekazuj `DateTimeOffset` ani własnego stringa, bo porównanie tekstowe może wtedy dać błędny wynik na granicy (niezweryfikowane: dokładny format zapisu w Microsoft.Data.Sqlite). |
| 5. Licznik 0 | OK | Licznik liczony osobno, domyślnie 0 dla sal bez wpisu. |
| 6. Mapowanie na `Room` w `List` | OK | Jedyne miejsce tworzenia `Room`. |

## Kroki implementacji (poprawione)

1. Dodaj `TimeProvider time` do konstruktora `RoomsController(Db db, TimeProvider time)`.
2. Rozszerz zapytanie `List` o `JOIN offices o ON o.id=r.office_id` i dodaj `time_zone` do `RoomRow`.
3. **Nie używaj `FinanceWeek`.** Granice wyznacz przez `TimeZoneInfo`, podobnie jak `OccupancyWindow`, ale z przesunięciem o 6 h:
   - `local = TimeZoneInfo.ConvertTime(now, zone)`,
   - `day = local.AddHours(-6).Date` (poniedziałek 05:59 trafia do poprzedniego tygodnia),
   - `monday = day.AddDays(-((7 + (int)day.DayOfWeek - (int)DayOfWeek.Monday) % 7))`,
   - `start = TimeZoneInfo.ConvertTimeToUtc(monday.AddHours(6), zone)`, `end = TimeZoneInfo.ConvertTimeToUtc(monday.AddDays(7).AddHours(6), zone)`.
   W strefach Warszawy i Lizbony godzina 06:00 nie wypada w zmianie czasu, więc nie powstaje chwila nieistniejąca ani niejednoznaczna. Wyznaczaj granice raz na każdą strefę z wyniku zapytania.
   `FinanceWeek` nie pasuje do reguły: `LocalDay` zwraca `DateOnly`, a `FollowingMidnightUtc` liczy granicę od północy, nie od 06:00.
4. Zlicz rezerwacje jednym zapytaniem z grupowaniem po sali, z granicami biura każdej sali, np. `LEFT JOIN`, albo osobnym zapytaniem na biuro. Warunek: `status='confirmed' AND starts_at_utc >= @start AND starts_at_utc < @end`, z `@start` i `@end` jako `DateTime` UTC.
5. Zmapuj wynik na `Room(..., weekly_booking_count)` z wartością domyślną 0.
6. Dodaj pole `int weekly_booking_count` na końcu rekordu `Room`.
7. Uruchom `./check.sh api`.

## Kryteria akceptacji (poprawione)

- Nowy plik `api/tests/Rezerwo.Api.Tests/WeeklyRoomCountTests.cs`, każda klasa testowa z własnym `ApiFactory` (osobny plik SQLite).
- **Kolejność w teście:** seed uruchamia się przy starcie hosta (`Program.cs:34`) i bierze czas z `Clock`. Na podstawie zegara tworzy 56 rezerwacji z poprzedniego miesiąca, 4 dla nieaktywnej sali 6 i 20 nadchodzących od `now + 1 dzień`.
  - Wariant zalecany: najpierw `CreateClient()` (seed przy domyślnym `2026-12-01T09:00Z`), potem `Clock.AdjustTime(2026-11-25T12:00Z)`. Rezerwacje z seeda wypadają wtedy poza tygodniem 23–30.11: historyczne 1–14.11, sala 6 17–20.11, nadchodzące od 2.12. Testowe rezerwacje wstawiaj bezpośrednio do SQLite albo przez API.
  - Jeśli zegar zostanie ustawiony przed `CreateClient()`, nadchodzące rezerwacje z seeda (26–30.11) wpadną do tygodnia i zmienią liczniki sal 1–5.
- Granice dla zegara `2026-11-25T12:00Z` (bez czasu letniego):
  - Warszawa: `2026-11-23T05:00Z` – `2026-11-30T05:00Z`,
  - Lizbona: `2026-11-23T06:00Z` – `2026-11-30T06:00Z`.
- Rezerwacja potwierdzona dokładnie na `start` jest liczona, a dokładnie na `end` nie.
- Rezerwacja o 05:59 czasu lokalnego w poniedziałek rozpoczynający tydzień nie jest liczona.
- Rezerwacja zaczęta przed `start` i trwająca w tygodniu nie jest liczona.
- Rezerwacja `cancelled` nie jest liczona.
- Ta sama chwila UTC, np. `2026-11-23T05:30Z`, liczy się w Warszawie (06:30 lokalnie), a w Lizbonie nie (05:30 lokalnie).
- Sala bez pasujących rezerwacji ma `weekly_booking_count = 0`.
- `?officeId=2` zwraca tylko sale 7–9 z poprawnymi licznikami. `?equipment=TABLICA` zwraca sale z tablicą niezależnie od wielkości liter.
- Asercje na `JsonElement` (jak w `HttpSmokeTests`): dokładne `id` sal i ich liczniki.
- Inne trasy bez nowego pola, w szczególności `GET /rooms/{id}/availability` i odpowiedzi administracyjne.

## Otwarte kwestie

1. Granica 06:00 (OpenWiki) czy 00:00 (raporty, `OccupancyWindow`): czeka na decyzję uczestnika.
2. REZ-100, reguła 9: liczniki ma widzieć tylko office manager biura i administrator, także przez API. `GET /rooms` nie sprawdza dziś ról. REZ-101 tego nie wymaga. Do potwierdzenia, czy pole ma być widoczne dla wszystkich.
3. `FinanceWeek.Bounds(DateOnly date, TimeZoneInfo zone)`: LSP pokazał tylko nazwę i parametry, bez typu zwracanego i treści. Metoda nie ma użyć w kodzie, więc nie da się przejść do jej definicji. Nie używaj jej, dopóki ktoś nie potwierdzi, co liczy.
