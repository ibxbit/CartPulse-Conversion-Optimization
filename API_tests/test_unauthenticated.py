"""Unauthenticated negative-path coverage.

Every protected endpoint must reject anonymous callers with HTTP 401 and
must not leak data in the body. Covers admin-only and analyst-allowed routes
across every controller surface that requires authentication.
"""

import uuid

import pytest


# (method, path, kind) — kind is admin|user|broadcast for documentation only.
ANON_PROTECTED_ENDPOINTS = [
    # ----- admin-only surfaces -----
    ("GET", "/api/users", "admin"),
    ("GET", "/api/rules", "admin"),
    ("GET", "/api/coupons", "admin"),
    ("GET", "/api/canary", "admin"),
    ("GET", "/api/audit", "admin"),
    ("GET", "/api/versions", "admin"),
    ("GET", "/api/campaigns", "admin"),
    ("GET", "/api/flashsales", "admin"),
    ("GET", "/api/interventions", "admin"),
    ("GET", "/api/slots", "admin"),
    # ----- analyst-allowed surfaces -----
    ("GET", "/api/dashboard/funnel", "user"),
    ("GET", "/api/dashboard/heatmap", "user"),
    ("GET", "/api/dashboard/top-abandoned", "user"),
    ("GET", "/api/menu", "user"),
    ("GET", "/api/notifications", "user"),
    ("GET", "/api/notifications/unread-count", "user"),
    # ----- export / reports -----
    ("POST", "/api/reports/export", "user"),
    ("GET", "/api/products", "user"),
    ("GET", "/api/sessions", "user"),
]


@pytest.mark.parametrize("method,path,_kind", ANON_PROTECTED_ENDPOINTS)
def test_anonymous_request_is_rejected_with_401(http, base_url, method, path, _kind):
    """Anonymous requests against any protected route get 401, not 200/403/404/500."""
    response = http.request(method, f"{base_url}{path}", timeout=30)
    assert response.status_code == 401, (
        f"{method} {path} returned {response.status_code} for anonymous caller; "
        f"body={response.text[:300]}"
    )


def test_anonymous_post_to_admin_mutation_is_rejected(http, base_url):
    """A write against an admin-only endpoint without a token is 401, not 403."""
    response = http.post(
        f"{base_url}/api/rules",
        json={"name": "anon", "category": "PriceSensitivity", "operator": "AND", "active": True},
        timeout=30,
    )
    assert response.status_code == 401, response.text


def test_anonymous_report_download_is_rejected(http, base_url):
    """The download route requires authentication before object-level checks fire."""
    response = http.get(f"{base_url}/api/reports/download/{uuid.uuid4()}", timeout=30)
    assert response.status_code == 401, response.text


def test_anonymous_notification_mark_read_is_rejected(http, base_url):
    response = http.post(f"{base_url}/api/notifications/{uuid.uuid4()}/read", timeout=30)
    assert response.status_code == 401, response.text


def test_invalid_jwt_is_rejected_with_401(http, base_url):
    """A malformed bearer token must be rejected by the JWT pipeline, not silently allowed."""
    response = http.get(
        f"{base_url}/api/notifications",
        headers={"Authorization": "Bearer not-a-real-jwt"},
        timeout=30,
    )
    assert response.status_code == 401


def test_health_endpoint_remains_anonymous(http, base_url):
    """Health probe must stay open so the orchestrator's healthcheck works."""
    response = http.get(f"{base_url}/api/health", timeout=30)
    assert response.status_code == 200
