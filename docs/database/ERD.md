# CivicPulse — Database Design & Entity Relationship Diagram

CivicPulse uses **PostgreSQL** with **EF Core 10** (Npgsql provider) and code-first migrations. This document
describes the logical schema, relationships, delete behaviour, constraints and indexes produced by the initial
migration (`20261231064024_InitialCreate`).

- **Provider:** Npgsql (`timestamp with time zone`, `uuid`, `character varying`, `double precision`)
- **Primary keys:** application-generated UUIDs (`Guid.NewGuid()`) except `SystemSettings` (key string) and
  `IssueReferenceCounters` (year integer)
- **Timestamps:** all `timestamp with time zone`, populated with UTC from an injectable `TimeProvider`
- **Naming:** PascalCase tables/columns quoted by Npgsql; EF Core snake-less default naming
- **Verified migration output:** the idempotent script generated with
  `dotnet ef migrations script --idempotent` contains **20 `CREATE TABLE`** and **39 `CREATE INDEX` / unique-index**
  statements.

---

## 1. Entity relationship diagram

The identity tables are ASP.NET Core Identity's standard schema. `AspNetUsers` is extended by CivicPulse's
`ApplicationUser` with profile fields and a link to `Departments`.

```mermaid
erDiagram
    Departments {
        uuid Id PK
        string Name UK "max 120, unique"
        string Code UK "max 12, unique, letters/digits/_/-"
        string Description "max 500"
        string ContactEmail "max 256"
        string ContactPhone "max 30"
        bool IsActive
        datetime CreatedAt
        datetime UpdatedAt
    }

    AspNetUsers {
        uuid Id PK
        string FirstName "max 80"
        string LastName "max 80"
        uuid DepartmentId FK "nullable, RESTRICT"
        bool IsActive "default true"
        datetime CreatedAt
        datetime UpdatedAt
        string Email "max 256"
        string NormalizedEmail "indexed"
        bool EmailConfirmed
        string UserName "max 256"
        string NormalizedUserName "unique"
        string PasswordHash
        string SecurityStamp "rotated to revoke sessions"
        string ConcurrencyStamp
        string PhoneNumber
        bool PhoneNumberConfirmed
        bool TwoFactorEnabled
        datetime LockoutEnd "nullable"
        bool LockoutEnabled
        int AccessFailedCount
    }

    AspNetRoles {
        uuid Id PK
        string Name "max 256"
        string NormalizedName "unique"
        string ConcurrencyStamp
    }

    AspNetUserRoles {
        uuid UserId PK "FK to AspNetUsers, CASCADE"
        uuid RoleId PK "FK to AspNetRoles, CASCADE"
    }

    AspNetRoleClaims {
        int Id PK
        uuid RoleId FK "CASCADE"
        string ClaimType
        string ClaimValue
    }

    AspNetUserClaims {
        int Id PK
        uuid UserId FK "CASCADE"
        string ClaimType
        string ClaimValue
    }

    AspNetUserLogins {
        string LoginProvider PK
        string ProviderKey PK
        uuid UserId FK "CASCADE"
        string ProviderDisplayName
    }

    AspNetUserTokens {
        uuid UserId PK "FK to AspNetUsers, CASCADE"
        string LoginProvider PK
        string Name PK
        string Value
    }

    IssueCategories {
        uuid Id PK
        string Name UK "max 100, unique"
        string Description "max 500"
        bool IsActive
        datetime CreatedAt
        datetime UpdatedAt
    }

    Issues {
        uuid Id PK
        string ReferenceNumber UK "max 32, format CP-YYYY-NNNNNN"
        string Title "max 150"
        string Description "max 4000"
        uuid CategoryId FK "RESTRICT"
        uuid ReporterId FK "RESTRICT"
        uuid DepartmentId FK "nullable, RESTRICT"
        uuid AssignedToId FK "nullable, RESTRICT"
        int Priority "enum 1-4: Low..Critical"
        int Status "enum 1-8: Submitted..Reopened"
        double Latitude
        double Longitude
        string Address "max 300"
        datetime CreatedAt
        datetime UpdatedAt
        datetime ResolvedAt "nullable"
        datetime ResolutionConfirmedAt "nullable"
        datetime RejectedAt "nullable"
        int Version "optimistic concurrency token"
    }

    IssueImages {
        uuid Id PK
        uuid IssueId FK "CASCADE"
        uuid UploadedById FK "RESTRICT"
        string StoredFileName "max 300, server-generated relative path"
        string OriginalFileName "max 200"
        string ContentType "max 100 (image/jpeg, png, webp)"
        bigint SizeBytes
        datetime CreatedAt
    }

    IssueAssignments {
        uuid Id PK
        uuid IssueId FK "CASCADE"
        uuid DepartmentId FK "RESTRICT"
        uuid AssignedToId FK "RESTRICT"
        uuid AssignedById FK "RESTRICT"
        string Remarks "max 1000"
        datetime AssignedAt
        datetime UpdatedAt
        datetime EndedAt "nullable"
        bool IsActive "at most one active per issue (enforced by workflow)"
    }

    IssueStatusHistory {
        uuid Id PK
        uuid IssueId FK "CASCADE"
        uuid ChangedById FK "RESTRICT"
        int FromStatus "nullable for initial record"
        int ToStatus
        datetime ChangedAt
        string Remarks "nullable, max 1000"
    }

    IssueComments {
        uuid Id PK
        uuid IssueId FK "CASCADE"
        uuid AuthorId FK "RESTRICT"
        string Body "max 2000"
        bool IsInternal
        datetime CreatedAt
        datetime UpdatedAt
    }

    Notifications {
        uuid Id PK
        uuid UserId FK "CASCADE"
        uuid IssueId FK "nullable, SET NULL"
        int Type "enum 1-7"
        string Title "max 160"
        string Message "max 600"
        bool IsRead
        datetime CreatedAt
        datetime ReadAt "nullable"
    }

    RefreshTokens {
        uuid Id PK
        uuid UserId FK "CASCADE"
        string TokenHash UK "max 64, SHA-256 of raw token"
        uuid FamilyId "rotation family"
        datetime CreatedAt
        datetime ExpiresAt
        string CreatedByIp "max 64, nullable"
        datetime RevokedAt "nullable, concurrency token"
        string RevokedReason "max 100, nullable"
        string ReplacedByTokenHash "max 64, nullable"
    }

    AuditLogs {
        uuid Id PK
        uuid UserId "nullable, intentionally no FK"
        string UserName "max 256, snapshot"
        string Action "max 100, indexed"
        string EntityType "max 100"
        uuid EntityId "nullable"
        string Details "max 2000"
        string IpAddress "max 64, nullable"
        datetime CreatedAt "indexed"
    }

    SystemSettings {
        string Key PK "max 100"
        string Value "max 500"
        string Description "max 300"
        datetime UpdatedAt
    }

    IssueReferenceCounters {
        int Year PK
        int LastValue "last issued sequence for the year"
    }

    AspNetUsers }o--o| Departments : "belongs to (DepartmentId)"
    AspNetUsers ||--o{ AspNetUserRoles : "has roles"
    AspNetRoles ||--o{ AspNetUserRoles : "assigned to"
    AspNetRoles ||--o{ AspNetRoleClaims : "role claims"
    AspNetUsers ||--o{ AspNetUserClaims : "user claims"
    AspNetUsers ||--o{ AspNetUserLogins : "external logins"
    AspNetUsers ||--o{ AspNetUserTokens : "tokens"

    AspNetUsers ||--o{ RefreshTokens : "owns"
    AspNetUsers ||--o{ Notifications : "receives"

    IssueCategories ||--o{ Issues : "classifies"
    Departments |o--o{ Issues : "responsible for"
    AspNetUsers ||--o{ Issues : "reports (ReporterId)"
    AspNetUsers |o--o{ Issues : "assigned to (AssignedToId)"

    Issues ||--o{ IssueImages : "has evidence"
    AspNetUsers ||--o{ IssueImages : "uploads"
    Issues ||--o{ IssueAssignments : "assignment history"
    Departments ||--o{ IssueAssignments : "assigned department"
    AspNetUsers ||--o{ IssueAssignments : "assignee (AssignedToId)"
    AspNetUsers ||--o{ IssueAssignments : "assigned by (AssignedById)"
    Issues ||--o{ IssueStatusHistory : "status timeline"
    AspNetUsers ||--o{ IssueStatusHistory : "changed by"
    Issues ||--o{ IssueComments : "discussion"
    AspNetUsers ||--o{ IssueComments : "writes"
    Issues |o--o{ Notifications : "refers to (optional)"
```

