#!/usr/bin/env bash
# =============================================================================
# CartPulse Docker-only test entrypoint.
#
# This host-side script is a thin wrapper around docker compose. It NEVER
# installs anything on the host, NEVER invokes dotnet, pytest, python, pip,
# or curl on the host, and NEVER expects those tools to be present. The
# only host dependencies are `docker` plus shell coreutils that ship with
# every POSIX environment (`base64`, `tr`, `head`, `dd` — Git Bash, WSL,
# macOS, and Linux all have these out of the box).
#
# What it does:
#   1) Picks whichever Compose CLI flavor is on PATH (`docker compose` or
#      the legacy `docker-compose`).
#   2) Materializes ephemeral random secrets for the compose stack from
#      /dev/urandom (only when the operator has not already exported real
#      ones). Docker compose's `${VAR:?...}` gates are evaluated against
#      this shell, so the values MUST be present here, not just inside the
#      tests container.
#   3) Brings up the full stack (`api` + `tests`) defined in
#      repo/docker-compose.yml.
#   4) Streams output from both containers and exits with the `tests`
#      container's exit code, so CI gets a hard pass/fail.
#
# What actually runs the tests:
#   The `tests` service in docker-compose.yml runs
#   repo/scripts/run_tests_in_container.sh INSIDE the cartpulse-tests image
#   (.NET SDK + Python + pip installed there, never on the host).
#
# Usage:
#   ./repo/run_tests.sh                # build + run + exit on tests' status
#   ./repo/run_tests.sh down           # stop and remove the stack
#   ./repo/run_tests.sh logs           # follow logs of the running stack
# =============================================================================
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "$0")" && pwd)"
COMPOSE_FILE="$SCRIPT_DIR/docker-compose.yml"

if [ ! -f "$COMPOSE_FILE" ]; then
    echo "[run_tests] expected docker-compose.yml at $COMPOSE_FILE" >&2
    exit 1
fi

# --- Compose CLI auto-detection ---------------------------------------------
if docker compose version >/dev/null 2>&1; then
    COMPOSE=(docker compose)
elif command -v docker-compose >/dev/null 2>&1; then
    COMPOSE=(docker-compose)
else
    echo "[run_tests] neither 'docker compose' nor 'docker-compose' is on PATH." >&2
    echo "[run_tests] install Docker Desktop or the Compose plugin and retry." >&2
    exit 1
fi

if ! docker info >/dev/null 2>&1; then
    echo "[run_tests] Docker daemon is not reachable. Start Docker and retry." >&2
    exit 1
fi

# --- Ephemeral secret minting (host-side, no language runtime needed) -------
#
# docker-compose.yml refuses to start unless these env vars are set, because
# they back SecretsValidator's strength bar. To keep "docker compose up" a
# true one-command experience we mint random values here when the operator
# has not exported real ones. No literal fallback is ever committed.
#
# All generators use /dev/urandom + coreutils only — no python, no openssl,
# no pip install required on the host.
# ---------------------------------------------------------------------------
gen_hex() {
    # bytes -> lowercase hex string of length (bytes * 2)
    local bytes="$1"
    head -c "$bytes" /dev/urandom | od -An -tx1 | tr -d ' \n'
}

gen_b64() {
    # bytes -> standard base64 with padding, single line
    local bytes="$1"
    head -c "$bytes" /dev/urandom | base64 | tr -d '\n'
}

gen_password() {
    # 24 url-safe base64 chars + a fixed strong suffix to satisfy the
    # uppercase/digit/symbol policy enforced by SecretsValidator.
    head -c 18 /dev/urandom | base64 | tr -d '\n=' | tr '+/' 'ab' | head -c 24
}

ensure_secret() {
    # ensure_secret <ENV_VAR> <generator_command>
    local var="$1"; shift
    if [ -z "${!var:-}" ]; then
        local value
        value="$("$@")"
        export "$var=$value"
        echo "[run_tests] generated ephemeral $var for this run"
    fi
}

ensure_secret CARTPULSE_JWT_SECRET    gen_hex 32
ensure_secret CARTPULSE_ENC_KEY       gen_b64 32
ensure_secret CARTPULSE_ADMIN_PASSWORD bash -c 'echo "Tr$(head -c 16 /dev/urandom | base64 | tr -d "\n=" | tr "+/" "ab" | head -c 20)!1"'
ensure_secret CARTPULSE_ANALYST_PASSWORD bash -c 'echo "An$(head -c 16 /dev/urandom | base64 | tr -d "\n=" | tr "+/" "ab" | head -c 20)!2"'

# --- Sub-commands ------------------------------------------------------------
case "${1:-up}" in
    up)
        # Wipe persistent volumes from any prior run so the API boots against a
        # fresh SQLite DB and an empty reports/ directory. This is required
        # because each invocation mints a fresh ephemeral Encryption__Key:
        # leaving encrypted rows from a previous run with a different key
        # would cause an AuthenticationTagMismatchException at seed time.
        echo "[run_tests] cleaning previous volumes via: ${COMPOSE[*]} -f $COMPOSE_FILE down -v"
        "${COMPOSE[@]}" -f "$COMPOSE_FILE" down -v --remove-orphans >/dev/null 2>&1 || true

        echo "[run_tests] running stack via: ${COMPOSE[*]} -f $COMPOSE_FILE up ..."
        # --abort-on-container-exit tears the api container down when tests
        # exits; --exit-code-from tests propagates the tests container's exit
        # code back to this script so CI can fail on a non-zero result.
        exec "${COMPOSE[@]}" -f "$COMPOSE_FILE" up \
            --build \
            --abort-on-container-exit \
            --exit-code-from tests
        ;;
    down)
        echo "[run_tests] tearing down stack ..."
        exec "${COMPOSE[@]}" -f "$COMPOSE_FILE" down -v
        ;;
    logs)
        echo "[run_tests] streaming logs ..."
        exec "${COMPOSE[@]}" -f "$COMPOSE_FILE" logs -f
        ;;
    *)
        echo "[run_tests] unknown sub-command '$1' (expected: up | down | logs)" >&2
        exit 2
        ;;
esac
