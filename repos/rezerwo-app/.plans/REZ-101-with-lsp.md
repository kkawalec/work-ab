# REZ-101: Tygodniowa liczba rezerwacji sal — plan zweryfikowany z kodem (z LSP)

Status: plan poprawiony po weryfikacji `.plans/REZ-101.md` i `.plans/REZ-101-changes.md` z kodem.
Symbole C# sprawdzone przez `csharp-definition` (Docker, `../../compose.yml`, usługa `dotnet`).
Zachowanie `Rezerwo.Finance.Weeks.dll` sprawdzone dodatkowo przez refleksję i wywołanie w `dotnet fsi` w kontenerze, bo `Bounds` nie ma użycia w kodzie, więc LSP nie zwraca jego sygnatury.
Decyzje uczestniczki: `.plans/REZ-101-clarifications.md` (granica tygodnia 06:00, widoczność licznika).

## Wyniki weryfikacji

| # | Twierdzenie w planie | Stan w kodzie | Ocena |
|---|---|---|---|
| 1 | `FinanceWeek.LocalDay(now, zone)` zwraca chwilę UTC typu `DateTime` | LSP: `public static DateOnly LocalDay(DateTimeOffset instant, TimeZoneInfo zone)`. Zwraca lokalną datę kalendarzową (bez przesunięcia o 06:00): Warszawa `2026-11-23T04:59Z` (05:59 lokalnie) → `2026-11-23`. | **Błąd.** Krok 2 planu i opis w `REZ-101-changes.md` są nie do zrealizowania. |
| 2 | `FollowingMidnightUtc` | LSP: `public static DateTimeOffset FollowingMidnightUtc(DateOnly day, TimeZoneInfo zone)`, liczy północ następnego dnia lokalnego. Używane tylko w `RoomsController.Availability` (`RoomsController.cs:61-62`). | Nie dotyczy tygodnia. Nie używać, nie zmieniać. |
| 3 | (brak w planie) `FinanceWeek.Bounds` | Refleksja: `ValueTuple<DateTime, DateTime> Bounds(DateOnly, TimeZoneInfo)`. Wynik to **lokalny czas ścienny** poniedziałku 06:00 i następnego poniedziałku 06:00, `DateTimeKind.Unspecified` — identyczny dla Warszawy i Lizbony (`2026-11-23 06:00`, `2026-11-30 06:00`). Dla daty poniedziałkowej zwraca tydzień zaczynający się tego dnia, także gdy chwila wypada między 00:00 a 05:59. | Pułapka: porównanie z `starts_at_utc` bez konwersji daje przesunięcie o offset strefy; `Bounds(LocalDay(now))` w poniedziałek 00:00–05:59 wskazuje następny tydzień. **Nie używać** (zgodnie z decyzją w clarifications). |
| 4 | Pobierz czas z `TimeProvider` | `Program.cs:10` rejestruje `TimeProvider.System`; `ApiFactory.cs:26-27` podmienia go na `FakeTimeProvider Clock`. `RoomsController` (`RoomsController.cs:11`) ma dziś tylko `Db`. | OK — trzeba dodać `TimeProvider` do konstruktora podstawowego. |
| 5 | Strefa biura przez projekcję `RoomRow` | `RoomRow` to `file sealed record` (`RoomsController.cs:78-86`) bez strefy; strefa jest w `offices.time_zone` (`001_init.up.sql:1`). | OK — wymaga `JOIN offices` i pola `time_zone` w `RoomRow`. |
| 6 | Dodać pole do `Room`, inne trasy bez zmian | `Room` (`RoomModels.cs:3-11`) jest konstruowany tylko w `RoomsController.List` (`RoomsController.cs:35`). `AdminRoomsController` i `Availability` go nie zwracają. | OK. |
| 7 | Filtry `officeId` i `equipment` | `officeId` w SQL (`RoomsController.cs:22`), `equipment` w pamięci z `StringComparer.OrdinalIgnoreCase` (`:31-34`), tylko `is_active=1`. | OK — zachować bez zmian. |
| 8 | Pole jako liczba całkowita | Decyzja w clarifications: licznik widzi tylko office manager biura sali i administrator, reszta dostaje `null`. | **Zmiana:** typ `int?`, nie `int`. |
| 9 | `Clock.AdjustTime` na chwilę wcześniejszą niż domyślna | LSP: `FakeTimeProvider` ma `SetUtcNow`, `Advance`, `AdjustTime(DateTimeOffset)`. Seed (`SqliteExtensions.cs:13`, `:68-148`) używa zegara **w chwili startu hosta** i dodaje rezerwacje względem niego. | OK, ale kolejność ma znaczenie (zob. testy). |
| 10 | Tylko `GET /rooms` zwraca nowe pole; brak wpływu poza API | `../rezerwo-e2e/tests/api-rooms.spec.ts:14-22` sprawdza **dokładny** zestaw kluczy sali. `web/packages/api-client/src/index.ts:48-52` ignoruje nadmiarowe pola. | **Brak w planie.** Test e2e przestanie przechodzić. Decyzja uczestniczki: e2e nie zmieniamy w REZ-101 (zob. „Ryzyka”). |
| 11 | Format czasu w zapytaniu | `starts_at_utc` to `TEXT`; seed i `BookingService` zapisują przez parametr `DateTime` UTC (`SqliteExtensions.cs:163-181`, `BookingService.cs:73-74`), a `Availability` tak samo filtruje. Handler `DateTimeOffset` w `Db.cs:125-128` też zamienia na `UtcDateTime`. | Granice przekazywać jako `DateTime` z `Kind=Utc` — wtedy porównanie tekstowe jest spójne z zapisem. Nie formatować ręcznie do ISO z `T`/`Z`. |
| 12 | Wartości graniczne w przykładzie | Sprawdzone uruchomieniem: Warszawa `2026-11-23T05:00Z`–`2026-11-30T05:00Z`, Lizbona `2026-11-23T06:00Z`–`2026-11-30T06:00Z`. Strefy w seedzie: `Europe/Warsaw` (biuro 1), `Europe/Lisbon` (biuro 2) — `SqliteExtensions.cs:19-21`. | OK. |
| 13 | `OccupancyWindow` | `OccupancyWindow.ForOffice` liczy od poniedziałku 00:00 lokalnie (`OccupancyWindow.cs:5-12`, test `OccupancyWindowTests`). | OK — nie używać, nie zmieniać (rozbieżność z raportami świadomie poza zakresem). |

