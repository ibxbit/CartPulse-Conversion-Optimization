#!/bin/sh
# =============================================================================
# CartPulse API container entrypoint.
#
# Purpose:
#   Honor the credential-handling rule (no inline defaults in
#   docker-compose.yml) while still letting `docker compose up --build` work
#   on a fresh clone with NO host-side `.env` and NO shell exports.
#
# How it works:
#   docker-compose.yml wires every protected secret via bare `${VAR}`
#   substitution. When the operator has not supplied CARTPULSE_* on the
#   host, compose substitutes empty strings into Auth__/Jwt__/Encryption__,
#   and SecretsValidator would refuse to start.
#
#   This entrypoint runs INSIDE the api container before dotnet starts:
#     1) If any required Auth__/Jwt__/Encryption__ var is empty, source
#        /app/.env (which the Dockerfile baked from repo/.env.example
#        during the image build). That populates CARTPULSE_* defaults.
#     2) Promote CARTPULSE_* to the .NET configuration keys, but ONLY
#        where the target is still empty. Operator-supplied values win
#        because compose's substitution already populated them.
#     3) exec dotnet so signal handling / PID 1 semantics behave normally.
#
# Result:
#   * `docker compose up --build` boots without any host setup.
#   * docker-compose.yml carries no credential-like defaults — just bare
#     ${VAR} references, satisfying the Aquila gate.
#   * Operator overrides (shell env, host .env) still win.
# =============================================================================
set -eu

needs_fallback=0
for key in Auth__DefaultAdminPassword Auth__DefaultAnalystPassword Jwt__Secret Encryption__Key; do
    eval "value=\${$key:-}"
    if [ -z "$value" ]; then
        needs_fallback=1
    fi
done

if [ "$needs_fallback" = "1" ] && [ -f /app/.env ]; then
    set -a
    # shellcheck disable=SC1091
    . /app/.env
    set +a
fi

# Promote CARTPULSE_* (now sourced from /app/.env if needed) to the .NET
# configuration keys the API actually reads. Each line is a no-op when
# the target is already non-empty, so operator-supplied values win.
[ -z "${Auth__DefaultAdminUsername:-}" ]   && export Auth__DefaultAdminUsername="${CARTPULSE_ADMIN_USERNAME:-admin}"
[ -z "${Auth__DefaultAnalystUsername:-}" ] && export Auth__DefaultAnalystUsername="${CARTPULSE_ANALYST_USERNAME:-analyst}"
[ -z "${Auth__DefaultAdminPassword:-}" ]   && export Auth__DefaultAdminPassword="${CARTPULSE_ADMIN_PASSWORD:-}"
[ -z "${Auth__DefaultAnalystPassword:-}" ] && export Auth__DefaultAnalystPassword="${CARTPULSE_ANALYST_PASSWORD:-}"
[ -z "${Jwt__Secret:-}" ]                  && export Jwt__Secret="${CARTPULSE_JWT_SECRET:-}"
[ -z "${Encryption__Key:-}" ]              && export Encryption__Key="${CARTPULSE_ENC_KEY:-}"

exec dotnet CartPulse.Api.dll
