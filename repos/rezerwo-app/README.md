# Rezerwo

Rezerwo is a practice repository for a room booking application for offices in Warsaw and Lisbon. It contains an independent `api/` service and `web/` frontend; you can set up, check and run either one on its own.

## Requirements

| Part | Requirement | How to check |
|---|---|---|
| Both | Git | `git --version` |
| `api/` | .NET 10 SDK with .NET 10 and ASP.NET Core 10 runtimes | `dotnet --list-sdks` shows `10.x` |
| `web/` | Node.js 22 or later, npm | `node --version` shows at least `v22` |

You do not need Docker, administrator rights or an external database: data is stored in SQLite files. For frontend-only work, you do not need .NET; for API-only work, you do not need Node.

Install SDK 10 from https://dotnet.microsoft.com/download/dotnet/10.0 (macOS: `brew install --cask dotnet-sdk@10`, Windows: `winget install Microsoft.DotNet.SDK.10`). SDK 11 alone can build the project, but it cannot run the application or tests without runtime 10. Both versions can be installed side by side. The `setup` and `check` scripts check requirements and report what is missing.

## Quickstart

Run all commands from the repository root.

| Step | macOS, Linux | Windows (PowerShell) |
|---|---|---|
| 1. Set up | `./setup.sh all` | `./setup.ps1 all` |
| 2. Check | `./check.sh all` | `./check.ps1 all` |

You can pass `api` or `web` instead of `all`.

- **`setup`** downloads packages, builds the project, creates `.env` from `.env.example`, and creates `dev.db` and `prod.db` with seed data. These files are not tracked. You can run setup multiple times.
- **`check`** builds the API and runs its tests, then checks frontend types and runs frontend tests. On success, the last line is `Sprawdzenie zakończone: all`.

## Running the application

### Simplest option: frontend only with sample data

This does not require the API or .NET. It is the default mode: unless you set `NEXT_PUBLIC_API_MODE=api`, `web/packages/api-client` returns data built into the code and does not send requests.

Use this mode to work on screens, not to check booking behavior:

- Nothing is saved: the form reports success, but the booking does not appear in the list or reserve the time slot.
- Only the API enforces the domain rules (overlaps, lead time, office working hours, capacity and permissions).
- Room availability is fixed, the same for every room and day.
- The user you select does not matter.

