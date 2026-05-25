"""RBAC: Analysts cannot reach admin endpoints."""

import pytest


@pytest.mark.parametrize("path", [
    "/api/users",
    "/api/rules",
    "/api/coupons",
    "/api/canary",
    "/api/audit",
    "/api/versions",
])
def test_analyst_denied_on_admin_endpoints(http, base_url, analyst_headers, path):
    response = http.get(f"{base_url}{path}", headers=analyst_headers, timeout=30)
    assert response.status_code == 403, f"{path} returned {response.status_code}"


def test_analyst_can_read_dashboard(http, base_url, analyst_headers):
    response = http.get(f"{base_url}/api/dashboard/funnel", headers=analyst_headers, timeout=30)
    assert response.status_code == 200


def test_analyst_can_read_menu(http, base_url, analyst_headers):
    response = http.get(f"{base_url}/api/menu", headers=analyst_headers, timeout=30)
    assert response.status_code == 200
    body = response.json()
    assert body["role"] == "Analyst"
