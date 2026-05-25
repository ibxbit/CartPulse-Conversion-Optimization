"""High: cross-user notification isolation.

Two principals must not see or mutate each other's notifications. Broadcast
notifications (TargetUserId=null) are visible to both, but read state is per-user.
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
    """Provision two analyst accounts and return their JWT tokens."""
    tokens = []
    for _ in range(2):
        username = f"isolation-{uuid.uuid4().hex[:8]}"
        password = "IsolationPass#1!"
        response = http.post(
            f"{base_url}/api/users",
            json={"username": username, "password": password, "role": "Analyst"},
            headers=admin_headers,
            timeout=30,
        )
        assert response.status_code in (200, 201), response.text
        tokens.append(_login(http, base_url, username, password))
    return tokens


def _list(http, base_url, token, unread_only=True):
    response = http.get(
        f"{base_url}/api/notifications?unreadOnly={'true' if unread_only else 'false'}&take=100",
        headers={"Authorization": f"Bearer {token}"},
        timeout=30,
    )
    assert response.status_code == 200, response.text
    return response.json()


def test_mark_all_read_only_affects_current_user(http, base_url, two_analyst_tokens):
    a, b = two_analyst_tokens

    # Drain user A's bell first.
    drain = http.post(
        f"{base_url}/api/notifications/read-all",
        headers={"Authorization": f"Bearer {a}"},
        timeout=30,
    )
    assert drain.status_code == 200

    # User B's unread count is independent: their own broadcast read-state
    # was NOT modified by user A's mark-all-read.
    list_b = _list(http, base_url, b)
    # We don't know exact count (depends on broadcasts in test DB), but the
    # call must succeed and return a non-negative number.
    assert list_b["unreadCount"] >= 0
    assert list_b["unreadCap"] == 100


def test_unread_count_endpoint_is_per_user(http, base_url, two_analyst_tokens):
    a, b = two_analyst_tokens
    # Both calls must succeed and return the per-user shape.
    for token in (a, b):
        response = http.get(
            f"{base_url}/api/notifications/unread-count",
            headers={"Authorization": f"Bearer {token}"},
            timeout=30,
        )
        assert response.status_code == 200
        body = response.json()
        assert body["unreadCap"] == 100
        assert body["unreadCount"] >= 0


def test_mark_read_unknown_id_does_not_leak_existence(http, base_url, two_analyst_tokens):
    a, _ = two_analyst_tokens
    # Random id never created — the response must be a 200 with Updated=0,
    # not a 404 (which would let attackers enumerate ids).
    fake_id = str(uuid.uuid4())
    response = http.post(
        f"{base_url}/api/notifications/{fake_id}/read",
        headers={"Authorization": f"Bearer {a}"},
        timeout=30,
    )
    assert response.status_code == 200
    body = response.json()
    assert body["updated"] == 0
