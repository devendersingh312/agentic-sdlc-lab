# Implementation Plan — User Registration and Authentication

**Branch** `001-user-auth` · **Date** 2026-12-07 · **Input** [Feature specification](spec.md)

## Summary

Deliver self-service registration, email-and-password sign-in, a basic authenticated landing page, and sign-out for DocFlow. ASP.NET Core Identity manages accounts and credentials. An ASP.NET Core application cookie identifies a SQL-backed session for immediate revocation and two time limits. React serves the user flows over the same HTTPS origin. The feature permits immediate sign-in with an unverified address. Email-based document and workspace grants require proof of ownership, and the verification workflow is a separate prerequisite for public production release. [Product vision](../../docs/product/vision.md) · [Decisions and alternatives](research.md)

## Technical Context

| Area | Direction |
|---|---|
| Languages and platform | C# on .NET 10 and ASP.NET Core Web API. React and TypeScript built with Vite and served by the same ASP.NET Core application. Modern browsers over HTTPS. |
| Runtime dependencies | ASP.NET Core Identity with the EF Core store, EF Core 10 SQL Server provider, built-in cookie authentication, Data Protection, authorization, antiforgery, rate limiting and Problem Details. |
| Persistence | SQL Server for accounts, sessions, and throttle state. One EF Core context and reviewed migrations. Pinned, breach-derived SecLists blocklist shipped as an offline digest resource. |
| Test tools | xUnit, `WebApplicationFactory`, `FakeTimeProvider`, isolated SQL Server databases, and Playwright against the HTTPS host. |
| Local infrastructure | Docker Compose runs only SQL Server. Reuse the locally verified `mcr.microsoft.com/mssql/server:2022-CU22-ubuntu-22.04` image with `pull_policy: never`. The dedicated `docflow-sql` container maps `127.0.0.1:14331` to `1433/tcp` and uses the `docflow-sql-data` volume. The application runs on the host and connects to the `DocFlow` database. An external supported SQL Server remains an option where the local image is unsupported. |
| Scope and scale | One modular monolith for individuals and small teams. No numeric service-level target in the spec. Verify password-verification cost on a representative host, cap concurrent hashing requests, and use indexed point lookups for current sessions and throttle state. |

## Constitution Check

Checks passed before research and were re-evaluated against the completed design. No exceptions are required. [DocFlow Constitution](../../.specify/memory/constitution.md)

| Principle | Design and acceptance evidence |
|---|---|
| I. Security and data isolation | Server authorization on every protected route, session validation against SQL, same-origin HTTPS, antiforgery on auth POSTs, and negative access tests after both logout and expiry. No sensitive request bodies, credential material or document data in logs, errors, or source. Email ownership grants are outside this slice. |
| II. Simplicity and maintainability | One backend runtime, feature folders, one web client, one EF context, and the existing SQL Server dependency. App-specific logic is limited to policy, tracked sessions, exact throttle behavior, and the browser route guard. |
| III. Specification-driven development | Requirements FR-001–FR-012 and outcomes SC-001–SC-006 map to the implementation and acceptance matrix below. The data model and contract are review inputs. |
| IV. Correctness and testability | Deterministic policy tests, real-database integration tests for concurrency and negative security boundaries, and browser tests for restoration. All existing and feature-specific checks must pass before merge. |
| V. Reliability and operability | Named constraints, transactional throttle decisions and session creation, fail-closed protected access, bounded cleanup, and structured diagnostics without credential or identity data. |
| Technical constraints | .NET 10 and React/TypeScript in a modular monolith. SQL Server stores auth metadata. This feature stores no documents. Document features will use Azure Blob Storage and Azurite locally under the constitution. |
| Workflow and quality gates | Version the plan, contract, migrations and dependency locks. Review and apply deployment migrations explicitly. Follow the validation commands and review the security boundaries before merge. |

## Project Structure

### Documentation

```text
specs/001-user-auth/
├── spec.md
├── plan.md
├── research.md
├── data-model.md
├── contracts/
│   └── auth.openapi.yaml
└── quickstart.md
```

### Source layout for implementation

```text
compose.yaml
.env.example
DocFlow.slnx
src/
├── DocFlow.Api/
│   ├── DocFlow.Api.csproj
│   ├── Program.cs
│   ├── appsettings.Development.example.json
│   ├── Auth/
│   └── Data/
│       └── Migrations/
└── DocFlow.Web/
    ├── package.json
    ├── src/
    │   └── auth/
    └── e2e/
tests/
└── DocFlow.Api.Tests/
    ├── DocFlow.Api.Tests.csproj
    ├── Unit/
    └── Integration/
```

`Program.cs` wires the application. `Auth/` owns endpoints and DTOs, account workflow, password policy, session validation and sign-out, and the sign-in attempt policy. `Data/` contains the application DbContext, EF mappings and migrations. Use Identity and EF directly inside the module. Use one focused SQL application-lock helper for sign-in and throttle cleanup. Add classes only for clear responsibilities. React auth owns form state, the API client and the authenticated route guard. Frontend dependencies are React, the TypeScript build toolchain, and browser tests. Serve the built SPA from `src/DocFlow.Web/dist/` in development and include it in the API publish output for deployment. Serve the public shell on `/register`, `/sign-in` and `/app`. API requests never fall back to the shell.

## Implementation Design

