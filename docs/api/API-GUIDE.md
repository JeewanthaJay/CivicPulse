# CivicPulse — API Guide

Base URL (local development): `http://localhost:5080`  
Base URL (Docker Compose through the web client origin): `http://localhost:3000`  
All REST endpoints are versioned under **`/api/v1`**. There is no unversioned alias.

Interactive OpenAPI documentation is available **only in Development**:

- Swagger UI: `http://localhost:5080/swagger`
- OpenAPI JSON: `http://localhost:5080/swagger/v1/swagger.json`

In Production (including the Docker image) Swagger is intentionally disabled. This guide documents every
controller endpoint implemented in `backend/src/CivicPulse.API/Controllers`.

---

## 1. Conventions

| Topic | Rule |
| --- | --- |
| JSON casing | `camelCase` property names; responses omit `null` properties |
| Enums | Serialised and accepted as **strings** (`"Submitted"`, `"High"`); integers are rejected |
| IDs | UUID strings (`00000000-0000-0000-0000-000000000000` style, lowercase in responses) |
| Timestamps | ISO-8601 UTC (`2026-12-31T09:30:00Z`). Inputs for `from`/`to` are interpreted against the stored UTC timestamps |
| Request body | `Content-Type: application/json`, except image upload which is `multipart/form-data` |
| Success bodies | Plain resource JSON or `PagedResult<T>` for paged lists; no wrapper envelope |
| Authentication | `Authorization: Bearer <accessToken>` on protected endpoints |
| API version | Required URL segment `/api/v1/...` |

### Pagination envelope

List endpoints that page return:

```json
{
  "items": [],
  "page": 1,
  "pageSize": 10,
  "totalCount": 0,
  "totalPages": 0,
  "hasPreviousPage": false,
  "hasNextPage": false
}
```

- `page` below 1 is normalised to 1.
- `pageSize` defaults to **10**; values below 1 become 10 and values above **100** are capped at 100.
- The notifications endpoint has its own envelope and caps `pageSize` at **50** (see §5).

### Error format (RFC 7807)

Every failure — validation, authentication, authorization, business rules, unknown routes and rate limiting — is
returned as `application/problem+json`:

```json
{
  "type": "https://httpstatuses.io/400",
  "title": "Validation failed",
  "status": 400,
  "detail": "One or more validation errors occurred.",
  "instance": "/api/v1/issues",
  "traceId": "00-...",
  "errors": {
    "title": ["Title must be between 5 and 150 characters."]
  }
}
```

| HTTP status | When |
| --- | --- |
| `400 Bad Request` | FluentValidation failure (`errors` map keyed by camelCase field name), domain rule violation, bad request parameters, invalid/expired reset token |
| `401 Unauthorized` | Missing/invalid/expired access token, failed login, invalid/expired/reused refresh token, wrong current password |
| `403 Forbidden` | Authenticated but role policy or resource-level policy denies access; also login of a deactivated account |
| `404 Not Found` | Resource does not exist or is not visible to the caller (ownership-scoped notifications intentionally return 404) |
| `409 Conflict` | Invalid status transition, duplicate unique value (email, department name/code, category name), optimistic concurrency conflict |
| `415 Unsupported Media Type` | Wrong request content type for the endpoint |
| `429 Too Many Requests` | Auth rate limit exceeded (see below) |
| `500 Internal Server Error` | Unexpected error; details are logged with the trace ID and never returned to the client |

Unexpected exception details and stack traces are never returned. Request trace IDs are included in logs and in
the `traceId` property.

### Rate limiting

A fixed-window limiter named `auth` (default **10 requests per minute per client IP**, configurable through
`RateLimiting:AuthPermitsPerMinute`) applies to:

- `POST /api/v1/auth/register`
- `POST /api/v1/auth/login`
- `POST /api/v1/auth/refresh`
- `POST /api/v1/auth/forgot-password`
- `POST /api/v1/auth/reset-password`

Exceeding it returns `429` with a `problem+json` body (`title: "Too many requests"`).

---

## 2. Authentication and sessions

### Token model

- **Access token** — signed JWT, default lifetime **15 minutes** (`Jwt:AccessTokenMinutes`). Claims: `sub` (user
  ID), `role`, `sst` (security stamp), `name`, `email`, `jti` (token ID). On every request the API checks the user still exists, is
  active and that their current security stamp matches `sst`. Deactivation, logout, password change/reset and role
  changes therefore invalidate existing access tokens immediately.
- **Refresh token** — 256-bit opaque random value, default lifetime **7 days** (`Jwt:RefreshTokenDays`). It is
  **never returned in a JSON body**. The API sets it in an `HttpOnly`, `SameSite=Strict`, path-scoped cookie:
  - name: `civicpulse_rt` (configurable via `Jwt:RefreshTokenCookieName`)
  - `Path=/api/v1/auth`
  - `Secure` whenever the request is HTTPS (directly or via `X-Forwarded-Proto` behind nginx)
  - `Expires` = refresh lifetime
- The server stores only the SHA-256 hash of the refresh token, along with the `FamilyId` used for reuse
  detection. Rotating a token revokes the old one (`RevokedReason = "Rotated"`). Presenting an already
  revoked/rotated token revokes the entire token family and returns `401`.
- The frontend keeps the access token **in memory only** (not `localStorage`). After a page reload it calls
  `POST /api/v1/auth/refresh`, relying on the cookie.

Because the refresh cookie is `SameSite=Strict` and scoped to `/api/v1/auth`, browser clients should call the API
through the same origin (the Vite dev proxy in development, nginx in Docker). When calling with `curl`/`Postman`
from another origin, hold cookies explicitly (for example `curl -c cookies.txt -b cookies.txt`) or pass
`refreshToken` in the request body of `/auth/refresh` and `/auth/logout` for non-browser tooling.

### Roles

