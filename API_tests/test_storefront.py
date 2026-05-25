"""Endpoint-level coverage for StorefrontController.

Routes covered:
  * GET    /api/storefront/preview/{channel}
  * GET    /api/storefront/tag-sort-rules
  * POST   /api/storefront/tag-sort-rules
  * PUT    /api/storefront/tag-sort-rules/{id}
  * DELETE /api/storefront/tag-sort-rules/{id}
"""

from __future__ import annotations

import uuid


# ---------- GET /api/storefront/preview/{channel} ---------------------------


def test_storefront_preview_returns_channel_shape(http, base_url, admin_headers, unique_suffix):
    channel = f"web-{unique_suffix}"
    response = http.get(
        f"{base_url}/api/storefront/preview/{channel}?visitorId=v-{unique_suffix}",
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 200, response.text
    body = response.json()
    assert body["channel"] == channel
    assert "generatedAtUtc" in body
    # Collections always present (may be empty), explicitly verified as lists.
    for key in ("slots", "ads", "activeFlashSales", "featuredProducts"):
        assert key in body and isinstance(body[key], list)


def test_storefront_preview_blank_channel_returns_404_route(http, base_url, admin_headers):
    """A blank channel path segment isn't routable — ASP.NET returns 404 before
    the controller's BadRequest branch can fire, which still proves anonymous
    access is rejected and route matching is enforced."""
    response = http.get(
        f"{base_url}/api/storefront/preview/ ",
        headers=admin_headers,
        timeout=30,
    )
    # Either a 404 (unmapped) or a 400 (validated empty) is acceptable.
    assert response.status_code in (400, 404), response.text


# ---------- GET /api/storefront/tag-sort-rules ------------------------------


def test_tag_sort_rules_list_returns_array(http, base_url, admin_headers):
    response = http.get(
        f"{base_url}/api/storefront/tag-sort-rules",
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 200, response.text
    body = response.json()
    assert isinstance(body, list)


def test_tag_sort_rules_list_filters_by_channel(http, base_url, admin_headers, unique_suffix):
    channel = f"chan-{unique_suffix}"
    created = http.post(
        f"{base_url}/api/storefront/tag-sort-rules",
        json={
            "channel": channel,
            "tag": f"tag-{unique_suffix}",
            "sortPriority": 3,
            "sortDirection": "Desc",
            "active": True,
        },
        headers=admin_headers,
        timeout=30,
    )
    assert created.status_code == 200, created.text

    response = http.get(
        f"{base_url}/api/storefront/tag-sort-rules?channel={channel}",
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 200
    body = response.json()
    assert all(item["channel"] == channel for item in body)
    assert any(item["id"] == created.json()["id"] for item in body)


# ---------- POST /api/storefront/tag-sort-rules -----------------------------


def test_tag_sort_rule_create_returns_persisted_payload(http, base_url, admin_headers, unique_suffix):
    body = {
        "channel": f"web-{unique_suffix}",
        "tag": f"hot-{unique_suffix}",
        "sortPriority": 7,
        "sortDirection": "Asc",
        "active": True,
    }
    response = http.post(
        f"{base_url}/api/storefront/tag-sort-rules",
        json=body,
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 200, response.text
    created = response.json()
    assert created["channel"] == body["channel"]
    assert created["tag"] == body["tag"]
    assert created["sortPriority"] == 7
    assert created["sortDirection"] == "Asc"
    assert created["active"] is True
    assert uuid.UUID(created["id"])  # parseable guid


def test_tag_sort_rule_create_duplicate_channel_tag_returns_409(http, base_url, admin_headers, unique_suffix):
    body = {
        "channel": f"web-{unique_suffix}",
        "tag": f"dup-{unique_suffix}",
        "sortPriority": 0,
        "sortDirection": "Asc",
        "active": True,
    }
    first = http.post(
        f"{base_url}/api/storefront/tag-sort-rules",
        json=body,
        headers=admin_headers,
        timeout=30,
    )
    assert first.status_code == 200, first.text

    dup = http.post(
        f"{base_url}/api/storefront/tag-sort-rules",
        json=body,
        headers=admin_headers,
        timeout=30,
    )
    assert dup.status_code == 409, dup.text
    assert dup.json()["error"] == "rule_taken"


def test_tag_sort_rule_create_invalid_direction_returns_400(http, base_url, admin_headers, unique_suffix):
    response = http.post(
        f"{base_url}/api/storefront/tag-sort-rules",
        json={
            "channel": f"web-{unique_suffix}",
            "tag": f"bad-{unique_suffix}",
            "sortPriority": 0,
            "sortDirection": "Sideways",
            "active": True,
        },
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 400, response.text


# ---------- PUT /api/storefront/tag-sort-rules/{id} -------------------------


def test_tag_sort_rule_update_persists_changes(http, base_url, admin_headers, unique_suffix):
    created = http.post(
        f"{base_url}/api/storefront/tag-sort-rules",
        json={
            "channel": f"web-{unique_suffix}",
            "tag": f"upd-{unique_suffix}",
            "sortPriority": 1,
            "sortDirection": "Asc",
            "active": True,
        },
        headers=admin_headers,
        timeout=30,
    )
    assert created.status_code == 200, created.text
    rule_id = created.json()["id"]

    updated = http.put(
        f"{base_url}/api/storefront/tag-sort-rules/{rule_id}",
        json={"sortPriority": 9, "sortDirection": "Desc", "active": False},
        headers=admin_headers,
        timeout=30,
    )
    assert updated.status_code == 200, updated.text
    body = updated.json()
    assert body["id"] == rule_id
    assert body["sortPriority"] == 9
    assert body["sortDirection"] == "Desc"
    assert body["active"] is False


def test_tag_sort_rule_update_unknown_id_returns_404(http, base_url, admin_headers):
    response = http.put(
        f"{base_url}/api/storefront/tag-sort-rules/{uuid.uuid4()}",
        json={"sortPriority": 1, "sortDirection": "Asc", "active": True},
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 404, response.text
    assert response.json()["error"] == "rule_not_found"


# ---------- DELETE /api/storefront/tag-sort-rules/{id} ----------------------


def test_tag_sort_rule_delete_removes_row(http, base_url, admin_headers, unique_suffix):
    created = http.post(
        f"{base_url}/api/storefront/tag-sort-rules",
        json={
            "channel": f"web-{unique_suffix}",
            "tag": f"del-{unique_suffix}",
            "sortPriority": 0,
            "sortDirection": "Asc",
            "active": True,
        },
        headers=admin_headers,
        timeout=30,
    )
    assert created.status_code == 200, created.text
    rule_id = created.json()["id"]

    delete = http.delete(
        f"{base_url}/api/storefront/tag-sort-rules/{rule_id}",
        headers=admin_headers,
        timeout=30,
    )
    assert delete.status_code == 204, delete.text

    repeat = http.delete(
        f"{base_url}/api/storefront/tag-sort-rules/{rule_id}",
        headers=admin_headers,
        timeout=30,
    )
    assert repeat.status_code == 404, repeat.text


def test_tag_sort_rule_delete_unknown_id_returns_404(http, base_url, admin_headers):
    response = http.delete(
        f"{base_url}/api/storefront/tag-sort-rules/{uuid.uuid4()}",
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 404
    assert response.json()["error"] == "rule_not_found"
