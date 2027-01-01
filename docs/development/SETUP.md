# CivicPulse — Development Setup Guide

This guide takes a clean machine to a running CivicPulse development stack (API + SPA + PostgreSQL), explains
how to run the tests, and lists common problems with their fixes.

For deployment-style startup with Docker Compose see the [README](../../README.md#how-to-run-with-docker).

---

## 1. Prerequisites

| Tool | Version needed | Check |
| --- | --- | --- |
| .NET SDK | **10.0.x** (solution targets `net10.0`; 10.0.405 was used for verification) | `dotnet --list-sdks` |
| Node.js | 20 LTS or newer (22.20.0 used for verification) | `node --version` |
| npm | bundled with Node (9.8.1+ / 10+) | `npm --version` |
| PostgreSQL | 16 or 17 (17 used in Compose); not needed if you use Compose's database | `psql --version` |
| Docker + Compose v2 | Optional; required only for the containerised database or full stack | `docker --version`, `docker compose version` |

> **Important:** .NET SDK **7** (or 8/9) cannot build this solution. If `dotnet --list-sdks` shows only older SDKs,
> install .NET 10 side by side. Installing the SDK does not remove older ones, and the newest SDK is selected by
> default for `net10.0` projects. If you keep a private SDK copy outside `PATH`, run commands with the full path to
> that `dotnet` executable (or add it to `PATH` for the session).

### Installing .NET 10 SDK

- Windows/macOS/Linux installer or package manager: follow <https://dotnet.microsoft.com/download/dotnet/10.0>.
- Scripted local install (Linux/macOS):
  ```bash
  curl -sSL https://dot.net/v1/dotnet-install.sh -o dotnet-install.sh
  bash dotnet-install.sh --channel 10.0
  export PATH="$HOME/.dotnet:$PATH"
  ```
- Scripted local install (Windows PowerShell):
  ```powershell
  Invoke-WebRequest https://dot.net/v1/dotnet-install.ps1 -OutFile dotnet-install.ps1
  .\dotnet-install.ps1 -Channel 10.0
  & "$env:USERPROFILE\.dotnet\dotnet.exe" --list-sdks
  ```

Verify:

```bash
dotnet --list-sdks      # must include a 10.0.x line
dotnet --version        # 10.0.x
node --version
npm --version
```

---

## 2. Get the code and install dependencies

```bash
# from the repository root
dotnet restore backend/CivicPulse.sln
cd frontend && npm ci && cd ..
```

- `backend/Directory.Build.props` sets `TargetFramework=net10.0`, nullable reference types, implicit usings and
  the latest-recommended analyzers for every backend project.
- The frontend has a committed `package-lock.json`; use `npm ci` for reproducible installs.
- NuGet restore can occasionally fail behind proxies or flaky connections (`NU1301`/`NU1900`). Retry with:
  ```bash
  NUGET_ENABLE_ENHANCED_HTTP_RETRY=true NUGET_MAX_RETRY_COUNT=5 dotnet restore backend/CivicPulse.sln --disable-parallel
  ```
  (In PowerShell set the variables with `$env:NUGET_ENABLE_ENHANCED_HTTP_RETRY = "true"` first.)

---

## 3. Provide a PostgreSQL database

### Option A — PostgreSQL container only (recommended if Docker is available)

```bash
cp .env.example .env       # Windows: copy .env.example .env
# edit .env and set at least POSTGRES_PASSWORD (other values are used only by the full Compose stack)
docker compose up -d postgres
docker compose ps          # wait for postgres to become "healthy"
```

The database is published only on `127.0.0.1:5432` with database `civicpulse` (default), user `civicpulse` and the
password from `.env`. Compose refuses to interpolate `${POSTGRES_PASSWORD:?...}` if it is empty.

### Option B — existing local PostgreSQL server

Create a database and user (example with `psql`):

```sql
CREATE USER civicpulse WITH PASSWORD 'choose-a-dev-password';
CREATE DATABASE civicpulse OWNER civicpulse;
```

The API runs migrations and seeds automatically on startup, so the database can be empty. The user only needs
ownership/create rights on that database (for tables, indexes and constraints).

### Option C — a hosted PostgreSQL instance

Use its connection string; add `SSL Mode=Require` (or the provider's recommended setting) when the server requires
TLS.

---

## 4. Configure backend secrets

The API fails fast at startup if `ConnectionStrings:DefaultConnection` is empty or `Jwt:SigningKey` is missing or
shorter than 32 characters. **Do not put secrets in `appsettings.json` or commit them.**

For local development use .NET user secrets (the API project already declares a `UserSecretsId`):

```bash
cd backend/src/CivicPulse.API

dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Host=localhost;Port=5432;Database=civicpulse;Username=civicpulse;Password=your-dev-password"
dotnet user-secrets set "Jwt:SigningKey" "replace-with-at-least-32-random-characters-for-local-dev"
dotnet user-secrets set "Seed:AdminEmail" "admin@civicpulse.local"
dotnet user-secrets set "Seed:AdminPassword" "Adm1n#LocalDev!2026"
```

PowerShell quoting tip: wrap each `"Name" "Value"` pair in quotes exactly as shown.

Generate a signing key with `openssl rand -base64 48` (Git Bash/Linux/macOS) or any password manager's random
generator. The sample admin password must satisfy the policy: at least 8 characters with uppercase, lowercase,
digit and symbol. In user secrets it is stored as plain text for that one bootstrap step; change it after first
sign-in if the environment is shared.

Alternatively set environment variables (double underscore `__` maps to `:` in configuration):

```bash
export ConnectionStrings__DefaultConnection="Host=localhost;Port=5432;Database=civicpulse;Username=civicpulse;Password=your-dev-password"
export Jwt__SigningKey="replace-with-at-least-32-random-characters-for-local-dev"
export Seed__AdminEmail="admin@civicpulse.local"
export Seed__AdminPassword="Adm1n#LocalDev!2026"
```

Defaults already in `appsettings.json`: JWT issuer `CivicPulse`, audience `CivicPulse.Client`, access token 15 min,
refresh token 7 days, cookie name `civicpulse_rt`, `App:ClientUrl = http://localhost:5173`, CORS origin
`http://localhost:5173`, uploads at `uploads/` served from `/uploads`, auth rate limit 10/min, Swagger enabled only
in Development. See the [configuration table](../../README.md#backend-configuration-keys) for every key.

### Optional: outbound email

With neither provider configured, password reset links are logged and (in Development only) returned by
`POST /api/v1/auth/forgot-password` as `resetLink`.

**Option A — Resend HTTPS API (recommended; works on Railway/Render free plans, which block outbound SMTP).**
Verify your sender domain in Resend, then configure:

```bash
dotnet user-secrets set "Email:Resend:ApiKey" "re_..."
dotnet user-secrets set "Email:FromAddress" "no-reply@your-verified-domain"
dotnet user-secrets set "Email:FromName" "CivicPulse"
```

When `Email:Resend:ApiKey` is set it takes precedence over SMTP.

**Option B — SMTP fallback (when no Resend API key is set):**

```bash
dotnet user-secrets set "Email:Host" "smtp.example.com"
dotnet user-secrets set "Email:Port" "587"
dotnet user-secrets set "Email:UserName" "smtp-user"
dotnet user-secrets set "Email:Password" "smtp-password-or-app-key"
dotnet user-secrets set "Email:FromAddress" "no-reply@example.com"
dotnet user-secrets set "Email:FromName" "CivicPulse"
dotnet user-secrets set "Email:UseStartTls" "true"
```

---

## 5. Run the backend

```bash
# from the repository root
dotnet run --project backend/src/CivicPulse.API
```

or from `backend/`:

```bash
dotnet run --project src/CivicPulse.API
```

The `http` launch profile listens on **http://localhost:5080** with `ASPNETCORE_ENVIRONMENT=Development`.

On first start the API:

1. Applies all EF Core migrations (PostgreSQL).
2. Seeds roles (`Citizen`, `Staff`, `DepartmentManager`, `Admin`).
3. Seeds 5 departments and 7 categories if those tables are empty.
4. Inserts the 7 default system settings if missing (existing values are preserved).
5. Creates the bootstrap admin from `Seed:AdminEmail` / `Seed:AdminPassword` if configured and not already present.

Verify:

- <http://localhost:5080/health> → `{"status":"Healthy","checks":[{"name":"database","status":"Healthy"}],...}`
- <http://localhost:5080/swagger> → Swagger UI (Development only)

No demo issues, users (other than the optional admin) or fake analytics are seeded. Create staff and managers from
**Admin → Users** after signing in as the admin.

### Manual migration commands (optional)

Startup runs migrations automatically unless `Database:SkipInitialization=true`. For explicit control:

```bash
cd backend
dotnet tool restore
dotnet ef database update --project src/CivicPulse.Infrastructure --startup-project src/CivicPulse.API
```

Generate an idempotent SQL script without touching a database:

```bash
dotnet ef migrations script --idempotent \
  --project src/CivicPulse.Infrastructure --startup-project src/CivicPulse.API \
  --output ../artifacts/civicpulse-schema.sql
```

Create a new migration after changing entities/configurations:

```bash
dotnet ef migrations add AddSomething \
  --project src/CivicPulse.Infrastructure --startup-project src/CivicPulse.API
```

The design-time factory (`AppDbContextFactory`) uses `CIVICPULSE_CONNECTION` or a localhost placeholder; it does
not connect to the database.

---

## 6. Run the frontend

In a second terminal:

```bash
cd frontend
npm ci            # only needed the first time
npm run dev
```

Open **http://localhost:5173**. Vite proxies `/api`, `/uploads`, `/hubs` (WebSocket) and `/health` to
`http://localhost:5080`. Override the backend target with `VITE_DEV_BACKEND_URL` if needed.

`frontend/.env.example` documents the two variables:

| Variable | Default | Notes |
| --- | --- | --- |
| `VITE_API_BASE_URL` | empty | **Keep empty** for same-origin use through Vite/nginx. The refresh cookie is `SameSite=Strict` and only works when the browser sees one origin. |
| `VITE_DEV_BACKEND_URL` | `http://localhost:5080` | Proxy target for `npm run dev` only. |

Copy `.env.example` to `.env.local` only if you need to override these; `.env.local` is git-ignored.

### First walkthrough

1. Sign in at `/login` with the seeded admin account (or create a citizen at `/register`).
2. As admin, open **Admin → Departments / Categories / Users** to confirm seed data and create a
   `DepartmentManager` (must have a department) and at least one `Staff` member (must have a department).
3. In a private window, register a citizen and report an issue from **Report Issue**: search/select a location on
   the map, fill in details, attach images, and observe duplicate suggestions if a similar issue exists nearby.
4. As admin or the department manager, open the issue, move it `Submitted → UnderReview → Approved`, then assign
   it to the department's staff member (`Approved → Assigned` happens through the assignment workflow).
5. As staff, start work (`InProgress`), add comments/internal notes, and resolve it (`Resolved`).
6. As the citizen, confirm the resolution or reopen it within the reopen window; check the notification bell and
   toast in real time.

### Routes

| Area | Paths | Who can access |
| --- | --- | --- |
| Public | `/`, `/about`, `/login`, `/register`, `/forgot-password`, `/reset-password` | Everyone (anonymous-only redirects signed-in users away from login/register/forgot/reset) |
| Fallbacks | `/forbidden`, any unknown path | Everyone |
| Shared app | `/dashboard`, `/map`, `/notifications`, `/profile`, `/issues/:id` | Any signed-in user |
| Citizen | `/issues/new`, `/my-reports` | `Citizen` only |
| Staff workspace | `/issues` | `Staff`, `DepartmentManager`, `Admin` |
| Manager | `/assignments` | `DepartmentManager`, `Admin` |
| Department manager | `/staff`, `/analytics` | `DepartmentManager` only (the API also allows admins on staff/dashboard endpoints) |
| Admin | `/admin/users`, `/admin/departments`, `/admin/categories`, `/admin/audit-logs`, `/admin/settings` | `Admin` only |

Unauthorized route access shows the `/forbidden` page rather than leaking a page shell.

---

## 7. Run the tests and checks

```bash
# All backend tests (unit + integration)
dotnet test backend/CivicPulse.sln

# Individually
dotnet test backend/tests/CivicPulse.UnitTests/CivicPulse.UnitTests.csproj
dotnet test backend/tests/CivicPulse.IntegrationTests/CivicPulse.IntegrationTests.csproj

# Frontend — strict type check and production build
cd frontend
npm run typecheck
npm run build
```

- Unit tests cover domain rules, validators, workflow transitions, similarity/geo helpers and entity behaviours.
- Integration tests use `WebApplicationFactory<Program>` with **in-memory SQLite** per test host and seed their own
  data; **no PostgreSQL or Docker is required** for `dotnet test`. They exercise the real HTTP pipeline,
  authentication, rate limiting, authorization, issue workflow and admin endpoints.
- `npm run build` runs `tsc -b` followed by `vite build`; it fails on any TypeScript error.
- There is no ESLint configuration in the repository, so no lint script is provided; rely on TypeScript strictness,
  the build and code review.

### What was verified in the build environment

- .NET SDK 10.0.405 on Windows: `dotnet build` 0 errors (103 warnings), `dotnet test` **103 unit + 43 integration
  passed, 0 failed**.
- Node 22.20.0 / npm 9.8.1: `npm run typecheck` and `npm run build` succeeded.
- `dotnet ef migrations script --idempotent` succeeded (20 tables, 39 indexes).
- `docker compose --env-file .env.example config --quiet` succeeded.
- Live PostgreSQL 17.12 path: the API was also started in Production mode against a real PostgreSQL 17.12 server
  (migrations and seeding applied on startup, `/health` reported the database healthy) and the full
  register → report → upload → approve → assign → resolve → confirm workflow was exercised through the deployed
  Vercel link, including the SignalR WebSocket notification and a Chromium browser walkthrough.
- GitHub Actions CI passed on every push: backend build + tests, frontend typecheck + build, and Docker image builds
  for both Dockerfiles.
- Live forgot-password delivery through the Resend HTTPS API was verified end-to-end through the deployed Vercel link:
  reset email received, reset link consumed, new password accepted, old password rejected.
- **Still not run:** local `docker compose up` / local Docker image builds (the Docker daemon was unavailable on the
  development machine; images were built in CI) and live SMTP fallback delivery (the SMTP path is covered by tests and
  configuration only). See [Current verification status](../../README.md#current-verification-status) for the full list.

---

## 8. Run the full stack with Docker Compose

```bash
cp .env.example .env
# edit .env: set POSTGRES_PASSWORD, JWT_SIGNING_KEY (32+ chars), SEED_ADMIN_PASSWORD and optionally email
docker compose up --build -d
docker compose ps
```

- Web app: <http://localhost:3000> (nginx serves the SPA and proxies API, uploads and SignalR on the same origin)
- API direct: <http://localhost:5080> (Swagger is off because `ASPNETCORE_ENVIRONMENT=Production`)
- PostgreSQL: `127.0.0.1:5432` (loopback only)
- Logs: `docker compose logs -f backend` / `frontend` / `postgres`
- Stop: `docker compose down` (keeps volumes) · reset data: `docker compose down -v` (**destructive**)

Only `postgres`, `backend` and `frontend` are defined. Named volumes hold database data, uploaded files and log
files. Both app images define health checks; service startup is ordered by health (`postgres` → `backend` →
`frontend`).

---

## 9. Troubleshooting

| Symptom | Likely cause | Fix |
| --- | --- | --- |
| `NETSDK1045: The current .NET SDK does not support targeting .NET 10.0` | An older SDK (e.g. 7.x) is first on `PATH` | Install .NET 10, open a new terminal, check `dotnet --list-sdks`, or invoke the .NET 10 `dotnet` by full path |
| `InvalidOperationException: ConnectionStrings:DefaultConnection is not configured` | Secrets not set | Set user secrets or environment variables as in §4 |
| `Jwt:SigningKey is missing or too short` | Key empty or shorter than 32 chars | Set a 32+ character `Jwt:SigningKey` |
| `NU1301` / `NU1900` during restore | Proxy, TLS inspection or flaky network | Retry with enhanced retry env vars and `--disable-parallel` (§2) |
| `Connection refused` / `28P01` / `3D000` on API start | PostgreSQL not running, wrong password or database missing | Start `docker compose up -d postgres` or create the DB/user; verify the connection string |
| API starts but `/health` is `Unhealthy` | Database unreachable or credentials wrong | Check the `postgres` service/health and connection string; read the API log output |
| Browser keeps returning to `/login` or `/api/...` calls fail with `401` | Refresh cookie not sent or API/SPA on different origins; HTTP vs HTTPS `Secure` cookie mismatch | Use the app through the Vite dev server (5173) or nginx (3000); keep `VITE_API_BASE_URL` empty; when using a separate frontend origin, put both behind one origin/TLS |
| `403` on an expected action | Role/resource policy | Confirm the user's role, department and assignment; see the permission matrix in the [API guide](../api/API-GUIDE.md) |
| `429 Too many requests` during manual auth testing | Auth rate limit (default 10/min/IP) | Wait for the one-minute window or raise `RateLimiting:AuthPermitsPerMinute` locally |
| Image upload fails with `413` in Docker | Reverse proxy body limit | `frontend/nginx.conf` already allows 52 MB; if you change it, keep it at or above the API's 50 MB request cap |
| Swagger 404 on port 5080 in Docker | Expected: Swagger is Development-only | Use `dotnet run` locally for Swagger or follow the API guide |
| Seeds missing after restart | Rows already exist or optional admin already created | Seeding is idempotent; for a clean slate remove the volumes (`docker compose down -v`) or drop the local database |

### Clearing local state

- Local API: stop it, drop/recreate the PostgreSQL database (or `docker compose down -v` if you used the container),
  and delete `backend/src/CivicPulse.API/uploads` and `backend/src/CivicPulse.API/logs` if present.
- Tests create their own in-memory SQLite databases and leave no state behind.
- Frontend: `dist/` and `node_modules/.vite/` are disposable build caches.

---

## 10. Project conventions for contributors

- **Backend layers:** `Domain` has no dependencies; `Application` references `Domain`; `Infrastructure` implements
  Application interfaces; `API` composes them. Controllers stay thin and send requests through `ISender`.
- **Authorization:** add the controller-level `[Authorize]`/policy and enforce resource rules inside the handler
  via `IssueAccessPolicy` (or equivalent). Never rely on the UI hiding a control.
- **Validation:** add or update a FluentValidation validator next to the feature; validator failures become `400`
  with an `errors` map.
- **Auditing and notifications:** use `AuditService.Log(...)` for sensitive mutations and `NotificationService` for
  user-facing notifications; push queued notifications only after `SaveChangesAsync` succeeds.
- **Database:** update EF configurations and add a migration; keep timestamps UTC and all writes through
  `TimeProvider`.
- **Frontend:** add endpoints to `src/lib/endpoints.ts` (and types to `src/lib/types.ts`), reuse the
  `components/ui` primitives, keep pages lazy-loaded in `src/App.tsx`, and let the server remain the source of
  truth for permissions via `permissions` flags.