| Role | Description |
| --- | --- |
| `Citizen` | Reports issues, tracks own reports, comments on and reopens own issues, confirms resolutions |
| `Staff` | Department member; works on issues assigned to them |
| `DepartmentManager` | Belongs to a department; triages and assigns issues for that department |
| `Admin` | Full access across departments plus user/department/category/settings/audit administration |

Policies: `StaffOrAbove` = `Staff | DepartmentManager | Admin`; `ManagerOrAdmin` = `DepartmentManager | Admin`;
`AdminOnly` = `Admin`.

### Auth endpoints

| Method | Path | Auth | Purpose |
| --- | --- | --- | --- |
| `POST` | `/api/v1/auth/register` | Anonymous, rate-limited | Register a `Citizen` account and start a session |
| `POST` | `/api/v1/auth/login` | Anonymous, rate-limited | Sign in and start a session |
| `POST` | `/api/v1/auth/refresh` | Refresh cookie or body token, rate-limited | Rotate the refresh token and obtain a new access token |
| `POST` | `/api/v1/auth/logout` | Anonymous (uses refresh cookie/body and optional bearer) | Revoke the session/family, rotate the security stamp when possible, clear the cookie |
| `GET` | `/api/v1/auth/me` | Authenticated | Current user profile |
| `PUT` | `/api/v1/auth/profile` | Authenticated | Update first name, last name, phone number |
| `POST` | `/api/v1/auth/change-password` | Authenticated | Change password; revokes all sessions and clears the cookie |
| `POST` | `/api/v1/auth/forgot-password` | Anonymous, rate-limited | Request a password reset link |
| `POST` | `/api/v1/auth/reset-password` | Anonymous, rate-limited | Complete a password reset with email + token |

#### `POST /api/v1/auth/register`

Request:

```json
{
  "firstName": "Nimali",
  "lastName": "Perera",
  "email": "nimali@example.com",
  "password": "Str0ng!Passw0rd",
  "phoneNumber": "+94 71 234 5678"
}
```

Validation: `firstName`/`lastName` 2–80; valid email ≤ 256; password 8–128 containing upper, lower, digit and
special character; optional `phoneNumber` ≤ 20 matching `^[0-9+\-\s()]*$`.

Response `201 Created` with `Set-Cookie: civicpulse_rt=...`:

```json
{
  "accessToken": "<jwt>",
  "expiresAtUtc": "2026-12-31T10:00:00Z",
  "user": {
    "id": "…",
    "firstName": "Nimali",
    "lastName": "Perera",
    "fullName": "Nimali Perera",
    "email": "nimali@example.com",
    "phoneNumber": "+94 71 234 5678",
    "role": "Citizen",
    "departmentId": null,
    "departmentName": null,
    "isActive": true,
    "createdAt": "2026-12-31T09:45:00Z"
  }
}
```

Errors: `400` validation, `409` email already registered.

#### `POST /api/v1/auth/login`

Request `{ "email": "...", "password": "..." }` → `200 OK` with the same `AuthResponse` shape and refresh cookie.

Errors: `400` validation, `401` invalid email or password, `403` account deactivated, `429` rate limited.
Failed logins and successful logins are written to the audit log (`auth.login_failed`, `auth.login`).

#### `POST /api/v1/auth/refresh`

Request body is optional: `{ "refreshToken": "..." }`. If omitted, the cookie is used. → `200 OK` with a new
`accessToken`, `expiresAtUtc`, `user` and a rotated refresh cookie. Invalid/missing/expired/reused tokens →
`401`; the cookie is cleared on `401`.

#### `POST /api/v1/auth/logout`

Request body optional `{ "refreshToken": "..." }`. Uses the body token if supplied, otherwise the cookie. → `204
No Content` and clears the cookie. Revokes the token family if a valid token was presented. When called with a
valid bearer token, the security stamp is rotated so all access tokens for that user become invalid.

#### `GET /api/v1/auth/me` → `200 OK` `UserProfileDto` (same fields as `user` above).

#### `PUT /api/v1/auth/profile`

Request `{ "firstName": "Nimali", "lastName": "Perera", "phoneNumber": "+94 71 234 5678" }` (phone optional;
same rules as registration) → `200 OK` `UserProfileDto`.

#### `POST /api/v1/auth/change-password`

Request `{ "currentPassword": "...", "newPassword": "..." }` → `200 OK`

```json
{ "message": "Password changed. For your security, please sign in again." }
```

Rules: new password meets the password policy and must differ from the current password. All refresh tokens are
revoked, the security stamp is rotated and the refresh cookie is cleared. Errors: `400` validation/policy, `401`
if the current password is wrong or the caller is not authenticated.

#### `POST /api/v1/auth/forgot-password`

Request `{ "email": "nimali@example.com" }` → always `200 OK`, whether or not the account exists:

```json
{
  "message": "If an account exists for that email address, a password reset link has been sent.",
  "resetLink": null
}
```

`resetLink` (for example `http://localhost:5173/reset-password?email=...&token=...`) is populated **only** when
the API runs in the `Development` environment and outbound email was not sent (no `Email:Resend:ApiKey` and no
`Email:Host` configured). With Resend or SMTP configured the link is emailed instead and `resetLink` stays `null`.
The link base URL comes from `App:ClientUrl`.

#### `POST /api/v1/auth/reset-password`

Request `{ "email": "...", "token": "<token from link>", "newPassword": "..." }` → `200 OK`

```json
{ "message": "Your password has been reset. You can now sign in with your new password." }
```

Invalid or expired token → `400`. On success all refresh tokens are revoked, the security stamp rotates and the
refresh cookie is cleared.

---

## 3. Issues

Issues are visible according to the caller's role (`IssueAccessPolicy`):

| Caller | Visible issues |
| --- | --- |
| `Citizen` | Issues they reported |
| `Staff` | Issues currently assigned to them (`AssignedToId = caller`) |
| `DepartmentManager` | Issues in their department **plus** unassigned issues (`DepartmentId = null`) for triage |
| `Admin` | All issues |