To test real booking behavior, see [Frontend connected to the API](#frontend-connected-to-the-api) below.

```bash
cd web
npm run dev
```

Employee app: http://localhost:3000. Start the office manager dashboard in a second terminal:

```bash
cd web
npm run dev --workspace @rezerwo/admin -- -p 3001
```

Dashboard: http://localhost:3001. Stop either app with `Ctrl+C`.

### API

```bash
dotnet run --project api/src/Rezerwo.Api
```

The service listens at http://localhost:5078 and uses `dev.db` in the repository root. There is no home page; the easiest way to check it is:

```bash
curl http://localhost:5078/offices
curl -H "X-User-Id: 1" "http://localhost:5078/bookings?mine=true"
```

In PowerShell, use `curl.exe` instead of `curl`.

### Frontend connected to the API

1. Start the API as shown above.
2. Create `web/apps/booking/.env.local` (for the dashboard, use `web/apps/admin/.env.local`):

   ```env
   NEXT_PUBLIC_API_MODE=api
   NEXT_PUBLIC_API_URL=http://localhost:5078
   NEXT_PUBLIC_USER_ID=1
   ```

3. Restart the frontend (`npm run dev`); changes to `.env.local` require a restart.

The API accepts requests only from `http://localhost:3000` and `http://localhost:3001`. If port 3000 is busy, Next.js chooses another port and the browser blocks the connection to the API. Free port 3000 or run the app on port 3001.

Delete `.env.local` to return to sample-data mode.

## Users

There is no real sign-in. Set the user with the `X-User-Id` request header or with `NEXT_PUBLIC_USER_ID` in the frontend. This is a local stand-in that works only in the Development environment and in tests.

| ID | User | Role | Office |
|---|---|---|---|
| 1, 2, 4, 5 | Anna Kowalska, Piotr Nowak, Jan Zielinski, Ola Wisniewska | Employee | Warsaw |
| 3, 6, 12 | Marta Silva, Ines Costa, Zoe Martin | Employee | Lisbon |
| 7 | `Manager Warszawa` | Office manager | Warsaw |
| 8 | `Manager Lisboa` | Office manager | Lisbon |
| 9 | `Administrator` | Administrator | Warsaw |
| 10, 11 | Inactive for more than a year | Employee | Warsaw |

## Main endpoints

| Method and path | Access |
|---|---|
| `GET /offices`, `GET /rooms?officeId=&equipment=`, `GET /rooms/{id}/availability?date=` | Anyone. `GET /rooms` returns `weekly_booking_count` per active room: confirmed bookings starting in the office's current week (Monday 06:00 local time, inclusive, to the next Monday 06:00, exclusive). Only administrators and the manager of the room's office get a number; everyone else, including anonymous callers, gets `null` |
| `POST /bookings`, `GET /bookings?mine=true`, `GET /bookings/{id}`, `PUT /bookings/{id}`, `DELETE /bookings/{id}` | Signed-in users, subject to the rules |
| `POST /admin/rooms`, `PUT /admin/rooms/{id}` | Office managers, administrators |
| `POST /billing/{yyyy-MM}/run`, `GET /billing/{yyyy-MM}` | Administrators |
| `POST /maintenance/anonymize` | Administrators |

Timestamps use UTC (ISO 8601), and amounts are in grosz. Domain rules: [`context/foundation/zlote-reguly.md`](context/foundation/zlote-reguly.md).

## Tests

| Scope | Command | Directory |
|---|---|---|
| Everything | `./check.sh all` (`./check.ps1 all`) | Repository root |
| API only | `dotnet test api/Rezerwo.sln` | Repository root |
| Frontend only | `npm run check` | `web/` |
| Frontend build | `npm run build` | `web/` |

## Database

Inspect or reset the local database with `DbAdmin`:

```bash
dotnet run --project api/tools/DbAdmin -- query "select count(*) as n from bookings" --env dev
dotnet run --project api/tools/DbAdmin -- show-config --env dev
dotnet run --project api/tools/DbAdmin -- reset --env dev
```

After `reset`, rerun `setup` or start the API to recreate the schema and seed data. Booking dates are calculated relative to the day the database is created. `prod.db` stands in for a production database; `.env` contains only explicitly fake values with the `FAKE-` prefix.

## Troubleshooting

| Symptom | What to do |
|---|---|
| `Wymagane są .NET SDK 10…` | Install SDK 10 (links above) and open a new terminal |
| `Wymagany Node.js 22 lub nowszy` | Update Node.js: https://nodejs.org/ |
| `./setup.sh: Permission denied` | `bash setup.sh all` |
| PowerShell blocks the script | `powershell -ExecutionPolicy Bypass -File .\setup.ps1 all` |
| `address already in use` when starting the API | Port 5078 is busy, usually because the API is already running; stop the old instance |
| The frontend shows a connection error in API mode | Check that the API is running and the frontend is on port 3000 or 3001 |
| The API returns 401 | The `X-User-Id` header is missing or the user ID is unknown |
| Unexpected data after experimenting | Run `reset --env dev` (above), then `./setup.sh api` |

## Repository layout

- `api/` — ASP.NET Core Web API, Dapper, SQLite and NUnit tests.
- `web/` — npm workspace: `apps/booking` (employees), `apps/admin` (office managers), and shared packages in `packages/`.
- `context/` — versioned project context, including the foundational rules.
- `tickets/` — current work, without implementations: [REZ-100](tickets/REZ-100.md) (epic) and [REZ-101](tickets/REZ-101.md) (API task).
- `.plans/` — plans, clarifications and reviews.
- `.knowledge/` — post-implementation learnings.

Neighboring repositories:

- `../rezerwo-e2e` — end-to-end tests for the employee app and office manager dashboard.
- `../rezerwo-reports` — office manager reports and metric definitions.

The neighboring projects are inline copies in this checkout. Do not fetch or push an upstream Rezerwo repository. Instructions are in each project's `AGENTS.md`.

Before making changes, read [`context/foundation/zlote-reguly.md`](context/foundation/zlote-reguly.md), the relevant ticket and the `AGENTS.md` for the directory you are working in. Do not put secrets, production data or personal data in the repository.
