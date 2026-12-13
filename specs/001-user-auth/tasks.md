---
description: "Implementation tasks for DocFlow user registration and authentication"
---

# Tasks — User Registration and Authentication

**Branch** `001-user-auth`

**Inputs** [Feature specification](spec.md) · [Implementation plan](plan.md) · [Research and decisions](research.md) · [Data model](data-model.md) · [API contract](contracts/auth.openapi.yaml) · [Quickstart](quickstart.md) · [Constitution](../../.specify/memory/constitution.md)

Paths are repository-relative. **[P]** marks tasks that can run together in the corresponding dependency group below, after their prerequisites are complete. **AC** refers to the numbered acceptance scenarios in the named user story. Write the story's API and browser tests before its implementation. Confirm an expected behavior failure before making the implementation pass.

## Phase 1 — Setup

- [X] T001 [P] Create the .NET 10 Web API and xUnit projects in `src/DocFlow.Api/DocFlow.Api.csproj` and `tests/DocFlow.Api.Tests/DocFlow.Api.Tests.csproj`. Add them to `DocFlow.slnx`, pin the SDK in `global.json` and EF tool in `.config/dotnet-tools.json`, and add only the approved runtime and test dependencies.
- [X] T002 [P] Create the minimal React and TypeScript Vite shell under `src/DocFlow.Web/`. Configure the repository-pinned Node LTS version and lockfile in `src/DocFlow.Web/.nvmrc` and `src/DocFlow.Web/package-lock.json`, and the build and Playwright scripts in `src/DocFlow.Web/package.json`. Set up the Playwright base URL and supported browser projects in `src/DocFlow.Web/playwright.config.ts`.
- [X] T003 [P] Configure the dedicated `docflow` Compose project and `sqlserver` service in `compose.yaml` using the locally verified `mcr.microsoft.com/mssql/server:2022-CU22-ubuntu-22.04` image and `pull_policy: never`. Set the container name to `docflow-sql`, bind `127.0.0.1:14331:1433`, and mount the dedicated named volume `docflow-sql-data` at `/var/opt/mssql`. Add a health check and preserve all existing containers and volumes. Add the placeholder-only `.env.example` for `MSSQL_SA_PASSWORD` and ignore `.env`, `src/DocFlow.Api/appsettings.Development.json`, and generated build/test output in `.gitignore`.

## Phase 2 — Foundational work

**Checkpoint** — The migrated SQL Server schema, same-origin HTTPS shell, shared HTTP behavior, and isolated test host work before story development begins.