> The diagram omits the ASP.NET Core Identity `__EFMigrationsHistory` table, which is tooling metadata.
> `AuditLogs`, `SystemSettings` and `IssueReferenceCounters` are intentionally unconnected to other tables:
> audit rows keep a snapshot of the actor so they survive account changes; settings and counters are keyed by
> business keys instead of GUIDs.

---

## 2. Table reference

### 2.1 `AspNetUsers` (`ApplicationUser`)

Extends `IdentityUser<Guid>` with:

| Column | Type | Notes |
| --- | --- | --- |
| `Id` | `uuid` | PK |
| `FirstName`, `LastName` | `varchar(80)` | Required, 2–80 characters validated at API boundary |
| `DepartmentId` | `uuid` NULL | FK → `Departments.Id` (`RESTRICT`). Required for `Staff` and `DepartmentManager` roles by application rules; forbidden for `Citizen`/`Admin` |
| `IsActive` | `boolean` | Default `true`. Inactive users fail JWT validation immediately and cannot be assigned work |
| `CreatedAt`, `UpdatedAt` | `timestamptz` | UTC |
| `Email`, `NormalizedEmail`, `UserName`, `NormalizedUserName` | `varchar(256)` | Identity fields; unique normalized username, indexed normalized email |
| `PasswordHash` | `text` | Identity PBKDF2 hash |
| `SecurityStamp` | `text` | Included as `sst` claim in every JWT and checked on each request; rotated on logout, password change/reset and role changes |
| `PhoneNumber` | `text` | Optional, max 20 chars, digits/`+`/`-`/spaces/parentheses only |
| `LockoutEnd`, `LockoutEnabled`, `AccessFailedCount`, `EmailConfirmed`, `PhoneNumberConfirmed`, `TwoFactorEnabled`, `ConcurrencyStamp` | Identity standard | `RequireConfirmedEmail = false`; no lockout workflow is currently exposed |

