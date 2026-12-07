# Khaled Tasks API

[العربية](README.ar.md) | English

A task management REST API built with ASP.NET Core 8, EF Core and SQLite. It covers the parts of a real backend: JWT authentication with two roles, refresh token rotation, per-user ownership rules, filtering, sorting and pagination, request validation, and one consistent error shape for every failure.

This is a personal project I built to practise backend design end to end, and it runs with two commands.

## Features

- **JWT authentication.** Access tokens live 15 minutes. Refresh tokens live 7 days, are rotated on every use, and are stored only as SHA-256 hashes.
- **Refresh token reuse detection.** Replaying a rotated token revokes every session of that user.
- **Two roles.** `Member` and `Admin`, enforced with `[Authorize(Roles = ...)]` and a policy.
- **Ownership rules.** A member can only read and change their own tasks. Asking for somebody else's task returns 404, not 403, so the API does not confirm that the task exists. An admin sees everything and can filter by owner.
- **Task CRUD** with status, priority, due date and description.
- **List endpoint** with filtering (`status`, `priority`, `search`, `dueFrom`, `dueTo`, `ownerId`), sorting (`sortBy`, `sortDir`) and pagination (`page`, `pageSize`), returning the total count and page count.
- **Validation** through data annotations, returning a `ValidationProblemDetails` with the field errors.
- **Global exception handling.** One middleware maps every failure to RFC 9457 `application/problem+json` with a `traceId`.
- **Swagger UI** with the bearer scheme wired up, so you can authorise and call any endpoint from the browser.
- **36 integration tests** that boot the real pipeline against an in-memory SQLite database.

## Tech stack

| Area | Choice |
| --- | --- |
| Runtime | .NET 8 / ASP.NET Core 8 |
| Data | EF Core 8 with SQLite and code-first migrations |
| Auth | JWT bearer (`Microsoft.AspNetCore.Authentication.JwtBearer`), `PasswordHasher<T>` for passwords |
| Docs | Swashbuckle 6 (Swagger UI + OpenAPI 3) |
| Tests | xUnit + `Microsoft.AspNetCore.Mvc.Testing` |

## Run it

You need the .NET 8 SDK.

```bash
git clone <this repo>
cd task-management-api
dotnet restore
dotnet run --project src/KhaledTasks.Api
```

Then open <http://localhost:5080/swagger>.

The database is created and migrated on start-up. In development two accounts are seeded:

| Account | Email | Password | Role |
| --- | --- | --- | --- |
| Administrator | `admin@khaledtasks.local` | `Admin#12345` | Admin |
| Demo member | `demo@khaledtasks.local` | `Demo#12345` | Member |

The demo member comes with four sample tasks. Both accounts exist only when the environment is Development.

## Call it

```bash
# sign in
curl -s http://localhost:5080/api/auth/login \
  -H "Content-Type: application/json" \
  -d '{"email":"demo@khaledtasks.local","password":"Demo#12345"}'

# copy accessToken from the response, then
curl -s "http://localhost:5080/api/tasks?status=Todo&sortBy=Priority&sortDir=Desc&page=1&pageSize=5" \
  -H "Authorization: Bearer <accessToken>"

# create a task
curl -s -X POST http://localhost:5080/api/tasks \
  -H "Authorization: Bearer <accessToken>" \
  -H "Content-Type: application/json" \
  -d '{"title":"Write the deployment checklist","priority":"High","dueDateUtc":"2026-12-20T09:00:00Z"}'
```

## Endpoints