- [X] T004 [P] Define the Identity account, session, and throttle records and their EF mappings in `src/DocFlow.Api/Data/ApplicationDbContext.cs` and the record files under `src/DocFlow.Api/Data/`. Apply the fields and constraints for [`AspNetUsers.Id`, `AspNetUsers.DisplayName`, `AspNetUsers.Email`, `AspNetUsers.NormalizedEmail`, `AspNetUsers.UserName`, `AspNetUsers.NormalizedUserName`, `AspNetUsers.PasswordHash`, `AspNetUsers.EmailConfirmed` and Identity stamp metadata in data-model.md](data-model.md#user-account--aspnetusers), [`AuthSessions.Id`, `AuthSessions.UserId`, `AuthSessions.StartedAtUtc`, `AuthSessions.LastActivityAtUtc`, `AuthSessions.IdleTimeoutSeconds` and `AuthSessions.AbsoluteExpiresAtUtc` in data-model.md](data-model.md#authenticated-session--authsessions), and [`AuthSignInAttempts.EmailKey`, `AuthSignInAttempts.RecentFailuresUtc`, `AuthSignInAttempts.PauseUntilUtc` and `AuthSignInAttempts.ExpiresAtUtc` in data-model.md](data-model.md#sign-in-attempt-state--authsigninattempts). Preserve database-enforced normalized email uniqueness, the session foreign key, and both expiry indexes.
- [X] T005 [P] Implement shared authentication HTTP behavior in `src/DocFlow.Api/Auth/AuthHttp.cs` and `src/DocFlow.Api/Auth/AntiforgeryEndpoints.cs`. Map `GET /api/auth/antiforgery` and establish the contract's header validation, sanitized Problem Details, credential request size and media-type errors, and `no-store` responses. Keep credentials, tokens, and request bodies out of diagnostics. Covers FR-005, FR-006, FR-009 and FR-011.
- [X] T006 [P] Build the same-origin auth API client in `src/DocFlow.Web/src/auth/api.ts` against the approved contract. Implement typed success and error handling, in-memory antiforgery token acquisition for auth POSTs, and token refresh after an identity change. Keep auth requests and protected state out of browser storage.
- [X] T007 Wire the SQL-backed Identity store, application-cookie options, authorization, antiforgery endpoint, credential-endpoint concurrency limiter, `TimeProvider`, and sanitized error handling in `src/DocFlow.Api/Program.cs` and `src/DocFlow.Api/appsettings.json`. Configure validated session settings, a secret throttle key, and stable Data Protection keys. Add the tracked `src/DocFlow.Api/appsettings.Development.example.json` with a placeholder connection to `127.0.0.1,14331` and database `DocFlow`, a throttle-key placeholder, and approved session defaults. Run the API on the development host using the ignored `src/DocFlow.Api/appsettings.Development.json`. Omit .NET User Secrets, exclude the local Development JSON from publish output, and keep environment variable overrides for CI/CD and deployed environments. Require HTTPS at the public credential ingress, either on the app listener or at trusted TLS termination with a private backend. Refuse HTTP credential submissions before they reach a handler. An HTTP-to-HTTPS redirect does not satisfy this requirement. Wire the Vite build output and public SPA routes in `src/DocFlow.Api/DocFlow.Api.csproj` and `src/DocFlow.Api/Program.cs`, with API paths excluded from shell fallback. Generate and review the initial migration under `src/DocFlow.Api/Data/Migrations/` and apply it explicitly using the quickstart. Covers FR-006, FR-008, FR-009 and FR-011.
- [X] T008 Build the real SQL Server `WebApplicationFactory` fixture in `tests/DocFlow.Api.Tests/Integration/AuthApplicationFactory.cs`. Require a test-capable SQL Server connection. CI must set `DOCFLOW_TEST_SQL_CONNECTION_STRING`. For local runs, use that override when set and otherwise use `ConnectionStrings:DocFlow` from the API's ignored Development settings. Create a unique `DocFlowTest_*` database per fixture, apply the migration there, and delete that database during teardown. Keep the `DocFlow` application database out of integration setup and teardown, use generated test credentials, and inject `FakeTimeProvider` into application, cookie, and stamp-validation paths. Provide anonymous clients and captured diagnostics, and seed an unconfirmed account through Identity. Later authenticated integration tests obtain their cookies through production sign-in. Verify migrations and the shared antiforgery endpoint through the fixture.

## Phase 3 — US1 Register an account (P1)

**Goal** — Register one account per normalized email and offer the same neutral sign-in prompt for valid new and duplicate submissions.

**Independent test** — Submit a valid registration, then an otherwise valid duplicate with case and whitespace variations. Verify identical public responses, one stored account, and that Identity verifies the original password. Check rejected inputs, password screening and form behavior through the API and browser tests. The complete registration-to-landing walk is verified after US2.

### Tests

- [X] T009 [P] [US1] Write registration contract and SQL integration tests in `tests/DocFlow.Api.Tests/Integration/RegistrationTests.cs` for `POST /api/auth/register`. Cover malformed, oversized, missing and invalid input; unsupported media types; missing antiforgery; new/duplicate status, body and relevant header parity; simultaneous duplicates; unmodified credentials; salted hash storage; and sanitized retry behavior on write or screening failure. Covers US1 AC1–AC4 and AC6, FR-001–FR-003, FR-009–FR-011 and SC-001, SC-002, SC-005.
- [X] T010 [P] [US1] Write browser tests in `src/DocFlow.Web/e2e/registration.spec.ts` for registration, the neutral sign-in prompt, field errors, password paste, and password-manager autocomplete attributes. Covers US1 AC1–AC5 and SC-002, SC-005.

### Implementation

- [X] T011 [P] [US1] Implement the Identity registration password policy in `src/DocFlow.Api/Auth/PasswordPolicy.cs` and exercise it in `tests/DocFlow.Api.Tests/Unit/RegistrationPasswordPolicyTests.cs`. Use the planned salted Identity hasher, whole-password matching, character count rules, and unmodified password input. Package the pinned SecLists digest resource and source revision, checksum, and license notice in `src/DocFlow.Api/Auth/PasswordScreening/` via `src/DocFlow.Api/DocFlow.Api.csproj`. Verify the length boundaries, spaces, a length-eligible packaged match, and fail-closed behavior for missing or invalid screening data. Covers US1 AC3–AC4 and AC6, FR-002, FR-009–FR-011 and SC-005.
- [X] T012 [P] [US1] Build the registration form and neutral sign-in prompt in `src/DocFlow.Web/src/auth/RegisterPage.tsx`, and mount the route in `src/DocFlow.Web/src/App.tsx`. Present the password rules before submission, support paste and password-manager autocomplete, and show field-level or retry guidance from the API. Covers US1 AC1–AC5, FR-001, FR-002, FR-009–FR-011 and SC-002, SC-005.
- [X] T013 [US1] Implement and wire `POST /api/auth/register` in `src/DocFlow.Api/Auth/RegistrationEndpoints.cs` and `src/DocFlow.Api/Program.cs`. Normalize with the shared Identity normalizer, validate before distinguishing outcomes, and create through Identity. Treat only expected Identity duplicate results and the named uniqueness conflicts as neutral acknowledgments. Preserve existing credentials, issue no authentication cookie, and return sanitized retry guidance on other failures. Covers US1 AC1–AC4 and AC6, FR-001–FR-003, FR-009–FR-011 and SC-001, SC-002, SC-005.

**Completion** — The registration integration, password policy, and browser suites pass. Simultaneous and normalized duplicate requests leave exactly one account with unchanged credentials.

## Phase 4 — US2 Sign in and access DocFlow (P1)

**Goal** — Sign in with an unverified email, open the protected landing page with a working sign-out action, and enforce the same failed-attempt policy for known and unknown addresses.

**Independent test** — With a fixture-seeded account and a signed-out browser, attempt direct protected access, try valid and invalid credentials, and run the throttle scenarios with an injected server clock. Verify that a successful sign-in opens the landing page and exposes sign-out.

### Tests

- [ ] T014 [P] [US2] Write contract and SQL integration tests in `tests/DocFlow.Api.Tests/Integration/SignInTests.cs` and `tests/DocFlow.Api.Tests/Integration/SignInThrottleTests.cs` for `POST /api/auth/sign-in`, `GET /api/auth/session`, and the basic `POST /api/auth/sign-out` action. Cover normalized unconfirmed sign-in, wrong-versus-unknown response parity, malformed requests, failed authorization and antiforgery, cookie attributes, pause and reset boundaries, parallel checks for the same key, independent keys, real lock contention, and failed writes or commit failures with no session cookie. Start with anonymous clients and obtain authenticated cookies through production `POST /api/auth/sign-in`. Observe calls to the Identity password verifier in the test fixture. Assert one dummy verification for an eligible unknown address and zero verifications during an active pause for registered and unregistered addresses. Assert verifier call counts instead of elapsed time. Use a fake clock for throttle boundaries. Use controlled persistence failures. Covers US2 AC1–AC6, FR-003–FR-007, FR-009, FR-011, FR-012 and SC-001, SC-003, SC-004, SC-006.
- [ ] T015 [P] [US2] Write browser tests in `src/DocFlow.Web/e2e/sign-in.spec.ts` for registration through the landing page, direct access while signed out, normalized sign-in, invalid fields, paste and autocomplete, generic credential and pause feedback, and the working sign-out action on the landing page. Covers US2 AC1–AC5, US1 AC5 and SC-001, SC-003–SC-006.

### Implementation

- [ ] T016 [P] [US2] Implement the per-address throttle and transaction-owned SQL application-lock helper in `src/DocFlow.Api/Auth/SignInThrottle.cs`. Follow the data model's lock return-code, timeout, cancellation and disposal rules, bounded rolling window, exact threshold and pause behavior, and reset rules. Keep the transaction under the caller's control so credential verification, the throttle result and any new session are coordinated. Add deterministic policy tests in `tests/DocFlow.Api.Tests/Unit/SignInThrottlePolicyTests.cs`. Covers US2 AC5–AC6, FR-012 and SC-006.
- [ ] T017 [P] [US2] Implement session creation, cookie issuance, SQL-backed principal validation, and basic current-session invalidation in `src/DocFlow.Api/Auth/AuthSessions.cs` and `src/DocFlow.Api/Auth/SessionEndpoints.cs`. Implement passive `GET /api/auth/session` and authorized, antiforgery-protected `POST /api/auth/sign-out`. Set the cookie ticket expiry to the immutable SQL absolute deadline. Validate user, session and both deadlines. Preserve Identity stamp rejection and suppress ticket renewal. Commit sign-out invalidation before clearing the cookie, preserve independent sessions, and return no protected data when validation fails. Covers US2 AC1 and AC4, FR-004, FR-006–FR-008 and SC-004.
- [ ] T018 [US2] Implement and wire `POST /api/auth/sign-in` and the session endpoints and validator in `src/DocFlow.Api/Auth/SignInEndpoints.cs` and `src/DocFlow.Api/Program.cs`. Validate input and antiforgery, then use the shared normalized email and throttle transaction. For existing accounts verify the password with Identity's `UserManager.CheckPasswordAsync`. Keep account-level Identity lockout outside the sign-in path and use the SQL throttle as the sole authority for failed-attempt restrictions. Perform equivalent dummy verification for eligible unknown addresses. Commit throttle reset and session creation together before issuing a cookie. Return the contract's generic 401, 429 with retry guidance, or 503 outcomes without exposing account existence. Roll back failed writes and avoid automatic replay after an indeterminate commit. Covers US2 AC1–AC6, FR-003–FR-006, FR-009, FR-011, FR-012 and SC-001, SC-003, SC-006.
- [ ] T019 [P] [US2] Build the sign-in form and protected landing view in `src/DocFlow.Web/src/auth/SignInPage.tsx` and `src/DocFlow.Web/src/auth/LandingPage.tsx`, and connect `/sign-in` and `/app` in `src/DocFlow.Web/src/App.tsx`. Use the API contract for field feedback, credential and wait-and-retry guidance, and the sign-out action. Keep protected content hidden until a passive server check succeeds and clear it on sign-out. Covers US2 AC1–AC5, US1 AC5, FR-004–FR-007, FR-009, FR-011, FR-012 and SC-001, SC-003–SC-006.

**Completion** — The sign-in, throttle, and browser suites pass. A valid account can reach the landing page, a signed-out request receives no protected data, and failed checks follow the exact same policy regardless of account existence.

## Phase 5 — US3 End or resume access (P1)

**Goal** — Immediately invalidate the current session on sign-out, enforce both expiration boundaries, and require an active session before displaying protected content after restoration.

**Independent test** — Sign in separately for the sign-out, inactivity, and absolute-expiry scenarios. Reopen the protected page after each. Test history and tab return after sign-out and verify an independent session survives.

### Tests

- [ ] T020 [P] [US3] Write contract, clock-driven policy, and real SQL integration tests in `tests/DocFlow.Api.Tests/Integration/SessionLifecycleTests.cs` for `POST /api/auth/session/activity`, current-session invalidation, and passive session validation. Verify idle and absolute equality boundaries, configured overrides, activity versus passive reads, independent sessions, immediate denial and sign-out/activity concurrency, antiforgery, and fail-closed responses without protected content on database outage. Sign in through the production endpoint. Assert that a pre-sign-in antiforgery request token is rejected with 403 for activity under the new identity and leaves the session unchanged. Fetch a fresh token in the same client and verify that the retried action succeeds. Exercise Identity stamp validation and assert it emits no renewed auth cookie. Verify SQL denies at the original deadline even with a later-expiring test ticket. Verify ended-session guidance and access restored only by new sign-in. Covers US3 AC1–AC4, FR-006–FR-008 and SC-004.
- [ ] T021 [P] [US3] Write browser tests in `src/DocFlow.Web/e2e/session-lifecycle.spec.ts` for sign-out, refresh, back/forward, return to a tab sharing the ended session, and a separate browser context with its own session. Delay revalidation and check visible content both before the response and after denial. For a dedicated cache case, enable back/forward caching where supported using case-scoped launch options in `src/DocFlow.Web/playwright.config.ts`. For Chromium, omit Playwright's default `--disable-back-forward-cache` argument only for that case. Keep browser cookies unchanged in the cache case and assert `pageshow.persisted === true` after navigating back. Verify that the restored view stays hidden during its passive session read and after a controlled ended-session response. Keep the real sign-out cases separate. The integration suite covers actual time boundaries. Covers US3 AC1–AC4 and SC-004.

### Implementation

- [ ] T022 [P] [US3] Complete the activity and expiration paths in `src/DocFlow.Api/Auth/AuthSessions.cs` and `src/DocFlow.Api/Auth/SessionEndpoints.cs`. Implement authorized, antiforgery-protected `POST /api/auth/session/activity` using the conditional monotonic update for [`AuthSessions.LastActivityAtUtc` in data-model.md](data-model.md#authenticated-session--authsessions). Use the immutable deadline and user/session predicates so activity cannot revive an expired or deleted session. Return expired or ended session guidance, keep passive requests read-only, and fail closed on unavailable state. Covers US3 AC1–AC4, FR-006–FR-008 and SC-004.
- [ ] T023 [P] [US3] Complete the protected-view guard in `src/DocFlow.Web/src/auth/LandingPage.tsx` and `src/DocFlow.Web/src/auth/api.ts`. Reuse one passive read on navigation, refresh, history restore, and tab return. Hide synchronously when the page becomes hidden or is being left, and discard stale reads. Record activity only for deliberate landing entry or reload. Clear protected state on sign-out, show ended-session guidance when appropriate, and leave content hidden when revalidation or sign-out needs retry. Covers US3 AC1–AC4, FR-006–FR-008 and SC-004.

**Completion** — The lifecycle integration and browser suites pass. Ended sessions authorize no further protected access, the inactivity and absolute limits are enforced, and protected content stays hidden during restoration until a valid server response.

## Phase 6 — Cross-cutting verification

- [ ] T024 Implement and wire the bounded, non-overlapping expiry sweep described in `specs/001-user-auth/data-model.md` under `src/DocFlow.Api/Auth/AuthExpirySweep.cs` and `src/DocFlow.Api/Program.cs`. Reuse the application-lock helper, skip busy throttle keys, recheck expiry, respect batch limits and shutdown, and keep the sweep independent of request authorization. Verify skipped and refreshed keys, session batch deletion, and cleanup racing a live check in `tests/DocFlow.Api.Tests/Integration/AuthExpirySweepTests.cs`. Covers FR-008, FR-012, SC-004 and SC-006.
- [ ] T025 Run `specs/001-user-auth/quickstart.md` from a clean local checkout using `compose.yaml`, `DocFlow.slnx`, and `src/DocFlow.Web/package.json`. Verify both example files are tracked and their credential-bearing copies are ignored. Apply and review the migration in `DocFlow`, verify backend integration runs use isolated test databases, run all backend and browser checks, complete the acceptance walkthrough, and verify the same-origin publish layout, HTTPS credential transport, and redaction across logs, responses and versioned configuration. Check with synthetic input that HTTP requests cannot reach a credential handler or create account or session state. Measure password verification and lock wait on the intended host against the approved plan. Review evidence against FR-001–FR-012, SC-001–SC-006 and the constitution before marking the feature complete.

## Dependencies and execution order

Default story completion is **Setup → Foundation → US1 → US2 → US3 → Cross-cutting verification**. US1 supplies the account-creation path for the integrated journey. US2 can exercise sign-in independently with its own seeded account, but this execution order avoids conflicting work in `Program.cs` and `App.tsx`. US3 builds on the session and landing-page behavior delivered by US2.

| Group | Start after | Concurrent work allowed |
|---|---|---|
| Setup | Start of implementation | T001, T002, T003 |
| Shared components | All setup tasks | T004, T005, T006 |
| Foundation checkpoint | T004, T005, T006 | T007, then T008 |
| US1 tests | T008 | T009 and T010 |
| US1 implementation | T009 and T010 | T011 and T012 can start together. T013 starts after T011. Both T012 and T013 must finish before the checkpoint. |
| US2 tests | US1 checkpoint | T014 and T015 |
| US2 implementation | T014 and T015 | T016, T017 and T019 can start together. T018 starts after T016 and T017. T018 and T019 must finish before the checkpoint. |
| US3 tests | US2 checkpoint | T020 and T021 |
| US3 implementation | T020 and T021 | T022 and T023 |
| Final verification | US3 checkpoint | T024, then T025 |

For example, US1 can pair registration SQL tests with browser tests, US2 can pair throttle logic with session validation and UI work, and US3 can pair the activity endpoint with the browser restoration guard. Each pair has distinct file ownership and builds against the agreed contract. Run database tests in isolated databases and browser cases with unique test accounts.

## Incremental delivery

Use US1 as the first internal checkpoint. Add US2 for the complete registration-to-landing journey. Finish US3 and the cross-cutting checks before considering this authentication feature complete. Email ownership verification stays in its separately planned feature and remains required before public production release.