Indexes: `EmailIndex (NormalizedEmail)`, `UserNameIndex (NormalizedUserName)` unique, `IX_AspNetUsers_DepartmentId`,
`IX_AspNetUsers_IsActive`.

### 2.2 Identity role & join tables

| Table | Primary key | FK / notes |
| --- | --- | --- |
| `AspNetRoles` | `Id` | `NormalizedName` unique. Seeded roles: `Citizen`, `Staff`, `DepartmentManager`, `Admin` |
| `AspNetUserRoles` | `(UserId, RoleId)` | Both FKs `ON DELETE CASCADE`; each user has exactly one application role |
| `AspNetRoleClaims` | `Id` (identity int) | `RoleId` FK cascade (unused by app logic) |
| `AspNetUserClaims` | `Id` (identity int) | `UserId` FK cascade (unused) |
| `AspNetUserLogins` | `(LoginProvider, ProviderKey)` | `UserId` FK cascade (unused; no external providers configured) |
| `AspNetUserTokens` | `(UserId, LoginProvider, Name)` | `UserId` FK cascade (used by Identity token providers) |

### 2.3 `Departments`

| Column | Type | Constraints |
| --- | --- | --- |
| `Id` | `uuid` | PK |
| `Name` | `varchar(120)` | Required, 2–120 chars, **unique** |
| `Code` | `varchar(12)` | Required, 2–12 chars, `^[A-Za-z0-9_-]+$`, **unique** |
| `Description`, `ContactEmail`, `ContactPhone` | `varchar(500)`, `varchar(256)`, `varchar(30)` | Non-null strings; empty string when not supplied |
| `IsActive` | `boolean` | Inactive departments are hidden from lookup endpoints and cannot receive new staff/assignments |
| `CreatedAt`, `UpdatedAt` | `timestamptz` | UTC |

Seeded: Public Works & Roads (`PWD`), Street Lighting & Electrical (`ELEC`), Waste Management (`WASTE`),
Water & Drainage (`WATER`), Parks & Public Property (`PARKS`).

### 2.4 `IssueCategories`