An issue the caller cannot view returns `403` on direct access (the issue exists) and is never included in lists.
New report creation requires only authentication at the API level; the web client exposes the report form to
citizens.

### Issue endpoints

| Method | Path | Auth | Purpose |
| --- | --- | --- | --- |
| `POST` | `/api/v1/issues` | Authenticated | Report a new issue; returns created issue and advisory duplicate suggestions |
| `GET` | `/api/v1/issues` | Authenticated | List issues in the caller's scope (paged, filtered, sorted) |
| `GET` | `/api/v1/issues/{id}` | Authenticated + view policy | Issue detail with images, computed permissions and allowed transitions |
| `PUT` | `/api/v1/issues/{id}` | Reporter while `Submitted` | Correct title, description, category, priority |
| `POST` | `/api/v1/issues/{id}/images` | Upload policy | Attach images (`multipart/form-data`, field `files`) |
| `GET` | `/api/v1/issues/{id}/history` | View policy | Status history in chronological order |
| `GET` | `/api/v1/issues/{id}/comments` | View policy | Comments; internal notes omitted for citizens |
| `POST` | `/api/v1/issues/{id}/comments` | Comment policy | Add a public comment or (staff+) an internal note |
| `POST` | `/api/v1/issues/{id}/status` | Workflow policy | Change status |
| `POST` | `/api/v1/issues/{id}/confirm-resolution` | Reporting citizen | Confirm a resolution as fixed |
| `GET` | `/api/v1/issues/{id}/duplicates` | Reporter / visible staff+ | Possible duplicate candidates for an existing issue |
| `GET` | `/api/v1/issues/map` | Authenticated | Map points with privacy-rounded coordinates and density cells |
| `POST` | `/api/v1/issues/check-duplicates` | Authenticated | Pre-submission duplicate check |

### `POST /api/v1/issues`

Request:

```json
{
  "title": "Large pothole near the school gate",
  "description": "The pothole has been growing for two weeks and is dangerous for cyclists and school children.",
  "categoryId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "priority": "High",
  "latitude": 6.9271,
  "longitude": 79.8612,
  "address": "123 Galle Road, Colombo 03"
}
```

| Field | Rules |
| --- | --- |
| `title` | Required, non-blank, 5–150 chars |
| `description` | Required, non-blank, 20–4000 chars |
| `categoryId` | Required, must be an existing **active** category |
| `priority` | `Low`, `Medium`, `High`, `Critical` |
| `latitude` | −90 to 90 |
| `longitude` | −180 to 180 |
| `address` | Required, non-blank, 3–300 chars |

Response `201 Created`, `Location: /api/v1/issues/{id}`:

```json
{
  "issue": {
    "id": "…",
    "referenceNumber": "CP-2026-000042",
    "title": "Large pothole near the school gate",
    "description": "…",
    "categoryId": "…",
    "categoryName": "Roads & Potholes",
    "priority": "High",
    "status": "Submitted",
    "latitude": 6.9271,
    "longitude": 79.8612,
    "address": "123 Galle Road, Colombo 03",
    "reporterId": "…",
    "reporterName": "Nimali Perera",
    "departmentId": null,
    "departmentName": null,
    "assignedToId": null,
    "assignedToName": null,
    "createdAt": "2026-12-31T09:50:00Z",
    "updatedAt": "2026-12-31T09:50:00Z",
    "resolvedAt": null,
    "resolutionConfirmedAt": null,
    "rejectedAt": null,
    "images": [],
    "permissions": {
      "canEdit": true,
      "canChangeStatus": false,
      "canAssign": false,
      "canComment": true,
      "canUploadImages": true,
      "canConfirmResolution": false,
      "canReopen": false,
      "canViewInternalNotes": false,
      "canViewDuplicates": true,
      "isReporter": true,
      "isAssignedStaff": false
    },
    "allowedTransitions": []
  },
  "possibleDuplicates": [
    {
      "issueId": "…",
      "referenceNumber": "CP-2026-000018",
      "title": "Pothole on Galle Road near school",
      "status": "UnderReview",
      "createdAt": "2026-12-20T08:10:00Z",
      "distanceMeters": 38.4,
      "similarityScore": 0.612,
      "address": "Galle Road, Colombo 03"
    }
  ]
}
```

Behaviour:

- The reference number is generated atomically inside the same transaction as the insert. The first status history
  row is `null → Submitted` with remarks `"Issue reported"`.
- Duplicate candidates are **advisory only**; no merge happens automatically.
- `AppRoles.Triage` users (all active `DepartmentManager` and `Admin` accounts) receive an `IssueSubmitted`
  notification after commit.
- Audit action: `issue.created`.

Error examples: `400` validation or inactive category, `401` unauthenticated.

### `GET /api/v1/issues`

Query parameters:

| Parameter | Type | Notes |
| --- | --- | --- |
| `page` | int | Default 1 |
| `pageSize` | int | Default 10, max 100 |
| `status` | `IssueStatus` | Exact status |
| `categoryId` | uuid | |
| `priority` | `IssuePriority` | |
| `departmentId` | uuid | |
| `assignedToId` | uuid | Only applied for `Admin` and `DepartmentManager`; ignored for other roles |
| `search` | string | Case-insensitive match on title, reference number or address |
| `from`, `to` | ISO-8601 datetime | Inclusive filter on `createdAt` |
| `sortBy` | string | `createdAt` (default), `updatedAt`, `priority`, `status`, `reference` / `referenceNumber`, `title` |
| `sortDirection` | `asc` / `desc` | Default `desc` when sorting by `createdAt`/default; `asc` for other fields unless specified |

