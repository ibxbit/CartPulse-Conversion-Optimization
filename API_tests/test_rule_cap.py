"""Abandonment rule cap: ≤ 30 active rules."""


def test_creating_31st_active_rule_is_rejected(http, base_url, admin_headers, unique_suffix):
    # Drain existing active rules first by creating 30 explicit, deterministic ones,
    # but only after deactivating any pre-existing ones to keep the test independent.
    existing = http.get(f"{base_url}/api/rules?activeOnly=true", headers=admin_headers, timeout=30)
    assert existing.status_code == 200
    for rule in existing.json():
        update = {
            "name": rule["name"],
            "category": rule["category"],
            "cartValueThreshold": rule["cartValueThreshold"],
            "idleSecondsThreshold": rule["idleSecondsThreshold"],
            "pageScope": rule["pageScope"],
            "operator": rule["operator"],
            "active": False,
        }
        r = http.put(f"{base_url}/api/rules/{rule['id']}", json=update, headers=admin_headers, timeout=30)
        assert r.status_code in (200, 204)

    # Create 30 active rules.
    for i in range(30):
        body = {
            "name": f"cap-rule-{unique_suffix}-{i}",
            "category": "PriceSensitivity",
            "cartValueThreshold": 50 + i,
            "idleSecondsThreshold": None,
            "pageScope": "checkout",
            "operator": "AND",
            "active": True,
        }
        response = http.post(f"{base_url}/api/rules", json=body, headers=admin_headers, timeout=30)
        assert response.status_code in (200, 201), response.text

    # 31st should fail with rule_cap_reached.
    overflow = http.post(
        f"{base_url}/api/rules",
        json={
            "name": f"cap-rule-{unique_suffix}-OVER",
            "category": "PriceSensitivity",
            "cartValueThreshold": 999,
            "operator": "AND",
            "active": True,
        },
        headers=admin_headers,
        timeout=30,
    )
    assert overflow.status_code == 409, overflow.text
    assert overflow.json()["error"] == "rule_cap_reached"