| Column | Type | Constraints |
| --- | --- | --- |
| `Id` | `uuid` | PK |
| `Name` | `varchar(100)` | Required, 2–100 chars, **unique** |
| `Description` | `varchar(500)` | Required, default empty |
| `IsActive` | `boolean` | Inactive categories are hidden from active lookups |
| `CreatedAt`, `UpdatedAt` | `timestamptz` | UTC |

Seeded: Roads & Potholes, Street Lighting, Waste Management, Drainage & Flooding, Water Supply,
Public Property Damage, Other Community Issues.

### 2.5 `Issues`

| Column | Type | Constraints / meaning |
| --- | --- | --- |
| `Id` | `uuid` | PK |
| `ReferenceNumber` | `varchar(32)` | **Unique**, generated as `CP-{year}-{sequence:D6}` from `IssueReferenceCounters` inside a transaction |
| `Title` | `varchar(150)` | 5–150 chars, trimmed |
| `Description` | `varchar(4000)` | 20–4000 chars, trimmed |
| `CategoryId` | `uuid` | FK → `IssueCategories.Id` (`RESTRICT`) |
| `Priority` | `integer` | `1=Low`, `2=Medium`, `3=High`, `4=Critical` |
| `Status` | `integer` | `1=Submitted`, `2=UnderReview`, `3=Approved`, `4=Assigned`, `5=InProgress`, `6=Resolved`, `7=Rejected`, `8=Reopened` |
| `Latitude`, `Longitude` | `double precision` | Exact issue location (`-90..90`, `-180..180`); only privacy-rounded values leave via the map endpoint |
| `Address` | `varchar(300)` | 3–300 chars, trimmed |
| `ReporterId` | `uuid` | FK → `AspNetUsers.Id` (`RESTRICT`) |
| `DepartmentId` | `uuid` NULL | FK → `Departments.Id` (`RESTRICT`); set when assigned |
| `AssignedToId` | `uuid` NULL | FK → `AspNetUsers.Id` (`RESTRICT`); current assignee |
| `CreatedAt`, `UpdatedAt` | `timestamptz` | UTC |
| `ResolvedAt` | `timestamptz` NULL | Set on transition to `Resolved`; cleared on `Reopened`; starts the reopen window |
| `ResolutionConfirmedAt` | `timestamptz` NULL | Set by the reporter's confirm-resolution action; cleared on `Resolved`/`Reopened` |
| `RejectedAt` | `timestamptz` NULL | Set on transition to `Rejected` |
| `Version` | `integer` | EF Core **optimistic concurrency token**; incremented on every domain mutation |

Indexes: `IX_Issues_ReferenceNumber` (unique), `IX_Issues_Status`, `IX_Issues_CategoryId_CreatedAt`,
`IX_Issues_DepartmentId_Status`, `IX_Issues_AssignedToId_Status`, `IX_Issues_ReporterId_CreatedAt`,
`IX_Issues_CreatedAt`, `IX_Issues_Latitude_Longitude` (bounding-box prefilter for duplicate detection).

### 2.6 `IssueImages`

| Column | Type | Constraints / meaning |
| --- | --- | --- |
| `Id` | `uuid` | PK |
| `IssueId` | `uuid` | FK → `Issues.Id` (`CASCADE`) |
| `UploadedById` | `uuid` | FK → `AspNetUsers.Id` (`RESTRICT`) |
| `StoredFileName` | `varchar(300)` | Server-generated relative path, e.g. `issues/{issueId}/{guid}.jpg`; never derived from the client filename |
| `OriginalFileName` | `varchar(200)` | Sanitised display name |
| `ContentType` | `varchar(100)` | `image/jpeg`, `image/png` or `image/webp`, confirmed by magic bytes |
| `SizeBytes` | `bigint` | Actual stored size; enforced limit `min(Issues.MaxImageSizeMb, 20 MB hard cap)` |
| `CreatedAt` | `timestamptz` | UTC |

Indexes: `IX_IssueImages_IssueId`, `IX_IssueImages_UploadedById`.

### 2.7 `IssueAssignments`

