# SFPL Attendance System

Attendance tracking for ZKTeco biometric terminals. Pulls users and attendance logs from devices, stores them in SQL Server, and surfaces devices/employees/attendance logs in a web UI.

## Stack

- **Backend:** .NET 10 Web API (`AttendanceApi`) — Controllers → Services → EF Core (SQL Server provider), no CQRS/MediatR.
- **Database:** Microsoft SQL Server, plain EF Core — no RLS/multi-tenancy. Timestamps are stored as UTC `datetime2`; `AttendanceDbContext` re-stamps them as UTC on read.
- **Device integration:** two independent paths.
  - **Pull** — `DevicesController`'s `/sync` endpoint uses the ZKTeco `zkemkeeper.dll` COM SDK to actively fetch users/logs from a device. This forces the API to run as a 32-bit (x86) process, and `zkemkeeper.dll` must be registered (`regsvr32`) on any machine that runs it.
  - **Push (ADMS)** — `AdmsController` (`/iclock/*`) receives data the terminal pushes on its own, over plain HTTP/text, when configured under the device's COMM > Cloud Server Setting. No COM interop and no x86 requirement for this path.
- **Frontend:** Next.js 16 (App Router) + React 19 + Tailwind 4, pnpm. Plain `fetch`-based API client talking to the backend over HTTP; Server Actions for mutations.

## Repository map

```
backend/AttendanceApi/    .NET 10 Web API
  Controllers/             Auth + Users (IT login), Adms (ADMS push, no zkemkeeper), Devices (zkemkeeper pull), Agent (Site Agent API, API-key auth), Agents (agent admin), ProcessJobs (download + process a date range), Locations, Employees, AttendanceLogs, Dashboard
  Services/                DeviceSyncService, AgentCommandService, AgentAuthentication, ProcessJob{Service,Runner,Worker}, ZkemkeeperDeviceClient (COM pull path only)
  Models/                  Location, Device, Employee, AttendanceLog (EF entities)
  Data/                    AttendanceDbContext
  Migrations/              EF Core migrations (source of truth for schema)
  ComInterop/               Interop.zkemkeeper.dll (generated COM shim, do not hand-edit)
agent/SiteAgent/           Site Agent: Windows service (x86, self-contained) that reads a site's devices on its LAN and calls /api/agent/*
agent/install-service.ps1   Installs/upgrades the agent as a service on a site PC (uninstall-service.ps1 removes it)
deploy/                    Server release: build-release.ps1 (API + web UI + migrate.sql), install-api-service.ps1, install-web.ps1, set-user.ps1 (IT logins)
frontend/                  Next.js app (devices / employees / logs pages)
```

## Prerequisites

