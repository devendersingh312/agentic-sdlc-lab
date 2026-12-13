# Quickstart — Validate User Registration and Authentication

Run these commands from the repository root after implementation. Project paths and script names are defined in the [plan](plan.md). The expected HTTP behavior and persistence rules are in the [API contract](contracts/auth.openapi.yaml) and [data model](data-model.md).

## Prerequisites

- .NET 10 SDK and the repository-pinned Node LTS version with npm.
- A trusted ASP.NET Core development HTTPS certificate.
- Docker Engine or Docker Desktop with Compose on a supported x86-64 host and the locally available `mcr.microsoft.com/mssql/server:2022-CU22-ubuntu-22.04` image. For a reachable supported external SQL Server, skip Compose and set its authenticated, encrypted connection string in the ignored Development JSON file. Use isolated databases for integration tests.
- OpenSSL for the example’s generated, local-only values.

## Local setup

Compose starts only `docflow-sql` in the dedicated `docflow` project. It reuses the cached image, maps `127.0.0.1:14331` to container port `1433`, and persists SQL Server data in `docflow-sql-data`. Keep other containers and volumes untouched. The API runs directly on the host and serves the React app over the same HTTPS origin.

Create missing local configuration files from the tracked examples.

```bash
test -f .env || cp .env.example .env
test -f src/DocFlow.Api/appsettings.Development.json || cp src/DocFlow.Api/appsettings.Development.example.json src/DocFlow.Api/appsettings.Development.json
```

Set `MSSQL_SA_PASSWORD` in `.env`. Keep that password when restarting the same initialized DocFlow volume. In `src/DocFlow.Api/appsettings.Development.json`, replace the password placeholder in `ConnectionStrings:DocFlow` with the same local password and set `Auth:ThrottleKey` to a stable local value generated with `openssl rand -base64 32`. The example connection targets `Server=127.0.0.1,14331;Database=DocFlow`. Both local files are ignored by Git. Keep actual credentials out of the tracked examples.

```bash
export ASPNETCORE_ENVIRONMENT=Development

docker compose --project-name docflow --env-file .env up -d --wait sqlserver
dotnet dev-certs https --trust
dotnet tool restore
dotnet restore DocFlow.slnx

dotnet ef database update --project src/DocFlow.Api --startup-project src/DocFlow.Api

npm --prefix src/DocFlow.Web ci
npm --prefix src/DocFlow.Web run build
dotnet run --project src/DocFlow.Api --no-launch-profile --urls https://localhost:7043
```

Use the container bootstrap account and certificate trust override only for this isolated local example. Reuse the saved throttle key on routine restarts so the active pause state survives. Defaults are `Auth:Session:IdleTimeout` set to `00:30:00` and `Auth:Session:AbsoluteLifetime` set to `08:00:00`. For CI/CD and deployed environments, supply configuration through environment variables such as `ConnectionStrings__DocFlow` and `Auth__ThrottleKey`. Use a restricted persistent Data Protection key ring when deployed. Use separate migration credentials and a least-privilege app connection for deployed environments.

## Automated checks

In CI, set `DOCFLOW_TEST_SQL_CONNECTION_STRING` to a test-capable SQL Server connection. For local runs, the fixture uses that override when set and otherwise reads `ConnectionStrings:DocFlow` from the API's ignored `src/DocFlow.Api/appsettings.Development.json`. Use credentials authorized to create and drop disposable databases. The fixture substitutes a unique `DocFlowTest_*` database name, applies the migration and runs test writes there, and deletes that database at teardown. The `DocFlow` application database stays outside integration setup, test writes, and teardown. The tests use an injected server clock for exact time boundaries. Registration uses the packaged offline blocklist. See [provenance and licensing](research.md#3-password-validation-and-compromised-password-screening).

```bash
dotnet test DocFlow.slnx
npm --prefix src/DocFlow.Web exec -- playwright install
DOCFLOW_E2E_BASE_URL=https://localhost:7043 npm --prefix src/DocFlow.Web run test:e2e
```

Run the browser tests against the local HTTPS app started above. The test uses fresh browser contexts and unique test addresses. Run the navigation and restore cases in Chromium, Firefox and WebKit. Use `playwright install --with-deps` where supported if the CI host also needs browser system dependencies.

## Acceptance walkthrough

| Scenario | Expected outcome |
|---|---|
| Open `https://localhost:7043/app` while signed out | Redirect in the browser to `/sign-in`. The shell contains no private data and a protected API read returns 401. |
| Register at `/register`, then submit the same email with altered case and surrounding whitespace | Identical public response, HTTP status and sign-in prompt. Only one account exists and the original password still works. Neither submission claims an account was created. |
| Try a 14-character password, a screened password that meets the length policy, and a long passphrase containing spaces | Invalid passwords get actionable correction. An otherwise eligible long passphrase registers. Verify paste and the password manager field hints. |
| Use a wrong password for a known account and try an unknown address | Same generic credential feedback until the pause. The fifth failed check within 15 minutes triggers a generic five-minute retry response. Further attempts during the pause preserve the end time. Exercise exact boundaries and resets through the integration tests. |
| Sign in with valid credentials | Reach `/app` immediately with an unverified address. Refresh preserves access while the session is active. |
| In a second same-context tab open `/app`, then sign out in the first tab | Current session requests are denied. Back, forward, refresh, and returning to the second tab keep protected content hidden while the session read is delayed and after it returns 401. A separate browser context with its own valid session stays signed in. |
| In the integration suite, advance server time through stamp validation and to each expiry boundary | Stamp validation leaves the authentication cookie unchanged. Passive requests leave both deadlines unchanged. User activity moves only the idle deadline. SQL denies the session at the original absolute deadline, even with a later test-ticket expiry. Reauthentication creates a new session. |
| In the integration suite, hold the per-email SQL lock or force a write or commit failure | The request fails closed with generic 503 and no cookie. Concurrent same-email checks follow the exact threshold. Cleanup skips a busy key and retains refreshed rows. |
| Omit the CSRF header from an otherwise eligible auth POST | The API rejects the request and leaves account or session state intact. |