Response `200 OK` `PagedResult<IssueSummaryDto>` where each item has: `id`, `referenceNumber`, `title`,
`categoryId`, `categoryName`, `priority`, `status`, `address`, `createdAt`, `updatedAt`, `resolvedAt`,
`isResolutionConfirmed`, `reporterName`, `assignedToName`, `departmentName`, `imageCount`, `commentCount`.

Role scoping is always applied before filters (see table at the start of §3). Staff get only their assigned issues;
citizens only their own reports.

### `GET /api/v1/issues/{id}`

Returns `IssueDetailDto` as shown above. Extra details:

- `images[]`: `{ id, url, originalFileName, contentType, sizeBytes, createdAt }`; `url` is `/uploads/...` on the
  API origin (proxied by Vite/nginx).
- `permissions`: computed flags — `canEdit`, `canChangeStatus`, `canAssign`, `canComment`, `canUploadImages`,
  `canConfirmResolution`, `canReopen`, `canViewInternalNotes`, `canViewDuplicates`, `isReporter`,
  `isAssignedStaff`.
- `allowedTransitions`: array of `IssueStatus` values the caller may apply next via the status endpoint. For
  `Approved`/`Reopened` issues assignment may still be required before `Assigned` succeeds (use the assignment
  endpoint).

Errors: `404` unknown ID, `403` not visible to caller.

### `PUT /api/v1/issues/{id}`

Request `{ "title", "description", "categoryId", "priority" }` with the same rules as creation (title 5–150,
description 20–4000, active category, valid priority). Only the reporting citizen can edit and only while status
is `Submitted`; otherwise `403`/`400`. → `200 OK` updated `IssueDetailDto`.
Audit: `issue.updated`.

### `POST /api/v1/issues/{id}/images`

`Content-Type: multipart/form-data`, one or more parts named **`files`**. → `200 OK` updated `IssueDetailDto`.

| Rule | Value |
| --- | --- |
| Request size limit | 50 MB (`[RequestSizeLimit]`) |
| Allowed content types | `image/jpeg`, `image/png`, `image/webp` with matching extension (`.jpg`/`.jpeg`, `.png`, `.webp`) |
| Content verification | Magic bytes are inspected; declared type alone is not trusted |
| Max images per issue | `Issues.MaxImagesPerIssue` (default 5, allowed range 1–10) |
| Max size per image | `min(Issues.MaxImageSizeMb, 20) MB` (default 5 MB) |
| Who may upload | Reporting citizen while `Submitted`/`UnderReview`/`Reopened`; assigned staff while not `Rejected`; managers for visible issues not `Rejected`; admin |

At least one file is required. Stored file names are server-generated UUIDs under `issues/{issueId}/`; failed
uploads clean up already-written files. Audit: `issue.images_uploaded`.

### History and comments

`GET /api/v1/issues/{id}/history` → `200 OK` array of:

```json
{
  "id": "…",
  "fromStatus": null,
  "toStatus": "Submitted",
  "changedById": "…",
  "changedByName": "Nimali Perera",
  "changedAt": "2026-12-31T09:50:00Z",
  "remarks": "Issue reported"
}
```

Ordered oldest → newest.

`GET /api/v1/issues/{id}/comments` → `200 OK` array of:

```json
{
  "id": "…",
  "authorId": "…",
  "authorName": "Kamal Silva",
  "authorRole": "Staff",
  "body": "Crew scheduled for tomorrow morning.",
  "isInternal": false,
  "createdAt": "2026-12-31T11:00:00Z"
}
```

Ordered oldest → newest. `isInternal = true` rows are removed server-side for citizens.

`POST /api/v1/issues/{id}/comments` request `{ "body": "text", "isInternal": false }` (defaults to `false`):

- `body` required, non-blank, 1–2000 characters.
- `isInternal: true` requires a staff/manager/admin who can view the issue and internal notes; citizens get `403`.
- Comment permission: citizen reporter, assigned staff, manager for visible issues, admin.
- → `201 Created` with the created `IssueCommentDto`.
- Notifications: public comment → reporter and assignee (excluding author, deduplicated); internal note → assignee
  (excluding author). Audit: `issue.comment_added` / `issue.internal_note_added`.

### `POST /api/v1/issues/{id}/status`

Request `{ "newStatus": "InProgress", "remarks": "Crew dispatched" }` (`remarks` optional, ≤ 1000).

→ `200 OK` updated `IssueDetailDto` including the newly appended history entry. See §8 for the transition table
and role rules. Invalid transition → `409`; caller not permitted → `403`; `Assigned` without an active assignment →
`400`/`409` with a message to use the assignment workflow. Status change notifications are sent to the reporter
and current assignee (excluding the actor). Audit: `issue.status_changed`.

### `POST /api/v1/issues/{id}/confirm-resolution`

No body. The reporting citizen confirms a `Resolved` issue is fixed. Only allowed when the caller is the reporter,
status is `Resolved`, and the resolution has not already been confirmed. → `200 OK` updated `IssueDetailDto`
(`resolutionConfirmedAt` set). Audit: `issue.resolution_confirmed`. The assignee is notified when someone else
confirmed.

### `GET /api/v1/issues/{id}/duplicates`

→ `200 OK` array of `DuplicateCandidateDto`: `{ issueId, referenceNumber, title, status, createdAt,
distanceMeters, similarityScore, address }`. Permitted for the reporter and for staff/manager/admin who can view
the issue.

### `POST /api/v1/issues/check-duplicates`

Used by the report form before submission. Request:

```json
{
  "categoryId": "…",
  "latitude": 6.9271,
  "longitude": 79.8612,
  "title": "Large pothole near the school gate",
  "description": "The pothole has been growing for two weeks and is dangerous…"
}
```

Rules: `categoryId` non-empty; latitude −90..90; longitude −180..180; title 3–150; description 10–4000. → `200 OK`
array of `DuplicateCandidateDto` (possibly empty).

