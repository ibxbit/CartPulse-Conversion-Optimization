#!/usr/bin/env bash
# =============================================================================
# CartPulse in-container test runner.
#
# This script is the entrypoint of the `cartpulse-tests` image. It assumes:
#   * .NET SDK 8 and Python 3 + pip are baked into the image (NOT on the host).
#   * An `api` service is already healthy at $CARTPULSE_BASE_URL (compose
#     enforces this via `depends_on: condition: service_healthy`).
#
# Host developers must NEVER invoke this script directly. Use the Docker
# entrypoint instead:
#
#     ./repo/run_tests.sh                  # convenience wrapper
#     docker-compose -f repo/docker-compose.yml up --build \
#         --abort-on-container-exit --exit-code-from tests
#
# Both paths run this script INSIDE the `tests` container so the host needs
# only Docker — no .NET SDK, no Python, no pip install.
# =============================================================================
set -euo pipefail

# When invoked by docker-compose the working_dir is /workspace and this repo
# is mounted/copied at /workspace/repo. Resolve $REPO_DIR off that.
SCRIPT_DIR="$(cd "$(dirname "$0")" && pwd)"
REPO_DIR="$(cd "$SCRIPT_DIR/.." && pwd)"

TESTS_PROJECT="$REPO_DIR/src/CartPulse.Tests/CartPulse.Tests.csproj"
API_PROJECT="$REPO_DIR/src/CartPulse.Api/CartPulse.Api.csproj"
COVERAGE_DIR="$REPO_DIR/coverage"
COVERAGE_XML="$COVERAGE_DIR/coverage.cobertura.xml"
COVERAGE_THRESHOLD="${CARTPULSE_COVERAGE_THRESHOLD:-80}"
HEALTH_TIMEOUT="${CARTPULSE_API_HEALTH_TIMEOUT:-90}"
SKIP_API_BOOT="${CARTPULSE_SKIP_API_BOOT:-1}"

mkdir -p "$COVERAGE_DIR"
rm -f "$COVERAGE_XML"

# --- secret resolution --------------------------------------------------------
# The api container's entrypoint sources /app/.env (baked from .env.example
# during image build) when compose substituted empty values, so its seed
# uses the .env.example defaults. The pytest API_tests then need to log in
# with the SAME credentials, so we resolve secrets from the matching baked
# copy in this container ($REPO_DIR/.env, copied by Dockerfile.tests from
# repo/.env.example) before falling back to an ephemeral generator.
#
# Resolution order per variable:
#   1) operator-supplied value already in the env (shell export / compose),
#   2) value from $REPO_DIR/.env (the in-image bake of .env.example),
#   3) ephemeral random value scoped to this container run (last resort
#      so this script still works in environments where the bake step
#      did not happen — e.g. unit-test invocation outside Docker).
# -----------------------------------------------------------------------------
if [ -f "$REPO_DIR/.env" ]; then
    BAKED_ENV="$REPO_DIR/.env"
    # Source into a subshell-ish manner: only export keys that are still
    # unset in the current env, so operator overrides win.
    while IFS='=' read -r key value; do
        case "$key" in
            ''|\#*) continue ;;
        esac
        # Strip surrounding quotes from the value if present.
        value="${value%\"}"; value="${value#\"}"
        value="${value%\'}"; value="${value#\'}"
        if [ -z "$(eval "echo \"\${$key:-}\"")" ]; then
            export "$key=$value"
        fi
    done < "$BAKED_ENV"
    unset BAKED_ENV
fi

ensure_secret() {
    local var="$1"; local gen_cmd="$2"
    if [ -z "${!var:-}" ]; then
        local value
        value="$(eval "$gen_cmd")"
        export "$var=$value"
        echo "[run_tests] generated ephemeral $var for this run"
    fi
}

ensure_secret CARTPULSE_JWT_SECRET \
    'python3 -c "import secrets; print(secrets.token_hex(32))"'
ensure_secret CARTPULSE_ENC_KEY \
    'python3 -c "import secrets, base64; print(base64.b64encode(secrets.token_bytes(32)).decode())"'
ensure_secret CARTPULSE_ADMIN_PASSWORD \
    'python3 -c "import secrets; print(\"Tr\" + secrets.token_urlsafe(20).replace(\"_\",\"a\").replace(\"-\",\"b\") + \"!1\")"'
ensure_secret CARTPULSE_ANALYST_PASSWORD \
    'python3 -c "import secrets; print(\"An\" + secrets.token_urlsafe(20).replace(\"_\",\"a\").replace(\"-\",\"b\") + \"!2\")"'

echo "[run_tests] === step 1: dotnet test (xUnit + bUnit, with coverage) ==="
dotnet test "$TESTS_PROJECT" \
    --configuration Release \
    --logger "console;verbosity=normal" \
    --results-directory "$COVERAGE_DIR" \
    /p:CollectCoverage=true \
    /p:CoverletOutput="$COVERAGE_XML" \
    /p:CoverletOutputFormat=cobertura \
    /p:Exclude='[xunit*]*%2c[*.Tests]*%2c[*]CartPulse.Api.Migrations.*'

# ----- Step 2: integration suite against a live API -----

