# CartPulse Conversion Optimization Platform

**Project type: fullstack** (ASP.NET Core 8 REST API + Blazor WebAssembly SPA, packaged together and run via Docker).

Self-hosted, fully offline analytics + merchandising platform.
Backend: ASP.NET Core 8 REST API. Frontend: Blazor WebAssembly. Database: SQL Server in production / SQLite in CI + tests. Tests: xUnit + bUnit (.NET) and pytest (Python integration) — both run inside the test container, never on the host.

## One-command start (Docker)

From the `repo/` directory:

```bash
docker compose up --build
```

That is the single supported startup path. The host needs nothing beyond Docker — every other dependency (.NET SDK, Python, pip packages, NuGet, `curl`) lives inside the two images. No host-side `pip install`, no `dotnet restore`, no manual DB import, no `cp .env.example .env`, no shell exports.

For CI / scripted runs that need a hard pass-fail exit code on the same command:

```bash
docker compose up --build --abort-on-container-exit --exit-code-from tests
```

The compose file builds two services and runs them with a healthcheck-gated dependency:

| Service | Image                  | Purpose                                            |
| ------- | ---------------------- | -------------------------------------------------- |
| `api`   | `cartpulse-api`        | ASP.NET Core API + bundled Blazor WASM client      |
| `tests` | `cartpulse-tests`      | xUnit/bUnit + pytest test runner; coverage gate    |

The `tests` container is brought up by the same `docker compose up --build` invocation and waits for `api`'s `/api/health` (`condition: service_healthy`) before running the full suite. Health polling caps at 120 s; `tests` exits non-zero on any failure or coverage shortfall.

### Secret contract (single source of truth)

The credential-handling rule is enforced as ONE consistent contract — no `${VAR:?...}` "required" form, no `${VAR:-default}` "inline default" form, no `__SET_ME_VIA_ENV__` placeholders.

What `repo/docker-compose.yml` actually does:

* Wires each protected variable via **bare `${VAR}` substitution**. When the variable is unset on the host, compose substitutes the empty string (the build still proceeds — there is no `:?` gate).
* Statically guarded by `ConfigSecretHygieneTests.DockerComposeManifest_ReferencesSecretsViaBareInterpolation_NoInlineDefaults`, which fails CI if anyone reintroduces `:-` or `:?` for any of the four protected variables.

What both Dockerfiles do:

* `repo/Dockerfile.api:57` and `repo/Dockerfile.tests:28` `COPY repo/.env.example` into the image as `.env`. Statically guarded by `ConfigSecretHygieneTests.DockerfilesCopyEnvExampleToEnv`.
* `repo/.env.example` is the **single committed source of dev defaults** for `CARTPULSE_*`. Statically guarded by `ConfigSecretHygieneTests.EnvExampleContainsAllRequiredKeys`.

What the api container does at startup (`repo/scripts/api_entrypoint.sh`):

1. If any of `Auth__DefaultAdminPassword`, `Auth__DefaultAnalystPassword`, `Jwt__Secret`, `Encryption__Key` is empty in the container's environment (i.e. compose substituted blank because the operator supplied nothing), source `/app/.env` (the in-image bake of `repo/.env.example`).
2. Promote `CARTPULSE_*` to the .NET configuration keys (`Auth__DefaultAdminPassword`, `Auth__DefaultAnalystPassword`, `Jwt__Secret`, `Encryption__Key`, `Auth__DefaultAdminUsername`, `Auth__DefaultAnalystUsername`) — but **only where the target is still empty**, so any operator-supplied value wins.
3. `exec dotnet CartPulse.Api.dll`. `SecretsValidator` then runs against the now-populated configuration. It still hard-fails on banned/weak/placeholder values, so a stale `.env.example` carrying a banned literal cannot ship.

What the tests container does at startup (`repo/scripts/run_tests_in_container.sh`):

