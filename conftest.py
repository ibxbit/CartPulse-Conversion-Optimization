"""Shared pytest fixtures for the CartPulse test suites.

The API is launched by the ``tests`` container (see
``repo/docker-compose.yml``) and only ever talks to the test runner over
HTTP — there is no in-process / host runtime here.

Token strategy:
  * ``admin_token`` / ``analyst_token`` are session-scoped and minted once.
    Use them when a test only needs to read identity claims (e.g. checking
    that the issued JWT decodes correctly).
  * ``admin_headers`` / ``analyst_headers`` are **function-scoped** and mint
    a fresh JWT per test. That keeps each test in its own
    per-jti rate-limit bucket (120 requests / minute) so a chatty test
    cannot starve the next one. Login is anonymous and not subject to the
    rate limiter, so this is cheap.
"""

from __future__ import annotations

import os
import uuid

import pytest
import requests

BASE_URL = os.environ.get("CARTPULSE_BASE_URL", "http://127.0.0.1:3000")
ADMIN_USERNAME = os.environ.get("CARTPULSE_ADMIN_USERNAME", "admin")
# No insecure literal fallback. The bootstrap admin password must come from
# the environment (set by repo/run_tests.sh, docker compose, or the developer's
# shell). Keeping a default here would defeat the SecretsValidator gate by
# letting a stale password silently authenticate against the live API.
ADMIN_PASSWORD = os.environ.get("CARTPULSE_ADMIN_PASSWORD")
ANALYST_USERNAME = os.environ.get("CARTPULSE_ANALYST_USERNAME", "analyst")
ANALYST_PASSWORD = os.environ.get("CARTPULSE_ANALYST_PASSWORD")
DEFAULT_TIMEOUT = float(os.environ.get("CARTPULSE_HTTP_TIMEOUT", "30"))


def _login(session: requests.Session, base_url: str, username: str, password: str) -> str:
    response = session.post(
        f"{base_url}/api/auth/login",
        json={"username": username, "password": password},
        timeout=DEFAULT_TIMEOUT,
    )
    response.raise_for_status()
    return response.json()["token"]


@pytest.fixture(scope="session")
def base_url() -> str:
    return BASE_URL


@pytest.fixture(scope="session")
def http() -> requests.Session:
    s = requests.Session()
    s.headers.update({"Accept": "application/json"})
    return s


def _require_admin_password() -> str:
    if not ADMIN_PASSWORD:
        raise RuntimeError(
            "CARTPULSE_ADMIN_PASSWORD must be set via environment variable "
            "before running pytest (see repo/README.md#secret-management). "
            "repo/run_tests.sh generates an ephemeral one automatically; "
            "for ad-hoc runs export your own value."
        )
    return ADMIN_PASSWORD


@pytest.fixture(scope="session")
def admin_token(http: requests.Session, base_url: str) -> str:
    return _login(http, base_url, ADMIN_USERNAME, _require_admin_password())


@pytest.fixture()
def admin_headers(http: requests.Session, base_url: str) -> dict[str, str]:
    """Fresh admin JWT per test so the per-jti rate-limit bucket is isolated."""
    token = _login(http, base_url, ADMIN_USERNAME, _require_admin_password())
    return {"Authorization": f"Bearer {token}"}


@pytest.fixture(scope="session")
def analyst_credentials(
    http: requests.Session, base_url: str, admin_token: str
) -> tuple[str, str]:
    """Returns a (username, password) tuple for an Analyst account.

    Prefers the seeded demo Analyst (CARTPULSE_ANALYST_USERNAME /
    CARTPULSE_ANALYST_PASSWORD from the environment) so we avoid a per-session
    POST /api/users round trip; falls back to creating an ad-hoc analyst when
    no seeded credentials are available (e.g. for an externally-hosted API).
    """
    if ANALYST_PASSWORD:
        return ANALYST_USERNAME, ANALYST_PASSWORD

    username = f"analyst-{uuid.uuid4().hex[:8]}"
    password = "AnalystPass#1!"
    response = http.post(
        f"{base_url}/api/users",
        json={"username": username, "password": password, "role": "Analyst"},
        headers={"Authorization": f"Bearer {admin_token}"},
        timeout=DEFAULT_TIMEOUT,
    )
    if response.status_code not in (200, 201):
        raise RuntimeError(
            f"Could not seed analyst account: {response.status_code} {response.text}"
        )
    return username, password


@pytest.fixture(scope="session")
def analyst_token(
    http: requests.Session, base_url: str, analyst_credentials: tuple[str, str]
) -> str:
    username, password = analyst_credentials
    return _login(http, base_url, username, password)


@pytest.fixture()
def analyst_headers(
    http: requests.Session, base_url: str, analyst_credentials: tuple[str, str]
) -> dict[str, str]:
    """Fresh analyst JWT per test so the per-jti rate-limit bucket is isolated."""
    username, password = analyst_credentials
    token = _login(http, base_url, username, password)
    return {"Authorization": f"Bearer {token}"}


@pytest.fixture()
def unique_suffix() -> str:
    """Short hex suffix used to keep per-test resource names isolated."""
    return uuid.uuid4().hex[:8]


@pytest.fixture()
def fresh_admin_token(http: requests.Session, base_url: str) -> str:
    """Issues a brand-new admin JWT (jti) so per-session rate limit counters are isolated."""
    return _login(http, base_url, ADMIN_USERNAME, _require_admin_password())


def make_campaign(http: requests.Session, base_url: str, headers: dict, name: str) -> str:
    """Helper used across tests that need a backing campaign id."""
    response = http.post(
        f"{base_url}/api/campaigns",
        json={
            "name": name,
            "description": "test campaign",
            "startUtc": "2024-01-01T00:00:00Z",
            "endUtc": "2030-12-31T00:00:00Z",
            "active": True,
        },
        headers=headers,
        timeout=DEFAULT_TIMEOUT,
    )
    response.raise_for_status()
    return response.json()["id"]
