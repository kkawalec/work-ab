# REZ-101: Ustalenia

## Decisions

- **Granica tygodnia (2026-12-15):** tydzień biura trwa od poniedziałku 06:00 czasu lokalnego (włącznie) do następnego poniedziałku 06:00 (wyłącznie). Źródło: OpenWiki `workshop`, `openwiki/week-policy.md`, sekcja `finance-week`. Decyzję podjęła uczestniczka.
- Granice tygodnia liczymy przez `TimeZoneInfo`, nie przez `Rezerwo.Finance.Weeks.FinanceWeek`. Sygnatury z LSP:
  - `LocalDay` zwraca `DateOnly`,
  - `FollowingMidnightUtc` liczy od północy,
  - `Bounds` zwraca `(DateTime start, DateTime endExclusive)`, ale strefa i semantyka wyniku są nieznane.

- **Widoczność licznika (2026-12-15):** `weekly_booking_count` widzi tylko office manager biura, w którym jest sala, oraz administrator (REZ-100, reguła 9). Pozostali dostają `null`. `GET /rooms` zostaje dostępne dla wszystkich. Decyzję podjęła uczestniczka.
- **Test e2e (2026-12-15):** REZ-101 nie zmienia `../rezerwo-e2e/tests/api-rooms.spec.ts`, choć test sprawdza dokładną listę kluczy sali i po dodaniu `weekly_booking_count` nie przejdzie. Aktualizacja e2e to osobne zadanie. Decyzję podjęła uczestniczka.
- **Nazwa pola (2026-12-15):** zostaje `weekly_booking_count`, mimo że `../rezerwo-reports/definicje.md:21-23` wymaga `bookings_in_week` dla API. Rozbieżność nazwy z raportem jest świadoma. Decyzję podjęła uczestniczka.

## Acceptance criteria (refined)

- Zob. `.plans/REZ-101-with-lsp.md`, sekcja „Kryteria akceptacji (poprawione)”.
- Rezerwacja o 05:59 czasu lokalnego w poniedziałek należy do poprzedniego tygodnia.

## Out of scope

- Zmiana `rezerwo-reports` (`definicje.md`, `raport_tygodniowy.py`) i `OccupancyWindow`, które liczą tydzień od poniedziałku 00:00. Rozbieżność z API jest znana i świadomie zostaje.
- UI, wykresy, eksport, inne tygodnie (zgodnie z ticketem).

## Assumptions

- Ukryty licznik ma wartość `null`, a pole zostaje w JSON-ie. Dzięki temu kształt odpowiedzi jest stały dla klientów. Decyzja wykonawcza, do zmiany na pominięcie pola na życzenie.
- Niezalogowany caller (bez `X-User-Id`) dostaje listę sal jak dotąd, z `null` w liczniku. Nie zmieniamy uwierzytelniania `GET /rooms`.
