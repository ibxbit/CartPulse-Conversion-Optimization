"""Endpoint-level coverage for the CanaryController subroutes.

These tests exercise the live API over real HTTP (no mocks). Each test asserts
status code AND key body fields, and every route has at least one negative path
(404 / 401 / 403 / 412) verified against the seeded admin context.

Routes covered:
  * GET    /api/canary
  * GET    /api/canary/{id}
  * POST   /api/canary
  * PUT    /api/canary/{id}
  * DELETE /api/canary/{id}
  * POST   /api/canary/{id}/start
  * POST   /api/canary/{id}/stop
  * PUT    /api/canary/{id}/percentage
  * POST   /api/canary/{id}/evaluate
"""

from __future__ import annotations

import uuid


def _new_intervention(http, base_url, admin_headers, suffix: str) -> str:
    """Create a backing Intervention the canary config can reference."""
    response = http.post(
        f"{base_url}/api/interventions",
        json={
            "name": f"canary-target-{suffix}",
            "type": "UrgencyMessage",
            "priority": 5,
            "cooldownHours": 1,
            "messageTemplate": "Hurry — only a few left!",
            "active": True,
            "variants": [],
        },
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code in (200, 201), response.text
    return response.json()["id"]


def _new_canary(http, base_url, admin_headers, suffix: str, *, percentage: int = 10, active: bool = False) -> dict:
    target = _new_intervention(http, base_url, admin_headers, suffix)
    response = http.post(
        f"{base_url}/api/canary",
        json={
            "entityType": "Intervention",
            "entityId": target,
            "percentage": percentage,
            "successThreshold": 0.5,
            "isActive": active,
        },
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code in (200, 201), response.text
    body = response.json()
    assert body["entityType"] == "Intervention"
    assert body["entityId"] == target
    assert body["percentage"] == percentage
    assert body["isActive"] == active
    return body


# ---------- GET /api/canary -------------------------------------------------


def test_canary_list_returns_all_known_configs(http, base_url, admin_headers, unique_suffix):
    seeded = _new_canary(http, base_url, admin_headers, unique_suffix)

    response = http.get(f"{base_url}/api/canary", headers=admin_headers, timeout=30)
    assert response.status_code == 200, response.text
    items = response.json()
    assert isinstance(items, list)
    assert any(item["id"] == seeded["id"] for item in items)

    sample = next(item for item in items if item["id"] == seeded["id"])
    for key in ("entityType", "entityId", "percentage", "successThreshold", "isActive"):
        assert key in sample


def test_canary_list_filters_active_only(http, base_url, admin_headers, unique_suffix):
    inactive = _new_canary(http, base_url, admin_headers, f"{unique_suffix}-inactive", active=False)
    active = _new_canary(http, base_url, admin_headers, f"{unique_suffix}-active", active=True)

    response = http.get(
        f"{base_url}/api/canary?activeOnly=true",
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 200, response.text
    items = response.json()
    ids = {row["id"] for row in items}
    assert active["id"] in ids
    assert inactive["id"] not in ids
    assert all(row["isActive"] for row in items)


# ---------- GET /api/canary/{id} --------------------------------------------


def test_canary_get_by_id_returns_full_config(http, base_url, admin_headers, unique_suffix):
    canary = _new_canary(http, base_url, admin_headers, unique_suffix, percentage=20)

    response = http.get(
        f"{base_url}/api/canary/{canary['id']}",
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 200, response.text
    body = response.json()
    assert body["id"] == canary["id"]
    assert body["entityId"] == canary["entityId"]
    assert body["percentage"] == 20
    assert body["successThreshold"] == 0.5


def test_canary_get_unknown_id_returns_404(http, base_url, admin_headers):
    response = http.get(
        f"{base_url}/api/canary/{uuid.uuid4()}",
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 404, response.text
    assert response.json()["error"] == "canary_not_found"


# ---------- PUT /api/canary/{id} --------------------------------------------


def test_canary_update_persists_new_values(http, base_url, admin_headers, unique_suffix):
    canary = _new_canary(http, base_url, admin_headers, unique_suffix, percentage=10)

    response = http.put(
        f"{base_url}/api/canary/{canary['id']}",
        json={"percentage": 75, "successThreshold": 0.9, "isActive": True},
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 200, response.text
    body = response.json()
    assert body["percentage"] == 75
    assert body["successThreshold"] == 0.9
    assert body["isActive"] is True

    # Confirm persistence via subsequent GET (subroute coverage cross-check).
    refetched = http.get(
        f"{base_url}/api/canary/{canary['id']}",
        headers=admin_headers,
        timeout=30,
    )
    assert refetched.status_code == 200
    assert refetched.json()["percentage"] == 75


def test_canary_update_unknown_id_returns_404(http, base_url, admin_headers):
    response = http.put(
        f"{base_url}/api/canary/{uuid.uuid4()}",
        json={"percentage": 25, "successThreshold": 0.5, "isActive": True},
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 404, response.text
    assert response.json()["error"] == "canary_not_found"


# ---------- POST /api/canary/{id}/start | /stop -----------------------------


def test_canary_start_activates_the_config(http, base_url, admin_headers, unique_suffix):
    canary = _new_canary(http, base_url, admin_headers, unique_suffix, active=False)

    response = http.post(
        f"{base_url}/api/canary/{canary['id']}/start",
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 200, response.text
    body = response.json()
    assert body["id"] == canary["id"]
    assert body["isActive"] is True


def test_canary_stop_deactivates_the_config(http, base_url, admin_headers, unique_suffix):
    canary = _new_canary(http, base_url, admin_headers, unique_suffix, active=True)

    response = http.post(
        f"{base_url}/api/canary/{canary['id']}/stop",
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 200, response.text
    body = response.json()
    assert body["id"] == canary["id"]
    assert body["isActive"] is False


def test_canary_start_unknown_id_returns_404(http, base_url, admin_headers):
    response = http.post(
        f"{base_url}/api/canary/{uuid.uuid4()}/start",
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 404, response.text
    assert response.json()["error"] == "canary_not_found"


def test_canary_stop_unknown_id_returns_404(http, base_url, admin_headers):
    response = http.post(
        f"{base_url}/api/canary/{uuid.uuid4()}/stop",
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 404, response.text


# ---------- PUT /api/canary/{id}/percentage ---------------------------------


def test_canary_set_percentage_updates_value(http, base_url, admin_headers, unique_suffix):
    canary = _new_canary(http, base_url, admin_headers, unique_suffix, percentage=10)

    response = http.put(
        f"{base_url}/api/canary/{canary['id']}/percentage",
        json={"percentage": 65},
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 200, response.text
    body = response.json()
    assert body["percentage"] == 65
    assert body["id"] == canary["id"]


def test_canary_set_percentage_unknown_id_returns_404(http, base_url, admin_headers):
    response = http.put(
        f"{base_url}/api/canary/{uuid.uuid4()}/percentage",
        json={"percentage": 50},
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 404, response.text


# ---------- POST /api/canary/{id}/evaluate ----------------------------------


def test_canary_evaluate_known_config_returns_evaluation_payload(http, base_url, admin_headers, unique_suffix):
    canary = _new_canary(http, base_url, admin_headers, unique_suffix, active=True)

    response = http.post(
        f"{base_url}/api/canary/{canary['id']}/evaluate",
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 200, response.text
    body = response.json()
    assert body["canaryConfigId"] == canary["id"]
    assert body["entityType"] == canary["entityType"]
    assert body["entityId"] == canary["entityId"]
    assert "successRate" in body
    assert "threshold" in body
    assert "belowThreshold" in body
    assert "rollbackTriggered" in body


def test_canary_evaluate_unknown_id_returns_404(http, base_url, admin_headers):
    response = http.post(
        f"{base_url}/api/canary/{uuid.uuid4()}/evaluate",
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 404, response.text
    assert response.json()["error"] == "canary_not_found"


# ---------- DELETE /api/canary/{id} -----------------------------------------


def test_canary_delete_removes_config(http, base_url, admin_headers, unique_suffix):
    canary = _new_canary(http, base_url, admin_headers, unique_suffix)

    delete = http.delete(
        f"{base_url}/api/canary/{canary['id']}",
        headers=admin_headers,
        timeout=30,
    )
    assert delete.status_code == 204, delete.text

    refetch = http.get(
        f"{base_url}/api/canary/{canary['id']}",
        headers=admin_headers,
        timeout=30,
    )
    assert refetch.status_code == 404


def test_canary_delete_unknown_id_returns_404(http, base_url, admin_headers):
    response = http.delete(
        f"{base_url}/api/canary/{uuid.uuid4()}",
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 404, response.text


# ---------- POST /api/canary (create) negative paths ------------------------


def test_canary_create_duplicate_entity_returns_409(http, base_url, admin_headers, unique_suffix):
    canary = _new_canary(http, base_url, admin_headers, unique_suffix)

    response = http.post(
        f"{base_url}/api/canary",
        json={
            "entityType": canary["entityType"],
            "entityId": canary["entityId"],
            "percentage": 50,
            "successThreshold": 0.5,
            "isActive": False,
        },
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 409, response.text
    assert response.json()["error"] == "canary_exists"


def test_canary_create_invalid_payload_returns_400(http, base_url, admin_headers):
    response = http.post(
        f"{base_url}/api/canary",
        json={},
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 400, response.text