## Zakres

- `GET /rooms` zwraca dla każdej aktywnej sali pole `weekly_booking_count` (`int?`).
- Wartość liczbowa (w tym `0`) tylko dla: administratora (`role=admin`) oraz office managera (`role=office_manager`), gdy `office_id` z claimu równa się `office_id` sali. Pozostali, także wywołanie bez `X-User-Id`: `null`. Pole zawsze obecne w JSON.
- `GET /rooms` nadal dostępne bez uwierzytelnienia (brak `[Authorize]` — bez zmian).
- Nie zmieniać: `Availability`, `AdminRoomsController`, `OccupancyWindow`, `Rezerwo.Finance.Weeks.dll`, `rezerwo-reports`, uwierzytelniania (`X-User-Id`).
- Poza zakresem: UI, wykresy, eksport, inne tygodnie.

## Reguła tygodnia (bez zmian merytorycznych)

Tydzień biura: od poniedziałku 06:00 czasu lokalnego (włącznie) do następnego poniedziałku 06:00 (wyłącznie), w strefie biura sali. Liczymy rezerwacje `status='confirmed'`, których `starts_at_utc` mieści się w `[start, end)`. Źródło: OpenWiki `workshop`, `openwiki/week-policy.md`, sekcja `finance-week`.

Wyliczenie — wyłącznie przez `TimeZoneInfo`:

```csharp
var local = TimeZoneInfo.ConvertTime(now, zone).DateTime;     // Kind=Unspecified
var shifted = local.AddHours(-6);                              // poniedziałek 00:00–05:59 -> poprzedni tydzień
var sinceMonday = ((int)shifted.DayOfWeek + 6) % 7;
var startLocal = shifted.Date.AddDays(-sinceMonday).AddHours(6);
var startUtc = TimeZoneInfo.ConvertTimeToUtc(startLocal, zone);
var endUtc = TimeZoneInfo.ConvertTimeToUtc(startLocal.AddDays(7), zone);
```

Zmiana czasu w UE następuje w niedzielę ok. 01:00 UTC, więc poniedziałek 06:00 lokalnie nigdy nie jest godziną nieistniejącą ani niejednoznaczną.

## Kroki implementacji

