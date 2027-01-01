# CivicPulse — System Architecture

This document describes how CivicPulse is structured, how a request travels through the system, and the reasoning
behind the main architectural choices.

## 1. Goals and constraints

| Goal | How the architecture supports it |
| --- | --- |
| Transparent issue resolution | Every status transition is persisted in `IssueStatusHistory` with actor, UTC timestamp and remarks. |
| Secure multi-role access | Role policies on controllers + resource-based `IssueAccessPolicy` evaluated in every issue handler. |
| Real-time communication | SignalR hub authenticated with the same JWT; messages addressed to individual users only. |
| Maintainability | Clean Architecture layers with one-way dependencies; features grouped vertically in the Application project. |
| Testability | Domain logic is pure C#; application handlers depend on interfaces; integration tests boot the real pipeline on SQLite. |
| International readiness | No hardcoded country logic; departments, categories, duplicate thresholds and reopen windows are data/configuration. |
| Operational simplicity | One API container, one nginx frontend container, one PostgreSQL container. No microservice overhead. |

## 2. Context diagram

```mermaid
flowchart LR
    Citizen["Citizen (browser)"]
    Staff["Staff (browser)"]
    Manager["Department Manager (browser)"]
    Admin["Administrator (browser)"]

    subgraph CivicPulse["CivicPulse deployment"]
        Web["Frontend<br/>React SPA served by nginx<br/>reverse proxy for same-origin API"]
        API["Backend<br/>ASP.NET Core 10 Web API<br/>REST + SignalR"]
        DB[("PostgreSQL 17")]
        Files[("Uploads volume")]
    end

    Email["Resend HTTPS API (or SMTP fallback, optional)"]
    OSM["OpenStreetMap tile servers"]

    Citizen --> Web
    Staff --> Web
    Manager --> Web
    Admin --> Web
    Web --> API
    API --> DB
    API --> Files
    API -. password reset email .-> Email
    Web -. map tiles .-> OSM
```

- The browser only talks to the nginx origin. nginx serves static assets and proxies `/api/`, `/hubs/`, `/uploads/`
  and `/health` to the backend container. This keeps the refresh cookie `SameSite=Strict` functional with no CORS
  pre-flights.