- **Registration** — Validate name, email and password on the server before selecting the account outcome. Trim name and email, preserve password input, apply the shared policy, then create through Identity. The database enforces uniqueness on the normalized email. Handle recognized duplicate conflicts as the same neutral 200 result without mutating the account. Keep `EmailConfirmed` false and omit identity and session data from the response.
- **Sign-in** — Validate and normalize the email, evaluate and update the per-address throttle under a database transaction, and use Identity to verify the password. Use Identity's `UserManager.CheckPasswordAsync` for registered accounts. The SQL-backed throttle is the sole authority for failed-attempt restrictions. Eligible unknown addresses perform equivalent hasher work. An active pause skips credential verification for both cases. Handle lock and transaction failures explicitly. Commit the throttle result before responding and commit reset and session creation together before issuing a cookie. Generic 503 covers unavailable state. Do not replay an indeterminate transaction.
- **Sessions** — Use an HTTPS cookie with an opaque random session reference in protected properties. The server validates each request against SQL and enforces the absolute and inactivity deadlines. User-initiated landing entry records activity explicitly. A passive read or tab restoration never updates activity. Disable sliding and suppress Identity stamp-triggered ticket renewal. The immutable SQL absolute deadline remains authoritative. Sign-out commits invalidation before clearing the cookie and returning success. One browser guard keeps content hidden until a passive session read succeeds on protected navigation, reload, history restore, or tab return.
- **API and errors** — Implement the [OpenAPI contract](contracts/auth.openapi.yaml) using small request and response DTOs, endpoint authorization and ASP.NET Core Problem Details. Require HTTPS at the public credential ingress. Refuse HTTP credential submissions before they reach a handler and keep any backend HTTP listener behind trusted TLS termination private. Cap credential request bodies at 8 KiB. Use field-level errors for input, identical credential failures before throttling, and generic retries during pauses or temporary failures. Match unique-index conflicts by the specific constraint, never by treating all database errors as duplicates. Do not serialize Identity diagnostics or request values.
- **Configuration and operations** — Configure validated, positive session timeouts, defaulting to 30 minutes idle and eight hours absolute. Snapshot limits for new sessions at successful sign-in. Keep the Data Protection key ring stable and protected across restarts. Use separate database migration and runtime permissions in deployed environments. Persist no plaintext passwords, submission digests, raw throttle identifiers, or auth headers in logs. Emit structured operation, outcome category and correlation data for significant failures. Use a bounded, non-overlapping expiry sweep in the app host. Request-time checks remain authoritative.

Use the dedicated `docflow` Compose project, `sqlserver` service and `docflow-sql-data` named volume for local development. Leave existing containers and volumes untouched. Read the local SQL Server credential from the ignored repository-root `.env` file. Read host application settings from the ignored `src/DocFlow.Api/appsettings.Development.json`, without .NET User Secrets. Track only `.env.example` and `src/DocFlow.Api/appsettings.Development.example.json` as templates with placeholders and safe defaults. Keep the local Development JSON out of publish output. Keep environment variable overrides for CI/CD and deployed environments. CI integration runs must supply `DOCFLOW_TEST_SQL_CONNECTION_STRING`. Local runs may use that override or the API's ignored Development connection settings. Each fixture creates a unique `DocFlowTest_*` database, applies the migration there, and deletes the database during teardown. The `DocFlow` application database stays outside integration setup, test writes, and teardown.

See [data model](data-model.md) for normalization, deadlines and transactional invariants. See [quickstart](quickstart.md) for local configuration and test commands.

## Verification Plan

| Requirements | Unit and integration coverage | Browser coverage |
|---|---|---|
| FR-001–FR-003, FR-009, SC-001–SC-002 | Validate required inputs. Compare neutral response, status, headers and persisted data for new, duplicate, normalized and simultaneous submissions. Simulate failed writes and verify sanitized errors and stable data. | Register and follow the sign-in prompt. Verify neutral wording and actionable field feedback. |
| FR-004–FR-005, SC-003 | Verify immediate sign-in for unconfirmed email, identical wrong/unknown responses, and normalized email lookup. Obtain test session cookies through production sign-in. Assert dummy verification for eligible unknown addresses and skipped verification during pauses using verifier call counts. Check that failed sign-in issues no session or cookie. | Sign in, see the authenticated landing page, and check wrong credentials leave the browser signed out. |
| FR-006–FR-008, SC-004 | Check authorization for missing, ended and expired sessions. Assert stale antiforgery rejection after sign-in with unchanged session state, successful retry using a fresh token, denial after current-session invalidation, independent sessions surviving sign-out, logout/activity concurrency, both exact time boundaries, configured overrides, and no idle extension from passive checks. Exercise Identity's stamp-validation path and verify that it emits no replacement auth cookie. Verify that SQL denies access at the original absolute deadline even with a later test-ticket expiry. Test retry and denied access on database failure. | Cover direct entry while signed out, signed-in refresh, sign-out, back/forward and tab return. Check visible content while revalidation is pending and after denial. In a dedicated cache-enabled case, assert `pageshow.persisted` and hidden content during revalidation and after denial. |
| FR-010–FR-011, SC-005 | Test 14/15 and 64/128 boundaries, spaces, no composition rules, a length-eligible match from the packaged blocklist, missing or corrupt screening data, salted Identity hashes and sensitive-data redaction. Verify HTTPS cookie attributes and confirm that plain HTTP cannot reach credential handlers. | Check password autocomplete attributes, actual paste behavior and field guidance. |
| FR-012, SC-006 | Advance the test server clock across the window and pause boundaries. Compare known vs unknown addresses, normalized variants, parallel submissions, no pause extension, reset after successful authentication, and reset after pause completion. Exercise real SQL lock contention, failed writes/commit handling, and cleanup racing a live check. | Confirm generic wait-and-retry feedback. Keep exact timing tests in the integration suite. |

## Complexity Tracking

No constitutional exceptions. SQL-backed sessions and serialized per-email throttle decisions implement explicit acceptance criteria with the existing database. There is no additional service or deployment unit for them.