* Sources `$REPO_DIR/.env` (baked from `.env.example` by `Dockerfile.tests`) before any `ensure_secret` call. This makes the pytest fixtures use the same `CARTPULSE_*` values the api container seeded with, so login works end-to-end with no host setup. If the bake step did not happen for some reason, `ensure_secret` falls back to per-run ephemeral randoms (last resort).

How to override for a real deployment (operator wins, in this priority order):

1. **Shell env exports before `docker compose up`** — highest priority. Set `CARTPULSE_*` and compose substitutes them into the api container's `Auth__/Jwt__/Encryption__` env. The entrypoint sees them non-empty and skips the fallback. Example:
   ```bash
   export CARTPULSE_ADMIN_PASSWORD='<≥ 10 chars, mixed case, digit, symbol>'
   export CARTPULSE_ANALYST_PASSWORD='<same strength bar>'
   export CARTPULSE_JWT_SECRET="$(python3 -c 'import secrets; print(secrets.token_hex(32))')"
   export CARTPULSE_ENC_KEY="$(python3 -c 'import secrets, base64; print(base64.b64encode(secrets.token_bytes(32)).decode())')"
   docker compose up --build
   ```
2. **Host `repo/.env`** (gitignored) — compose auto-loads it for `${VAR}` substitution. Same end result as option 1.
3. **Fall through to the in-image `/app/.env`** baked from `repo/.env.example` — this is the dev-default path that makes `docker compose up --build` work on a fresh clone with no setup at all.

`SecretsValidator` (`repo/src/CartPulse.Api/Security/SecretsValidator.cs`) runs in every path and rejects:

* values shorter than 32 UTF-8 bytes (Jwt secret) or that don't decode to exactly 32 bytes (Encryption key),
* any value containing a placeholder marker (`REPLACE_ME`, `CHANGE_ME`, `PLACEHOLDER`, `TODO`, `SET_ME_VIA_ENV`),
* any value listed in `KnownWeakSecrets` (e.g. `ChangeMe!Now1`, `password`, the historic `REPLACE_WITH_…` placeholders, the dev literals previously committed to `appsettings.Development.json`).

## Service endpoints

After `docker-compose up` you can hit:

* `GET  http://localhost:3000/api/health` — liveness probe (used by the healthcheck).
* `GET  http://localhost:3000/swagger` — interactive API explorer.
* Any `/` route under `http://localhost:3000/` — Blazor WASM SPA (login at `/login`, dashboard at `/`).

## Demo credentials

CartPulse seeds two demo accounts at first boot from the values injected into the `api` container's environment. Each password is either the dev default (from `repo/.env` / `repo/.env.example`) or whatever you override via shell env. Use these to sign in via the SPA at `http://localhost:3000/login` or to call the API directly.

| Role    | Username (default) | Password (committed dev default)         | What it can do |
| ------- | ------------------ | ---------------------------------------- | -------------- |
| Admin   | `admin`            | `CartPulseDevAdmin#Pw1`                  | Full authority — rules, canaries, coupons, interventions, users, campaigns, merch, reports. |
| Analyst | `analyst`          | `CartPulseDevAnalyst#Pw1`                | Read-focused — dashboards, menu, reports export/download, notifications. Cannot mutate admin resources (403 on admin-only writes). |

> The dev-default passwords above are the literal values in `repo/.env.example` / `repo/.env`. If you set `CARTPULSE_ADMIN_PASSWORD` / `CARTPULSE_ANALYST_PASSWORD` (in `.env` or via shell export) before `docker compose up`, log in with those values instead. The seed re-syncs the stored bcrypt hash whenever the supplied password fails to verify against what is on disk, so rotating a password against a persistent `cartpulse-data` volume always takes effect on the next boot — no need to wipe the volume.

Default usernames are configurable via `Auth__DefaultAdminUsername` / `Auth__DefaultAnalystUsername`.

Usage notes:

* Both accounts authenticate against `POST /api/auth/login` with `{"username":"...","password":"..."}` and receive a JWT under `token`.
* The Analyst account exists specifically so role boundaries can be verified in the browser without provisioning extra users — it is restricted to read scopes plus user-scoped notifications/reports.
* Both accounts are subject to the same lockout policy as production users (5 failed attempts → 15-minute lockout).
* The compose stack always supplies a strong dev default for both accounts (see `repo/.env.example`); the pending-hash sentinel fallback only kicks in when the API is run directly without any password injection (e.g. in some unit-test boundary scenarios).

## Verification steps

After bringing the stack up with `docker-compose up`, all checks below run **inside containers** — no host-side `curl`, `dotnet`, or `python` is required.

1. **Health (from inside the api container).**

   ```bash
   docker exec cartpulse-api curl -fs http://127.0.0.1:3000/api/health
   ```

   Prints a JSON status payload.

2. **Auth — Admin (from inside the api container).**

   ```bash
   docker exec cartpulse-api sh -c \
     'curl -s -X POST http://127.0.0.1:3000/api/auth/login \
        -H "Content-Type: application/json" \
        -d "{\"username\":\"admin\",\"password\":\"$Auth__DefaultAdminPassword\"}"'
   ```

   Returns a JSON body containing a `token` field (JWT).

3. **Auth — Analyst (from inside the api container).**

   ```bash
   docker exec cartpulse-api sh -c \
     'curl -s -X POST http://127.0.0.1:3000/api/auth/login \
        -H "Content-Type: application/json" \
        -d "{\"username\":\"analyst\",\"password\":\"$Auth__DefaultAnalystPassword\"}"'
   ```

   Returns a JWT. Using that JWT against `GET /api/users` returns `403` (RBAC enforced); against `GET /api/menu` returns `200`.

4. **Frontend bundle (browser).** Open `http://localhost:3000/login` and sign in with the credentials above. The SPA loads, renders the login form, and on success redirects to the dashboard.

5. **Tests passed.** `docker logs cartpulse-tests` ends with `[run_tests] === all checks passed ===` and the container exits with code 0. Equivalently:

   ```bash
   docker wait cartpulse-tests        # prints 0
   ```

6. **Coverage report.** Inside the `tests` container, `repo/coverage/coverage.cobertura.xml` is the Cobertura report parsed against the threshold:

   ```bash
   docker exec cartpulse-tests test -f /workspace/repo/coverage/coverage.cobertura.xml
   ```

## Project layout

```
repo/
├── docker-compose.yml      # the only supported runtime entrypoint
├── Dockerfile.api          # production-like API image
├── Dockerfile.tests        # CI test runner image (.NET SDK + Python live INSIDE this image only)
├── Dockerfile              # backwards-compatible alias of Dockerfile.tests
├── run_tests.sh            # HOST entrypoint — thin Docker-only wrapper around `docker compose up`
├── scripts/
│   └── run_tests_in_container.sh  # IN-CONTAINER runner: dotnet test + pytest + coverage (executes only inside the tests image)
├── check_coverage.py       # parses Cobertura XML, enforces threshold
├── conftest.py             # pytest shared fixtures
├── requirements.txt        # pytest + requests (installed inside the tests image only)
├── unit_tests/             # pytest unit-style tests (CSV, funnel, bcrypt, time, blacklist)
├── API_tests/              # pytest end-to-end HTTP tests (true no-mock against live API)
└── src/
    ├── CartPulse.Api/      # ASP.NET Core REST API
    ├── CartPulse.Client/   # Blazor WebAssembly SPA
    ├── CartPulse.Shared/   # DTOs + enums shared across API and Client
    └── CartPulse.Tests/    # xUnit + bUnit unit/component tests
```

## Configuration knobs

The API and test runner both read these (Docker compose presets sensible defaults):