1. **Nowy plik** `api/src/Rezerwo.Api/Rooms/WeeklyBookingWindow.cs`: `public static class WeeklyBookingWindow` z metodą `(DateTime StartUtc, DateTime EndUtc) ForOffice(DateTimeOffset now, TimeZoneInfo zone)` według wzoru wyżej. Osobna klasa zamiast rozszerzania `OccupancyWindow`, bo ta ma inną regułę (00:00) i zostaje bez zmian.
2. **`RoomModels.cs`**: dodać na końcu `Room` parametr `int? weekly_booking_count`. Domyślna polityka nazw JSON (camelCase) nie zmienia `weekly_booking_count`, a `null` jest serializowany.
3. **`RoomsController.cs`**:
   1. Konstruktor: `RoomsController(Db db, TimeProvider time)`.
   2. Zapytanie listy: `JOIN offices o ON o.id=r.office_id`, dodać `o.time_zone` do `SELECT` i `time_zone` do `RoomRow`. Warunki `officeId`, `is_active=1` i filtr `equipment` bez zmian.
   3. Ustalić uprawnienie: `User.IsInRole("admin")` albo `User.IsInRole("office_manager")` + `int.TryParse(User.FindFirst("office_id")?.Value, ...)` (claimy z `DevAuthenticationHandler.cs:36-39`; ten sam wzorzec w `AdminRoomsController.cs:66`). Zbiór biur, dla których liczymy: admin → wszystkie z wyniku; manager → tylko własne; inni → żadne (bez zapytania o rezerwacje).
   4. `var now = time.GetUtcNow();` — raz na żądanie. Dla każdego biura z wyniku (po filtrach) i z prawem do licznika: `WeeklyBookingWindow.ForOffice(now, TimeZoneInfo.FindSystemTimeZoneById(time_zone))`, potem jedno zapytanie:
      `SELECT room_id, COUNT(*) FROM bookings WHERE status='confirmed' AND starts_at_utc >= @start AND starts_at_utc < @end AND room_id IN @roomIds GROUP BY room_id`
      z `@start`/`@end` jako `DateTime` UTC (pkt 11 weryfikacji).
   5. Mapowanie: dla sali z prawem do licznika `counts.GetValueOrDefault(id, 0)`, w przeciwnym razie `null`.

## Testy

