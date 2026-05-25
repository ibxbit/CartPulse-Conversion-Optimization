"""Endpoint-level coverage for the merchandising surface.

Covers:
  * GET    /api/recommendations
  * GET    /api/flashsales
  * GET    /api/flashsales/{id}
  * POST   /api/flashsales
  * PUT    /api/flashsales/{id}
  * DELETE /api/flashsales/{id}
  * GET    /api/slots
  * POST   /api/slots
  * PUT    /api/slots/{id}
  * DELETE /api/slots/{id}
  * GET    /api/slots/ads
  * POST   /api/slots/ads
  * PUT    /api/slots/ads/{id}
  * DELETE /api/slots/ads/{id}
"""

from __future__ import annotations

import uuid

from conftest import make_campaign


def _make_product(http, base_url, admin_headers, suffix: str, *, stock: int = 100) -> dict:
    response = http.post(
        f"{base_url}/api/products",
        json={
            "sku": f"sku-{suffix}-{uuid.uuid4().hex[:6]}",
            "name": f"product-{suffix}",
            "category": "test",
            "priceUsd": 9.99,
            "stockQuantity": stock,
            "marginPercent": 25,
        },
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code in (200, 201), response.text
    return response.json()


# ---------- GET /api/recommendations ----------------------------------------


def test_recommendations_cold_start_returns_global(http, base_url, admin_headers):
    response = http.get(
        f"{base_url}/api/recommendations?limit=5",
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 200, response.text
    body = response.json()
    assert body["source"] in ("cold-start", "personalized")
    assert isinstance(body["items"], list)
    assert len(body["items"]) <= 5


def test_recommendations_unknown_visitor_returns_cold_start(http, base_url, admin_headers, unique_suffix):
    response = http.get(
        f"{base_url}/api/recommendations?visitorId=visitor-{unique_suffix}&limit=3",
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 200
    body = response.json()
    assert body["source"] == "cold-start"
    assert body["visitorId"] == f"visitor-{unique_suffix}"


def test_recommendations_clamps_oversize_limit(http, base_url, admin_headers):
    """The service hard-clamps the limit to MaxLimit (50); even a huge request
    is honored without erroring."""
    response = http.get(
        f"{base_url}/api/recommendations?limit=99999",
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 200
    body = response.json()
    assert len(body["items"]) <= 50


# ---------- GET /api/flashsales ---------------------------------------------


def test_flashsales_list_returns_array(http, base_url, admin_headers):
    response = http.get(f"{base_url}/api/flashsales", headers=admin_headers, timeout=30)
    assert response.status_code == 200
    assert isinstance(response.json(), list)


# ---------- POST /api/flashsales --------------------------------------------


def _create_flashsale(http, base_url, admin_headers, suffix: str, *, stock: int = 5) -> dict:
    campaign_id = make_campaign(http, base_url, admin_headers, f"flash-{suffix}")
    product = _make_product(http, base_url, admin_headers, suffix, stock=20)
    response = http.post(
        f"{base_url}/api/flashsales",
        json={
            "campaignId": campaign_id,
            "productId": product["id"],
            "reservedStockQuantity": stock,
            "salePriceUsd": 4.99,
            "startUtc": "2024-01-01T00:00:00Z",
            "endUtc": "2030-12-31T00:00:00Z",
        },
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code in (200, 201), response.text
    body = response.json()
    assert body["campaignId"] == campaign_id
    assert body["productId"] == product["id"]
    assert body["reservedStockQuantity"] == stock
    return body


def test_flashsale_create_returns_persisted_payload(http, base_url, admin_headers, unique_suffix):
    flashsale = _create_flashsale(http, base_url, admin_headers, unique_suffix, stock=3)
    assert flashsale["salePriceUsd"] == 4.99
    assert uuid.UUID(flashsale["id"])


def test_flashsale_create_invalid_window_returns_400(http, base_url, admin_headers, unique_suffix):
    campaign_id = make_campaign(http, base_url, admin_headers, f"badwin-{unique_suffix}")
    product = _make_product(http, base_url, admin_headers, unique_suffix)
    response = http.post(
        f"{base_url}/api/flashsales",
        json={
            "campaignId": campaign_id,
            "productId": product["id"],
            "reservedStockQuantity": 1,
            "salePriceUsd": 1.0,
            "startUtc": "2030-12-31T00:00:00Z",
            "endUtc": "2024-01-01T00:00:00Z",
        },
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 400, response.text
    assert response.json()["error"] == "invalid_window"


# ---------- GET /api/flashsales/{id} ----------------------------------------


def test_flashsale_get_by_id_returns_full_payload(http, base_url, admin_headers, unique_suffix):
    flashsale = _create_flashsale(http, base_url, admin_headers, unique_suffix)
    response = http.get(
        f"{base_url}/api/flashsales/{flashsale['id']}",
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 200, response.text
    body = response.json()
    assert body["id"] == flashsale["id"]
    assert body["campaignId"] == flashsale["campaignId"]
    assert body["productId"] == flashsale["productId"]


def test_flashsale_get_unknown_id_returns_404(http, base_url, admin_headers):
    response = http.get(
        f"{base_url}/api/flashsales/{uuid.uuid4()}",
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 404, response.text
    assert response.json()["error"] == "flash_sale_not_found"


# ---------- PUT /api/flashsales/{id} ----------------------------------------


def test_flashsale_update_persists_new_values(http, base_url, admin_headers, unique_suffix):
    flashsale = _create_flashsale(http, base_url, admin_headers, unique_suffix, stock=2)
    response = http.put(
        f"{base_url}/api/flashsales/{flashsale['id']}",
        json={
            "reservedStockQuantity": 4,
            "salePriceUsd": 3.50,
            "startUtc": "2024-02-01T00:00:00Z",
            "endUtc": "2031-06-30T00:00:00Z",
        },
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 200, response.text
    body = response.json()
    assert body["id"] == flashsale["id"]
    assert body["reservedStockQuantity"] == 4
    assert body["salePriceUsd"] == 3.50


def test_flashsale_update_unknown_id_returns_404(http, base_url, admin_headers):
    response = http.put(
        f"{base_url}/api/flashsales/{uuid.uuid4()}",
        json={
            "reservedStockQuantity": 1,
            "salePriceUsd": 1.0,
            "startUtc": "2024-01-01T00:00:00Z",
            "endUtc": "2030-12-31T00:00:00Z",
        },
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 404, response.text


# ---------- DELETE /api/flashsales/{id} -------------------------------------


def test_flashsale_delete_removes_row(http, base_url, admin_headers, unique_suffix):
    flashsale = _create_flashsale(http, base_url, admin_headers, unique_suffix)
    delete = http.delete(
        f"{base_url}/api/flashsales/{flashsale['id']}",
        headers=admin_headers,
        timeout=30,
    )
    assert delete.status_code == 204, delete.text

    refetch = http.get(
        f"{base_url}/api/flashsales/{flashsale['id']}",
        headers=admin_headers,
        timeout=30,
    )
    assert refetch.status_code == 404


def test_flashsale_delete_unknown_id_returns_404(http, base_url, admin_headers):
    response = http.delete(
        f"{base_url}/api/flashsales/{uuid.uuid4()}",
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 404


# ---------- GET /api/slots --------------------------------------------------


def test_slots_list_returns_array(http, base_url, admin_headers):
    response = http.get(f"{base_url}/api/slots", headers=admin_headers, timeout=30)
    assert response.status_code == 200
    assert isinstance(response.json(), list)


# ---------- POST /api/slots -------------------------------------------------


def _create_slot(http, base_url, admin_headers, suffix: str) -> dict:
    campaign_id = make_campaign(http, base_url, admin_headers, f"slot-{suffix}")
    product = _make_product(http, base_url, admin_headers, suffix)
    response = http.post(
        f"{base_url}/api/slots",
        json={
            "campaignId": campaign_id,
            "channel": f"web-{suffix}",
            "slotKey": f"hero-{suffix}",
            "productId": product["id"],
            "position": 1,
        },
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 200, response.text
    body = response.json()
    assert body["campaignId"] == campaign_id
    assert body["slotKey"] == f"hero-{suffix}"
    return body


def test_slot_create_returns_persisted_payload(http, base_url, admin_headers, unique_suffix):
    slot = _create_slot(http, base_url, admin_headers, unique_suffix)
    assert slot["channel"] == f"web-{unique_suffix}"
    assert slot["position"] == 1
    assert uuid.UUID(slot["id"])


def test_slot_create_unknown_campaign_returns_404(http, base_url, admin_headers, unique_suffix):
    response = http.post(
        f"{base_url}/api/slots",
        json={
            "campaignId": str(uuid.uuid4()),
            "channel": f"web-{unique_suffix}",
            "slotKey": f"slot-{unique_suffix}",
            "position": 0,
        },
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 404, response.text
    assert response.json()["error"] == "campaign_not_found"


def test_slot_create_duplicate_key_returns_409(http, base_url, admin_headers, unique_suffix):
    slot = _create_slot(http, base_url, admin_headers, unique_suffix)
    dup = http.post(
        f"{base_url}/api/slots",
        json={
            "campaignId": slot["campaignId"],
            "channel": slot["channel"],
            "slotKey": slot["slotKey"],
            "position": 2,
        },
        headers=admin_headers,
        timeout=30,
    )
    assert dup.status_code == 409, dup.text
    assert dup.json()["error"] == "slot_taken"


# ---------- PUT /api/slots/{id} ---------------------------------------------


def test_slot_update_persists_changes(http, base_url, admin_headers, unique_suffix):
    slot = _create_slot(http, base_url, admin_headers, unique_suffix)
    new_product = _make_product(http, base_url, admin_headers, f"{unique_suffix}-b")

    response = http.put(
        f"{base_url}/api/slots/{slot['id']}",
        json={"productId": new_product["id"], "position": 7},
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 200, response.text
    body = response.json()
    assert body["id"] == slot["id"]
    assert body["productId"] == new_product["id"]
    assert body["position"] == 7


def test_slot_update_unknown_id_returns_404(http, base_url, admin_headers):
    response = http.put(
        f"{base_url}/api/slots/{uuid.uuid4()}",
        json={"position": 0},
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 404, response.text
    assert response.json()["error"] == "slot_not_found"


# ---------- DELETE /api/slots/{id} ------------------------------------------


def test_slot_delete_removes_row(http, base_url, admin_headers, unique_suffix):
    slot = _create_slot(http, base_url, admin_headers, unique_suffix)
    delete = http.delete(
        f"{base_url}/api/slots/{slot['id']}",
        headers=admin_headers,
        timeout=30,
    )
    assert delete.status_code == 204, delete.text


def test_slot_delete_unknown_id_returns_404(http, base_url, admin_headers):
    response = http.delete(
        f"{base_url}/api/slots/{uuid.uuid4()}",
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 404


# ---------- GET /api/slots/ads ----------------------------------------------


def test_ads_list_returns_array(http, base_url, admin_headers):
    response = http.get(f"{base_url}/api/slots/ads", headers=admin_headers, timeout=30)
    assert response.status_code == 200
    assert isinstance(response.json(), list)


# ---------- POST /api/slots/ads ---------------------------------------------


def _create_ad(http, base_url, admin_headers, suffix: str) -> dict:
    campaign_id = make_campaign(http, base_url, admin_headers, f"ad-{suffix}")
    response = http.post(
        f"{base_url}/api/slots/ads",
        json={
            "campaignId": campaign_id,
            "channel": f"web-{suffix}",
            "placementKey": f"banner-{suffix}",
            "creative": f"creative-{suffix}",
            "targetUrl": "https://example.invalid/page",
            "active": True,
        },
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 200, response.text
    body = response.json()
    assert body["campaignId"] == campaign_id
    assert body["placementKey"] == f"banner-{suffix}"
    return body


def test_ad_create_returns_persisted_payload(http, base_url, admin_headers, unique_suffix):
    ad = _create_ad(http, base_url, admin_headers, unique_suffix)
    assert ad["creative"] == f"creative-{unique_suffix}"
    assert ad["active"] is True


def test_ad_create_unknown_campaign_returns_404(http, base_url, admin_headers, unique_suffix):
    response = http.post(
        f"{base_url}/api/slots/ads",
        json={
            "campaignId": str(uuid.uuid4()),
            "channel": f"web-{unique_suffix}",
            "placementKey": f"banner-{unique_suffix}",
            "creative": "x",
            "targetUrl": "https://example.invalid/x",
            "active": True,
        },
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 404, response.text


# ---------- PUT /api/slots/ads/{id} -----------------------------------------


def test_ad_update_persists_changes(http, base_url, admin_headers, unique_suffix):
    ad = _create_ad(http, base_url, admin_headers, unique_suffix)
    response = http.put(
        f"{base_url}/api/slots/ads/{ad['id']}",
        json={
            "creative": "new-creative",
            "targetUrl": "https://example.invalid/updated",
            "active": False,
        },
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 200, response.text
    body = response.json()
    assert body["id"] == ad["id"]
    assert body["creative"] == "new-creative"
    assert body["active"] is False


def test_ad_update_unknown_id_returns_404(http, base_url, admin_headers):
    response = http.put(
        f"{base_url}/api/slots/ads/{uuid.uuid4()}",
        json={"creative": "x", "targetUrl": None, "active": True},
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 404, response.text


# ---------- DELETE /api/slots/ads/{id} --------------------------------------


def test_ad_delete_removes_row(http, base_url, admin_headers, unique_suffix):
    ad = _create_ad(http, base_url, admin_headers, unique_suffix)
    delete = http.delete(
        f"{base_url}/api/slots/ads/{ad['id']}",
        headers=admin_headers,
        timeout=30,
    )
    assert delete.status_code == 204, delete.text


def test_ad_delete_unknown_id_returns_404(http, base_url, admin_headers):
    response = http.delete(
        f"{base_url}/api/slots/ads/{uuid.uuid4()}",
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 404