- .NET 10 SDK (x86/32-bit runtime available on Windows)
- Microsoft SQL Server (any edition, including Developer/Express)
- Node.js + [pnpm](https://pnpm.io/)
- Windows, with `zkemkeeper.dll` registered via `regsvr32` if you need real device I/O (not required to browse the UI against existing data)

## Getting started

### Backend

```bash
cd backend/AttendanceApi
dotnet user-secrets set "ConnectionStrings:Default" "Server=localhost;Database=SfplAttendance;Trusted_Connection=True;TrustServerCertificate=True"
# apply migrations - needs an AnyCPU build, see "EF Core migrations need an AnyCPU build" in CLAUDE.md
dotnet run
```

The example uses Windows authentication, so it holds no password. For SQL authentication use
`User Id=...;Password=...` instead of `Trusted_Connection=True` - still only via user-secrets.
`TrustServerCertificate=True` is for a local server with a self-signed certificate; drop it
against a server with a trusted certificate. The connection string is kept out of the repo via [.NET user-secrets](https://learn.microsoft.com/aspnet/core/security/app-secrets) rather than `appsettings.Development.json`. The API listens on `http://localhost:5098` by default.

### Frontend

```bash
cd frontend
cp env.example .env.local   # set API_BASE_URL if it differs
pnpm install --frozen-lockfile
pnpm dev
```

The app runs on port 5000. Every page needs a login, so create one first (the API
prompts for a name and password):

```bash
cd backend/AttendanceApi
dotnet run --property:PlatformTarget=AnyCPU -- user set <your-user-name>
```

## IT login

The web UI and the whole API require a signed-in IT user. The exceptions are
`POST /api/auth/login`, the Site Agent API (`/api/agent/*`, which uses its own API keys)
and ADMS (`/iclock/*`, because terminals cannot send credentials). New endpoints are
protected by default through the fallback authorization policy, so they need no
`[Authorize]`.

- **Accounts** are managed on the **IT users** page. There are no roles: every IT user
  can do everything, including managing the others. Users are deactivated, never
  deleted. You cannot deactivate yourself, so at least one active user always remains.
- **Passwords** need at least 10 characters and must not contain the user name. They
  are stored as salted PBKDF2 hashes. Five wrong passwords in a row lock the account for
  15 minutes. Another IT user can unlock it at once with *Reset password*.
- **Sessions** are random tokens, stored only as SHA-256 hashes. A session ends after 12
  hours without use or 7 days in total. Signing out, a password change or reset, and
  deactivation all end sessions immediately.
- **How the pieces connect:** the browser only talks to Next.js. Next.js keeps the token
  in an `httpOnly`, `SameSite=Lax` cookie (also `Secure` when the UI is served over
  HTTPS) and forwards it to the API as `Authorization: Bearer`. `proxy.ts` sends
  visitors without a cookie to `/login`. The API decides whether a session is valid:
  on a 401, `apiFetch` redirects to `/login?expired=1`.
- **Locked out entirely?** On the server, run `deploy\set-user.ps1 -UserName <name>`. It
  creates the user, or resets the password, unlocks and reactivates the account.

## Commands

**Backend**

```bash
dotnet build
dotnet run --project backend/AttendanceApi
```

EF Core migrations need an AnyCPU build first — `dotnet ef` runs 64-bit and cannot
load the x86 output. See `CLAUDE.md` → "EF Core migrations need an AnyCPU build".

**Frontend**

```bash
pnpm install --frozen-lockfile
pnpm lint
pnpm build
```

## Deploying to the office server

> Everything except login, `/api/agent/*` and `/iclock/*` needs an IT login (see
> [IT login](#it-login)). Even so, expose only `/api/agent/*` (and `/iclock/*` if devices
> push over ADMS) to the internet, through a reverse proxy or firewall rule. Keep the web
> UI and the rest of the API on the office LAN: there is no reason to offer a password
> prompt to the whole internet.

**1. Build** (on a dev machine with the .NET 10 SDK, `dotnet tool install -g dotnet-ef`,
Node.js and pnpm):

```powershell
.\deploy\build-release.ps1
```

This fills `deploy\publish\` with:

- `api\`: a self-contained **win-x86** build, so the server needs no .NET runtime.
- `web\`: a Next.js standalone build of the web UI, so the server needs Node.js only, with
  no pnpm, source code or package download.
- `migrate.sql`: an idempotent schema script that applies only the migrations a database
  is missing.

The frontend uses a flat `node_modules` (`node-linker=hoisted` in `frontend/.npmrc`). pnpm's
default linked layout would put Windows junctions pointing back at the build machine, and
paths over 260 characters, into the standalone build.

**2. Database.** Copy the `deploy` folder to the server. Back up the database, then:

```powershell
sqlcmd -S <server> -E -b -I -d <database> -i deploy\publish\migrate.sql
```

`-I` is required (the filtered index needs `QUOTED_IDENTIFIER ON`). Add `-C` if the SQL
Server uses a self-signed certificate. Run this **before** starting a new API version.

**3. API.** In an elevated PowerShell on the server:

```powershell
.\deploy\install-api-service.ps1     # prompts for the connection string, without echoing it
```

This installs the `SfplAttendanceApi` Windows service. It starts automatically, restarts
after a crash, and keeps the 23:45 day-close job running. It listens on **5098** (API,
Site Agents) and **8081** (ADMS), set in `appsettings.Production.json`. The connection
string is stored only in the service's registry key, readable by SYSTEM and Administrators.
The service runs as LocalSystem, so with Windows authentication SQL Server sees it as
`NT AUTHORITY\SYSTEM` (local DB) or `DOMAIN\SERVER$` (remote DB). Grant that login access,
or use a SQL login. To upgrade, run the script again, which keeps the stored connection
string. `uninstall-api-service.ps1` removes the service.

Then create the first IT login, which prompts for a name and password:

```powershell
.\deploy\set-user.ps1 -UserName <name>
```

Add everyone else from the **IT users** page once signed in.

Register `zkemkeeper.dll` (`C:\Windows\SysWOW64\regsvr32.exe`) on the server only if you
use *Direct* devices or template transfer. Site Agent and ADMS devices don't need it.

**4. HTTPS for Site Agents.** Agents send their API key on every call, so put the API
behind TLS: for example IIS with URL Rewrite + ARR as a reverse proxy to
`http://localhost:5098`, with a certificate for the public name. Then install agents with
`-ServerUrl https://<public-name>`.

**5. Web UI.** Install Node.js (x64 LTS) on the server, then in an elevated PowerShell:

```powershell
.\deploy\install-web.ps1     # port 5000, API at http://localhost:5098
```

This copies `publish\web\` to `C:\Program Files\SFPL\AttendanceWeb\app` and registers the
**SFPL Attendance Web** Task Scheduler task. The task runs as SYSTEM, starts at boot without
anyone signed in, and restarts every minute if it stops. It also opens the port in Windows
Firewall for the Domain and Private profiles only. The port and API address are kept in
`web.env` next to `app\`. Pass `-Port` or `-ApiBaseUrl` to change them; upgrades keep them
otherwise. To upgrade, run the script again with the new build. `uninstall-web.ps1` removes
it. If it does not start, run it by hand to see the error:
`cd "C:\Program Files\SFPL\AttendanceWeb\app"; node --env-file=..\web.env server.js`.

## Locations

Every device and employee belongs to a `Location` (a site). Employee IDs on the terminals
are only unique **within** a location - PIN 101 at two sites is two different people - so
employees are keyed on `(LocationId, DeviceUserId)` and device sync resolves users within
the syncing device's location. A fresh database starts with one seeded "Default" location;
rename it on the Locations page. A location can only be deleted once it has no devices or
employees.

## Unmatched punches

A punch is stored even when its user ID has no employee at the device's location yet - a
punch can arrive before its user record, and dropping it would lose it for good. Such
punches have a null `EmployeeId`, count towards nobody's attendance, and are listed under
**Attendance logs → Unmatched only** (the dashboard shows a notice while any exist). When
that user later syncs at the same location, `DeviceSyncService` links the punches and
recomputes the affected days. A punch's identity is `(DeviceId, DeviceUserId, Timestamp)`.

`AttendanceLogs` has a filtered index, so any manual SQL that writes to it needs
`SET QUOTED_IDENTIFIER ON` (EF and SqlClient set this by default; `sqlcmd` needs `-I`).

## Site Agent API

Sites are on their own networks, so the server cannot reach their devices. A **Site Agent**
(a Windows service on a PC at the site) reads them on the LAN and calls this API - outbound
only, no ports opened at the site. Each device has a **connection type**: `Direct` (this
server connects via zkemkeeper - the old `/sync`), `Agent` (read by the site's agent), or
`Adms` (the device pushes to `/iclock`). An agent only ever sees and writes `Agent` devices
at its own location.

Agents are created on the **Site agents** page, which shows the API key once. Only its
SHA-256 hash is stored; a lost key is replaced with *Rotate key*, which cuts the old one off
immediately. Every call sends `Authorization: Bearer <key>` and updates the agent's
last-seen time (online = seen within 2 minutes).

| Call | Purpose |
|---|---|
| `POST /api/agent/heartbeat` `{agentVersion}` | Every minute. Returns server time and the devices to read. |
| `POST /api/agent/users` `{deviceId, users[]}` | Upload a device's user list (max 5000). |
| `POST /api/agent/punches` `{deviceId, punches[]}` | Upload punches (max 5000). `localTime` is the device's wall clock, no offset; the server converts it. Punches over a day in the future are rejected. |
| `GET /api/agent/commands` | Work to do now: `DownloadLogs` (device, from/to dates) or `SyncUsers`. |
| `POST /api/agent/commands/{id}/result` `{success, message}` | Report a command's outcome. The first report wins. |

A command the agent takes but never reports on is re-sent after 10 minutes, and expires
after 3 deliveries. Commands are queued with `POST /api/agents/{id}/commands`; a download
covers at most 31 days and cannot end in the future.

## Installing a Site Agent

The agent (`agent/SiteAgent`) is a self-contained x86 Windows service: the site PC needs
no .NET runtime, only the ZKTeco SDK (`zkemkeeper.dll` registered with the 32-bit
`C:\Windows\SysWOW64\regsvr32.exe`) and a network route to its devices.

1. On the Locations page, make sure the site exists. On the Devices page, set each of its
   terminals' **Connection** to *Site Agent* and enter the IP the agent will reach it on.
2. On the Site agents page, add an agent for the location and copy the key it shows.
3. Build once, anywhere with the .NET SDK: `dotnet publish agent/SiteAgent -c Release -o agent/publish`
4. Copy the `agent` folder to the site PC and, in an elevated PowerShell:
   `.\install-service.ps1 -ServerUrl https://<your-server>` (it prompts for the key).

Within a minute the agent shows **Online**. It then syncs users hourly and uploads new
punches every 5 minutes; the first pull covers the last 7 days. Older days are fetched with
a `DownloadLogs` command. Logs go to Event Viewer → Application, source *SFPL Site Agent*.
Re-running the script upgrades in place.

How it behaves when things fail:
- **Internet or server down:** nothing is lost. The terminal is the buffer: the agent's
  per-device cursor (`%ProgramData%\SFPL\SiteAgent\cursors.json`) only advances on a
  confirmed upload, so the next successful pull sends everything since.
- **A device is off:** logged and retried next pull; the site's other devices carry on.
- **Key rotated or agent removed:** logged as critical; retried every 5 minutes until the
  service is reinstalled with the new key.
- **Device clock far ahead:** punches more than a day in the future are not uploaded, so a
  wrong clock cannot push the cursor past real punches.

For demos, `-UseSimulator` replaces the real devices with generated, repeatable punches
(8 people per device, ~45 days of history), so one PC can stand in for a whole site.

## Processing past days

Today is processed automatically as punches arrive. For a past day - a site was offline,
a device was replaced, the schedule changed - use **Process attendance**: pick dates (at
most 31 days, none in the future) and locations, and it runs as one background job
(`POST /api/process-jobs`, progress at `GET /api/process-jobs/{id}`):

1. **Download** (optional, on by default), per device by its connection type:
   *Site Agent* - a `DownloadLogs` command is queued and the job waits up to 5 minutes for
   the agent's result; if the agent is offline the command stays queued for when it
   reconnects, but the job does not wait. *Direct* - the server reads the device itself.
   *ADMS* - skipped, the device pushes on its own.
2. **Process** - the chosen locations' employees are recalculated for the range. Absences
   are only recorded for days that are over, never for today.
3. **Result** - *Done*, or *Done with problems* naming each device that could not be
   refreshed and why, so it is clear which days may be missing punches.

Jobs run one at a time, in order. A job interrupted by a restart is picked up again on
start; every step is safe to repeat.

## Daily attendance

Punches roll up into one `DailyAttendance` row per active employee per working day.
The rollup runs automatically after every ingest (ADMS push and device pull), and a
`BackgroundService` closes each day out at **23:45 Asia/Dhaka**, writing `Absent` rows
for anyone who never punched. On startup it also sweeps the previous 7 days, so a night
of downtime heals itself.

- **Business timezone is fixed to `Asia/Dhaka`** (`Services/BusinessTime.cs`). Timestamps
  stay UTC in the database; every day boundary and late check converts through that one class.
- **Check-in / check-out are `MIN` / `MAX` of the day's punches across all devices.** The
  device `InOutMode` flag is ignored — most deployments leave it at 0.
- **Office hours, grace period and weekend days** live in the single-row `WorkSchedule`
  table, editable via `PUT /api/work-schedule`. Late minutes are counted past
  `StartTime + GraceMinutes`, so they are always 0 for a `Present` day.
- **Changing the schedule does not rewrite history.** Follow it with
  `POST /api/attendance-days/recompute` (`{ "from": "...", "to": "..." }`) for the range
  that should be re-derived.
- **`Employee.IsActive` / `JoinDate`** decide who absence is generated for. Set them on
  the Employees page — they are not device-owned.

Deployment notes:

- The 23:45 job only fires while the process is alive. Under IIS, enable app-pool
  `startMode=AlwaysRunning` with Application Initialization and disable the idle timeout,
  or host the API as a Windows Service / console process.
- **Night shifts are not supported.** A shift crossing midnight splits into two business
  days: the first gets a check-in with no check-out, the second an unusually early
  check-in. Supporting them means adding a day-start hour to `WorkSchedule`, which
  `BusinessTime.ToBusinessDate` can absorb in one place.
- Device clocks are assumed to be set to the office timezone. Punches stored before this
  rollup shipped were converted using the *API host's* timezone; if that host was not on
  UTC+6, those historical timestamps are shifted and recomputing will not fix them.

## Non-negotiables

- Never commit secrets. `.env` files are gitignored; `env.example` is committed with keys but no values.
- The API must stay x86 — `zkemkeeper.dll` is a 32-bit-only COM server.
- `Migrations/` is the source of truth for schema; never hand-edit the database.
- No `any`, no `!` assertions in TypeScript.

## Workflow

Conventional Commits, imperative mood. Small, focused PRs off `main`. CI must be green before merge.

See [`CLAUDE.md`](./CLAUDE.md) for full contributor/agent guidance.