**Nowy** `api/tests/Rezerwo.Api.Tests/WeeklyRoomCountTests.cs` (NUnit, wzorzec z `HttpSmokeTests.cs`: `ApiFactory`, `JsonElement`, bez nowego typu odpowiedzi C#).

Przygotowanie danych — kolejność jest istotna:

1. `using var app = new ApiFactory(); using var client = app.CreateClient();` — host startuje i seeduje przy domyślnym zegarze `2026-12-01T09:00:00Z`. Seed tworzy wtedy rezerwacje 1–14 listopada, 17–20 listopada (nieaktywna sala 6) i 2–6 grudnia, czyli **żadnej** w tygodniu 23–30 listopada.
2. Dopiero potem `app.Clock.AdjustTime(DateTimeOffset.Parse("2026-11-25T12:00:00Z"))`. `AdjustTime` pozwala cofnąć zegar. Ustawienie zegara przed `CreateClient` przesunęłoby seed na 26–30 listopada i zanieczyściło liczniki.
3. Rezerwacje testowe wstawiać bezpośrednio przez `app.Services.GetRequiredService<Db>().Open()` i `INSERT INTO bookings(...)` z parametrami `DateTime` UTC (jak `SqliteExtensions.InsertBooking`). Przez `POST /bookings` się nie da: rezerwacje o 05:59/06:00 łamią regułę godzin pracy biura 08:00–20:00 (złota reguła 3), a rezerwacje w przeszłości — regułę 2.

Dane (sale z seeda: Warszawa 1–5, Lizbona 7–9; użytkownicy: 1 pracownik WAW, 7 manager WAW, 8 manager LIS, 9 admin):

| Sala | `starts_at_utc` | Status | Liczyć? | Po co |
|---|---|---|---|---|
| 1 (WAW) | `2026-11-23T04:59:00Z` (pon. 05:59 lokalnie) | confirmed | nie | 05:59 należy do poprzedniego tygodnia |
| 1 (WAW) | `2026-11-23T05:00:00Z` (pon. 06:00) | confirmed | tak | początek włącznie |
| 1 (WAW) | `2026-11-30T05:00:00Z` (nast. pon. 06:00) | confirmed | nie | koniec wyłącznie |
| 1 (WAW) | `2026-11-23T03:00Z`–`2026-11-23T07:00Z` | confirmed | nie | tylko nachodzi na tydzień |
| 2 (WAW) | `2026-11-25T10:00:00Z` | cancelled | nie | anulowane pomijane |
| 7 (LIS) | `2026-11-23T05:30:00Z` (pon. 05:30 lokalnie, w WAW byłoby już w tygodniu) | confirmed | nie | osobna strefa Lizbony |
| 7 (LIS) | `2026-11-23T06:00:00Z` | confirmed | tak | początek Lizbony |
| 7 (LIS) | `2026-11-30T05:30:00Z` (pon. 05:30 lokalnie) | confirmed | tak | w WAW byłoby już po końcu |

Oczekiwane (admin, `X-User-Id: 9`): sala 1 → 1, sala 7 → 2, sale 2, 3, 4, 5, 8, 9 → 0; sala 6 (nieaktywna) nieobecna. Sprawdzać dokładne `id` i liczniki.

Przypadki testowe:

- Admin: pełna lista jak wyżej.
- Manager WAW (`7`): sale WAW z licznikami, sale LIS z `null`.
- Manager LIS (`8`): odwrotnie.
- Pracownik (`1`) i brak nagłówka `X-User-Id`: wszystkie liczniki `null`, pole obecne, status 200.
- `?officeId=2` (admin): tylko sale 7, 8, 9 z licznikami 2, 0, 0.
- `?equipment=PROJEKTOR` (admin): tylko sale 1 i 7 (bez rozróżniania wielkości liter) z licznikami 1 i 2.
- Inne trasy bez pola: odpowiedź `GET /rooms/{id}/availability` nie zawiera `weekly_booking_count`. `AdminRoomsController` ma tylko `POST` i `PUT` (`AdminRoomsController.cs:12`, `:34`) i nie zwraca `Room`, więc nie wymaga osobnego testu.

**Testy jednostkowe** `WeeklyBookingWindow` (w tym samym pliku lub `WeeklyBookingWindowTests.cs`): Warszawa i Lizbona dla `2026-11-25T12:00Z` (granice z tabeli w pkt 12), poniedziałek 05:59 lokalnie → poprzedni tydzień, poniedziałek 06:00 → nowy tydzień, tydzień ze zmianą czasu (np. `2026-03-30T04:00Z` dla Warszawy: tydzień od `2026-03-30T04:00Z`, bo od 29 marca UTC+2).

Uruchomienie: `./check.sh api`.

## Poprawki po analizie wpływu (2026-12-15, `impact-parallel.md`)

Wiążą przy implementacji; mają pierwszeństwo przed krokami wyżej, jeśli są sprzeczne.

1. **Kolumny w SQL listy muszą być kwalifikowane.** `offices` ma też `id` i `name`, więc po `JOIN` zapytanie `SELECT id,office_id,name,...` kończy się błędem „ambiguous column name” (500). Użyć `r.id, r.office_id, r.name, r.capacity, r.hourly_rate_minor, r.equipment, r.is_active, o.time_zone` oraz `r.office_id=@officeId`, `r.is_active=1`; kolejność zgodna z `RoomRow`.
2. **`LEFT JOIN offices`** (nie INNER). Klucze obce są włączone tylko przy migracji (`Db.cs:65`), a `AdminRoomsController.Create` nie sprawdza istnienia biura — sala bez biura ma zostać na liście jak dotąd. `time_zone` w `RoomRow` jako `string?`; dla takiej sali licznik `null` u każdego.
3. **Uprawnienia: najpierw rola `admin`** (bez porównania biura — admin ma `office_id=1`), potem `office_manager` z `int.TryParse` claimu `office_id` (wzorzec `AdminRoomsController.cs:64-67`). Pracownik, nieuwierzytelniony, nieprawidłowy lub nieznany `X-User-Id` → `null`, status 200, bez zapytania o rezerwacje.
4. **Zliczanie: osobne zapytanie dla każdego biura** z uprawnieniem i salami w wyniku (granice różnią się per strefa). `COUNT(*)` czytać jako `long`.
5. **Dodatkowe testy:**
   - kontrakt kluczy `GET /rooms`: dokładnie `capacity, equipment, hourly_rate_minor, id, is_active, name, office_id, weekly_booking_count`;
   - `ValueKind == Null` dla pracownika (klucz obecny);
   - `X-User-Id: abc` i `X-User-Id: 999` → 200, wszystkie liczniki `null`;
   - manager WAW (`7`) z `?officeId=2` → same `null`;
   - `?officeId=1&equipment=wideokonferencja` (admin) → sale 1, 2, 4 z licznikami;
   - sala nieaktywna (6) z rezerwacją w bieżącym tygodniu nie pojawia się na liście;
   - `WeeklyBookingWindow` dla tygodni przechodzących przez zmianę czasu, Warszawa i Lizbona: 23–30.03.2026 i 19–26.10.2026 (start/koniec w UTC wyliczone z `TimeZoneInfo`, długość 167 h / 169 h);
   - test HTTP z zegarem ustawionym na pon. 05:59:59 i 06:00:00 czasu Warszawy (zmiana bieżącego tygodnia).
6. **Dokumentacja:** w `README.md` (tabela „Main endpoints”, wiersz `GET /rooms`) opisać pole `weekly_booking_count` i regułę `null`.
7. **Nie zmieniać:** `rezerwo-e2e`, `rezerwo-reports`, `web/` (w tym znanej usterki `mapRoom`), `OccupancyWindow`, `Availability`, `Billing`, uwierzytelniania.

## Kryteria akceptacji (poprawione)

- `GET /rooms` zwraca `weekly_booking_count` dla każdej aktywnej sali; liczba dla admina i managera biura sali, `null` dla pozostałych.
- Tydzień: poniedziałek 06:00 lokalnie (włącznie) do następnego poniedziałku 06:00 (wyłącznie), osobno dla strefy każdego biura; czas z `TimeProvider`.
- Liczone tylko `confirmed`, według `starts_at_utc`; rezerwacja zaczęta przed tygodniem jest pomijana, nawet jeśli na niego nachodzi.
- Sala bez pasujących rezerwacji: `0` (dla uprawnionego).
- Filtry `officeId` i `equipment` (bez rozróżniania wielkości liter) działają jak dotąd.
- Inne trasy bez zmian; `OccupancyWindow`, `Availability`, `FinanceWeek` bez zmian.
- Testy HTTP z `ApiFactory.Clock` (`AdjustTime` po starcie hosta) i odizolowaną bazą SQLite; asercje na `JsonElement`.

## Lista zmian w plikach (zastępuje `REZ-101-changes.md`)

| Plik | Zmiana |
|---|---|
| `api/src/Rezerwo.Api/Rooms/WeeklyBookingWindow.cs` | nowy — granice tygodnia 06:00 przez `TimeZoneInfo` |
| `api/src/Rezerwo.Api/Rooms/RoomModels.cs` | `Room` + `int? weekly_booking_count` |
| `api/src/Rezerwo.Api/Rooms/RoomsController.cs` | `TimeProvider` w konstruktorze, `JOIN offices`, `time_zone` w `RoomRow`, uprawnienia, zapytanie zliczające |
| `api/tests/Rezerwo.Api.Tests/WeeklyRoomCountTests.cs` | nowy — testy HTTP i jednostkowe |

## Ryzyka i otwarte kwestie

- **Nazwa pola:** `../rezerwo-reports/definicje.md:21-23` wymaga dla API nazwy `bookings_in_week`. Decyzja uczestniczki (2026-12-15): zostaje `weekly_booking_count`, a rozbieżność z raportem jest świadoma.
- **Znany skutek:** `../rezerwo-e2e/tests/api-rooms.spec.ts:14-22` oczekuje dokładnej listy kluczy sali i po tej zmianie nie przejdzie. Decyzja uczestniczki (2026-12-15): REZ-101 nie zmienia `rezerwo-e2e`. Aktualizacja kontraktu w e2e to osobne zadanie.
- Rozbieżność z `rezerwo-reports` i `OccupancyWindow` (00:00 vs 06:00) — świadomie poza zakresem, ale REZ-100 zapowiada później „zgodność z raportem tygodniowym”. Do rozstrzygnięcia w tamtym zadaniu.
- `TimeZoneInfo.FindSystemTimeZoneById` z identyfikatorami IANA wymaga danych ICU/tzdata w środowisku uruchomieniowym — `Availability` już na tym polega, więc bez nowego ryzyka.
- REZ-100, wymaganie 4 (świeżość ≤ 1 min): brak cache, licznik liczony przy każdym żądaniu — spełnione.
