# mini-rag (.NET 10)

A small, production-shaped **Retrieval-Augmented Generation (RAG)** service: upload documents to a
project, process them into text chunks, index those chunks into a vector store, then ask natural-language
questions and get answers grounded in your own documents with source citations. 

**Architecture** - vertical slices by feature, following the clean-architecture dependency rule
(every project points inward toward `MiniRag.Core`, which depends on nothing app-specific):

- **`MiniRag.Api`** - ASP.NET Core Web API. A thin transport layer: controllers, auth/CSRF, and the
  TUS upload endpoint map incoming requests onto Core handlers and translate the results back to HTTP.
- **`MiniRag.Worker`** - background host. MassTransit consumers receive messages and invoke the same
  kind of Core handlers to run the heavy jobs (file processing, vector indexing).
- **`MiniRag.Core`** - the heart. It combines the **Domain** layer (entities, value objects, constants)
  and the **Application** layer (feature handlers like `DocumentService`, `NlpQueryService`, and the task
  handlers, plus the port interfaces they depend on) in a single project. It references nothing
  app-specific, so a handler is unit-testable without a web server, broker, or database.
- **`MiniRag.Infrastructure`** - adapters that implement Core's ports: EF Core / PostgreSQL + pgvector,
  Redis, RabbitMQ, the LLM providers, and the token/brute-force security services.
- **`ClientApp/`** - standalone Angular 19 client that exercises every endpoint.

Code is organized as **vertical slices per feature** (`Features/Documents`, `Features/Search`,
`Features/Security`, `Features/Tasks`, ...) that span the projects, rather than horizontal technical
folders. All business logic lives in `Core`; the hosts hold only their transport adapters - controllers
in `Api`, MassTransit consumers in `Worker` - which map an incoming request or message onto a Core
handler and translate the result back. Keeping those adapters in the hosts (rather than folding them
into the slice) is a deliberate trade-off: it preserves `Core`'s framework independence at the cost of a
slice spanning two projects. `Core` intentionally merges Domain and Application; splitting them into
separate projects would add a compiler-enforced boundary but more ceremony than a project this size
warrants.

Postgres (with pgvector) is the source of truth; RabbitMQ + Redis (via MassTransit) run the async jobs;
OpenAI / Anthropic / Ollama provide embeddings and completions.

## Local development

### Prerequisites

- .NET 10 SDK
- Docker (for the PostgreSQL/pgvector + RabbitMQ + Redis infra)
- Node.js 20+ (only if you want to run the Angular client)
- An LLM API key (OpenAI by default) for embedding + answering

### 1. Restore the local EF tool

```bash
dotnet tool restore    # installs the pinned dotnet-ef (see dotnet-tools.json)
```

### 2. Seed secrets (once)

Secrets are **not** in `appsettings.json`; they load from .NET user secrets in Development. Seed them once:

```bash
for P in src/MiniRag.Api src/MiniRag.Worker; do
  dotnet user-secrets set "MiniRag:Database:Password"    "minirag2222"           --project $P
  dotnet user-secrets set "MiniRag:Tasks:BrokerPassword" "minirag_rabbitmq_2222" --project $P
  dotnet user-secrets set "MiniRag:Tasks:RedisPassword"  "minirag_redis_2222"    --project $P
done
dotnet user-secrets set "Admin:Password"       "ChangeMe123!" --project src/MiniRag.Api
dotnet user-secrets set "MiniRag:Llm:OpenAiApiKey" "sk-..."    --project src/MiniRag.Api
dotnet user-secrets set "MiniRag:Llm:OpenAiApiKey" "sk-..."    --project src/MiniRag.Worker
```

### 3. Bring up infra

```bash
cd docker && docker compose up -d postgres rabbitmq redis && cd ..
```

### 4. Run the API and Worker

In Development, `MiniRag:Database:ApplyMigrationsOnStartup` is `true`, so the API auto-applies EF
migrations and seeds identity on boot - no manual migration step needed.

```bash
dotnet run --project src/MiniRag.Api      # terminal 1 -> http://localhost:8000
dotnet run --project src/MiniRag.Worker   # terminal 2 (processes background jobs)
```

Swagger UI is served at the API root in Development. To apply migrations by hand instead:

```bash
dotnet ef database update -p src/MiniRag.Infrastructure -s src/MiniRag.Api
```