| Column | Type | Constraints / meaning |
| --- | --- | --- |
| `Id` | `uuid` | PK |
| `IssueId` | `uuid` | FK → `Issues.Id` (`CASCADE`) |
| `DepartmentId` | `uuid` | FK → `Departments.Id` (`RESTRICT`) |
| `AssignedToId` | `uuid` | FK → `AspNetUsers.Id` (`RESTRICT`) — staff member |
| `AssignedById` | `uuid` | FK → `AspNetUsers.Id` (`RESTRICT`) — manager/admin who assigned |
| `Remarks` | `varchar(1000)` | Optional text, default empty |
| `AssignedAt`, `UpdatedAt` | `timestamptz` | UTC |
| `EndedAt` | `timestamptz` NULL | Set when the assignment is closed/replaced |
| `IsActive` | `boolean` | New assignment closes any previously active row; only one active row per issue at a time (application-enforced) |

Indexes: `IX_IssueAssignments_IssueId_IsActive`, `IX_IssueAssignments_AssignedToId_IsActive`,
`IX_IssueAssignments_DepartmentId_IsActive`, `IX_IssueAssignments_AssignedById`.

### 2.8 `IssueStatusHistory`

Append-only timeline; one row is written when an issue is created (`FromStatus = NULL`) and for every status
change (including the automatic `Approved/Reopened → Assigned` transition made by the assignment workflow).

| Column | Type | Constraints / meaning |
| --- | --- | --- |
| `Id` | `uuid` | PK |
| `IssueId` | `uuid` | FK → `Issues.Id` (`CASCADE`) |
| `FromStatus` | `integer` NULL | Previous `IssueStatus`; `NULL` for the initial record |
| `ToStatus` | `integer` | New `IssueStatus` |
| `ChangedById` | `uuid` | FK → `AspNetUsers.Id` (`RESTRICT`) |
| `ChangedAt` | `timestamptz` | UTC |
| `Remarks` | `varchar(1000)` NULL | Optional remarks |

Indexes: `IX_IssueStatusHistory_IssueId_ChangedAt`, `IX_IssueStatusHistory_ChangedById`.

### 2.9 `IssueComments`

| Column | Type | Constraints / meaning |
| --- | --- | --- |
| `Id` | `uuid` | PK |
| `IssueId` | `uuid` | FK → `Issues.Id` (`CASCADE`) |
| `AuthorId` | `uuid` | FK → `AspNetUsers.Id` (`RESTRICT`) |
| `Body` | `varchar(2000)` | 1–2000 chars, non-blank |
| `IsInternal` | `boolean` | Internal notes are filtered out server-side for citizens and never returned to them |
| `CreatedAt`, `UpdatedAt` | `timestamptz` | UTC |

Indexes: `IX_IssueComments_IssueId_CreatedAt`, `IX_IssueComments_AuthorId`.

### 2.10 `Notifications`

| Column | Type | Constraints / meaning |
| --- | --- | --- |
| `Id` | `uuid` | PK |
| `UserId` | `uuid` | FK → `AspNetUsers.Id` (`CASCADE`) — recipient |
| `IssueId` | `uuid` NULL | FK → `Issues.Id` (`SET NULL`) — optional related issue |
| `Type` | `integer` | `1=IssueSubmitted`, `2=IssueStatusChanged`, `3=IssueAssigned`, `4=IssueComment`, `5=IssueResolved`, `6=IssueReopened`, `7=InternalNote` |
| `Title` | `varchar(160)` | Notification headline |
| `Message` | `varchar(600)` | Body text |
| `IsRead` | `boolean` | Unread flag |
| `CreatedAt` | `timestamptz` | UTC |
| `ReadAt` | `timestamptz` NULL | Set on first mark-as-read |

Indexes: `IX_Notifications_UserId_IsRead_CreatedAt` (unread badge/count), `IX_Notifications_UserId_CreatedAt`
(listing), `IX_Notifications_IssueId`.

### 2.11 `RefreshTokens`