- Map tiles are loaded directly from OpenStreetMap by Leaflet in the browser (no API key required for light use;
  review OSM's tile usage policy for production traffic).
- Email is optional. Resend's HTTPS API is preferred because managed platforms such as Railway's free plan block
  outbound SMTP; SMTP remains available as a fallback when `Email:Resend:ApiKey` is not set. Without either provider,
  password-reset links are logged and (in Development only) returned in the API response for local testing.

## 3. Container / component view

```mermaid
flowchart TB
    subgraph Backend["CivicPulse.API (ASP.NET Core 10)"]
        direction TB
        PIPE["Middleware pipeline<br/>ExceptionHandling → SecurityHeaders → StatusCodePages → Serilog → HSTS → Routing → CORS → RateLimiter → AuthN → AuthZ"]
        CTRLS["Controllers<br/>Auth · Issues · Assignments · Dashboards · Notifications · Admin · Lookups"]
        SIGNALR["NotificationHub (/hubs/notifications)"]
        HEALTH["/health health check"]
        DI["Composition root<br/>Program.cs"]
    end

    subgraph Application["CivicPulse.Application"]
        DISPATCH["ISender + ValidationDecorator"]
        HANDLERS["Feature handlers<br/>Auth · Issues · Assignments · Dashboards · Admin · Notifications · Lookups"]
        APPSVC["Common services<br/>DuplicateDetectionService · NotificationService · AuditService · ImageFileInspector"]
        IFACES["Interfaces<br/>IAppDbContext · ICurrentUser · IJwtTokenService · IFileStorage · IEmailService · ISettingsService · IRealtimeNotifier"]
    end

    subgraph Domain["CivicPulse.Domain"]
        AGG["Aggregates & entities<br/>Issue · Department · IssueCategory · Notification · RefreshToken · …"]
        RULES["IssueWorkflow · GeoMath · TextSimilarity<br/>GeoCoordinate value object · domain exceptions"]
    end

    subgraph Infra["CivicPulse.Infrastructure"]
        EFC["AppDbContext + IEntityTypeConfiguration + Migrations"]
        INIT["DatabaseInitializer (migrate + seed)"]
        JWTSVC["JwtTokenService"]
        STORSVC["LocalFileStorage"]
        MAILSVC["SmtpEmailService"]
        SETSVC["SettingsService (cached)"]
        REFGEN["ReferenceNumberGenerator"]
    end

    PG[("PostgreSQL")]
    DISK[("uploads/")]

    PIPE --> CTRLS
    PIPE --> SIGNALR
    CTRLS --> DISPATCH --> HANDLERS
    HANDLERS --> APPSVC
    HANDLERS --> RULES
    HANDLERS --> IFACES
    AGG --> RULES
    IFACES -. implemented by .-> EFC
    IFACES -. implemented by .-> JWTSVC
    IFACES -. implemented by .-> STORSVC
    IFACES -. implemented by .-> MAILSVC
    IFACES -. implemented by .-> SETSVC
    EFC --> PG
    STORSVC --> DISK
    INIT --> PG
```

### Project responsibilities

| Project | Target | References | Contains |
| --- | --- | --- | --- |
| `CivicPulse.Domain` | `net10.0` | none | Entities with invariants, enums, value objects (`GeoCoordinate`), domain exceptions, `IssueWorkflow`, `GeoMath`, `TextSimilarity`, `AppRoles`, `SystemSettingKeys`. |
| `CivicPulse.Application` | `net10.0` | Domain | CQRS requests/handlers, DTOs, FluentValidation validators, mapping extensions, common interfaces, `IssueAccessPolicy`, duplicate detection, notification orchestration, audit helper, image inspection. |
| `CivicPulse.Infrastructure` | `net10.0` | Application | EF Core `AppDbContext` + configurations + migrations, `DatabaseInitializer`, Identity stores, JWT token service, refresh-token hashing, local file storage, Resend HTTPS + SMTP email, settings cache, reference number generator. |
| `CivicPulse.API` | `net10.0` | Application, Infrastructure | Controllers (thin adapters), `Program.cs`, middleware, SignalR hub + `IUserIdProvider`, health check, Swagger, rate limiter, CORS, current-user accessor. |

The API references Infrastructure only for dependency injection composition; no controller touches EF Core or
infrastructure types directly.

## 4. Request lifecycle

```mermaid
sequenceDiagram
    autonumber
    participant B as Browser (SPA)
    participant N as nginx
    participant A as ASP.NET Core pipeline
    participant C as Controller
    participant V as FluentValidation decorator
    participant H as Command/Query handler
    participant D as Domain aggregate
    participant E as EF Core / PostgreSQL
    participant S as SignalR notifier

    B->>N: HTTPS request (Bearer access token)
    N->>A: proxy /api/v1/...
    A->>A: ExceptionHandling → SecurityHeaders → StatusCodePages → Routing → CORS → RateLimiter → JWT AuthN → AuthZ
    A->>C: route to action
    C->>V: ISender.Send(request)
    V->>V: run all validators; throw ValidationException on failure
    V->>H: validated request
    H->>E: load needed data (AsNoTracking for reads)
    H->>H: resource authorization (IssueAccessPolicy)
    H->>D: invoke behaviour (e.g. Issue.ChangeStatus)
    D-->>H: state changed + history recorded, or domain exception
    H->>E: SaveChangesAsync (transaction where needed)
    H->>S: push notification(s) after commit
    H-->>C: DTO
    C-->>B: 200/201 JSON (or ProblemDetails via middleware)
```

**Error handling.** `ExceptionHandlingMiddleware` maps domain/application exceptions to RFC 7807 responses:

| Exception | HTTP status | Notes |
| --- | --- | --- |
| `ValidationException` | 400 | `errors` map keyed by camelCase property name |
| `DomainException`, `BadRequestException` | 400 | Message is safe to show to the user |
| `UnauthorizedException` | 401 | Invalid credentials, expired/reused refresh token |
| `ForbiddenException` | 403 | Resource-level denial |
| `NotFoundException` | 404 | Missing or inaccessible resource (some flows return 404 deliberately to avoid leaking existence) |
| `InvalidStatusTransitionException` | 409 | Illegal workflow jump |
| `ConflictException`, `DbUpdateConcurrencyException` | 409 | Duplicate unique value or concurrent modification |
| anything else | 500 | Generic message to the client; full exception logged with trace id |

## 5. Authentication & session design

```mermaid
sequenceDiagram
    autonumber
    participant U as Browser
    participant API as AuthController + handlers
    participant ID as Identity (UserManager)
    participant DB as RefreshTokens table

    U->>API: POST /api/v1/auth/login { email, password }
    API->>ID: FindByEmail + CheckPasswordAsync (rate limited 10/min/IP)
    ID-->>API: user + roles + security stamp
    API->>API: create JWT (sub, role, sst, name; 15 min)
    API->>DB: store SHA-256 hash of new refresh token + family id (7 days)
    API-->>U: 200 { accessToken, expiresAtUtc, user } + Set-Cookie civicpulse_rt (HttpOnly, SameSite=Strict, Path=/api/v1/auth)

    Note over U: Access token kept in memory only (never localStorage). On page reload the SPA calls /auth/refresh.

    U->>API: POST /api/v1/auth/refresh (cookie sent automatically)
    API->>DB: look up hash; reject if missing/expired/revoked
    alt token already revoked (reuse)
        API->>DB: revoke every active token in the family; audit event
        API-->>U: 401 (cookie cleared)
    else valid
        API->>DB: revoke old token ("Rotated"), insert replacement in same family
        API-->>U: 200 new access token + rotated cookie
    end

    U->>API: POST /api/v1/auth/logout (Bearer token + cookie)
    API->>DB: revoke token family
    API->>ID: rotate security stamp (immediately invalidates all access tokens)
    API-->>U: 204 + cookie cleared
```

- **JWT claims**: `sub` (user id), `role`, `sst` (security stamp), `name`, `email`, `jti`. Validation checks signature,
  issuer, audience, lifetime and that the security stamp still matches the database user and the account is active.
- **Concurrency safety**: `RefreshTokens.RevokedAt` is an optimistic concurrency token. Two simultaneous refreshes of
  the same token cause one to fail with a concurrency exception; the handler treats this as reuse and revokes the
  family.
- **Refresh token storage**: only a SHA-256 hash is stored (`TokenHash`, unique index); the raw value exists only in
  the cookie. Replaced tokens reference their successor hash (`ReplacedByTokenHash`).
- **Passwords**: Identity's default PBKDF2 hasher, policy: length ≥ 8, uppercase, lowercase, digit, non-alphanumeric,
  unique email, no confirmed-email requirement.

## 6. Authorization model

Two layers, both enforced server-side:

1. **Role policies** (`Program.cs`):
   - `AdminOnly` → `Admin`
   - `ManagerOrAdmin` → `DepartmentManager`, `Admin`
   - `StaffOrAbove` → `Staff`, `DepartmentManager`, `Admin`
   - All other controllers require an authenticated user (`[Authorize]`), except `/auth/register|login|refresh|logout|forgot-password|reset-password` and `/health`.
2. **Resource-based policy** (`CivicPulse.Application.Common.Security.IssueAccessPolicy`):

| Capability | Citizen | Staff | Department Manager | Admin |
| --- | --- | --- | --- | --- |
| View issue | Reporter only | Assigned staff only | Issues in own department, plus unassigned (`DepartmentId = null`) for triage | All |
| Edit details | Reporter, while `Submitted` | – | – | – |
| Upload images | Reporter while `Submitted`/`UnderReview`/`Reopened` | Assigned, status not `Rejected` | Visible issues not `Rejected` | All |
| Comment | Reporter | Assigned only | Visible issues | All |
| Internal notes | Never | Yes (visible issues) | Yes | Yes |
| Assign / reassign | – | – | Own department (or unassigned) issues in `Approved`/`Reopened`/`Assigned`/`InProgress` | All issues in those statuses |
| Change status | Reopen own resolved issue within window (and confirm resolution) | `Assigned → InProgress`, `InProgress → Resolved` | Visible issues per workflow | All per workflow |
| View duplicate candidates | Reporter | Assigned | Visible | All |

`IssuePermissionDto` exposes the computed capabilities to the frontend so buttons match the backend, but the frontend
never makes authorization decisions on its own.

## 7. Issue state machine

```mermaid
stateDiagram-v2
    [*] --> Submitted: citizen reports
    Submitted --> UnderReview: manager/admin
    Submitted --> Rejected: manager/admin
    UnderReview --> Approved: manager/admin
    UnderReview --> Rejected: manager/admin
    Approved --> Assigned: assignment workflow (manager/admin)
    Assigned --> InProgress: assigned staff (or manager/admin)
    InProgress --> Resolved: assigned staff (or manager/admin)
    Resolved --> Reopened: reporter within reopen window (or manager/admin)
    Reopened --> UnderReview: manager/admin
    Reopened --> Assigned: assignment workflow
    Rejected --> [*]
    Resolved --> Resolved: reporter confirms, stays Resolved

    note right of Resolved
      ResolvedAt is set; ResolutionConfirmedAt is cleared.
      Reopen allowed for ReopenWindowDays (default 14).
    end note

    note right of Reopened
      ResolvedAt and ResolutionConfirmedAt are cleared.
    end note
```

Rules are defined once in `CivicPulse.Domain.Workflows.IssueWorkflow` and enforced in `Issue.ChangeStatus`.

## 8. Assignment workflow

- `POST /api/v1/assignments` (manager/admin): validates the issue is in `Approved`, `Reopened`, `Assigned` or
  `InProgress`; validates the staff member is active and belongs to the chosen department; closes any active
  assignment (`IsActive = false`, `EndedAt = now`) and creates a new active one; calls `Issue.Assign(...)`.
- When the issue was `Approved` or `Reopened`, `Issue.Assign` applies the `Assigned` status transition and records
  history. Reassigning an `Assigned`/`InProgress` issue keeps its current status and updates `UpdatedAt`.
- Department managers may only assign within their own department and for issues their department can see (including
  unassigned issues waiting for triage). Admins may assign across departments.
- Notifications: the new assignee receives `IssueAssigned`; the reporter is notified when someone else assigns their
  issue to a different staff member; a previous assignee is notified when work is moved elsewhere (see §10).
- `GET /api/v1/assignments/staff?departmentId=` returns staff in the caller's scope (managers: own department;
  admins: any department) with `isActive` and current active workload; only active staff can actually be assigned.

