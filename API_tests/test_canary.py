"""Canary rollback requires the secondary-confirmation token (Module 9)."""


def _make_intervention(http, base_url, admin_headers, unique_suffix):
    body = {
        "name": f"canary-iv-{unique_suffix}",
        "type": "UrgencyMessage",
        "priority": 5,
        "cooldownHours": 1,
        "messageTemplate": "Only a few left!",
        "active": True,
        "variants": [],
    }
    response = http.post(f"{base_url}/api/interventions", json=body, headers=admin_headers, timeout=30)
    assert response.status_code in (200, 201), response.text
    return response.json()["id"]


def test_rollback_without_confirmation_token_is_rejected(http, base_url, admin_headers, unique_suffix):
    intervention_id = _make_intervention(http, base_url, admin_headers, unique_suffix)

    canary = http.post(
        f"{base_url}/api/canary",
        json={
            "entityType": "Intervention",
            "entityId": intervention_id,
            "percentage": 25,
            "successThreshold": 0.5,
            "isActive": True,
        },
        headers=admin_headers,
        timeout=30,
    )
    assert canary.status_code in (200, 201), canary.text
    canary_id = canary.json()["id"]

    rollback = http.post(
        f"{base_url}/api/canary/{canary_id}/rollback",
        headers=admin_headers,
        timeout=30,
    )
    assert rollback.status_code == 412, rollback.text
    assert rollback.json()["error"] == "confirmation_required"


def test_rollback_with_confirmation_token_succeeds(http, base_url, admin_headers, unique_suffix):
    intervention_id = _make_intervention(http, base_url, admin_headers, unique_suffix)

    canary = http.post(
        f"{base_url}/api/canary",
        json={
            "entityType": "Intervention",
            "entityId": intervention_id,
            "percentage": 25,
            "successThreshold": 0.5,
            "isActive": True,
        },
        headers=admin_headers,
        timeout=30,
    )
    assert canary.status_code in (200, 201)
    canary_id = canary.json()["id"]

    token_response = http.post(
        f"{base_url}/api/confirmations",
        json={"actionSignature": "canary.rollback"},
        headers=admin_headers,
        timeout=30,
    )
    assert token_response.status_code == 200, token_response.text
    token = token_response.json()["confirmationToken"]

    rollback = http.post(
        f"{base_url}/api/canary/{canary_id}/rollback",
        headers={**admin_headers, "X-Confirmation-Token": token},
        timeout=30,
    )
    assert rollback.status_code == 200, rollback.text
    body = rollback.json()
    # Applied may be true or false depending on whether a prior version exists,
    # but the request must be accepted (no 412/403/401).
    assert "applied" in body