| Column | Type | Constraints / meaning |
| --- | --- | --- |
| `Id` | `uuid` | PK |
| `UserId` | `uuid` | FK → `AspNetUsers.Id` (`CASCADE`) |
| `TokenHash` | `varchar(64)` | **Unique**; SHA-256 hex of the raw 256-bit token. Raw token only exists in the HttpOnly cookie |
| `FamilyId` | `uuid` | Groups a login session's chain of rotated tokens; revoking the family signs the session out |
| `CreatedAt`, `ExpiresAt` | `timestamptz` | UTC; expiry = created + `Jwt:RefreshTokenDays` (default 7) |
| `CreatedByIp` | `varchar(64)` NULL | Client IP at issue time |
| `RevokedAt` | `timestamptz` NULL | EF Core **concurrency token**; protects against two simultaneous rotations |
| `RevokedReason` | `varchar(100)` NULL | For example `Rotated`, `Logout`, `ReuseDetected`, `PasswordChanged`, `PasswordReset` |
| `ReplacedByTokenHash` | `varchar(64)` NULL | Successor token hash for rotation auditing |

Indexes: `IX_RefreshTokens_TokenHash` (unique), `IX_RefreshTokens_FamilyId`, `IX_RefreshTokens_UserId_ExpiresAt`.

### 2.12 `AuditLogs`

| Column | Type | Constraints / meaning |
| --- | --- | --- |
| `Id` | `uuid` | PK |
| `UserId` | `uuid` NULL | Actor ID snapshot — **no FK** so logs survive account deletion |
| `UserName` | `varchar(256)` | Actor display name snapshot |
| `Action` | `varchar(100)` | Dot-separated action, e.g. `issue.created`, `issue.status_changed`, `admin.user_created`, `auth.login_failed` |
| `EntityType` | `varchar(100)` | Affected entity type, e.g. `Issue`, `User`, `Department`, `SystemSetting` |
| `EntityId` | `uuid` NULL | Affected entity ID when known |
| `Details` | `varchar(2000)` | Human-readable summary (no secrets or tokens) |
| `IpAddress` | `varchar(64)` NULL | Client IP |
| `CreatedAt` | `timestamptz` | UTC |

Indexes: `IX_AuditLogs_Action`, `IX_AuditLogs_CreatedAt`, `IX_AuditLogs_EntityType_EntityId`.

### 2.13 `SystemSettings`

Runtime-editable settings, cached by `SettingsService` and seeded from `SystemSettingKeys.Definitions`.

| Key (`varchar(100)` PK) | Default | Allowed range | Purpose |
| --- | --- | --- | --- |
| `DuplicateDetection.MaxDistanceMeters` | `150` | 10–5000 | Maximum distance between two reports to be considered possible duplicates |
| `DuplicateDetection.MinTextSimilarity` | `0.45` | 0.05–0.95 | Minimum combined title/description similarity (0–1) |
| `DuplicateDetection.CandidateWindowDays` | `90` | 1–365 | Only active issues created within this many days are compared |
| `DuplicateDetection.MaxCandidates` | `5` | 1–20 | Maximum number of suggestions returned |
| `Issues.MaxImagesPerIssue` | `5` | 1–10 | Maximum images attached to one issue |
| `Issues.MaxImageSizeMb` | `5` | 1–20 | Maximum size of one image (also hard-capped at 20 MB) |
| `Issues.ReopenWindowDays` | `14` | 1–90 | Days after `ResolvedAt` during which the reporter may reopen |

Other columns: `Value varchar(500)`, `Description varchar(300)`, `UpdatedAt timestamptz`.

### 2.14 `IssueReferenceCounters`

| Column | Type | Meaning |
| --- | --- | --- |
| `Year` | `integer` PK | Calendar year (UTC) |
| `LastValue` | `integer` | Last sequence number handed out for that year |

The generator increments the row for the current year inside a transaction and formats `CP-{Year}-{Value:D6}`.
The unique index on `Issues.ReferenceNumber` is the final guard against duplicates.

---

## 3. Delete and update behaviour summary