## 9. Duplicate detection

`DuplicateDetectionService` runs on report submission and on the pre-submission check endpoint:

1. **Candidate query** (single SQL round-trip): same category, active statuses (`Submitted`, `UnderReview`, `Approved`,
   `Assigned`, `InProgress`, `Reopened`), created within `CandidateWindowDays`, inside a lat/lon bounding box around
   the new report (`GeoMath.BoundingBox` handles antimeridian wrap for ±180° longitude).
2. **Exact filter**: haversine distance (`GeoMath.DistanceMeters`) ≤ `MaxDistanceMeters`.
3. **Text similarity**: `TextSimilarity.ScoreIssue` normalises case/punctuation and combines title and description
   similarity; score must be ≥ `MinTextSimilarity`.
4. **Ordering**: highest similarity first, then nearest; capped at `MaxCandidates`.
5. **Result**: cached-free, advisory list returned with the created issue (`possibleDuplicates`) and via
   `GET /issues/{id}/duplicates`, `POST /issues/check-duplicates`.

All thresholds live in `SystemSettings` and are editable by admins at runtime (see `SystemSettingKeys`).

## 10. Real-time notifications

- Hub: `/hubs/notifications` (`NotificationHub`, `[Authorize]`). The browser connects with the access token supplied
  via `accessTokenFactory`; `JwtBearerEvents.OnMessageReceived` accepts the token from the `access_token` query
  string only for `/hubs` paths.
