"""High: object-level authorization for report downloads.

Only the report owner (or an Admin) may download a generated report. A
non-owning analyst gets 403; an unknown id gets 404 (no enumeration leak).
"""

import uuid

import pytest


def _login(http, base_url, username, password):
    response = http.post(
        f"{base_url}/api/auth/login",
        json={"username": username, "password": password},
        timeout=30,
    )
    response.raise_for_status()
    return response.json()["token"]


@pytest.fixture()
def two_analyst_tokens(http, base_url, admin_headers):
    tokens = []
    for _ in range(2):
        username = f"reportauthz-{uuid.uuid4().hex[:8]}"
        password = "ReportAuthz#1!"
        response = http.post(
            f"{base_url}/api/users",
            json={"username": username, "password": password, "role": "Analyst"},
            headers=admin_headers,
            timeout=30,
        )
        assert response.status_code in (200, 201), response.text
        tokens.append(_login(http, base_url, username, password))
    return tokens


def _export(http, base_url, token):
    response = http.post(
        f"{base_url}/api/reports/export",
        json={"from": "2024-01-01T00:00:00Z", "to": "2024-01-31T00:00:00Z"},
        headers={"Authorization": f"Bearer {token}"},
        timeout=120,
    )
    assert response.status_code == 200, response.text
    return response.json()


def test_owner_can_download_their_report(http, base_url, two_analyst_tokens):
    owner, _ = two_analyst_tokens
    payload = _export(http, base_url, owner)
    download = http.get(
        f"{base_url}{payload['downloadUrl']}",
        headers={"Authorization": f"Bearer {owner}"},
        timeout=60,
    )
    assert download.status_code == 200
    assert download.headers["Content-Type"].startswith("application/pdf")


def test_non_owner_analyst_gets_403_not_200(http, base_url, two_analyst_tokens):
    owner, other = two_analyst_tokens
    payload = _export(http, base_url, owner)
    download = http.get(
        f"{base_url}{payload['downloadUrl']}",
        headers={"Authorization": f"Bearer {other}"},
        timeout=60,
    )
    assert download.status_code == 403, download.text
    body = download.json()
    assert body["error"] == "report_forbidden"


def test_admin_can_download_any_report(http, base_url, admin_headers, two_analyst_tokens):
    owner, _ = two_analyst_tokens
    payload = _export(http, base_url, owner)
    download = http.get(
        f"{base_url}{payload['downloadUrl']}",
        headers=admin_headers,
        timeout=60,
    )
    assert download.status_code == 200
    assert download.headers["Content-Type"].startswith("application/pdf")


def test_unknown_report_id_returns_404_no_enumeration_leak(http, base_url, two_analyst_tokens):
    other, _ = two_analyst_tokens
    fake = str(uuid.uuid4())
    download = http.get(
        f"{base_url}/api/reports/download/{fake}",
        headers={"Authorization": f"Bearer {other}"},
        timeout=30,
    )
    assert download.status_code == 404
    assert download.json()["error"] == "report_not_found"


def test_export_response_includes_owner_user_id(http, base_url, two_analyst_tokens):
    owner_token, _ = two_analyst_tokens
    payload = _export(http, base_url, owner_token)
    assert "ownerUserId" in payload
    assert payload["ownerUserId"]  # non-empty / non-null


def test_non_owner_cannot_re_use_report_id_to_enumerate(http, base_url, two_analyst_tokens):
    """Object ids belonging to another user must always 403, never leak via timing/200."""
    owner, other = two_analyst_tokens
    payload = _export(http, base_url, owner)
    other_headers = {"Authorization": f"Bearer {other}"}

    # Repeated attempts must keep returning 403 — there is no "first request wins" caching bug.
    for _ in range(3):
        response = http.get(f"{base_url}{payload['downloadUrl']}", headers=other_headers, timeout=30)
        assert response.status_code == 403
        assert response.json()["error"] == "report_forbidden"


def test_owner_repeat_download_is_idempotent(http, base_url, two_analyst_tokens):
    """Owner can re-download — file is not deleted on first read."""
    owner, _ = two_analyst_tokens
    payload = _export(http, base_url, owner)
    owner_headers = {"Authorization": f"Bearer {owner}"}

    sizes = []
    for _ in range(2):
        response = http.get(f"{base_url}{payload['downloadUrl']}", headers=owner_headers, timeout=60)
        assert response.status_code == 200
        sizes.append(len(response.content))
    assert sizes[0] == sizes[1] > 0


def test_admin_download_does_not_strip_owner_metadata(http, base_url, admin_headers, two_analyst_tokens):
    """Admin override is read-only — the owner can still download afterward."""
    owner, _ = two_analyst_tokens
    payload = _export(http, base_url, owner)

    admin_response = http.get(f"{base_url}{payload['downloadUrl']}", headers=admin_headers, timeout=60)
    assert admin_response.status_code == 200

    owner_response = http.get(
        f"{base_url}{payload['downloadUrl']}",
        headers={"Authorization": f"Bearer {owner}"},
        timeout=60,
    )
    assert owner_response.status_code == 200