| Variable                              | Default                                               | Purpose                                  |
| ------------------------------------- | ----------------------------------------------------- | ---------------------------------------- |
| `ConnectionStrings__Default`          | `Data Source=/data/cartpulse.db` (Docker)             | EF Core connection string. Switches to SQLite when it starts with `Data Source=`; SQL Server otherwise. |
| `Reports__PdfOutputPath`              | `/reports`                                            | Where exported PDF reports are written. |
| `Auth__DefaultAdminUsername`          | `admin` (from baked `.env`)                           | Bootstrap admin username. |
| `Auth__DefaultAdminPassword`          | sourced from `/app/.env` if compose substituted blank | Bootstrap admin password. Validated at startup. See [Secret contract](#secret-contract-single-source-of-truth) for the resolution chain. |
| `Auth__DefaultAnalystUsername`        | `analyst` (from baked `.env`)                         | Demo analyst username (used by the seeded Analyst account). |
| `Auth__DefaultAnalystPassword`        | sourced from `/app/.env` if compose substituted blank | Demo analyst password. Same fallback chain + SecretsValidator gate. |
| `Jwt__Secret`                         | sourced from `/app/.env` if compose substituted blank | JWT HMAC signing key. Must be ≥ 32 bytes UTF-8 and not match a known weak/placeholder value. |
| `Encryption__Key`                     | sourced from `/app/.env` if compose substituted blank | AES-GCM key for encrypted-at-rest fields. Base64 of exactly 32 bytes. |
| `Startup__FailOnDbInitError`          | `true`                                                | If true (default), startup aborts when migration/seed fails. Override only for explicit non-prod scenarios. |
| `CARTPULSE_COVERAGE_THRESHOLD`        | `80`                                                  | Minimum line coverage % enforced by `check_coverage.py`. |
| `CARTPULSE_API_HEALTH_TIMEOUT`        | `90`                                                  | Seconds to wait for `/api/health` before failing. |
| `CARTPULSE_SKIP_API_BOOT`             | `0`                                                   | Set to `1` (Docker tests container does this) to skip starting a local API and use `CARTPULSE_BASE_URL` instead. |
| `CARTPULSE_BASE_URL`                  | `http://127.0.0.1:3000`                               | API URL used by pytest. |

## Secret management

The full operational rules and resolution chain live in [Secret contract (single source of truth)](#secret-contract-single-source-of-truth) above. This section documents the static-guard surface that keeps the contract from drifting.

**`appsettings.json` carries no secret keys.** Statically guarded by `ConfigSecretHygieneTests.ProductionAppSettings_ContainsNoSecretValues` and `…ContainsNoBannedLiterals`.

**`appsettings.Development.json` carries no secret leaves.** Statically guarded by `ConfigSecretHygieneTests.DevAppSettings_ContainsNoSecretLeaves` and `…ContainsNoBannedLiterals`.

**`docker-compose.yml` uses bare `${VAR}` substitution only — no `:-` or `:?` defaults for any protected variable.** Statically guarded by `ConfigSecretHygieneTests.DockerComposeManifest_ReferencesSecretsViaBareInterpolation_NoInlineDefaults`.

**Both Dockerfiles bake `repo/.env.example` into the image as `.env`.** Statically guarded by `ConfigSecretHygieneTests.DockerfilesCopyEnvExampleToEnv`.

**Test-runner scripts contain no banned literals and no `:-` literal-fallback expansions for the protected variables.** Statically guarded by `ConfigSecretHygieneTests.RunTestsScript_ContainsNoBannedLiterals` and `…DoesNotEmbedLiteralFallbackForSecrets`.

**`SecretsValidator` runs at every API startup** (`repo/src/CartPulse.Api/Program.cs:39`) and rejects:

* missing or blank values,
* anything on `KnownWeakSecrets` (e.g. `ChangeMe!Now1`, `password`, the historic `REPLACE_WITH_…` placeholders, dev literals previously committed to `appsettings.Development.json`),
* anything containing a placeholder token (`REPLACE_ME`, `CHANGE_ME`, `PLACEHOLDER`, `TODO`, `SET_ME_VIA_ENV`),
* below-strength values (Jwt secret < 32 UTF-8 bytes, Encryption key not exactly 32 decoded bytes).

## Security test coverage

Security-focused tests are split between the .NET test project (unit-level, deterministic) and the pytest API_tests directory (HTTP-level, exercises the live API):

| Boundary | Where | What it asserts |
|----------|-------|-----------------|
| Notification per-user isolation | `CartPulse.Tests/Services/Notifications/NotificationServiceTests.cs`, `NotificationDirectedEdgeCaseTests.cs` | Directed notifications invisible across users, broadcasts use per-user receipts, mark-read on another user's notification is a silent no-op (no leak), unread cap is per-user. |
| Report download object-level authz | `CartPulse.Tests/Services/Reporting/ReportExportServiceTests.cs`, `API_tests/test_report_download_authz.py` | Owner ✓, Admin ✓, non-owner ✗ (403 with stable `report_forbidden`), unknown id ✗ (404 — no enumeration), file-missing-but-metadata-present ✗ (404), idempotent owner re-download. |
| Confirmation-token gate | `API_tests/test_confirmation_gates.py` | Versions revert and rules bulk-delete each: missing token → 412 `Missing`, malformed token → 412 `Unknown`, wrong action signature → 412 `ActionMismatch`, valid token → 200 then immediately 412 `Unknown` (single-use). RBAC fires before the gate (analyst → 403, never 412). |
| Unauthenticated negative path | `API_tests/test_unauthenticated.py` | Every protected endpoint (admin + analyst-allowed) returns 401 to anonymous callers; malformed JWT also 401; `/api/health` stays open for the orchestrator probe. |
| RBAC role boundary | `API_tests/test_rbac.py` | Analyst ✗ on admin routes (403); analyst ✓ on dashboard/menu reads; verified against the seeded demo Analyst account. |
| Auth + lockout + logout | `API_tests/test_auth_and_lockout.py`, `API_tests/test_entities_crud.py`, `unit_tests/test_bcrypt_verification.py` | Bad password, unknown user, lockout window, 423 with remaining seconds, logout revokes JWT for subsequent requests. |
| Secret hygiene | `CartPulse.Tests/Security/SecretsValidatorTests.cs`, `ConfigSecretHygieneTests.cs` | Validator rejects placeholders/weak/missing values; static scan asserts no committed weak literal in production-path manifests/scripts. |
| Startup boundary | `CartPulse.Tests/Startup/StartupMigrationFailureTests.cs` | Seed throws on missing schema; pending sentinel pattern when no admin password injected; password is hashed when one is. |

## Time format contract

Every persisted timestamp in CartPulse is stored as **UTC ISO-8601** — that is the canonical, parseable format used by every API field ending in `…Utc` (e.g., `createdAtUtc`, `atUtc`, `generatedAtUtc`).

The 12-hour clock strings on responses (`createdAtDisplay12h`, `atDisplay12h`, `atDisplay12hFull`, etc.) are **presentation-only** — convenience renderings in the server-local zone for human-facing UI. They are **not** safe to parse and should never be used for sorting, indexing, or downstream processing. The audit list endpoint additionally surfaces explicit `storageFormat` and `displayFormat` metadata to make this contract self-describing.

The legacy aliases `atServerLocal` / `atServerLocalFull` / `createdAtServerLocal` are retained for backward compatibility with the existing client, but the new `…Display12h` names are preferred. They will be removed in a future release.

## Notification & report security model

* **Notifications** are scoped per authenticated principal. Directed notifications (`TargetUserId` set) are visible only to that user; broadcast notifications (`TargetUserId == null`) are visible to everyone but tracked with per-user read receipts in the `NotificationReads` table. The 100-unread cap is enforced **per user**, and `mark-read` calls referencing notifications that belong to other users return `Updated=0` without leaking existence.
* **Report downloads** require object-level authorization. Every successful `/api/reports/export` writes a `ReportExports` row capturing the owner. `/api/reports/download/{id}` responds:
  * `200` only if the requester is the owner or an Admin,
  * `403` (`report_forbidden`) only after a metadata row was found and the requester is neither owner nor Admin,
  * `404` (`report_not_found`) if no metadata row exists, so non-owners cannot enumerate report ids.