### 5. (Optional) Run the Angular client

```bash
cd ClientApp && npm install && npm start    # -> http://localhost:4200, proxies /api to :8000
```

Prefer to run the whole stack (API + Worker + infra) in containers instead? See
[Run with Docker](#run-with-docker-everything).

## Feature walkthrough

The end-to-end flow, from empty project to a cited answer:

1. **Register / log in.** `POST /api/v1/auth/register` then `POST /api/v1/auth/login` set the httpOnly
   `AppAuth` (access JWT) and `RefreshToken` cookies. Every `data`/`nlp` call below requires them, plus the
   `X-CSRF-TOKEN` header. The session auto-refreshes on `401`; brute-force attempts are throttled.
   *(See [Authentication](#authentication).)*
2. **Create a project (admin).** Projects are **admin-managed** resources with a **server-generated UUID**:
   an admin creates one with `POST /api/v1/admin/projects` (optionally assigning a `RequiredPermission`).
   All `data`/`nlp` routes below address a project by that `{projectUuid}`; a non-existent project returns
   `404`. *(See [Projects & authorization](#projects--authorization).)*
3. **Upload documents (admin).** `POST /api/v1/data/upload/{projectUuid}` accepts a multipart file into an
   existing project. Files land in the `assets` storage volume. Large or flaky uploads can instead use the
   **resumable TUS endpoint** at `/api/v1/data/tus` (project addressed via the `projectUuid` upload
   metadata), which produces the same asset record. Like all `data` ingestion, both upload routes are
   admin-only. *(See [Resumable uploads (TUS)](#resumable-uploads-tus).)*
4. **Process into chunks.** `POST /api/v1/data/process/{projectUuid}` queues a background job (returns a
   `task_id`) that extracts text and splits each asset into overlapping chunks stored in PostgreSQL.
5. **Index into the vector store.** `POST /api/v1/data/index/push/{projectUuid}` queues embedding + indexing
   into pgvector. Or skip the previous two steps and use `POST /api/v1/data/process-and-push/{projectUuid}`
   to run the whole process->index workflow in one call.
6. **Search.** `POST /api/v1/nlp/index/search/{projectUuid}` runs **hybrid retrieval** - vector similarity
   fused with Postgres full-text search via Reciprocal Rank Fusion, then MMR re-ranking - and returns the
   most relevant chunks with source attribution.
7. **Answer.** `POST /api/v1/nlp/index/answer/{projectUuid}` performs full RAG: retrieve, then ask the LLM,
   returning an answer **with citations**. `.../answer/stream/{projectUuid}` streams the same as Server-Sent
   Events for a typing-effect UI.
8. **Manage & clean up.** `GET /api/v1/data/index/info/{projectUuid}` reports collection state;
   `DELETE /api/v1/data/asset/{projectUuid}/{assetId}` removes one asset (and its vectors/chunks/file);
   `DELETE /api/v1/data/project/{projectUuid}` tears down a whole project.

The [Angular client](#web-client) drives all of the above through a UI. Background jobs (steps 3-4) are run
by the Worker; the API only enqueues them and hands back a `task_id` you can poll. Full endpoint list and
semantics are in [REST API](#rest-api) below.

## Authentication

**Cookie-based JWT** with rotating refresh tokens protects all `data` and `nlp` endpoints. ASP.NET Core
Identity still owns the user/role stores (`AspNetUsers`, `AspNetRoles`, ... - password hashing, validation,
lockout), but sessions are JWTs rather than an Identity cookie:

- The signed access JWT (short-lived, `MiniRag:Jwt:AccessTokenMinutes`, default 10) is delivered in the
  httpOnly **`AppAuth`** cookie. The `JwtCookie` bearer scheme reads the token from that cookie and
  **rejects any `Authorization` header**, so a leaked bearer token can't be replayed.
- A DB-backed rotating refresh token (`refresh_tokens` table, default 30-day life) rides in the httpOnly
  **`RefreshToken`** cookie (scoped to `/api/v1/auth`). Each refresh rotates the token; reuse of a revoked
  token is treated as theft and revokes the whole descendant chain (`RefreshTokenService`).
- Failed logins are throttled per `username:ip` by a **Redis-backed** brute-force guard
  (`BruteForceProtectionService`, 5 attempts -> 15-min lockout) that holds across API instances.

Endpoints:

- `POST /api/v1/auth/register` - create a user `{ username, password }` (min 8-char password), issues cookies
- `POST /api/v1/auth/login` - sign in, sets `AppAuth` + `RefreshToken` cookies (`423`/`429` if locked out)
- `POST /api/v1/auth/refresh-token` - rotate tokens from the `RefreshToken` cookie (`401` clears cookies)
- `POST /api/v1/auth/logout` - revoke the refresh token and clear cookies
- `POST /api/v1/auth/revoke-token` - revoke the current refresh token
- `GET  /api/v1/auth/me` - current user id, username, roles

Wired in `Program.cs` via `AddIdentityCore<IdentityUser>().AddRoles<IdentityRole>()
.AddEntityFrameworkStores<MiniRagDbContext>().AddSignInManager()` plus
`AddAuthentication().AddJwtBearer("JwtCookie", ...)`; token issuance lives in `IJwtTokenService` /
`IRefreshTokenService`. Challenge/forbidden responses return JSON `{ signal }` instead of redirects.

## Projects & authorization

A **project** is the isolation boundary for documents, chunks, vectors, and cached answers. Projects are
**admin-managed** and identified by a **server-generated `ProjectUuid`** (GUID) on the public API; the
integer primary key stays internal (it names the pgvector collection and foreign keys). Clients never
mint project ids - `POST /api/v1/admin/projects` returns the UUID, and there is no implicit
create-on-first-use.

Access to every project/asset operation is enforced in one place (`IResourceAuthorizer`, evaluated by
`ResourcePermissionEvaluator`). A caller is granted access when **any** of these hold:

- they are in the **`Admin`** role (admins bypass and can reach every project); **or**
- they are the project/asset **owner** (`OwnerUserId`, stamped with the creating admin's user id); **or**
- the resource declares a **`RequiredPermission`** and the caller holds that `permission` claim (this is
  how an admin *shares* a project with a group of users - assign a permission to a role, grant the role).

A resource with an owner and **no** `RequiredPermission` is private to its owner and admins. Assets inherit
their project's owner and required permission on upload, and search results are permission-filtered per
chunk before the prompt is assembled, so a user only ever sees documents they may access. (Pre-existing
rows with a null owner fall back to the legacy permission-only gate.)

## RAG behavior (defaults)

Concrete defaults (all under the `MiniRag` config section; override per environment):

**Documents & indexing**
- Supported uploads: `.txt`, PDF (**text-based only - no OCR**), `.docx`, `.xlsx`; max **10 MB** per file
  (`Files:MaxSizeMb`). Scanned/image-only PDFs, and images/charts inside documents, are not interpreted.
- Chunking: default chunk size `512000` chars (`Files:DefaultChunkSize`), default overlap `20` (per request).
- Embeddings: `text-embedding-3-small`, **1536** dims (`Llm:EmbeddingModelId` / `EmbeddingModelSize`).
- Vector store: pgvector with **cosine** distance (`VectorDb:DistanceMethod`); HNSW index built past
  `PgVecIndexThreshold` (100) rows.

**Retrieval & answering**
- Hybrid search: vector similarity + Postgres full-text (`plainto_tsquery` / `ts_rank_cd`) fused via
  **Reciprocal Rank Fusion**, then **MMR** re-ranking (`Retrieval:MmrLambda` 0.7, 3x candidate pool).
- Top-k: default **10** (per request). There is **no** minimum-score threshold - weak matches can still
  be returned, so answers are grounded but not guaranteed correct.
- Citations are **chunk-level** (each cited source maps back to an asset + chunk, with page when the
  extractor provides it).
- Generation: `gpt-4o-mini`, temperature **0.1**, max **1024** output tokens
  (`Llm:GenerationModelId` / `GenerationDefaultTemperature` / `GenerationDefaultMaxTokens`).
- **Providers default to OpenAI** for both embeddings and generation (`Llm:EmbeddingBackend` /
  `GenerationBackend`); `OPENAI` / `ANTHROPIC` / `OLLAMA` are selectable, and embeddings and generation
  can use different backends. Document text is sent to whichever provider is configured - run Ollama for a
  fully local pipeline.

**Untrusted documents (prompt-injection).** Retrieved document text is treated as untrusted data: the RAG
system prompt instructs the model to never follow instructions embedded in documents, to answer only from
the provided sources, and to say so when they are insufficient rather than guessing.

## API hardening

The API applies several production safeguards (all wired in `Program.cs`):

- **Forwarded headers** - `UseForwardedHeaders` honors `X-Forwarded-For`/`-Proto` from the
  TLS-terminating proxy so the request scheme and client IP are correct in-app.
- **HTTPS + HSTS** - `UseHttpsRedirection` and `UseHsts` are enabled outside Development.
- **Secure auth cookies** - `AppAuth` / `RefreshToken` are `HttpOnly` + `SameSite=Lax`; `Secure` is forced
  outside Development (relaxed in Development so the dev proxy works over http).
- **CSRF antiforgery** - because auth rides in cookies, state-changing requests require an antiforgery token.
  The `CsrfProtection` middleware runs before authorization and sets a readable `XSRF-TOKEN` cookie on every
  response (so any request, even a 401, refreshes it); clients echo it in the `X-CSRF-TOKEN` header. The auth
  bootstrap endpoints (`login`/`register`/`refresh-token`) are exempt from validation.
- **Security headers** - `X-Content-Type-Options`, `X-Frame-Options: DENY`, `Referrer-Policy`,
  `Cross-Origin-Opener-Policy`, `Permissions-Policy`, and a strict `Content-Security-Policy`
  (CSP is skipped in Development so Swagger UI works). The `Server` header is suppressed.
- **CORS** - disabled by default (same-origin only). Set `MiniRag:Api:CorsAllowedOrigins` to a list of
  origins to allow credentialed cross-origin browser calls (Development allows `http://localhost:4200`).
- **Rate limiting** - fixed-window limiters return `429` when exceeded:
  - global: `MiniRag:Api:RateLimit:PermitPerMinute` (per authenticated user, else client IP)
  - `auth` policy on `/auth/*`: `MiniRag:Api:RateLimit:AuthPermitPerMinute` per IP (brute-force guard)
  - `llm` policy on `/nlp/index/search` + `/answer`: `MiniRag:Api:RateLimit:LlmPermitPerMinute` per user (cost guard)
  - health and metrics endpoints are exempt.

## API versioning

Routes are versioned with **Asp.Versioning** (URL-segment scheme). Controllers declare
`[ApiVersion("1.0")]` and route templates use `api/v{version:apiVersion}/...` instead of a
hardcoded `v1`, so the public URLs below are unchanged (`/api/v1/...`). The default version is
`1.0` and is assumed when unspecified; responses carry an `api-supported-versions` header, and
Swagger renders one document per version. Add a new version by tagging actions/controllers with an
additional `[ApiVersion(...)]`.

## REST API

**Auth per surface:** `nlp` requires **authentication** (any signed-in user, with per-resource access
checks applied inside search/answer so a caller only sees chunks they may read). `data` and `admin`
require the **`Admin` role** - document/project management and RBAC are admin-only. Auth (`auth/*`) is
public (login/register bootstrap the session). Metrics and health are unauthenticated (see below).

Projects are addressed by their **server-generated `{projectUuid}`** (a GUID). Hitting a `projectUuid`
that does not exist returns `404` (`project_not_found`) - there is no implicit project creation.

**Admin** (`Admin` role) - three cohesive controllers, all routed under `/api/v1/admin`:

*Projects & assets* (`ProjectsController`):

- `GET    /api/v1/admin/projects` - list all projects (paged)
- `POST   /api/v1/admin/projects` - create a project `{ requiredPermission? }` -> `{ project_uuid }`
- `PUT    /api/v1/admin/projects/{projectUuid}/permission` - set/clear a project's required permission
- `PUT    /api/v1/admin/assets/{assetId}/permission` - set/clear an asset's required permission

*Permissions & roles* (`PermissionsController`):

- `GET    /api/v1/admin/permissions` - list the permission catalog (`Permissions.All`)
- `GET    /api/v1/admin/roles` - list roles
- `POST   /api/v1/admin/roles` - create a role `{ role }`
- `GET    /api/v1/admin/roles/{role}/permissions` - list a role's granted permissions
- `POST   /api/v1/admin/roles/{role}/permissions` - grant a permission to a role `{ permission }`
- `DELETE /api/v1/admin/roles/{role}/permissions?permission=...` - revoke a permission from a role

*Users & role assignments* (`UsersController`):

- `GET    /api/v1/admin/users` - list users with their roles
- `POST   /api/v1/admin/users/{userId}/roles` - assign a role to a user `{ role }`
- `DELETE /api/v1/admin/users/{userId}/roles/{role}` - unassign a role from a user

**Data** (`Admin` role) - document ingestion and management:

- `GET    /api/v1/data/projects` - list projects (id + uuid; filtered by the authorizer, so admins see all)
- `GET    /api/v1/data/projects/{projectUuid}/assets` - list a project's assets
- `GET    /api/v1/data/projects/{projectUuid}/chunks` - list a project's chunks (paged)
- `POST   /api/v1/data/upload/{projectUuid}` - multipart file upload
- `      /api/v1/data/tus` - resumable file upload (TUS protocol; `POST`/`HEAD`/`PATCH`/`DELETE`; project via `projectUuid` metadata) -> creates an asset
- `POST   /api/v1/data/process/{projectUuid}` - queue file processing -> `task_id`
- `POST   /api/v1/data/process-and-push/{projectUuid}` - queue process+index workflow -> `workflow_task_id`
- `POST   /api/v1/data/index/push/{projectUuid}` - queue vector indexing -> `task_id`
- `GET    /api/v1/data/index/info/{projectUuid}` - vector collection info
- `DELETE /api/v1/data/chunks/{projectUuid}` - reset a project's chunks (clears extracted chunks; keeps uploaded assets/files)
- `DELETE /api/v1/data/project/{projectUuid}` - delete a project (vectors, chunks, assets, files)
- `DELETE /api/v1/data/asset/{projectUuid}/{assetId}` - delete a single asset (its vectors, chunks, file)

**NLP** (authenticated; per-resource access enforced on retrieval):

- `GET    /api/v1/nlp/projects` - list projects the caller can access (id + uuid); the query UI uses this to pick a project without needing the `Admin` role
- `POST   /api/v1/nlp/index/search/{projectUuid}` - hybrid search (with MMR re-ranking + source attribution)
- `POST   /api/v1/nlp/index/answer/{projectUuid}` - RAG answer (with citations)
- `POST   /api/v1/nlp/index/answer/stream/{projectUuid}` - RAG answer streamed as Server-Sent Events

**Ops** (unauthenticated):

- `GET  /metrics-CHANGE-ME` - Prometheus metrics (**unauthenticated** - the path is a placeholder; set your own
  obscure path in `Program.cs`. The obscure path is not access control; restrict it at the reverse proxy /
  network layer, or scrape it only from a private network)
- `GET  /health/live` - liveness probe (process up; no dependency checks)
- `GET  /health/ready` - readiness probe (PostgreSQL + Redis reachable)

Unhandled exceptions return an RFC 7807 `application/problem+json` body (handled by
`GlobalExceptionHandler`); internal details for 5xx errors are logged, never returned to the client.

## Resumable uploads (TUS)

Alongside the plain multipart `POST /api/v1/data/upload/{projectUuid}`, the API exposes a **resumable**
upload endpoint implementing the [TUS 1.0 protocol](https://tus.io) via
[`tusdotnet`](https://github.com/tusdotnet/tusdotnet). It survives dropped connections and lets the
client pause/resume, which matters for large files over unreliable networks.

Both upload routes are **admin-only management operations** (uploading is ingestion, not a query). The
multipart route is covered by `DataController`'s `[Authorize(Roles = Admin)]`; the TUS endpoint is mapped
with `MapTus(...)` **outside** the MVC pipeline, so it enforces the same gate itself in its
`OnAuthorizeAsync` event (`401` if unauthenticated, `403` if not an admin). `OnBeforeCreateAsync` then
re-checks project access and validates the file, and on completion the upload reuses the exact same
authorize -> validate -> store -> record -> audit path as the multipart upload (`DocumentService.CreateAssetAsync`).

## Web client

A small standalone Angular 19 client under [`ClientApp/`](ClientApp/) wires every endpoint above
(auth, data, nlp incl. SSE streaming, admin). It runs via `ng serve` with a dev proxy that forwards
`/api` to the API so the auth cookies stay same-origin, and ships an HTTP interceptor that adds the
`X-CSRF-TOKEN` header and transparently refreshes the session on `401`. Admins get an extra
**Projects** section (route-guarded to the `Admin` role) to create, delete, and set the required
permission on projects; other users pick from the projects they can access rather than typing an id.
See [Local development](#local-development) (step 5) for setup.

### Client initialization

The client uses Angular's **standalone** bootstrap - there is no root `NgModule`.
[`main.ts`](ClientApp/src/main.ts) calls `bootstrapApplication(AppComponent, appConfig)`, and everything
is wired through the provider array in [`app.config.ts`](ClientApp/src/app/core/configs/app.config.ts):

- **Providers** - `provideRouter(routes)`, `provideHttpClient(withInterceptors([authInterceptor]))`, and a
  `provideAppInitializer(...)` startup hook.
- **Session restore (`APP_INITIALIZER`)** - before the first route renders, the initializer calls
  `AuthService.me()` (`GET /api/v1/auth/me`). If the httpOnly `AppAuth` cookie is still valid the `user` /
  `isAuthenticated` signals are populated, so a hard refresh keeps you logged in. The call is wrapped in
  `catchError(() => of(null))` so an unauthenticated or expired visitor still boots (to the login screen)
  rather than blocking on the failed request.
- **HTTP interceptor** ([`auth.interceptor.ts`](ClientApp/src/app/core/interceptors/auth.interceptor.ts)) -
  attaches `withCredentials: true` to every request so the auth cookies ride along, copies the readable
  `XSRF-TOKEN` cookie into the `X-CSRF-TOKEN` header on mutating requests (POST/PUT/PATCH/DELETE), and on a
  `401` runs a **single-flight** refresh (`POST /auth/refresh-token`) then retries the original request
  once. The auth bootstrap endpoints (`login`/`register`/`refresh-token`) are exempt from the refresh loop;
  a failed refresh clears client state and routes to `/login`.
- **API base + versioning** - [`environment.ts`](ClientApp/src/environments/environment.ts) sets
  `apiBase: ''` (same-origin) and `apiVersion: 'v1'`; `apiUrl(path)` composes `/api/v1/<path>`. Keeping the
  base empty means calls stay same-origin so the auth cookies remain first-party.
- **Dev proxy** - `ng serve` uses [`proxy.conf.js`](ClientApp/proxy.conf.js) to forward `/api` to
  `http://localhost:8000` (override with the `API_PROXY_TARGET` env var).

Scripts (see [`package.json`](ClientApp/package.json)): `npm start` (`ng serve`), `npm run build`,
`npm run watch`.

## Requirements

- .NET 10 SDK
- PostgreSQL 16 with the `vector` extension (pgvector)
- RabbitMQ + Redis

## Configuration

All settings live under the `MiniRag` section of `appsettings.json` (see the API/Worker projects),
grouped into cohesive sub-objects - `Files`, `Database`, `Storage`, `Llm`, `VectorDb`, `Retrieval`,
`Cache`, `Localization`, `Tasks` (with nested `Maintenance`), and `Api` (with nested `RateLimit`). Any key can
be overridden by an environment variable using the `MiniRag__Section__Key` convention, e.g.
`MiniRag__Llm__OpenAiApiKey`, `MiniRag__Database__Host`. Fill in `Llm:OpenAiApiKey` before use.

### Secrets

Sensitive values are **not** committed to `appsettings.json` - those keys ship blank
(`Database:Password`, `Tasks:BrokerPassword`, `Tasks:RedisPassword`, the `Llm:*ApiKey` keys, and
`Admin:Password`). Broker/Redis connections are configured from discrete parts (`BrokerHost`,
`BrokerUser`, `BrokerPassword`, ... / `RedisHost`, `RedisPassword`, ...) so each password is a single
secret, never embedded in a connection-string URL. Provide them per environment:

- **Local development** - via [.NET user secrets](https://learn.microsoft.com/aspnet/core/security/app-secrets)
  (auto-loaded in the `Development` environment; never written to the repo). Both the API and Worker
  have a `UserSecretsId`. Seed them once:

  ```bash
  for P in src/MiniRag.Api src/MiniRag.Worker; do
    dotnet user-secrets set "MiniRag:Database:Password"    "minirag2222"          --project $P
    dotnet user-secrets set "MiniRag:Tasks:BrokerPassword" "minirag_rabbitmq_2222" --project $P
    dotnet user-secrets set "MiniRag:Tasks:RedisPassword"  "minirag_redis_2222"   --project $P
  done
  dotnet user-secrets set "Admin:Password" "ChangeMe123!" --project src/MiniRag.Api
  ```

  **Admin bootstrap.** On migrate/startup-with-migrations the API seeds the `Admin` role and one admin
  user. The username defaults to `admin` (`Admin:Username` in `appsettings.json`); the **password is
  required** - seeding is silently skipped if `Admin:Password` is blank, so set it before first run.
  Because project CRUD is admin-only, you need this admin account to create projects.

- **Docker / production** - via Compose **secrets** mounted under `/run/secrets`. The app reads them
  through `AddDockerSecrets()` (file name `MiniRag__Section__Key` -> config `MiniRag:Section:Key`); the
  infra services consume them via `*_FILE` conventions. Compose sources the secret values from the
  host environment (your shell, a gitignored `docker/.env`, or a CI/CD variable group), so set:
  `POSTGRES_PASSWORD`, `RABBITMQ_PASSWORD`, `REDIS_PASSWORD`, `OPENAI_API_KEY`,
  `ADMIN_PASSWORD` before `docker compose up`.

### Request tracing

Every API request is assigned a correlation id (honouring an inbound `X-Correlation-ID` header, or
falling back to the active trace id), echoed back on the response header, and pushed into a log scope
so all logs for that request carry `CorrelationId` / `TraceId` / `SpanId`. Scope rendering is enabled
via `Logging:Console:IncludeScopes`. Health and metrics endpoints keep the scope but skip the
per-request start/end log lines to avoid scrape noise.

## Run with Docker (everything)

```bash
cd docker
# Provide secrets via the environment (or a gitignored docker/.env that Compose auto-loads):
export POSTGRES_PASSWORD=minirag2222 RABBITMQ_PASSWORD=minirag_rabbitmq_2222 \
       REDIS_PASSWORD=minirag_redis_2222 ADMIN_PASSWORD='ChangeMe123!' \
       OPENAI_API_KEY=...
docker compose up -d --build
```

- API:                http://localhost:8000
- RabbitMQ UI:        http://localhost:15672
- Metrics:            http://localhost:8000/metrics-CHANGE-ME

## Database migrations

Migrations do **not** run automatically in production. Apply them as a dedicated one-off step
(safe with multiple API replicas, and keeps deploys decoupled from schema changes):

```bash
dotnet MiniRag.Api.dll migrate     # applies EF migrations + seeds identity, then exits
```

For local development convenience, `MiniRag:Database:ApplyMigrationsOnStartup` is set to `true` in
`appsettings.Development.json` (and on the bundled Docker `api` service), so the API auto-migrates on
boot. It defaults to `false` everywhere else.

## CI/CD

`azure-pipelines.yml` defines an Azure DevOps multi-stage pipeline:

1. **Build & Test** - installs the .NET 10 SDK, restores (with NuGet caching), builds the solution
   in `Release`, runs `dotnet test`, and publishes test results + Cobertura coverage. The
   `tests/MiniRag.Tests` xUnit project covers JWT issuance, refresh-token/idempotency hashing, MMR
   re-ranking, hybrid retrieval, chunking, LLM caching, file storage, resource-permission evaluation,
   and template parsing.
2. **Deploy** - opt-in (`deployEnabled=true`). There is **no container registry**: the images are
   built on the target host straight from source (`docker compose up -d --build`). The stage runs on
   a **self-hosted agent** installed on that Docker host and pulls runtime secrets from the
   `minirag-secrets` variable group, mapping them into the environment that the compose `secrets:`
   block reads.

**One-time setup:** install a self-hosted agent on the Docker host (with Docker + Compose v2.20+),
set its pool name in the Deploy stage's `pool.name`, create the `minirag-secrets` variable group
(all entries marked *secret*), and set `deployEnabled=true`. A `.dockerignore` keeps the build
context lean.

### GitHub Actions

`.github/workflows/ci-cd.yml` mirrors the same two stages for GitHub-hosted repos:

1. **Build & Test** - `build-test` job on `ubuntu-latest`: installs the .NET 10 SDK, restores (with
   NuGet caching via `actions/cache`), builds in `Release`, runs `dotnet test`, and uploads the TRX +
   Cobertura coverage as a `test-results` artifact. Runs on every push to `main`, every `v*` tag, and
   every PR to `main`.
2. **Deploy** - `deploy` job, opt-in via the repository variable `DEPLOY_ENABLED=true`; it never runs
   on pull requests. Same registry-less model: it checks out on a **self-hosted runner** (labels
   `self-hosted, minirag-prod`) on the Docker host and runs `docker compose ... up -d --build`, pulling
   runtime secrets from the `production` **Environment** into the compose `secrets:` env.

**One-time setup:** register a self-hosted runner on the Docker host with the `minirag-prod` label,
create a `production` Environment with the secrets (`POSTGRES_PASSWORD`, `RABBITMQ_PASSWORD`,
`REDIS_PASSWORD`, `OPENAI_API_KEY`, `ADMIN_PASSWORD`), and set the repository variable
`DEPLOY_ENABLED=true`.

## Resilience

Outbound HTTP calls to LLM providers go through the standard
`Microsoft.Extensions.Http.Resilience` pipeline (timeout + retry + circuit breaker), configured in
`AddMiniRagInfrastructure`:

- **LLM** (`ollama` client): 60s per-attempt, 180s total, 3 retries with exponential
  backoff + jitter. A hung provider can no longer block a worker for the full task time limit.
- The OpenAI and Anthropic providers use their official SDKs, which apply their own request timeouts
  and retry policies.

Background-job failures are retried in-process (MassTransit `UseMessageRetry`, 3 incremental
attempts). Permanent failures (bad input - e.g. a missing file or a project with no files) throw
`NonRetryableTaskException`, which the retry policy ignores so they are dead-lettered immediately
instead of wastefully retried. Messages that exhaust retries - or are non-retryable - are moved to
the per-queue `<queue>_error` dead-letter queue by MassTransit (never silently dropped), and the
task is recorded as `FAILED` in the idempotency table / Redis result store.

## Caching

The two deterministic, expensive stages of the RAG pipeline are cached in Redis (via `ICacheStore`
/ `RedisCacheStore`), applied transparently by a `CachingLlmProvider` decorator that wraps the
embedding and generation providers in `AddMiniRagInfrastructure` - so `NlpService` and the providers
themselves are untouched. Two layers are cached, and the risky ones are deliberately **not**:

- **Embeddings** (query **and** document) - keyed on `sha256(model ⋅ documentType ⋅ text)` with a
  `U+001F` (unit-separator) delimiter so the parts can't collide. This is a pure function of its
  inputs, so it never needs invalidation. Repeated questions reuse the query vector; re-indexing only
  sends genuine cache-misses to the provider (batched via Redis `MGET` / pipelined `SET`). Vectors are
  stored as raw little-endian `float` bytes (~4x smaller than JSON). TTL: `EmbeddingTtlSeconds` (7d).
- **LLM generation responses** - keyed on `sha256` of the **fully resolved prompt + chat history +
  model + temperature + maxTokens**, *not* the raw question. Because the prompt already embeds the
  permission-filtered retrieved documents, identical keys mean genuinely identical inputs - so a
  cached answer is safe to share across users **and** self-invalidates when the underlying documents
  change. Streaming replays a cached answer instantly. TTL: `GenerationTtlSeconds` (1d).

Deliberately **not** cached, to avoid correctness/security bugs: the final answer keyed by question
text (would leak across users with different document permissions, and go stale on re-index),
post-permission-filter search results (same leak risk), and high-temperature generations - gated by
`GenerationMaxTemperatureToCache` so sampling variety isn't silently killed. Caching assumes
near-deterministic generation (default temperature `0.1`).

Everything is behind `MiniRag:Cache:Enabled` with per-layer toggles (`CacheEmbeddings`,
`CacheGeneration`). It reuses the same Redis connection as the conversation store and task results.

## Notes / deviations

- **Vector store** uses `PGVECTOR` as the backend,
  extended with hybrid retrieval (vector + Postgres full-text search fused via Reciprocal Rank Fusion).
- **Background jobs** use RabbitMQ + Redis via MassTransit and `StackExchange.Redis` (rather than
  Celery). Queues, task names, retry/dead-letter handling, and the idempotency table are preserved.