- `SubClaimUserIdProvider` maps `ClaimsPrincipal` → `sub`, so `Clients.User(userId)` targets exactly one user.
- `NotificationService` persists a `Notification` row for each recipient and, after the unit of work is saved, calls
  `IRealtimeNotifier` (`SignalRRealtimeNotifier`) to emit `ReceiveNotification` with the notification DTO.
- Notification triggers:
  - **New issue submitted** → every active user holding the `DepartmentManager` or `Admin` role (`AppRoles.Triage`).
  - **Status changed / resolved / reopened** → the reporter and the assigned staff member, excluding the actor who
    made the change. Confirming a resolution notifies the assignee when someone else confirmed it.
  - **Assignment or reassignment** → the new assignee (`IssueAssigned`), the reporter (when not the actor and the
    assignee actually changed), and the previous assignee when work is moved to someone else.
  - **Public comment** → the reporter and the assignee, excluding the author; **internal note** → the assignee only,
    excluding the author. Internal notes never generate citizen notifications.
- The SPA keeps an unread badge in `NotificationContext`, shows a toast, and refreshes open list pages on
  `NOTIFICATION_RECEIVED_EVENT`.

## 11. File storage & image validation

- `POST /issues/{id}/images` accepts `multipart/form-data` with `files`; request size is capped (50 MB) and per-file
  count/size come from runtime settings (`Issues.MaxImagesPerIssue`, `Issues.MaxImageSizeMb`).