| Method | Route | Who | Notes |
| --- | --- | --- | --- |
| POST | `/api/auth/register` | anyone | Creates a `Member` and returns the first token pair |
| POST | `/api/auth/login` | anyone | Returns an access token and a refresh token |
| POST | `/api/auth/refresh` | anyone with a refresh token | Rotates the refresh token |
| POST | `/api/auth/logout` | authenticated | Revokes the refresh token it is given |
| GET | `/api/auth/me` | authenticated | Profile of the caller |
| GET | `/api/tasks` | authenticated | Filtered, sorted, paged list |
| GET | `/api/tasks/{id}` | owner or admin | |
| POST | `/api/tasks` | authenticated | Admins may pass `ownerId` |
| PUT | `/api/tasks/{id}` | owner or admin | Replaces the editable fields |
| PATCH | `/api/tasks/{id}/status` | owner or admin | Status only |
| DELETE | `/api/tasks/{id}` | owner or admin | |
| GET | `/api/admin/users` | admin | |
| PATCH | `/api/admin/users/{id}/role` | admin | Refuses to demote the last administrator |

## How the pieces fit

```
src/KhaledTasks.Api
├── Controllers      thin HTTP layer, one controller per area
├── Contracts        request and response records with the validation rules
├── Services         AuthService, TaskService, TokenService (business rules live here)
├── Domain           AppUser, TaskItem, RefreshToken, enums
├── Data             AppDbContext, migrations, seeder
└── Infrastructure   problem details middleware, ApiException types, claims helpers
```

Controllers only translate HTTP to service calls. The ownership rule, the token rotation and the query building sit in the services, which is what makes them testable without a web server.

### Auth flow

1. `POST /api/auth/register` or `/login` returns an access token (JWT, 15 minutes) and a refresh token (random 64 bytes, 7 days).
2. The client sends the access token as `Authorization: Bearer <token>`.
3. When it expires, `POST /api/auth/refresh` exchanges the refresh token for a new pair. The old refresh token is revoked and linked to its replacement.
4. If a revoked token is presented again, the API treats it as stolen: every active refresh token of that user is revoked and the call returns 401.

Refresh tokens are stored as SHA-256 hashes, so a database leak cannot be replayed as a live session. Password hashing uses ASP.NET Core `PasswordHasher<T>` (PBKDF2 with a per-user salt).

### Errors

Every failure returns `application/problem+json`:

```json
{
  "type": "https://httpstatuses.io/404",
  "title": "Resource not found.",
  "status": 404,
  "detail": "Task 42 was not found.",
  "instance": "/api/tasks/42",
  "traceId": "0HNQKH55L6NQ7:00000001"
}
```

Validation failures add an `errors` object keyed by field. Unhandled exceptions become a 500 with the same shape, and the stack trace is only included in Development.

## Tests

```bash
dotnet test
```

36 tests, all green. They cover registration, login, wrong password, token rotation, reuse detection, logout, role checks, the admin-only endpoints, task CRUD, ownership isolation, filtering, search, sorting, pagination and validation. `ApiFactory` swaps the SQLite file for an in-memory database and boots the real `Program`, so middleware, authentication and EF Core all run.

## Configuration

| Key | Meaning |
| --- | --- |
| `ConnectionStrings:Default` | SQLite connection string |
| `Jwt:Issuer`, `Jwt:Audience` | token issuer and audience |
| `Jwt:Key` | signing key, at least 32 bytes |
| `Jwt:AccessTokenMinutes` | access token lifetime |
| `Jwt:RefreshTokenDays` | refresh token lifetime |
| `Admin:Email`, `Admin:Password` | account created on first start |
| `SeedDemoData` | seeds the demo member and sample tasks (development only) |

`appsettings.Development.json` holds a placeholder signing key and the seeded passwords so the project runs out of the box. The API refuses to start outside Development while that placeholder is still in use. For anything real, set the values with user secrets or environment variables:

```bash
dotnet user-secrets set "Jwt:Key" "<a long random string>" --project src/KhaledTasks.Api
dotnet user-secrets set "Admin:Password" "<a strong password>" --project src/KhaledTasks.Api
```

## Notes on what is not here

No deployment pipeline, no Docker image and no rate limiting. The scope was the API itself: auth, ownership, queries, errors and tests. SQLite keeps the project runnable anywhere; the data layer is EF Core, so moving to PostgreSQL or SQL Server is a provider change plus a new migration.