Candidate algorithm: same category + active status (`Submitted`, `UnderReview`, `Approved`, `Assigned`,
`InProgress`, `Reopened`) + created within `DuplicateDetection.CandidateWindowDays` + within
`DuplicateDetection.MaxDistanceMeters` (haversine) + text similarity ≥ `DuplicateDetection.MinTextSimilarity`.
Results are ordered by similarity descending, then distance ascending, and capped by
`DuplicateDetection.MaxCandidates`.

### `GET /api/v1/issues/map`

Any authenticated user. Query parameters: `categoryId`, `status`, `from`, `to` (all optional).

Response `200 OK`:

```json
{
  "points": [
    {
      "id": "…",
      "referenceNumber": "CP-2026-000042",
      "title": "Large pothole near the school gate",
      "categoryId": "…",
      "categoryName": "Roads & Potholes",
      "status": "Submitted",
      "priority": "High",
      "latitude": 6.927,
      "longitude": 79.861,
      "createdAt": "2026-12-31T09:50:00Z"
    }
  ],
  "densityCells": [
    { "latitude": 6.93, "longitude": 79.86, "count": 3 }
  ],
  "totalCount": 42
}
```

- `Rejected` issues are excluded.
- Coordinates are rounded to **3 decimal places** (roughly 110 m) before leaving the server. Exact locations are
  only visible through the authorized issue detail endpoint.
- At most **5000** most recent points are returned; `totalCount` is the number of all matching non-rejected issues.
- `densityCells` group returned points into ~1.1 km grid cells (2 decimal places), sorted by count descending.

---

## 4. Assignments

| Method | Path | Auth | Purpose |
| --- | --- | --- | --- |
| `POST` | `/api/v1/assignments` | `ManagerOrAdmin` | Assign an issue to a department and active staff member |
| `PUT` | `/api/v1/assignments/{id}` | `ManagerOrAdmin` | Update/reassign an active assignment |
| `GET` | `/api/v1/assignments` | `StaffOrAbove` | List assignments in the caller's scope |
| `GET` | `/api/v1/assignments/staff` | `ManagerOrAdmin` | List active staff candidates with active workload |

### `POST /api/v1/assignments`

Request:

```json
{
  "issueId": "…",
  "departmentId": "…",
  "assignedToId": "…",
  "remarks": "Crew with asphalt roller"
}
```

- `issueId`, `departmentId`, `assignedToId` required; `remarks` ≤ 1000.
- The caller must satisfy `CanAssign`: status must be `Approved`, `Reopened`, `Assigned` or `InProgress`; admin may
  assign anywhere, a manager only for their department or an unassigned issue (`DepartmentId = null`).
- The staff member must be active, hold the `Staff` role and belong to the chosen active department. Managers may
  only assign staff within their own department; admins may assign across departments.
- Any previously active assignment for the issue is closed (`IsActive = false`, `EndedAt = now`).
- If the issue was `Approved` or `Reopened`, it transitions to `Assigned` (history entry recorded). If it was
  already `Assigned` or `InProgress`, the status is unchanged and the issue is reassigned.
- → `201 Created` `AssignmentDto`.

### `PUT /api/v1/assignments/{id}`