- `ImageFileInspector` validates extension, declared content type and **magic bytes** (JPEG, PNG and WebP only; the
  extension must match the real content type) before storing. `LocalFileStorage` writes under a generated random name
  inside the configured upload root and never uses client-supplied paths.
- Files are served read-only from `/uploads` via ASP.NET Core static files with `nosniff` and a one-week cache
  header; in Docker nginx proxies that path to the API.
- Deleting an issue is not exposed through the API; images and history are retained.

## 12. Analytics

All dashboard endpoints compute aggregates with EF Core queries at request time (no stored rollups yet):

- **Citizen**: own report counts by status, recent reports, recent notifications.
- **Staff**: active assignments, in-progress count, resolved-by-me, total assignments, average resolution hours,
  status breakdown, recently assigned issues.
- **Manager**: department-scoped assigned/completed/outstanding counts, unassigned triage count, reopened count,
  average resolution hours, per-staff active/resolved workload, category distribution, 12-month reporting/resolution
  trend, recent issues.
- **Admin**: global totals, pending/resolved/rejected, resolution rate, average resolution hours, user/department/
  category counts, status/category/department breakdowns, monthly trend, top geographic density cells (rounded),
  recent issues.

Average resolution duration is computed from `ResolvedAt - CreatedAt` for resolved issues in scope.

## 13. Observability & operations

- **Logging**: Serilog structured logs to console and rolling daily files (`logs/civicpulse-.log`, 14 files retained),
  request logging via `UseSerilogRequestLogging`, enriched with machine/environment names. Credentials and tokens are
  never logged.
- **Health**: `GET /health` runs the `database` health check (PostgreSQL connectivity) and returns JSON status; used by
  Docker health checks and suitable for load-balancer probes.
- **Configuration**: environment variables override `appsettings.json`; startup fails fast when the connection string
  or JWT signing key is missing/short, preventing insecure deployments.
- **Data lifecycle**: startup migrates and seeds idempotently. The seed does **not** create demo issues, so analytics
  show real data only. Bootstrap admin comes from `Seed__AdminEmail` / `Seed__AdminPassword`.

## 14. Frontend architecture

- **Routing**: `src/App.tsx` defines public routes (`/`, `/about`, `/login`, `/register`, `/forgot-password`,
  `/reset-password`, `/forbidden`, `*`) and a protected shell (`AppShell`) under `RequireAuth`, with nested
  `RequireRole` guards per workspace. All pages are lazy-loaded.
- **Auth state**: `AuthContext` restores the session via `/auth/refresh` on load, holds the access token in memory
  through `lib/api.ts`, and listens for `civicpulse:session-expired`. Anonymous-only routes redirect signed-in users to
  `/dashboard`.
- **API client**: `lib/api.ts` wraps `fetch`, attaches the bearer token, performs a single refresh-and-retry on 401,
  parses RFC 7807 problem details into `ApiError` (with field errors), and exposes `api.get/post/put/delete`.
  `lib/endpoints.ts` centralises every route and payload type.
- **Data loading**: `useLoad` runs a loader on mount, tracks loading/error/data, supports realtime-triggered refresh,
  and is complemented by `useRealtimeRefresh` for pages with custom state (filters, pagination).
- **UI system**: Tailwind CSS 4 theme tokens in `src/index.css` (deep navy sidebar, teal/navy primary, accessible
  semantic colours, Inter font stack), local Radix-based primitives in `components/ui`, shared feedback states,
  skeleton loaders, confirm dialogs, toasts.
- **Maps**: `components/map/IssueMap.tsx` wraps Leaflet (`react-leaflet`) with markers, popups, density circles and a
  location picker; Leaflet CSS is bundled through Vite.
- **Role-aware navigation**: `components/layout/navigation.ts` generates the sidebar per role; every navigation item
  maps to a real route and page.

## 15. Internationalisation and expansion

Current limitations and extension points:

- **Language**: English only today. UI strings are inline; extracting them to an i18n library (e.g. `react-i18next`)
  is the main prerequisite for Sinhala/Tamil translations. API messages are English; validation errors are keyed by
  field so the client can localise them.
- **Time zones**: all persistence is UTC; display formatting uses the browser locale.
- **Geography**: coordinates are plain latitude/longitude; no country-specific assumptions. Departments, categories
  and duplicate settings are data. Map tiles can be switched to a local/regional provider in `IssueMap.tsx`.
- **Scale-out path**: stateless API (JWT, DB-backed refresh tokens, DB-persisted notifications) is ready for multiple
  replicas; SignalR would need a backplane (Redis) and uploaded files would move to object storage (`IFileStorage` is
  already an interface).

## 16. Deployment topology

```mermaid
flowchart LR
    Internet([Internet / TLS terminator]) --> FE["frontend container<br/>nginx :80<br/>host :3000"]
    FE -->|/api, /hubs, /uploads, /health| BE["backend container<br/>ASP.NET Core :8080<br/>host :5080"]
    BE --> PG[("postgres container :5432<br/>loopback only")]
    BE --- V1[("backend-uploads volume")]
    BE --- V2[("backend-logs volume")]
    PG --- V3[("postgres-data volume")]
```

- TLS is expected to terminate in front of nginx or in an extended nginx configuration. The API honours
  `X-Forwarded-Proto`/`X-Forwarded-For` when `ReverseProxy__Enabled=true`, which keeps the refresh cookie `Secure` when
  HTTPS is used.
- Backups: back up the `postgres-data` volume (logical dump recommended) and the `backend-uploads` volume together.
- Logs: container stdout via Docker logging driver plus the `backend-logs` volume.

### Hosted demo topology (Vercel + Railway API + Railway PostgreSQL)

The public demo at `https://civicpulse-kappa.vercel.app` keeps the Vercel/Compose single-origin model for REST calls
while sending the SignalR hub directly to the Railway backend origin:

```mermaid
flowchart LR
    B["Browser"] -->|SPA assets| V["Vercel CDN<br/>civicpulse project"]
    B -->|"/api/*, /uploads/*, /health"| V
    V -->|"vercel.json rewrites"| API["Railway · civicpulse-api<br/>ASP.NET Core 10 Docker service"]
    B -->|"WSS /hubs/notifications<br/>(VITE_SIGNALR_URL)"| API
    API -->|"private network"| PG[("Railway PostgreSQL<br/>Postgres service + 0.5 GB volume")]
```

- **Why the hub bypasses the proxy:** Vercel rewrites do not forward WebSocket upgrades, so `VITE_SIGNALR_URL` points
  the SignalR client directly at the Railway API origin
  (`https://civicpulse-api-production-a58a0358.up.railway.app/hubs/notifications`). The API's CORS policy allows the
  Vercel origin with credentials, and the JWT for the WebSocket handshake travels in the `access_token` query string
  because browsers cannot set an `Authorization` header on WebSocket upgrades.
- **Single origin for REST:** `/api` stays proxied through Vercel so the `SameSite=Strict` refresh cookie remains
  first-party. The API service receives forwarded headers (`ReverseProxy__Enabled=true`) so the cookie stays `Secure`.
- **Backend deployment:** the Railway project `civicpulse` contains the `Postgres` service and the `civicpulse-api`
  Docker service built from `backend/Dockerfile` (root directory `backend`, health check `/health`, port `$PORT` or
  `8080`). Environment variables configure the Postgres connection string via Railway reference variables, the JWT
  signing key, the seeded administrator, CORS (`App__ClientUrl` / `Cors__AllowedOrigins__0`), rate limits and upload
  path. Deployments are pushed with `railway up`.
- **Alternative blueprint:** `render.yaml` describes the same topology on Render (PostgreSQL + Docker web service).
  It is not applied because Render currently requires a payment method on file even for free resources.
- **Constraints:** Railway's free plan sleeps services after roughly 5–10 minutes of outbound inactivity and wakes
  them on the next request; the API container's filesystem is ephemeral, so uploaded images are lost on redeploy or
  restart (the single 0.5 GB free volume is used by PostgreSQL). For a production deployment use persistent/object
  storage for uploads and a SignalR backplane (Redis) if the API is scaled beyond one replica.
