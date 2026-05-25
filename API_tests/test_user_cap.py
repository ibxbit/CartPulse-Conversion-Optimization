"""User account cap: ≤ 50 active accounts."""


def test_create_beyond_50_active_users_returns_409(http, base_url, admin_headers, unique_suffix):
    existing = http.get(f"{base_url}/api/users", headers=admin_headers, timeout=30)
    assert existing.status_code == 200
    active = sum(1 for u in existing.json() if u["isActive"])

    available = max(0, 50 - active)
    for i in range(available):
        body = {
            "username": f"cap-{unique_suffix}-{i}",
            "password": "PassPhrase#1!",
            "role": "Analyst",
        }
        response = http.post(f"{base_url}/api/users", json=body, headers=admin_headers, timeout=30)
        assert response.status_code in (200, 201), f"row {i}: {response.text}"

    overflow = http.post(
        f"{base_url}/api/users",
        json={
            "username": f"cap-{unique_suffix}-OVER",
            "password": "PassPhrase#1!",
            "role": "Analyst",
        },
        headers=admin_headers,
        timeout=30,
    )
    assert overflow.status_code == 409, overflow.text
    assert overflow.json()["error"] == "user_cap_reached"
