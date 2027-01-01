# CivicPulse — Smart Community Issue Tracker

[![CI](https://github.com/JeewanthaJay/CivicPulse/actions/workflows/ci.yml/badge.svg)](https://github.com/JeewanthaJay/CivicPulse/actions/workflows/ci.yml)

> **Your Community. Your Voice. Real Change.**

CivicPulse is a production-oriented community issue reporting and management platform. Residents report public
infrastructure and community problems — potholes, broken streetlights, illegal dumping, blocked drains, water leaks,
damaged public property — and municipal teams triage, assign, fix and close the loop transparently.

The initial target market is **Sri Lanka**, but geography rules, departments, categories and duplicate-detection
thresholds are configuration, so the platform is ready to be adapted for any municipality.

**Live demo:** **https://civicpulse-kappa.vercel.app** · **Repository:** https://github.com/JeewanthaJay/CivicPulse

---

## Table of contents

- [Live demo](#live-demo)
- [Project overview](#project-overview)
- [Main features](#main-features)
- [Technology stack](#technology-stack)
- [Architecture overview](#architecture-overview)
- [Repository structure](#repository-structure)
- [Screenshots](#screenshots)
- [Database overview](#database-overview)
- [Installation](#installation)
- [Environment setup](#environment-setup)
- [How to run the backend](#how-to-run-the-backend)
- [How to run the frontend](#how-to-run-the-frontend)
- [How to run with Docker](#how-to-run-with-docker)
- [How to execute tests](#how-to-execute-tests)
- [API documentation](#api-documentation)
- [CI/CD](#cicd)
- [Security highlights](#security-highlights)
- [Engineering decisions](#engineering-decisions)
- [Current verification status](#current-verification-status)
- [Contribution guidelines](#contribution-guidelines)

---

## Live demo

| What | Where |
| --- | --- |
| **Live app (SPA + API + PostgreSQL)** | **https://civicpulse-kappa.vercel.app** |
| **GitHub repository** | https://github.com/JeewanthaJay/CivicPulse |
| **CI (GitHub Actions)** | [`.github/workflows/ci.yml`](.github/workflows/ci.yml) — backend build + 146 tests, frontend typecheck + build, Docker image builds |
| **Frontend hosting** | Vercel project `civicpulse` (Root Directory `frontend`), auto-deployed from `main` |
| **Backend hosting** | Railway free plan: Docker service `civicpulse-api` (ASP.NET Core 10, health check `/health`) + managed PostgreSQL in project `civicpulse`; public origin `https://civicpulse-api-production-a58a0358.up.railway.app` |

**How the live wiring works**

```mermaid
flowchart LR
    B["Browser<br/>https://civicpulse-kappa.vercel.app"] -->|"/ (static SPA)"| V["Vercel CDN"]
    B -->|"/api, /uploads, /health"| V
    V -->|"vercel.json rewrites"| API["Railway · civicpulse-api<br/>ASP.NET Core 10 Docker service"]
    B -->|"WSS /hubs/notifications<br/>VITE_SIGNALR_URL"| API
    API -->|"private network"| PG[("Railway PostgreSQL<br/>Postgres service")]
    API --- UP[("ephemeral uploads")]
```

- Vercel serves the React SPA and proxies `/api/*`, `/uploads/*` and `/health` to the Railway backend. Keeping these
  on one origin means the `HttpOnly; SameSite=Strict` refresh cookie keeps working in every browser.
- Vercel rewrites do not forward WebSocket upgrades, so the SignalR hub connects directly to the Railway backend via
  the `VITE_SIGNALR_URL` build variable (`https://civicpulse-api-production-a58a0358.up.railway.app/hubs/notifications`);
  the Vercel origin is listed in `Cors__AllowedOrigins__0` on the API.
- `frontend/vercel.json` holds the proxy destinations. The Railway API service is built from `backend/Dockerfile`
  (root directory `backend`) and gets its database connection from Railway reference variables to the `Postgres`
  service; JWT signing key, seeded administrator, CORS origin, forwarded headers and upload path are service variables.
- `render.yaml` is kept as an optional Render Blueprint alternative; it is not used by the live demo (Render currently
  requires a payment method on file even for free-plan resources).

> **Demo caveats — please read**
> - Railway runs on a **free plan** ($5 monthly usage credit, no credit card). Container services sleep after roughly
>   5–10 minutes without outbound traffic and wake on the next request, so the first request after a quiet period can
>   take tens of seconds. It is a live showcase, not an SLA-backed service.
> - PostgreSQL data is stored on Railway's 0.5 GB volume and persists across restarts. The API container's filesystem
>   is **ephemeral**: uploaded issue images are lost whenever the API service is rebuilt or restarted (the free plan's
>   single volume is used by Postgres). Use object storage for production.
> - The backend service is deployed and redeployed with the Railway CLI from this repository; pushing to GitHub does not
>   yet auto-deploy the backend unless the Railway GitHub integration is connected for the service.
> - Forgot-password email is sent through the **Resend HTTPS API** from `no-reply@civicpulse.cloud-url.net`
>   (Railway's free plan blocks outbound SMTP). Resend's free tier allows 100 emails/day (3,000/month), so heavy
>   testing can hit the daily limit; delivery failures are handled gracefully and never reveal whether an account
>   exists.
> - The demo database contains test reports and accounts created during verification; treat its data as disposable.

---

## Project overview

Most municipalities collect complaints through phone calls, paper notes and several inboxes. Residents have no
reference number and no way to follow up; staff cannot see the whole picture of demand.

CivicPulse replaces that fragmented loop with one accountable workflow:

1. A resident **pins the exact location** on an OpenStreetMap map, describes the problem, sets a priority and attaches
   photos. Possible duplicates nearby are suggested **before** and **after** submission — nothing is merged
   automatically.
2. The issue receives a unique reference number (for example `CP-2026-000042`) and starts in `Submitted`.
3. A **department manager** triages it (`UnderReview` → `Approved` / `Rejected`), assigns a department and a staff
   member, and can reassign work at any time while monitoring team workload.
4. **Staff** move the issue through `Assigned` → `InProgress` → `Resolved`, adding comments, internal notes and
   evidence photos.
5. The reporting **citizen** is notified in real time at every step, can confirm the resolution, or **reopen** the
   issue within a configurable window if the fix is inadequate.
6. **Administrators** manage users, roles, departments, categories and runtime settings, and review system-wide
   analytics and audit logs.

Every status change is validated on the server and recorded permanently with the previous status, new status, actor,
timestamp (UTC) and optional remarks.

---

## Main features

| Module | Capabilities |
| --- | --- |
| **Authentication** | Citizen self-registration, login, logout, JWT access tokens (short-lived), rotating refresh tokens in HttpOnly cookies with reuse detection and family revocation, password change, forgot/reset password workflow, account deactivation, role-based and resource-based authorization. |
| **Issue reporting** | Title, description, category, priority, latitude/longitude, address, image uploads (5 per issue and 5 MB per image by default, both adjustable by admins) with type/extension/magic-byte validation, unique reference number, submission confirmation, reporter editing while still `Submitted`. |
| **Status workflow** | `Submitted`, `UnderReview`, `Approved`, `Assigned`, `InProgress`, `Resolved`, `Rejected`, `Reopened`. Valid transitions and role permissions are centralised in the domain; complete immutable status history. |
| **Assignment** | Managers/admins assign a department + staff member, reassign, and add remarks. Assigning an `Approved`/`Reopened` issue moves it to `Assigned`; reassigning in-flight work keeps the current status. Staff only see issues assigned to them. |
| **Interactive map** | Leaflet + OpenStreetMap showing non-rejected issue locations to signed-in users, category/status/date filters, marker popups linking to issue details, density view, and a location picker while reporting. Map coordinates are privacy-rounded to three decimals and rejected reports are excluded. |
| **Real-time notifications** | SignalR hub authenticated with JWT. Status changes, assignments, staff comments, resolution updates and reopen events are pushed only to the affected user(s) and persisted in the notifications table. |
| **Duplicate detection** | Configurable maximum distance (default 150 m), minimum combined text similarity (default 0.45), candidate window (90 days) and maximum suggestions (5). Checks same category + nearby coordinates + similar title/description among active issues only. Advisory only. |
| **Analytics** | Live dashboards for citizens, staff, department managers and admins: totals, pending/resolved counts, category and department breakdowns, monthly reporting/resolution trends, average resolution duration, staff workload and geographical distribution — all computed from database queries. |
| **Comments & audit** | Public comments visible to the reporter and staff; internal notes visible only to staff, managers and admins (never exposed through the API to citizens). Audit log for security and administrative actions. |
| **Administration** | User management (create, edit role/department/active status), department and category management, runtime system settings, audit log viewer with filters and pagination. |
| **DevOps** | Multi-stage Dockerfiles, Docker Compose with PostgreSQL and health checks, nginx reverse proxy with same-origin API/SignalR/upload routing, GitHub Actions CI (restore, build, test, frontend typecheck/build, image builds). |

---

## Technology stack

### Backend

| Concern | Technology |
| --- | --- |
| Language / runtime | C# 14, ASP.NET Core Web API on **.NET 10** (`net10.0`) |
| Data access | Entity Framework Core 10, Npgsql provider, code-first migrations |
| Database | PostgreSQL 17 (Compose image) |
| Identity | ASP.NET Core Identity (`IdentityCore` + roles + EF stores) |
| Authentication | JWT Bearer access tokens, opaque rotating refresh tokens (stored hashed) in HttpOnly cookies |
| Real-time | ASP.NET Core SignalR |
| Validation | FluentValidation |
| API docs | Swagger / OpenAPI (Swashbuckle), API versioning via `Asp.Versioning` (URL segment `/api/v1`) |
| Logging | Serilog (console + rolling files, structured) |
| Testing | xUnit, FluentAssertions, WebApplicationFactory integration tests with in-memory SQLite |

### Frontend

| Concern | Technology |
| --- | --- |
| Language | TypeScript 5.9 (strict) |
| UI | React 19, Vite 7, Tailwind CSS 4 |
| Components | shadcn/ui-style local components built on Radix UI primitives, `class-variance-authority`, `tailwind-merge`, `lucide-react` icons |
| Routing | React Router 7 (route-level code splitting with `React.lazy`) |
| Data loading | Typed native `fetch` client with in-memory access token and automatic refresh-and-retry |
| Forms | Controlled React forms with explicit validation mirroring the server rules |
| Maps | Leaflet 1.9 + react-leaflet 5 with OpenStreetMap tiles |
| Charts | Recharts |
| Real-time | `@microsoft/signalr` |
| Toasts | Sonner |

### Infrastructure

- Docker (multi-stage builds), Docker Compose, nginx (SPA serving + reverse proxy), PostgreSQL 17.
- GitHub Actions CI for backend build/tests, frontend typecheck/build, Compose validation and image builds.
- Environment-based configuration (12-factor style environment variables); no secrets in source control.

> **Stack note:** the original brief listed Axios, TanStack Query, React Hook Form and Zod. The frontend was built
> with a small typed `fetch` client, purpose-built loading hooks and controlled forms instead, keeping the bundle
> lean and avoiding four extra dependencies for behaviour the app already implements. The trade-off is documented in
> [Engineering decisions](#engineering-decisions); the architecture does not prevent adopting those libraries later.

---

## Architecture overview

CivicPulse is a **modular monolith** following **Clean Architecture** with a CQRS-style application layer.

```mermaid
flowchart TB
    subgraph Client["Browser"]
        SPA["React SPA (Vite + Tailwind)"]
        MAP["Leaflet / OpenStreetMap"]
    end

    subgraph Edge["Frontend container (nginx, port 80 / host 3000)"]
        NGX["Static SPA + reverse proxy for /api, /hubs, /uploads, /health"]
    end

    subgraph API["CivicPulse.API (.NET 10, port 8080 / host 5080)"]
        CTRL["REST Controllers /api/v1"]
        HUB["SignalR Hub /hubs/notifications"]
        MW["Exception → Security headers → Status code pages → CORS → Rate limiting → AuthN/Z"]
    end

    subgraph APP["CivicPulse.Application"]
        CMD["Commands & Queries (handlers)"]
        VAL["FluentValidation validators"]
        SVC["Duplicate detection, notifications, audit, mapping"]
    end

    subgraph DOM["CivicPulse.Domain"]
        ENT["Entities, value objects, enums"]
        WF["IssueWorkflow rules"]
        SIM["GeoMath + TextSimilarity"]
    end

    subgraph INFRA["CivicPulse.Infrastructure"]
        EF["EF Core AppDbContext + configurations + migrations"]
        IDN["Identity stores, JWT + refresh token services"]
        FS["Local file storage, Resend/SMTP email, settings service"]
    end

    PG[("PostgreSQL")]
    DISK[("Uploads volume")]

    SPA --> MAP
    SPA --> NGX
    NGX --> CTRL
    NGX --> HUB
    CTRL --> CMD
    APP --> DOM
    CMD --> VAL
    CMD --> SVC
    CMD --> EF
    EF --> PG
    FS --> DISK
    HUB -. pushes .-> SPA
```

**Dependency rule:** `Domain` has no project references. `Application` references `Domain` only (plus framework
packages). `Infrastructure` references `Application` and implements its interfaces. `API` references `Application` and
`Infrastructure` for composition only — controllers never contain business logic.

**Request flow:** controller → `ISender.Send(command/query)` → FluentValidation decorator validates → handler loads
aggregates through `IAppDbContext`, invokes domain behaviour, writes audit/notifications and saves inside a
transaction where consistency matters. AI-style helper mapping methods convert entities to DTOs.

**Folder responsibilities**

```
backend/src/
  CivicPulse.Domain/         Entities, enums, value objects, workflow rules, domain events/guard rules, similarity algorithms
  CivicPulse.Application/    Features/{Auth,Issues,Assignments,Admin,Dashboards,Notifications,Lookups}, DTOs, validators,
                             interfaces, common services (duplicate detection, notifications, audit, image inspection)
  CivicPulse.Infrastructure/ AppDbContext, EF configurations, migrations, DatabaseInitializer (seed), JWT service,
                             refresh token hashing helpers, local file storage, Resend + SMTP email, settings service
  CivicPulse.API/            Controllers, Program.cs pipeline, middleware, SignalR hub, health check, Swagger
```

Deeper dives:

- [System architecture](docs/architecture/system-architecture.md)
- [Database & ERD](docs/database/ERD.md)
- [API guide](docs/api/API-GUIDE.md)
- [Development setup](docs/development/SETUP.md)

---

## Repository structure

```
CivicPulse/
├── backend/
│   ├── CivicPulse.sln
│   ├── Directory.Build.props
│   ├── Dockerfile
│   ├── dotnet-tools.json
│   ├── src/
│   │   ├── CivicPulse.API/
│   │   ├── CivicPulse.Application/
│   │   ├── CivicPulse.Domain/
│   │   └── CivicPulse.Infrastructure/
│   └── tests/
│       ├── CivicPulse.UnitTests/
│       └── CivicPulse.IntegrationTests/
├── frontend/
│   ├── Dockerfile
│   ├── nginx.conf
│   ├── vercel.json
│   ├── package.json
│   ├── vite.config.ts
│   └── src/
│       ├── components/{common,issues,layout,map,ui}/
│       ├── contexts/{AuthContext,NotificationContext}.tsx
│       ├── hooks/
│       ├── lib/{api,endpoints,types,utils}.ts
│       └── pages/{public,citizen,dashboard,admin}/
├── docs/
│   ├── architecture/system-architecture.md
│   ├── database/ERD.md
│   ├── api/API-GUIDE.md
│   ├── development/SETUP.md
│   └── screenshots/
├── .github/workflows/ci.yml
├── docker-compose.yml
├── render.yaml
├── .env.example
├── .gitignore
└── README.md
```

---

## Screenshots

Real screenshots captured in Chromium from the live demo at https://civicpulse-kappa.vercel.app (signed in as the
administrator, with one completed test report and one new citizen report in the database).

| Landing page (`/`) | Admin dashboard (`/dashboard`) |
| --- | --- |
| ![Landing page](docs/screenshots/landing.jpg) | ![Admin dashboard](docs/screenshots/admin-dashboard.jpg) |

| Issue details (`/issues/:id`) | Community map (`/map`) |
| --- | --- |
| ![Issue details](docs/screenshots/issue-detail.jpg) | ![Community map](docs/screenshots/community-map.jpg) |

| Admin — users (`/admin/users`) | Admin — system settings (`/admin/settings`) |
| --- | --- |
| ![Admin users](docs/screenshots/admin-users.jpg) | ![System settings](docs/screenshots/admin-settings.jpg) |

The issue-details capture shows a small test PNG uploaded through the real multipart upload pipeline (served back
through `/uploads/...`), the Leaflet/OpenStreetMap location map and the append-only status history.

---

## Database overview

- **PostgreSQL** with EF Core code-first migrations (`backend/src/CivicPulse.Infrastructure/Persistence/Migrations`).
- **Primary keys are GUIDs** generated in the application (`Guid.NewGuid()`), timestamps are **UTC** (`DateTime` with
  `DateTimeKind.Utc` validated by the domain).
- **Optimistic concurrency**: `Issue.Version` (integer token) and `RefreshToken.RevokedAt` are concurrency tokens.
- **Cascade / restrict strategy**: child records owned by an issue (`IssueImages`, `IssueAssignments`,
  `IssueStatusHistory`, `IssueComments`) cascade with the issue; user/role references on issues and history are
  `Restrict` so audit history cannot be orphaned; notifications cascade from the user and `SET NULL` from the issue;
  audit logs deliberately have no FK to users so they survive account removal.
- **Unique constraints**: issue reference number, department name/code, category name, refresh token hash.
- **Indexes** cover list/filter paths: issue status, category+created, department+status, assignee+status,
  reporter+created, coordinates, unread notifications, audit action/time, and assignment lookups.
- **Seeding** on startup (idempotent): roles, five departments, seven categories, default settings, optional bootstrap
  administrator from configuration. On Npgsql the initializer runs `MigrateAsync()`; tests use `EnsureCreated()`.

Core tables: `AspNetUsers` (+ Identity role/claim/login/token tables), `Departments`, `IssueCategories`, `Issues`,
`IssueImages`, `IssueAssignments`, `IssueStatusHistory`, `IssueComments`, `Notifications`, `RefreshTokens`,
`SystemSettings`, `AuditLogs`, `IssueReferenceCounters`.

See **[docs/database/ERD.md](docs/database/ERD.md)** for the full Mermaid ER diagram, column notes, indexes and delete
behaviour.

---

## Installation

### Prerequisites

| Tool | Version used / recommended | Notes |
| --- | --- | --- |
| .NET SDK | **10.0.405** (any 10.0.x feature band) | `dotnet --list-sdks` must show `10.0.x` — the solution targets `net10.0`. |
| Node.js | **22.x** (20+ should work) | `node --version` |
| npm | 10+ (9.8.1 was used in development) | comes with Node.js |
| PostgreSQL | 17 (16+ expected to work) | only needed for local backend development; Docker Compose provides it. |
| Docker + Docker Compose | recent Docker Engine / Compose v2 | optional, for the containerised stack. |
| Git | any recent version | |

### Clone and install

```bash
git clone <your-fork-url> CivicPulse
cd CivicPulse

# Backend
dotnet restore backend/CivicPulse.sln

# Frontend
cd frontend && npm ci && cd ..
```

---

## Environment setup

### Secrets and configuration model

The backend reads configuration from `appsettings.json` plus environment variables (and .NET user secrets in
Development). **Never commit real secrets.** `.env` and `appsettings.*.local.json` are git-ignored.

#### Backend configuration keys

Double underscores (`__`) map to nested configuration sections in environment variables.

| Key | Environment variable | Required | Default / notes |
| --- | --- | --- | --- |
| `ConnectionStrings:DefaultConnection` | `ConnectionStrings__DefaultConnection` | Yes | Npgsql connection string, e.g. `Host=localhost;Port=5432;Database=civicpulse;Username=civicpulse;Password=...` |
| `Jwt:SigningKey` | `Jwt__SigningKey` | Yes | At least 32 characters. Startup fails fast if missing/short. |
| `Jwt:Issuer` / `Jwt:Audience` | `Jwt__Issuer` / `Jwt__Audience` | No | `CivicPulse` / `CivicPulse.Client` |
| `Jwt:AccessTokenMinutes` | `Jwt__AccessTokenMinutes` | No | `15` |
| `Jwt:RefreshTokenDays` | `Jwt__RefreshTokenDays` | No | `7` |
| `Jwt:RefreshTokenCookieName` | `Jwt__RefreshTokenCookieName` | No | `civicpulse_rt` |
| `Seed:AdminEmail` / `Seed:AdminPassword` | `Seed__AdminEmail` / `Seed__AdminPassword` | No | Bootstrap administrator created on first start if both are set. |
| `App:ClientUrl` | `App__ClientUrl` | No | `http://localhost:5173` — used to build password-reset links. |
| `Cors:AllowedOrigins` | `Cors__AllowedOrigins__0`, `__1`, … | No | `http://localhost:5173` in development; set to the deployed web origin. |
| `Storage:UploadPath` | `Storage__UploadPath` | No | `uploads` relative to content root, or absolute. |
| `Storage:RequestPath` | `Storage__RequestPath` | No | `/uploads` |
| `Email:Resend:ApiKey` / `Email:Resend:ApiUrl` | `Email__Resend__ApiKey` / `Email__Resend__ApiUrl` | No | HTTPS transactional email via [Resend](https://resend.com). When the API key is set it takes precedence over SMTP; default URL `https://api.resend.com/emails`. The sender domain must be verified in Resend. |
| `Email:Host`, `Port`, `UserName`, `Password`, `FromAddress`, `FromName`, `UseStartTls` | `Email__Host`, … | No | SMTP fallback used when no Resend API key is set. When neither provider is configured, reset links are logged / returned only in Development. |
| `RateLimiting:AuthPermitsPerMinute` | `RateLimiting__AuthPermitsPerMinute` | No | `10` per IP per minute on auth endpoints. |
| `ReverseProxy:Enabled` | `ReverseProxy__Enabled` | No | `true` in Docker so forwarded headers from nginx are honoured. |
| `Database:SkipInitialization` | `Database__SkipInitialization` | No | `false`; set `true` to skip migrate/seed (e.g. when migrations run separately). |

**Development with user secrets (recommended):**

```bash
cd backend/src/CivicPulse.API
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Host=localhost;Port=5432;Database=civicpulse;Username=civicpulse;Password=your-dev-password"
dotnet user-secrets set "Jwt:SigningKey" "<at-least-32-random-characters>"
dotnet user-secrets set "Seed:AdminEmail" "admin@civicpulse.local"
dotnet user-secrets set "Seed:AdminPassword" "<strong-admin-password>"
```

> On Windows PowerShell quote each `Name`/`Value` pair as shown. The API project already has a `UserSecretsId`.

#### Frontend configuration

Copy `frontend/.env.example` to `frontend/.env.local` if you need to override defaults:

| Variable | Default | Purpose |
| --- | --- | --- |
| `VITE_API_BASE_URL` | empty | Leave empty so the browser calls the same origin (Vite dev proxy or nginx proxy). The refresh cookie is `SameSite=Strict` and requires one origin. |
| `VITE_SIGNALR_URL` | empty | Optional absolute hub URL (for example `https://api.example.com/hubs/notifications`). Set it when `/api` is proxied through a host that cannot forward WebSocket upgrades (as in the Vercel deployment); the backend origin must allow the SPA origin in `Cors:AllowedOrigins`. |
| `VITE_DEV_BACKEND_URL` | `http://localhost:5080` | Backend target for the Vite dev server proxy only. |

#### Docker Compose environment

Copy [`.env.example`](.env.example) to `.env` and replace `POSTGRES_PASSWORD`, `JWT_SIGNING_KEY`,
`SEED_ADMIN_PASSWORD` (and optionally email settings). Compose refuses to start if the required secrets are missing.

---

## How to run the backend

### 1. Make sure PostgreSQL is running

Use the Compose database only:

```bash
docker compose up -d postgres
```

or point `ConnectionStrings:DefaultConnection` at any local PostgreSQL instance.

### 2. Apply migrations and seed

The API runs migrations and seeding automatically on startup when `Database:SkipInitialization` is `false`
(the default), so no separate step is required. To apply them manually:

```bash
cd backend
dotnet tool restore
dotnet ef database update --project src/CivicPulse.Infrastructure --startup-project src/CivicPulse.API
```

### 3. Start the API

```bash
cd backend
dotnet run --project src/CivicPulse.API
```

- API base URL: `http://localhost:5080`
- Swagger UI (Development only): `http://localhost:5080/swagger`
- Health check: `http://localhost:5080/health`

---

## How to run the frontend

```bash
cd frontend
npm ci
npm run dev
```

Open `http://localhost:5173`. The Vite dev server proxies `/api`, `/hubs`, `/uploads` and `/health` to
`http://localhost:5080` (configurable via `VITE_DEV_BACKEND_URL`), so the browser sees a single origin.

Other scripts:

```bash
npm run typecheck   # strict TypeScript project build with no emit
npm run build       # typecheck + production bundle in dist/
npm run preview     # serve the production build on http://localhost:4173
```

**First login:** if you configured `Seed:AdminEmail` / `Seed:AdminPassword`, sign in with those credentials. Create a
citizen account from `/register`, then use the admin account to create staff/manager users under **Users** or let
citizens self-register.

---

## How to run with Docker

```bash
cp .env.example .env
# edit .env and replace all placeholder secrets
docker compose up --build -d
```

| Service | Address | Notes |
| --- | --- | --- |
| Frontend (nginx) | http://localhost:3000 | Serves the SPA and proxies `/api`, `/hubs`, `/uploads`, `/health` to the backend. |
| Backend API | http://localhost:5080 | Direct access for debugging/health checks. **Swagger is disabled in Production**; use Development mode or the API guide for endpoint reference. |
| PostgreSQL | `127.0.0.1:5432` | Published on loopback only; credentials from `.env`. |

```bash
docker compose ps            # service + health status
docker compose logs -f backend
docker compose down          # stop (volumes preserved)
docker compose down -v       # stop and delete database/uploads volumes (destructive)
```

The backend container is a non-root user, runs with `ASPNETCORE_ENVIRONMENT=Production`, applies migrations and
seeding on start, stores uploads in the `backend-uploads` volume and logs in `backend-logs`. Both images define
health checks; `frontend` waits for the backend health check and the backend waits for PostgreSQL.

For a public deployment, terminate TLS at a load balancer or reverse proxy in front of the frontend (or extend the
nginx config with certificates), set `APP_CLIENT_URL` to the public HTTPS URL, and keep `.env` out of source control.

---

## How to execute tests

```bash
# Everything (unit + integration)
dotnet test backend/CivicPulse.sln

# Individually
dotnet test backend/tests/CivicPulse.UnitTests/CivicPulse.UnitTests.csproj
dotnet test backend/tests/CivicPulse.IntegrationTests/CivicPulse.IntegrationTests.csproj

# Frontend static verification
cd frontend && npm run typecheck && npm run build
```

**What is covered**

- **Unit tests (103)** — issue creation invariants, status transition table and role permissions, reopen window,
  assignment rules, geo distance/bounding box, text similarity, duplicate candidate scoring helpers, FluentValidation
  validators for auth/issue/assignment/admin requests, entity behaviours (refresh token rotation reuse, notification
  read state, department/category updates, system settings).
- **Integration tests (40)** — boot the real API pipeline with `WebApplicationFactory` against private in-memory
  SQLite databases (no PostgreSQL required): registration/login/refresh/logout/revocation and rate limiting, password
  reset, profile/password changes, authorization and resource isolation between citizens/staff/managers/admins,
  issue creation/filtering/pagination/map privacy rounding, image upload validation, status workflow and history,
  comments/internal notes visibility, duplicate detection, assignments and reassignment, notifications access
  control, admin user/department/category/settings/audit endpoints, dashboard analytics, security headers and error
  shapes.

**Last verified locally (2026-12-31, .NET SDK 10.0.405, Windows):**

```
UnitTests:         Passed: 103, Failed: 0, Skipped: 0
IntegrationTests:  Passed: 40,  Failed: 0, Skipped: 0
Frontend:          tsc -b + vite build succeeded
EF migration:      idempotent Npgsql script generated (20 CREATE TABLE, 39 CREATE INDEX)
```

See [Current verification status](#current-verification-status) for what was **not** executed.

---

## API documentation

- **Interactive Swagger UI** (Development): `http://localhost:5080/swagger`
- **OpenAPI document**: `http://localhost:5080/swagger/v1/swagger.json`
- **Written guide**: [docs/api/API-GUIDE.md](docs/api/API-GUIDE.md) — every endpoint, roles, request bodies, status
  codes, error format, status workflow table and SignalR event contract.

Conventions:

- All routes are versioned under `/api/v1/...` (URL segment versioning).
- JSON is camelCase; enums are **string** values (`"Submitted"`, `"UnderReview"`, `"Critical"`, …).
- Authentication: `Authorization: Bearer <accessToken>`. Refresh tokens are delivered only as an HttpOnly,
  `SameSite=Strict` cookie scoped to `/api/v1/auth` (never in the response body).
- List endpoints accept `page`, `pageSize` (max 100), `sortBy`, `sortDirection` (`asc`/`desc`) plus resource filters.
- Paged responses: `{ items, page, pageSize, totalCount, totalPages, hasPreviousPage, hasNextPage }`.
- Errors use RFC 7807 `application/problem+json` with `title`, `status`, `detail`, `instance`, `traceId` and, for
  validation failures, an `errors` map. Internal exception details are never returned.
- Rate limit exceeded returns `429` with a problem+json body.

---

## CI/CD

[`.github/workflows/ci.yml`](.github/workflows/ci.yml) runs on pushes/PRs to `main` and manual dispatch:

1. **Backend** — checkout, set up .NET `10.0.x`, `dotnet restore`, `dotnet build -c Release --no-restore`,
   `dotnet test -c Release --no-build` (unit + integration), upload `.trx` results as an artifact.
2. **Frontend** — checkout, Node 22 with npm cache, `npm ci`, `npm run typecheck`, `npm run build`.
3. **Docker** (after both pass) — validate `docker compose --env-file .env.example config`, build backend and frontend
   images to prove the Dockerfiles work.

The workflow has read-only repository permissions and uses concurrency cancellation for superseded runs. All three
jobs passed on every push since the initial commit (first run `52946330394`, 2m14s).

**Deployment**

- **Frontend — Vercel:** the `civicpulse` project is connected to this repository (`main` = production, Root Directory
  `frontend`, framework Vite). Pushes to `main` deploy automatically. `frontend/vercel.json` rewrites `/api/*`,
  `/uploads/*` and `/health` to the backend origin and falls back to `/index.html` for SPA routes. Production
  environment variable `VITE_SIGNALR_URL` points the SignalR hub directly at the backend.
- **Backend — Railway (current live deployment):** Railway project `civicpulse` contains two services:
  - `Postgres` — Railway managed PostgreSQL with a 0.5 GB volume.
  - `civicpulse-api` — Docker build of `backend/Dockerfile` (root directory `backend`, health check `GET /health` on
    port `8080`, restart on failure, free plan). The Dockerfile already listens on `$PORT` when the platform provides
    one and defaults to `8080` for Docker Compose.
  - Service variables: `ConnectionStrings__DefaultConnection` (built from `Postgres` reference variables `PGHOST`,
    `PGPORT`, `PGDATABASE`, `PGUSER`, `PGPASSWORD` over Railway's private network), `Jwt__SigningKey` (generated,
    never in the repo), `Jwt__Issuer`, `Jwt__Audience`, `Seed__AdminEmail` / `Seed__AdminPassword`, `App__ClientUrl`,
    `Cors__AllowedOrigins__0`, `ReverseProxy__Enabled=true`, `RateLimiting__AuthPermitsPerMinute=10`,
    `Storage__UploadPath=/app/uploads`, `Email__Resend__ApiKey` (secret, never committed), `Email__FromAddress`
    (`no-reply@civicpulse.cloud-url.net`), `Email__FromName=CivicPulse` and `ASPNETCORE_ENVIRONMENT=Production`.
    Outbound email uses Resend's HTTPS API because Railway's free plan blocks outbound SMTP; the sending domain is
    verified in Resend with DKIM/SPF records hosted on the free ClouDNS zone `civicpulse.cloud-url.net`.
  - Public origin `https://civicpulse-api-production-a58a0358.up.railway.app`; Vercel rewrites in
    `frontend/vercel.json` and Vercel production env `VITE_SIGNALR_URL` point at it. Redeploy backend changes with
    `railway up . --path-as-root --service civicpulse-api` after linking the project (`railway link`).
- **Alternative — Render Blueprint (not applied):** [`render.yaml`](render.yaml) still describes a free Render
  PostgreSQL database plus Docker web service (`civicpulse-api-jeewanthajay`) with the same `backend/Dockerfile`.
  Render's API returned `402 Payment Required` for free resources because the workspace has no payment method, so
  the live demo uses Railway instead.

---

## Security highlights

- Server-side authorization on **every** endpoint with role policies plus resource-based checks (`IssueAccessPolicy`)
  so citizens only see their own reports, staff only see assigned work, and managers only see their department
  (plus unassigned triage items).
- Access tokens are short-lived JWTs with a security-stamp claim checked against the user record on every request —
  deactivation, role changes, password changes and logout revoke access immediately.
- Refresh tokens are random 256-bit values stored only as SHA-256 hashes, rotated on every use; presenting a revoked
  token revokes the whole token family (reuse detection). Logout and password reset revoke active tokens.
- Refresh cookie is HttpOnly, `SameSite=Strict`, `Secure` when the request is HTTPS, and path-scoped to `/api/v1/auth`.
- Passwords are hashed by ASP.NET Core Identity with a strong policy (8+ chars, upper, lower, digit, symbol).
- Input validation with FluentValidation on every command/query payload plus domain invariants; mass assignment is
  avoided through explicit request records.
- Image uploads are restricted by count, size, declared content type, extension **and** magic-byte inspection; files
  are stored under random server-generated names (no user-controlled paths) and served with `nosniff`.
- Auth endpoints are rate limited per IP (fixed window). CORS allows only configured origins with credentials.
- Security headers are applied on every response: `X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY`,
  `Referrer-Policy: no-referrer`, `Permissions-Policy`, `Cross-Origin-Resource-Policy: same-origin`,
  `Cache-Control: no-store` on `/api` paths, and HSTS in Production. The ASP.NET Core `Server` header is disabled.
- Serilog request logging excludes sensitive values; credentials, access tokens and refresh tokens are never logged.
- EF Core uses parameterized queries; no raw SQL string interpolation.
- Secrets only via environment variables / user secrets; `.env` and local settings are git-ignored.
- Audit logs record administrative and workflow-sensitive actions with actor and IP address.

---

## Engineering decisions

| Decision | Rationale |
| --- | --- |
| **Modular monolith + Clean Architecture** | A single deployable keeps operations simple for a municipal product while enforcing boundaries that allow modules to be extracted later if scale demands it. |
| **Custom CQRS dispatcher (`ISender`)** | A tiny handler abstraction avoids a heavyweight mediator dependency and keeps request pipelines explicit and testable. |
| **No generic repository** | Handlers use `IAppDbContext` directly with EF Core; queries stay expressive and avoid leaky abstractions. |
| **EF Core + PostgreSQL** | Strong relational integrity for workflow/audit data, geospatial-friendly numeric coordinates, mature Npgsql provider. |
| **Native `fetch` typed client instead of Axios; custom `useLoad` hook instead of TanStack Query** | The app needs a single-origin API client with token refresh-and-retry and simple page-level loading. The custom layer is ~250 lines, fully typed, and removes runtime dependencies. TanStack Query remains a straightforward upgrade if cache-heavy client state is needed. |
| **Controlled forms with explicit rules instead of React Hook Form + Zod** | Validation rules are enforced authoritatively on the server (FluentValidation); the client mirrors them for immediate feedback. Avoiding duplicated schema definitions keeps behaviour aligned with API error mapping (`ProblemDetails.errors` surfaced per field). |
| **Decimal coordinates stored as `double precision`** | Sufficient precision for civic issue mapping (sub-centimetre), simple geo math, and allows bounding-box index usage. |
| **Status history as append-only rows** | Transparency and auditability; the issue row stores current state, history stores every transition with actor/remarks. |
| **Duplicate detection is advisory** | Citizens and staff review candidates; automatic merging risks losing distinct reports and is intentionally omitted. |
| **Coordinates rounded on the public map endpoint** | Protects reporter privacy while preserving neighbourhood-level usefulness. Rejected issues are excluded from the map. |
| **UTC everywhere** | Domain constructors reject non-UTC `DateTime`; the frontend formats to local time. |
| **In-memory SQLite for integration tests** | Fast, hermetic tests of the full ASP.NET pipeline; PostgreSQL-specific behaviour is validated by generating migration SQL and exercised in Compose deployments. |

---

## Current verification status

**Verified on 2026-12-31 – 2027-01-01 (Windows, .NET SDK 10.0.405, Node 22.20.0, npm 9.8.1):**

*Build, tests and CI*

- `dotnet restore backend/CivicPulse.sln` — succeeded.
- `dotnet build backend/CivicPulse.sln -c Debug` — **0 errors** (103 analyzer warnings, mostly `CA1848`/`CA1861`/
  `CA1873` logging and migration constant-array suggestions; no functional issues).
- `dotnet test` — **103 unit + 43 integration passed, 0 failed, 0 skipped** (including 3 tests for the Resend HTTPS
  sender: payload/auth headers, provider rejection handling, and missing-key behaviour).
- `npm run typecheck` and `npm run build` in `frontend/` — succeeded; route-level code splitting applied.
- `dotnet ef migrations script --idempotent` — succeeded (20 tables, 39 indexes in generated SQL).
- `docker compose --env-file .env.example config --quiet` — succeeded (valid Compose definition).
- **GitHub Actions CI** — all three jobs (backend build + tests, frontend typecheck + build, Docker image builds)
  passed on every push (`52946330394`, `52946817577`, `52948876640`, and the run for `51f45f8`). The `docker` job
  builds both Dockerfiles in CI.

*Live runtime on Railway (current deployment)*

- Railway project `civicpulse` hosts the `Postgres` service and the `civicpulse-api` Docker service built from
  `backend/Dockerfile` (root directory `backend`, health check `/health`). The deploy log showed all EF Core
  migrations applied, roles/departments/categories/settings and the bootstrap administrator seeded, then
  `Now listening on: http://[::]:8080`, `Application started`, and `HTTP GET /health responded 200`; the Railway
  deployment reached `SUCCESS`.
- `https://civicpulse-api-production-a58a0358.up.railway.app/health` returned `200` with `database: Healthy`; direct
  admin login returned `200` with a refresh cookie; a CORS preflight from the Vercel origin returned `204` with
  matching `Access-Control-Allow-Origin` and credentials allowed.
- **Live forgot-password email (Resend HTTPS, 2027-01-01):** the sending domain `civicpulse.cloud-url.net` reached
  `verified` in Resend (DKIM TXT + SPF CNAME records on ClouDNS). Through the live Vercel proxy, a newly registered
  citizen requested a password reset: the API returned `200` with the generic message and no `resetLink`, Resend
  delivered the email from `no-reply@civicpulse.cloud-url.net` to a real mailbox, the link pointed at
  `https://civicpulse-kappa.vercel.app/reset-password?...`, `POST /api/v1/auth/reset-password` returned `200`, login
  with the new password succeeded, the old password was rejected (`401`), and unknown addresses still returned the
  generic `200` with no `resetLink` (13/13 assertions passed). The Railway API was redeployed via `railway up` and
  reached `SUCCESS`.
- After the Vercel production deployment for commit `a568c51` became `READY`, the full workflow was exercised through
  the Vercel proxy (`https://civicpulse-kappa.vercel.app`), all assertions passing: health; SPA fallback routes;
  admin login with refresh cookie; staff user creation; citizen registration; category and department lookups; issue
  creation (`CP-2026-000001`); multipart PNG upload and retrieval through `/uploads`; comment; status transitions
  `Submitted → UnderReview → Approved` (admin), assignment to a staff member (`Assigned`),
  `Assigned → InProgress → Resolved` (staff); reporter resolution confirmation; notifications; history; map
  (privacy-rounded point + density cell); paged issue list; admin dashboard; refresh-token rotation via cookie;
  SignalR negotiate; logout cookie clearing.
- **Browser walkthrough (Chromium)** on the live link against the Railway backend: admin login, admin dashboard with
  charts showing the seeded issue, session restored after a full page reload through the refresh cookie, and the
  live SignalR WebSocket connected to `wss://civicpulse-api-production-a58a0358.up.railway.app/hubs/notifications`
  (negotiate + WebSocket seen in the browser network log).
- **Real-time**: while the admin dashboard was open, a citizen report (`CP-2026-000002`) submitted through the live
  API appeared without reloading — the dashboard's `TOTAL ISSUES` counter changed from `1` to `2` after the SignalR
  event. On the earlier tunnel-hosted run the same flow also updated the unread badge `1 → 2` and showed the
  "New issue reported" toast.
- Earlier in the session the same API build was also run locally in `Production` against PostgreSQL 17.12 and the
  same browser walkthrough (issue detail with uploaded image and OpenStreetMap tiles, community map with Leaflet
  markers, admin users and settings pages, toast/badge real-time update) was verified; the committed screenshots
  were captured from that live demo.

**Not verified (honest gaps):**

- **SMTP fallback delivery** — the live demo uses Resend over HTTPS because Railway's free plan blocks outbound SMTP.
  The SMTP code path remains available as a fallback and is covered by the existing tests/configuration, but it was
  not exercised against a live SMTP server in this run.
- **Local `docker compose up` and local Docker image builds** — the Docker daemon was not running on this machine.
  Both images were built successfully in GitHub Actions, and the Compose definition was validated with
  `docker compose config`, but the containerised stack was not started locally.
- **Render Blueprint** — `render.yaml` was not applied because Render's API rejected free resource creation with
  `402 Payment Required` (a payment method is required on the workspace). Railway is used instead.
- **Rate-limit 429 responses in the live environment** — covered by integration tests, not triggered against the
  live deployment (auth limit is 10/min by default).
- **Railway free-plan limits** — the 5–10 minute idle sleep / cold-start timing was not benchmarked, and the backend's
  push-to-deploy GitHub integration is not connected (the API service was deployed with `railway up`). Uploaded files
  are stored on the API container's ephemeral filesystem and will not survive a redeploy or restart.

---

## Contribution guidelines

1. **Branching** — use short-lived feature branches (`feat/...`, `fix/...`, `docs/...`) and open a pull request
   against `main`. CI must be green before merging.
2. **Architecture** — respect the dependency rule. Domain must stay framework-free; business rules belong in domain
   entities or application handlers, never in controllers or React components.
3. **Backend style** — nullable reference types enabled; async I/O with `CancellationToken` propagation; records for
   DTOs and requests; FluentValidation validators for every request; keep controllers thin and under ~15 actions.
4. **Frontend style** — strict TypeScript (no `any` unless justified), reuse the existing `components/ui` primitives,
   keep API calls in `lib/endpoints.ts`, keep page state in hooks/components, and ensure keyboard/focus accessibility.
5. **Database changes** — add an EF Core migration (`dotnet ef migrations add <Name> --project src/CivicPulse.Infrastructure --startup-project src/CivicPulse.API`), include indexes and delete behaviours deliberately, and update `docs/database/ERD.md`.
6. **Tests** — new domain rules need unit tests; new endpoints or authorization paths need integration tests. State
   clearly what you ran.
7. **Security** — never log credentials/tokens, never commit secrets, validate all input server-side, and add
   authorization attributes/policies to new endpoints.
8. **Commits** — conventional, imperative subject lines (for example `feat(issues): add reopen window validation`);
   keep changes focused.
9. **Documentation** — update README/docs when behaviour, configuration or setup changes.

---

*CivicPulse — built as a serious, maintainable portfolio project. Actual verification status is documented above;
nothing is claimed to be tested or deployed unless it was executed.*
