"""bcrypt verification surface — exercised through /api/auth/login."""

import os

import pytest


def _require_admin_password() -> str:
    pw = os.environ.get("CARTPULSE_ADMIN_PASSWORD")
    if not pw:
        pytest.skip(
            "CARTPULSE_ADMIN_PASSWORD env var not set; skipping bcrypt round-trip "
            "(no insecure literal fallback by design — see repo/README.md#secret-management)."
        )
    return pw


def test_default_admin_login_succeeds(http, base_url):
    response = http.post(
        f"{base_url}/api/auth/login",
        json={
            "username": os.environ.get("CARTPULSE_ADMIN_USERNAME", "admin"),
            "password": _require_admin_password(),
        },
        timeout=30,
    )
    assert response.status_code == 200, response.text
    body = response.json()
    assert body["token"]
    assert body["role"] in ("Admin", 1)


def test_wrong_password_returns_unauthorized(http, base_url):
    response = http.post(
        f"{base_url}/api/auth/login",
        json={"username": "admin", "password": "definitely-wrong-password"},
        timeout=30,
    )
    assert response.status_code == 401
    assert response.json()["error"] in ("invalid_credentials", "account_locked")


def test_unknown_user_returns_unauthorized(http, base_url, unique_suffix):
    response = http.post(
        f"{base_url}/api/auth/login",
        json={"username": f"ghost-{unique_suffix}", "password": "whatever"},
        timeout=30,
    )
    assert response.status_code == 401
