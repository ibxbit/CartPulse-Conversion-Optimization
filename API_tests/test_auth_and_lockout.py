"""Auth flow + 5-fail / 15-min lockout."""


def test_lockout_after_five_failed_attempts(http, base_url, admin_headers, unique_suffix):
    username = f"lockme-{unique_suffix}"
    password = "InitialPass#1!"

    create = http.post(
        f"{base_url}/api/users",
        json={"username": username, "password": password, "role": "Analyst"},
        headers=admin_headers,
        timeout=30,
    )
    assert create.status_code in (200, 201), create.text

    # Five wrong attempts → still 401, then lockout kicks in.
    for _ in range(5):
        bad = http.post(
            f"{base_url}/api/auth/login",
            json={"username": username, "password": "wrong"},
            timeout=30,
        )
        assert bad.status_code in (401, 423)

    locked = http.post(
        f"{base_url}/api/auth/login",
        json={"username": username, "password": password},
        timeout=30,
    )
    assert locked.status_code == 423, locked.text
    payload = locked.json()
    assert payload["error"] == "account_locked"
    assert payload["remainingSeconds"] > 0