API_PID=""
cleanup() {
    if [ -n "${API_PID}" ] && kill -0 "$API_PID" 2>/dev/null; then
        kill "$API_PID" 2>/dev/null || true
        wait "$API_PID" 2>/dev/null || true
    fi
}
trap cleanup EXIT

if [ "$SKIP_API_BOOT" = "0" ]; then
    # Fallback path used when running this container WITHOUT the `api` service
    # (e.g., a single-container CI image). Production compose flow always uses
    # service_healthy on the sibling `api` container, so this branch is rare.
    TEST_DB="/tmp/cartpulse-test.db"
    REPORTS_DIR="/tmp/cartpulse-reports"
    API_PORT="${CARTPULSE_PORT:-3000}"
    BASE_URL="http://127.0.0.1:${API_PORT}"
    API_LOG="/tmp/cartpulse-api.log"

    rm -f "$TEST_DB"
    rm -rf "$REPORTS_DIR"
    mkdir -p "$REPORTS_DIR"

    export ConnectionStrings__Default="Data Source=${TEST_DB}"
    export Reports__PdfOutputPath="${REPORTS_DIR}"
    export Auth__DefaultAdminUsername="${CARTPULSE_ADMIN_USERNAME:-admin}"
    export Auth__DefaultAnalystUsername="${CARTPULSE_ANALYST_USERNAME:-analyst}"
    export Auth__DefaultAdminPassword="$CARTPULSE_ADMIN_PASSWORD"
    export Auth__DefaultAnalystPassword="$CARTPULSE_ANALYST_PASSWORD"
    export Jwt__Secret="$CARTPULSE_JWT_SECRET"
    export Encryption__Key="$CARTPULSE_ENC_KEY"
    export ASPNETCORE_ENVIRONMENT=Development
    export ASPNETCORE_URLS="http://0.0.0.0:${API_PORT}"

    echo "[run_tests] === step 2a: building API (Release) ==="
    dotnet build "$API_PROJECT" --configuration Release --nologo

    echo "[run_tests] === step 2b: starting API on ${BASE_URL} ==="
    nohup dotnet run --project "$API_PROJECT" --configuration Release --no-build > "$API_LOG" 2>&1 &
    API_PID=$!

    BASE_URL_FOR_TESTS="$BASE_URL"
else
    BASE_URL_FOR_TESTS="${CARTPULSE_BASE_URL:-http://api:3000}"
    echo "[run_tests] === step 2: using sibling API at ${BASE_URL_FOR_TESTS} ==="
fi

echo "[run_tests] === step 3: waiting for /api/health (timeout ${HEALTH_TIMEOUT}s) ==="
HEALTHY=0
for i in $(seq 1 "$HEALTH_TIMEOUT"); do
    if curl -fs "${BASE_URL_FOR_TESTS}/api/health" > /dev/null; then
        HEALTHY=1
        echo "[run_tests] API healthy after ${i}s"
        break
    fi
    if [ -n "${API_PID}" ] && ! kill -0 "$API_PID" 2>/dev/null; then
        echo "[run_tests] API process exited before becoming healthy"
        cat /tmp/cartpulse-api.log 2>/dev/null || true
        exit 1
    fi
    sleep 1
done

if [ "$HEALTHY" -ne 1 ]; then
    echo "[run_tests] API did not become healthy within ${HEALTH_TIMEOUT}s"
    [ -f /tmp/cartpulse-api.log ] && tail -n 200 /tmp/cartpulse-api.log
    exit 1
fi

export CARTPULSE_BASE_URL="$BASE_URL_FOR_TESTS"
export CARTPULSE_ADMIN_USERNAME="${CARTPULSE_ADMIN_USERNAME:-admin}"
export CARTPULSE_ADMIN_PASSWORD="$CARTPULSE_ADMIN_PASSWORD"
export CARTPULSE_ANALYST_USERNAME="${CARTPULSE_ANALYST_USERNAME:-analyst}"
export CARTPULSE_ANALYST_PASSWORD="$CARTPULSE_ANALYST_PASSWORD"

echo "[run_tests] === step 4: pytest (unit_tests + API_tests) ==="
set +e
pytest -q "$REPO_DIR/unit_tests" "$REPO_DIR/API_tests"
PYTEST_RC=$?
set -e

if [ "$PYTEST_RC" -ne 0 ]; then
    echo "[run_tests] pytest failed (rc=${PYTEST_RC})"
    [ -f /tmp/cartpulse-api.log ] && tail -n 100 /tmp/cartpulse-api.log
    exit "$PYTEST_RC"
fi

echo "[run_tests] === step 5: coverage threshold check (>= ${COVERAGE_THRESHOLD}%) ==="
COVERAGE_TARGET="$COVERAGE_XML"
if [ ! -f "$COVERAGE_TARGET" ]; then
    COVERAGE_TARGET=$(find "$COVERAGE_DIR" -name "coverage.cobertura.xml" | head -n 1 || true)
fi
if [ -z "$COVERAGE_TARGET" ] || [ ! -f "$COVERAGE_TARGET" ]; then
    echo "[run_tests] no coverage XML produced"
    exit 1
fi
python3 "$REPO_DIR/check_coverage.py" --threshold "$COVERAGE_THRESHOLD" "$COVERAGE_TARGET"

echo "[run_tests] === all checks passed ==="
exit 0