Request `{ "departmentId": "…", "assignedToId": "…", "remarks": "…" }`. Closed assignments (or assignments for
issues outside the caller's scope/state) are rejected (`400`/`403`). If the target staff/department changes, the
current assignment is closed and a new active assignment is created; if only remarks change, the active row is
updated. → `200 OK` `AssignmentDto`.

`AssignmentDto` fields: `id`, `issueId`, `issueReference`, `issueTitle`, `issueStatus`, `departmentId`,
`departmentName`, `assignedToId`, `assignedToName`, `assignedById`, `assignedByName`, `remarks`, `assignedAt`,
`updatedAt`, `endedAt`, `isActive`.

Assign/reassign notifications: new assignee (`IssueAssigned`), reporter when the assignee changes and the reporter
is not the actor (`IssueAssigned`), previous assignee when reassigned to someone else (`IssueStatusChanged`).
Audit: `issue.assigned`, `issue.reassigned`, `issue.assignment_updated`.

### `GET /api/v1/assignments`

Query: `page`, `pageSize`, `issueId`, `departmentId`, `assignedToId` (only applied for managers/admins),
`activeOnly` (bool). Ordering: active assignments first, then newest `assignedAt`.

Scope by role:

- `Admin` → all assignments.
- `DepartmentManager` → assignments in their department; a manager without a department sees none.
- `Staff` → only assignments where they are the assignee.

→ `200 OK` `PagedResult<AssignmentDto>`.

### `GET /api/v1/assignments/staff?departmentId=`

Optional `departmentId` filter. Returns users holding the `Staff` role with:
`{ id, fullName, email, departmentId, departmentName, isActive, activeAssignments }`. Inactive staff rows are
included with `isActive: false` and `activeAssignments: 0` (only active staff can actually be assigned). Managers
only receive staff in their own department; admins may query any department. → `200 OK` array.

---

## 5. Notifications & realtime

| Method | Path | Auth | Purpose |
| --- | --- | --- | --- |
| `GET` | `/api/v1/notifications` | Authenticated | Caller's notifications |
| `PUT` | `/api/v1/notifications/{id}/read` | Authenticated (owner only) | Mark one notification read |
| `PUT` | `/api/v1/notifications/read-all` | Authenticated | Mark all caller's notifications read |

### `GET /api/v1/notifications`

Query: `unreadOnly` (bool, default `false`), `page` (default 1, minimum 1), `pageSize` (default 20, clamped
1–50). Ordered newest first.

```json
{
  "items": [
    {
      "id": "…",
      "type": "IssueStatusChanged",
      "title": "Issue CP-2026-000042: In Progress",
      "message": "Issue CP-2026-000042 is now \"In Progress\". Remarks: Crew dispatched",
      "issueId": "…",
      "isRead": false,
      "createdAt": "2026-12-31T12:00:00Z",
      "readAt": null
    }
  ],
  "totalCount": 12,
  "unreadCount": 3,
  "hasMore": false
}
```

`type` values: `IssueSubmitted`, `IssueStatusChanged`, `IssueAssigned`, `IssueComment`, `IssueResolved`,
`IssueReopened`, `InternalNote`. `totalCount` respects `unreadOnly`; `unreadCount` is always the total unread count
for the caller.

`PUT /api/v1/notifications/{id}/read` → `200 OK` updated `NotificationDto`; marking an already-read notification
is idempotent. A notification belonging to another user returns `404` (not `403`) so existence is not revealed.

`PUT /api/v1/notifications/read-all` → `200 OK` `{ "updated": <number marked read> }`.

### SignalR hub

- URL: **`/hubs/notifications`** (through nginx/Vite proxy in browser deployments). The frontend can also be pointed
  at an absolute hub origin with the optional `VITE_SIGNALR_URL` build variable — used in the Vercel deployment
  because Vercel rewrites cannot forward WebSocket upgrades; the SPA origin must then be present in
  `Cors:AllowedOrigins`.
- Authentication: `[Authorize]`; the JWT is accepted from the standard `Authorization` header or, for
  WebSocket/SSE handshakes only, from the **`access_token` query string** on `/hubs` paths.
- Browser client:

```ts
const connection = new HubConnectionBuilder()
  .withUrl('/hubs/notifications', { accessTokenFactory: () => accessToken })
  .withAutomaticReconnect([0, 2000, 5000, 10000, 30000])
  .build();

connection.on('ReceiveNotification', (notification: NotificationDto) => { /* update badge + toast */ });
await connection.start();
```

- The server addresses messages to a single user using the JWT `sub` claim (`Clients.User(userId)` across all of
  that user's connections).
- **Only server-to-client event:** `ReceiveNotification` with payload = `NotificationDto` (same shape as list
  items above).
- **Client-invokable hub methods:** none. `NotificationHub` only overrides `OnConnectedAsync`.
- Notifications are persisted first and pushed after the transaction commits; realtime delivery is best-effort.
  A missed push is recovered by reloading `GET /api/v1/notifications`.

---

## 6. Dashboards

All dashboard endpoints are read-only aggregates computed from live database data.

| Method | Path | Auth | Scope |
| --- | --- | --- | --- |
| `GET` | `/api/v1/dashboard/citizen` | Authenticated | Issues reported by the caller + caller's recent notifications |
| `GET` | `/api/v1/dashboard/staff` | `StaffOrAbove` | Issues assigned to the caller and caller's resolution history |
| `GET` | `/api/v1/dashboard/manager` | `ManagerOrAdmin` | Caller's department (caller must have a department, including admins using this endpoint) |
| `GET` | `/api/v1/dashboard/admin` | `AdminOnly` | Whole system |

Response shapes (all properties always present unless noted):

**Citizen** — `totalReports`, `openReports`, `resolvedReports`, `rejectedReports`, `pendingConfirmation`,
`statusBreakdown[] {status,count}`, `recentReports[]` (latest 5 `IssueSummaryDto`), `recentNotifications[]`
(latest 5 `NotificationDto`). `openReports` counts `Submitted`, `UnderReview`, `Approved`, `Assigned`,
`InProgress`, `Reopened`.

**Staff** — `activeAssignments` (statuses `Assigned`, `InProgress`, `Reopened`), `inProgress`, `resolvedByMe`
(based on status history entries to `Resolved` made by the caller), `totalAssignments`, `averageResolutionHours`
(nullable, hours from issue creation to resolution, rounded to 1 decimal), `statusBreakdown[]`,
`recentAssigned[]` (latest 5 by `updatedAt`).

**Manager** — `departmentId`, `departmentName`, `assignedIssues`, `completedIssues`, `outstandingIssues`,
`unassignedTriageCount`, `reopenedCount`, `averageResolutionHours`, `staffWorkload[] { staffId, fullName, email,
activeCount, resolvedCount }`, `issuesByCategory[] { categoryId, categoryName, count }`, `monthlyTrend[] { year,
month, reported, resolved }` (12 months), `recentIssues[]`.

**Admin** — `totalIssues`, `pendingIssues`, `resolvedIssues`, `rejectedIssues`, `resolutionRate`,
`averageResolutionHours`, `totalUsers`, `totalDepartments`, `totalCategories`, `statusBreakdown[]`,
`issuesByCategory[]`, `issuesByDepartment[] { departmentId, departmentName, count }`, `monthlyTrend[]`,
`topAreas[] { latitude, longitude, count }`, `recentIssues[]`.

---

## 7. Lookups

For any authenticated user; only active rows are returned.

| Method | Path | Response |
| --- | --- | --- |
| `GET` | `/api/v1/categories` | `200 OK` `CategoryDto[]`: `{ id, name, description, isActive }`, ordered by name |
| `GET` | `/api/v1/departments` | `200 OK` `DepartmentDto[]`: `{ id, name, code, description, contactEmail, contactPhone, isActive, staffCount }` where `staffCount` = active users in role `Staff` belonging to that department |

Administrators use `/api/v1/admin/departments` and `/api/v1/admin/categories` to see inactive rows as well.

---

## 8. Issue workflow and permissions

### Status transitions

```mermaid
stateDiagram-v2
    [*] --> Submitted
    Submitted --> UnderReview
    Submitted --> Rejected
    UnderReview --> Approved
    UnderReview --> Rejected
    Approved --> Assigned: via assignment
    Assigned --> InProgress
    InProgress --> Resolved
    Resolved --> Reopened
    Reopened --> UnderReview
    Reopened --> Assigned: via assignment
    Rejected --> [*]
```

Allowed transitions enforced by the domain (`IssueWorkflow`):

| From | To | Who |
| --- | --- | --- |
| `Submitted` | `UnderReview`, `Rejected` | `Admin`; `DepartmentManager` who can view the issue (own department or unassigned) |
| `UnderReview` | `Approved`, `Rejected` | Same as above |
| `Approved` | `Assigned` | Only through `POST /assignments` (creates the active assignment and applies the transition); `Admin` / `DepartmentManager` who can assign |
| `Assigned` | `InProgress` | Assigned `Staff`; `DepartmentManager` of the issue; `Admin` |
| `InProgress` | `Resolved` | Assigned `Staff`; `DepartmentManager` of the issue; `Admin` |
| `Resolved` | `Reopened` | Reporting `Citizen` within `Issues.ReopenWindowDays` (default 14) of `ResolvedAt`; `Admin`; `DepartmentManager` who can view the issue |
| `Reopened` | `UnderReview` | `Admin`; `DepartmentManager` who can view the issue |
| `Reopened` | `Assigned` | Only through `POST /assignments` |
| `Rejected` | — | Terminal state |

`GET /issues/{id}` returns `allowedTransitions` filtered for the caller, status, ownership and reopen window.

### Resolution confirmation

`POST /issues/{id}/confirm-resolution` is separate from the status machine: the reporter confirms a `Resolved`
issue, setting `resolutionConfirmedAt`; the issue stays `Resolved`. It can be done only once per resolution
cycle; a subsequent `Resolved` transition clears `resolutionConfirmedAt`.

### Capability matrix (computed in `IssuePermissionDto`)

| Capability | Citizen | Staff | DepartmentManager | Admin |
| --- | --- | --- | --- | --- |
| View | Own reports | Assigned only | Own department + unassigned | All |
| Edit details | Own, `Submitted` only | – | – | – |
| Upload images | Own, `Submitted`/`UnderReview`/`Reopened` | Assigned, not `Rejected` | Visible, not `Rejected` | Always |
| Comment | Own reports | Assigned only | Visible issues | All |
| Internal notes | – | Assigned issues | Visible issues | All |
| Assign/reassign | – | – | Visible `Approved`/`Reopened`/`Assigned`/`InProgress` | Any `Approved`/`Reopened`/`Assigned`/`InProgress` |
| Confirm resolution | Own `Resolved`, not yet confirmed | – | – | – |
| View possible duplicates | Own reports | Assigned | Visible | All |

The frontend uses these flags to decide which controls to show, but the server re-checks every request.

---

## 9. Administration (`/api/v1/admin`)

Every endpoint in this section requires the **`Admin`** role. Non-admins receive `403 Forbidden`.

### Users

| Method | Path | Purpose |
| --- | --- | --- |
| `GET` | `/api/v1/admin/users` | Paged user list |
| `POST` | `/api/v1/admin/users` | Create a user with a specific role |
| `PUT` | `/api/v1/admin/users/{id}` | Update profile, role, department, active state, phone |

`GET /admin/users` query: `page`, `pageSize`, `search` (matches name, email, phone, role, department),
`role`, `departmentId`, `isActive` (bool), `sortBy` (`createdAt` default, `name`, `email`, `role`),
`sortDirection`. → `PagedResult<AdminUserDto>`
(`id`, `firstName`, `lastName`, `fullName`, `email`, `phoneNumber`, `role`, `departmentId`, `departmentName`,
`isActive`, `createdAt`).

`POST /admin/users` request:

```json
{
  "firstName": "Kamal",
  "lastName": "Silva",
  "email": "kamal@example.com",
  "password": "Welc0me!Pass123",
  "role": "Staff",
  "departmentId": "…",
  "phoneNumber": "+94 77 123 4567"
}
```

Rules: names 2–80; valid email ≤ 256; password policy 8–128 with upper/lower/digit/symbol; `role` one of the four
roles; `phoneNumber` optional ≤ 20 with allowed characters. `Staff` and `DepartmentManager` **must** have an
active `departmentId`; `Citizen` and `Admin` must **not** have a department. Duplicate email → `409`. → `201
Created` `AdminUserDto`.

`PUT /admin/users/{id}` request `{ "firstName", "lastName", "role", "departmentId", "isActive", "phoneNumber" }`
(same rules; `departmentId` nullable, `isActive` required). Admins cannot change their own role or deactivate
their own account (`400`). Changing a user's role rotates their security stamp so existing access tokens fail
immediately; deactivating a user rotates the stamp and revokes all of their active refresh tokens. → `200 OK`
`AdminUserDto`. Audit: `admin.user_created`, `admin.user_updated`.

### Departments

| Method | Path | Purpose |
| --- | --- | --- |
| `GET` | `/api/v1/admin/departments` | All departments, including inactive, with `staffCount` |
| `POST` | `/api/v1/admin/departments` | Create a department |
| `PUT` | `/api/v1/admin/departments/{id}` | Update a department |

Create request: `{ "name", "code", "description", "contactEmail", "contactPhone" }` — `name` 2–120; `code` 2–12
matching `^[A-Za-z0-9_-]+$`; description ≤ 500; contact email valid ≤ 256 when provided; contact phone ≤ 30.
Duplicate name or code → `409`. → `201 Created` `DepartmentDto`.  
Update request adds `"isActive"` (required) and uses `PUT` → `200 OK` `DepartmentDto`. Inactive departments are
hidden from `/api/v1/departments` and cannot be used for new staff or assignments. Audit:
`admin.department_created`, `admin.department_updated`.

### Categories

| Method | Path | Purpose |
| --- | --- | --- |
| `GET` | `/api/v1/admin/categories` | All categories, including inactive, with `issueCount` |
| `POST` | `/api/v1/admin/categories` | Create a category |
| `PUT` | `/api/v1/admin/categories/{id}` | Update a category |

`AdminCategoryDto`: `{ id, name, description, isActive, issueCount }`.  
Create request `{ "name": "…", "description": "…" }`: name 2–100 (unique, else `409`), description ≤ 500 → `201
Created`.  
Update request `{ "name", "description", "isActive" }` → `200 OK`. Audit: `admin.category_created`,
`admin.category_updated`.

### System settings

| Method | Path | Purpose |
| --- | --- | --- |
| `GET` | `/api/v1/admin/settings` | All settings with description, value type and last update time |
| `PUT` | `/api/v1/admin/settings` | Update one or more settings atomically |

`SystemSettingDto`: `{ key, value, description, valueType, updatedAt }` where `valueType` is `"int"` or
`"double"`.

Update request:

```json
{
  "values": [
    { "key": "DuplicateDetection.MaxDistanceMeters", "value": "200" },
    { "key": "DuplicateDetection.MinTextSimilarity", "value": "0.5" }
  ]
}
```

- `values` must be non-empty; every `key` must be a known setting; `value` ≤ 500 chars.
- Numeric values are parsed invariant-culture and persisted in normalised form (`double` with up to 3 decimals).
- Out-of-range or non-numeric values → `400` with a descriptive message; unknown keys → `400`.
- On success returns `200 OK` with the full updated list. Audit: `admin.settings_updated`.

| Key | Type | Default | Allowed range |
| --- | --- | --- | --- |
| `DuplicateDetection.MaxDistanceMeters` | int | 150 | 10–5000 |
| `DuplicateDetection.MinTextSimilarity` | double | 0.45 | 0.05–0.95 |
| `DuplicateDetection.CandidateWindowDays` | int | 90 | 1–365 |
| `DuplicateDetection.MaxCandidates` | int | 5 | 1–20 |
| `Issues.MaxImagesPerIssue` | int | 5 | 1–10 |
| `Issues.MaxImageSizeMb` | int | 5 | 1–20 |
| `Issues.ReopenWindowDays` | int | 14 | 1–90 |

### Audit logs

| Method | Path | Purpose |
| --- | --- | --- |
| `GET` | `/api/v1/admin/audit-logs` | Paged audit log ordered newest first |
| `GET` | `/api/v1/admin/audit-logs/actions` | Distinct action names present in the log |

Query for `GET /admin/audit-logs`: `page`, `pageSize`, `search` (matches user name, action, details, entity
type), `action` (exact), `entityType` (exact), `from`, `to` (inclusive on `createdAt`). → `PagedResult<AuditLogDto>`:

```json
{
  "id": "…",
  "userId": "…",
  "userName": "System Administrator",
  "action": "admin.settings_updated",
  "entityType": "SystemSetting",
  "entityId": null,
  "details": "Updated settings: Issues.ReopenWindowDays.",
  "ipAddress": "127.0.0.1",
  "createdAt": "2026-12-31T12:30:00Z"
}
```

`GET /admin/audit-logs/actions` → `200 OK` sorted `string[]`.

Audit actions currently emitted include:
`auth.register`, `auth.login`, `auth.login_failed`, `auth.logout`, `auth.refresh_reuse_detected`,
`auth.password_reset_requested`, `auth.password_reset`, `auth.password_changed`,
`profile.updated`, `issue.created`, `issue.updated`, `issue.status_changed`, `issue.assigned`,
`issue.reassigned`, `issue.assignment_updated`, `issue.comment_added`, `issue.internal_note_added`,
`issue.images_uploaded`, `issue.resolution_confirmed`, `admin.user_created`, `admin.user_updated`,
`admin.department_created`, `admin.department_updated`, `admin.category_created`, `admin.category_updated`,
`admin.settings_updated`.

---

## 10. Health check

`GET /health` — anonymous, outside `/api/v1`.

Runs the registered `database` check (PostgreSQL connectivity via the configured connection string).

```json
{
  "status": "Healthy",
  "checks": [
    { "name": "database", "status": "Healthy" }
  ],
  "duration": 4.21
}
```

Returns `200 OK` when healthy and `503 Service Unavailable` when unhealthy (standard ASP.NET Core health check
status codes). Used by the backend Docker `HEALTHCHECK` and the Compose `frontend` dependency.

---

## 11. Quick end-to-end example

```bash
BASE=http://localhost:5080
JAR=cookies.txt

# 1. Register a citizen (refresh cookie stored in JAR)
curl -s -c "$JAR" -X POST "$BASE/api/v1/auth/register" \
  -H "Content-Type: application/json" \
  -d '{"firstName":"Nimali","lastName":"Perera","email":"nimali@example.com","password":"Str0ng!Passw0rd"}'

# 2. Active categories
curl -s "$BASE/api/v1/categories" -H "Authorization: Bearer $TOKEN"

# 3. Check duplicates before reporting (optional)
curl -s -X POST "$BASE/api/v1/issues/check-duplicates" \
  -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" \
  -d '{"categoryId":"<category-id>","latitude":6.9271,"longitude":79.8612,"title":"Pothole near school","description":"Deep pothole near the school gate on Galle Road."}'

# 4. Report an issue (201; body contains issue + possibleDuplicates)
curl -s -X POST "$BASE/api/v1/issues" \
  -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" \
  -d '{"title":"Large pothole near the school gate","description":"The pothole has been growing for two weeks and is dangerous for cyclists.","categoryId":"<category-id>","priority":"High","latitude":6.9271,"longitude":79.8612,"address":"123 Galle Road, Colombo 03"}'

# 5. Admin signs in
curl -s -c "$ADMIN_JAR" -X POST "$BASE/api/v1/auth/login" \
  -H "Content-Type: application/json" \
  -d '{"email":"admin@civicpulse.local","password":"<SEED_ADMIN_PASSWORD>"}'
```

To exercise the browser flow, open the web client, sign in as admin, create a staff user and a department manager
under **Admin → Users**, then register a citizen in another browser profile, report an issue, and move it through
triage → assignment → in progress → resolved → confirm/reopen.