| Relationship | On delete | Reason |
| --- | --- | --- |
| `IssueImages.IssueId → Issues` | `CASCADE` | Evidence belongs to the issue |
| `IssueAssignments.IssueId → Issues` | `CASCADE` | Assignment history belongs to the issue |
| `IssueStatusHistory.IssueId → Issues` | `CASCADE` | Timeline belongs to the issue |
| `IssueComments.IssueId → Issues` | `CASCADE` | Comments belong to the issue |
| `Notifications.IssueId → Issues` | `SET NULL` | Keep the user's notification history if an issue is deleted |
| `Notifications.UserId → AspNetUsers` | `CASCADE` | Notifications are personal |
| `RefreshTokens.UserId → AspNetUsers` | `CASCADE` | Sessions die with the account |
| `Issues.CategoryId → IssueCategories` | `RESTRICT` | Never orphan an issue's classification |
| `Issues.ReporterId / AssignedToId → AspNetUsers` | `RESTRICT` | Preserve accountability; accounts are deactivated, not deleted |
| `Issues.DepartmentId → Departments` | `RESTRICT` | Preserve department accountability |
| `IssueAssignments.DepartmentId / AssignedToId / AssignedById → …` | `RESTRICT` | Preserve assignment audit trail |
| `IssueStatusHistory.ChangedById → AspNetUsers` | `RESTRICT` | Preserve who changed status |
| `IssueComments.AuthorId → AspNetUsers` | `RESTRICT` | Preserve authorship |
| `IssueImages.UploadedById → AspNetUsers` | `RESTRICT` | Preserve uploader |
| `AspNetUsers.DepartmentId → Departments` | `RESTRICT` | A department with members cannot be removed |
| `AuditLogs.UserId` | *(no FK)* | Audit trail survives any account cleanup |

The API exposes **no delete endpoints** for issues, users, departments or categories. Rows are deactivated
(`IsActive = false`) or closed (`IssueAssignments.IsActive = false`, `EndedAt`), keeping historical integrity.

---

## 4. Enum values stored as integers

| Enum | Values |
| --- | --- |
| `IssueStatus` | `Submitted=1`, `UnderReview=2`, `Approved=3`, `Assigned=4`, `InProgress=5`, `Resolved=6`, `Rejected=7`, `Reopened=8` |
| `IssuePriority` | `Low=1`, `Medium=2`, `High=3`, `Critical=4` |
| `NotificationType` | `IssueSubmitted=1`, `IssueStatusChanged=2`, `IssueAssigned=3`, `IssueComment=4`, `IssueResolved=5`, `IssueReopened=6`, `InternalNote=7` |

Explicit numeric values keep the database stable if enum members are reordered in code. The API serialises enums
as strings.

---

## 5. Concurrency, transactions and consistency

- **`Issues.Version`** is configured with `.IsConcurrencyToken()`. Assignment creation/reassignment catches
  `DbUpdateConcurrencyException` and returns `409 Conflict` with a refresh-and-retry message.
- **`RefreshTokens.RevokedAt`** is a concurrency token. Two parallel refreshes of the same token cannot both
  succeed; the losing request is treated as token reuse and the token family is revoked.
- **Issue creation** runs inside an explicit database transaction covering reference-number allocation and the
  issue insert; notifications are queued after commit.
- **Single `SaveChangesAsync` per handler** ensures the entity change, status history row, audit log and
  notification rows commit atomically. Realtime push happens strictly after a successful save and is best-effort.
- **Unique constraints** (`ReferenceNumber`, department `Name`/`Code`, category `Name`, refresh `TokenHash`)
  are translated to `409 Conflict` responses rather than leaking database errors.

---

## 6. Seed and migration lifecycle

`DatabaseInitializer` runs at API startup unless `Database:SkipInitialization=true`:

1. On Npgsql: `Database.MigrateAsync()`; on test SQLite: `EnsureCreatedAsync()`.
2. Seed the four roles if missing.
3. Seed five departments and seven categories **only when the respective table is empty**.
4. Insert any missing `SystemSettingKeys.Definitions` rows (existing values are never overwritten).
5. If `Seed:AdminEmail` and `Seed:AdminPassword` are both configured and no user exists with that email, create
   an active `Admin` account with that password.

Seeding is idempotent and does not create demo issues or fake analytics data. Logs state when optional admin
seeding is skipped.

To regenerate the schema script for review:

```bash
cd backend
dotnet tool restore
dotnet ef migrations script --idempotent \
  --project src/CivicPulse.Infrastructure \
  --startup-project src/CivicPulse.API \
  --output ../artifacts/civicpulse-schema.sql
```

To add a migration after changing an entity or configuration:

```bash
cd backend
dotnet ef migrations add <DescriptiveName> \
  --project src/CivicPulse.Infrastructure \
  --startup-project src/CivicPulse.API
```
