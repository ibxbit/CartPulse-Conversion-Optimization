"""Notification bell: surface ≤100 unread + lifecycle controls."""


def test_unread_cap_in_listing_response(http, base_url, admin_headers):
    response = http.get(f"{base_url}/api/notifications?unreadOnly=true&take=100", headers=admin_headers, timeout=30)
    assert response.status_code == 200
    body = response.json()
    assert body["unreadCap"] == 100
    assert body["unreadCount"] <= body["unreadCap"]
    assert len(body["items"]) <= 100


def test_unread_count_endpoint(http, base_url, admin_headers):
    response = http.get(f"{base_url}/api/notifications/unread-count", headers=admin_headers, timeout=30)
    assert response.status_code == 200
    body = response.json()
    assert body["unreadCap"] == 100
    assert body["unreadCount"] >= 0


def test_mark_all_read_drains_unread(http, base_url, admin_headers):
    response = http.post(f"{base_url}/api/notifications/read-all", headers=admin_headers, timeout=30)
    assert response.status_code == 200
    body = response.json()
    assert body["remainingUnread"] == 0
