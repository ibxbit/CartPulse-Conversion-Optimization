"""Endpoint coverage for campaigns/interventions/coupons/rules/sessions/products/versions/confirmations/users/auth.

Each section asserts status + key body fields for the happy path and at least
one negative path (404/409/400/422/401/403) per route.
"""

from __future__ import annotations

import io
import uuid

from conftest import make_campaign


# ============================================================================
# Campaigns: GET/{id}, DELETE
# ============================================================================


def test_campaign_get_by_id_returns_full_payload(http, base_url, admin_headers, unique_suffix):
    campaign_id = make_campaign(http, base_url, admin_headers, f"camp-{unique_suffix}")
    response = http.get(
        f"{base_url}/api/campaigns/{campaign_id}",
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 200, response.text
    body = response.json()
    assert body["id"] == campaign_id
    assert body["name"].startswith("camp-")
    assert body["active"] is True


def test_campaign_get_unknown_id_returns_404(http, base_url, admin_headers):
    response = http.get(
        f"{base_url}/api/campaigns/{uuid.uuid4()}",
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 404, response.text
    assert response.json()["error"] == "campaign_not_found"


def test_campaign_delete_removes_record(http, base_url, admin_headers, unique_suffix):
    campaign_id = make_campaign(http, base_url, admin_headers, f"del-{unique_suffix}")
    delete = http.delete(
        f"{base_url}/api/campaigns/{campaign_id}",
        headers=admin_headers,
        timeout=30,
    )
    assert delete.status_code in (200, 204), delete.text

    refetch = http.get(
        f"{base_url}/api/campaigns/{campaign_id}",
        headers=admin_headers,
        timeout=30,
    )
    assert refetch.status_code == 404


def test_campaign_delete_unknown_id_returns_404(http, base_url, admin_headers):
    response = http.delete(
        f"{base_url}/api/campaigns/{uuid.uuid4()}",
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 404


# ============================================================================
# Interventions: GET/{id}, PUT, DELETE, /preview
# ============================================================================


def _make_intervention(http, base_url, admin_headers, suffix: str, *, variants=None) -> dict:
    body = {
        "name": f"iv-{suffix}",
        "type": "PercentageDiscount",
        "priority": 4,
        "cooldownHours": 2,
        "discountPercent": 12,
        "active": True,
        "variants": variants or [],
    }
    response = http.post(
        f"{base_url}/api/interventions",
        json=body,
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code in (200, 201), response.text
    return response.json()


def test_intervention_get_by_id_returns_payload(http, base_url, admin_headers, unique_suffix):
    iv = _make_intervention(http, base_url, admin_headers, unique_suffix)
    response = http.get(
        f"{base_url}/api/interventions/{iv['id']}",
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 200, response.text
    body = response.json()
    assert body["id"] == iv["id"]
    assert body["name"] == f"iv-{unique_suffix}"
    assert body["discountPercent"] == 12


def test_intervention_get_unknown_id_returns_404(http, base_url, admin_headers):
    response = http.get(
        f"{base_url}/api/interventions/{uuid.uuid4()}",
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 404, response.text
    assert response.json()["error"] == "intervention_not_found"


def test_intervention_update_persists_changes(http, base_url, admin_headers, unique_suffix):
    iv = _make_intervention(http, base_url, admin_headers, unique_suffix)
    response = http.put(
        f"{base_url}/api/interventions/{iv['id']}",
        json={
            "name": f"iv-{unique_suffix}-renamed",
            "type": "PercentageDiscount",
            "priority": 8,
            "cooldownHours": 6,
            "discountPercent": 20,
            "active": False,
            "variants": [],
        },
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 200, response.text
    body = response.json()
    assert body["id"] == iv["id"]
    assert body["name"] == f"iv-{unique_suffix}-renamed"
    assert body["priority"] == 8
    assert body["active"] is False
    assert body["discountPercent"] == 20


def test_intervention_update_unknown_id_returns_404(http, base_url, admin_headers, unique_suffix):
    response = http.put(
        f"{base_url}/api/interventions/{uuid.uuid4()}",
        json={
            "name": f"iv-{unique_suffix}-x",
            "type": "PercentageDiscount",
            "priority": 1,
            "cooldownHours": 1,
            "discountPercent": 10,
            "active": True,
            "variants": [],
        },
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 404, response.text


def test_intervention_delete_removes_record(http, base_url, admin_headers, unique_suffix):
    iv = _make_intervention(http, base_url, admin_headers, unique_suffix)
    delete = http.delete(
        f"{base_url}/api/interventions/{iv['id']}",
        headers=admin_headers,
        timeout=30,
    )
    assert delete.status_code == 204, delete.text

    refetch = http.get(
        f"{base_url}/api/interventions/{iv['id']}",
        headers=admin_headers,
        timeout=30,
    )
    assert refetch.status_code == 404


def test_intervention_delete_unknown_id_returns_404(http, base_url, admin_headers):
    response = http.delete(
        f"{base_url}/api/interventions/{uuid.uuid4()}",
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 404


def test_intervention_preview_returns_render_payload(http, base_url, admin_headers, unique_suffix):
    iv = _make_intervention(
        http,
        base_url,
        admin_headers,
        unique_suffix,
        variants=[
            {"variantTag": "A", "weightPercent": 100, "payload": "preview-A"},
        ],
    )
    response = http.post(
        f"{base_url}/api/interventions/{iv['id']}/preview",
        json={"visitorId": f"prev-{unique_suffix}", "recordTrigger": False},
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 200, response.text
    body = response.json()
    assert body["interventionId"] == iv["id"]
    assert body["status"] in ("rendered", "in_cooldown", "no_variants", "inactive")


def test_intervention_preview_unknown_id_returns_404(http, base_url, admin_headers, unique_suffix):
    response = http.post(
        f"{base_url}/api/interventions/{uuid.uuid4()}/preview",
        json={"visitorId": f"x-{unique_suffix}", "recordTrigger": False},
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 404, response.text
    body = response.json()
    assert body["status"] == "not_found"


# ============================================================================
# Coupons: GET/{id}, GET /by-code/{code}, PUT, DELETE
# ============================================================================


def _make_coupon(http, base_url, admin_headers, suffix: str) -> tuple[str, dict]:
    campaign_id = make_campaign(http, base_url, admin_headers, f"coup-{suffix}")
    code = f"COUP-{suffix}"
    response = http.post(
        f"{base_url}/api/coupons",
        json={
            "code": code,
            "type": "DollarOff",
            "amount": 7.5,
            "campaignId": campaign_id,
            "perVisitorPurchaseLimit": 2,
            "validFromUtc": "2024-01-01T00:00:00Z",
            "validToUtc": "2030-12-31T00:00:00Z",
            "active": True,
        },
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code in (200, 201), response.text
    return code, response.json()


def test_coupon_get_by_id_returns_payload(http, base_url, admin_headers, unique_suffix):
    code, coupon = _make_coupon(http, base_url, admin_headers, unique_suffix)
    response = http.get(
        f"{base_url}/api/coupons/{coupon['id']}",
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 200, response.text
    body = response.json()
    assert body["id"] == coupon["id"]
    assert body["code"] == code
    assert body["amount"] == 7.5


def test_coupon_get_unknown_id_returns_404(http, base_url, admin_headers):
    response = http.get(
        f"{base_url}/api/coupons/{uuid.uuid4()}",
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 404, response.text
    assert response.json()["error"] == "coupon_not_found"


def test_coupon_get_by_code_returns_payload(http, base_url, admin_headers, unique_suffix):
    code, coupon = _make_coupon(http, base_url, admin_headers, unique_suffix)
    response = http.get(
        f"{base_url}/api/coupons/by-code/{code}",
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 200, response.text
    body = response.json()
    assert body["code"] == code
    assert body["id"] == coupon["id"]


def test_coupon_get_by_code_unknown_returns_404(http, base_url, admin_headers, unique_suffix):
    response = http.get(
        f"{base_url}/api/coupons/by-code/MISSING-{unique_suffix}",
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 404, response.text


def test_coupon_update_persists_changes(http, base_url, admin_headers, unique_suffix):
    code, coupon = _make_coupon(http, base_url, admin_headers, unique_suffix)
    response = http.put(
        f"{base_url}/api/coupons/{coupon['id']}",
        json={
            "type": "PercentOff",
            "amount": 15,
            "perVisitorPurchaseLimit": 5,
            "validFromUtc": "2024-01-01T00:00:00Z",
            "validToUtc": "2030-12-31T00:00:00Z",
            "active": False,
        },
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 200, response.text
    body = response.json()
    assert body["id"] == coupon["id"]
    assert body["type"] == "PercentOff"
    assert body["amount"] == 15
    assert body["active"] is False


def test_coupon_update_unknown_id_returns_404(http, base_url, admin_headers):
    response = http.put(
        f"{base_url}/api/coupons/{uuid.uuid4()}",
        json={
            "type": "DollarOff",
            "amount": 1,
            "perVisitorPurchaseLimit": 1,
            "validFromUtc": "2024-01-01T00:00:00Z",
            "validToUtc": "2030-12-31T00:00:00Z",
            "active": True,
        },
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 404, response.text


def test_coupon_delete_removes_record(http, base_url, admin_headers, unique_suffix):
    _, coupon = _make_coupon(http, base_url, admin_headers, unique_suffix)
    delete = http.delete(
        f"{base_url}/api/coupons/{coupon['id']}",
        headers=admin_headers,
        timeout=30,
    )
    assert delete.status_code == 204, delete.text

    refetch = http.get(
        f"{base_url}/api/coupons/{coupon['id']}",
        headers=admin_headers,
        timeout=30,
    )
    assert refetch.status_code == 404


def test_coupon_delete_unknown_id_returns_404(http, base_url, admin_headers):
    response = http.delete(
        f"{base_url}/api/coupons/{uuid.uuid4()}",
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 404


# ============================================================================
# Rules: GET/{id}, DELETE, /evaluate
# ============================================================================


def _make_rule(http, base_url, admin_headers, suffix: str) -> dict:
    response = http.post(
        f"{base_url}/api/rules",
        json={
            "name": f"rule-{suffix}",
            "category": "PriceSensitivity",
            "cartValueThreshold": 50,
            "idleSecondsThreshold": 60,
            "pageScope": "checkout",
            "operator": "AND",
            "active": True,
        },
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code in (200, 201), response.text
    return response.json()


def test_rule_get_by_id_returns_payload(http, base_url, admin_headers, unique_suffix):
    rule = _make_rule(http, base_url, admin_headers, unique_suffix)
    response = http.get(
        f"{base_url}/api/rules/{rule['id']}",
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 200, response.text
    body = response.json()
    assert body["id"] == rule["id"]
    assert body["name"] == f"rule-{unique_suffix}"
    assert body["category"] == "PriceSensitivity"
    assert body["operator"] == "AND"


def test_rule_get_unknown_id_returns_404(http, base_url, admin_headers):
    response = http.get(
        f"{base_url}/api/rules/{uuid.uuid4()}",
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 404, response.text
    assert response.json()["error"] == "rule_not_found"


def test_rule_delete_removes_record(http, base_url, admin_headers, unique_suffix):
    rule = _make_rule(http, base_url, admin_headers, unique_suffix)
    delete = http.delete(
        f"{base_url}/api/rules/{rule['id']}",
        headers=admin_headers,
        timeout=30,
    )
    assert delete.status_code in (200, 204), delete.text

    refetch = http.get(
        f"{base_url}/api/rules/{rule['id']}",
        headers=admin_headers,
        timeout=30,
    )
    assert refetch.status_code == 404


def test_rule_delete_unknown_id_returns_404(http, base_url, admin_headers):
    response = http.delete(
        f"{base_url}/api/rules/{uuid.uuid4()}",
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 404, response.text


def test_rules_evaluate_returns_aggregate_payload(http, base_url, admin_headers):
    response = http.post(
        f"{base_url}/api/rules/evaluate",
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 200, response.text
    body = response.json()
    assert isinstance(body, dict)
    assert body  # body should not be empty


# ============================================================================
# Sessions: GET /{id}
# ============================================================================


def _seed_session(http, base_url, admin_headers, suffix: str) -> str:
    """Import a single-row session CSV and return the imported session id."""
    visitor = f"vis-{suffix}"
    csv = (
        "VisitorId,Timestamp,PagesViewed,CartAdditions,CartRemovals,DwellTimePerPage,ExitPage\n"
        f"{visitor},2024-01-01T00:00:00Z,/home,0,0,1,/home\n"
    )
    upload = http.post(
        f"{base_url}/api/sessions/import",
        headers=admin_headers,
        files={"file": ("s.csv", io.BytesIO(csv.encode("utf-8")), "text/csv")},
        timeout=30,
    )
    assert upload.status_code == 200, upload.text

    listing = http.get(
        f"{base_url}/api/sessions?visitorId={visitor}",
        headers=admin_headers,
        timeout=30,
    )
    assert listing.status_code == 200
    items = listing.json()
    assert items, "session import should produce at least one row"
    return items[0]["id"]


def test_session_get_by_id_returns_full_payload(http, base_url, admin_headers, unique_suffix):
    session_id = _seed_session(http, base_url, admin_headers, unique_suffix)
    response = http.get(
        f"{base_url}/api/sessions/{session_id}",
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 200, response.text
    body = response.json()
    assert body["id"] == session_id
    assert body["visitorId"].startswith("vis-")
    assert isinstance(body["pageViews"], list)


def test_session_get_unknown_id_returns_404(http, base_url, admin_headers):
    response = http.get(
        f"{base_url}/api/sessions/{uuid.uuid4()}",
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 404, response.text
    assert response.json()["error"] == "session_not_found"


# ============================================================================
# Products: GET/{id}, POST, PUT, DELETE
# ============================================================================


def _make_product(http, base_url, admin_headers, suffix: str) -> dict:
    response = http.post(
        f"{base_url}/api/products",
        json={
            "sku": f"sku-{suffix}-{uuid.uuid4().hex[:6]}",
            "name": f"product-{suffix}",
            "category": "Widgets",
            "priceUsd": 19.99,
            "stockQuantity": 10,
            "marginPercent": 30,
        },
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code in (200, 201), response.text
    return response.json()


def test_product_create_returns_persisted_payload(http, base_url, admin_headers, unique_suffix):
    product = _make_product(http, base_url, admin_headers, unique_suffix)
    assert product["name"] == f"product-{unique_suffix}"
    assert product["priceUsd"] == 19.99
    assert product["stockQuantity"] == 10
    assert uuid.UUID(product["id"])


def test_product_create_duplicate_sku_returns_409(http, base_url, admin_headers, unique_suffix):
    product = _make_product(http, base_url, admin_headers, unique_suffix)
    duplicate = http.post(
        f"{base_url}/api/products",
        json={
            "sku": product["sku"],
            "name": "dup",
            "category": "Widgets",
            "priceUsd": 1,
            "stockQuantity": 1,
            "marginPercent": 1,
        },
        headers=admin_headers,
        timeout=30,
    )
    assert duplicate.status_code == 409, duplicate.text


def test_product_get_by_id_returns_payload(http, base_url, admin_headers, unique_suffix):
    product = _make_product(http, base_url, admin_headers, unique_suffix)
    response = http.get(
        f"{base_url}/api/products/{product['id']}",
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 200, response.text
    body = response.json()
    assert body["id"] == product["id"]
    assert body["sku"] == product["sku"]


def test_product_get_unknown_id_returns_404(http, base_url, admin_headers):
    response = http.get(
        f"{base_url}/api/products/{uuid.uuid4()}",
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 404, response.text
    assert response.json()["error"] == "product_not_found"


def test_product_update_persists_changes(http, base_url, admin_headers, unique_suffix):
    product = _make_product(http, base_url, admin_headers, unique_suffix)
    response = http.put(
        f"{base_url}/api/products/{product['id']}",
        json={
            "name": "renamed-product",
            "category": "Renamed",
            "priceUsd": 99.99,
            "stockQuantity": 1,
            "marginPercent": 50,
        },
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 200, response.text
    body = response.json()
    assert body["id"] == product["id"]
    assert body["name"] == "renamed-product"
    assert body["priceUsd"] == 99.99
    assert body["stockQuantity"] == 1


def test_product_update_unknown_id_returns_404(http, base_url, admin_headers):
    response = http.put(
        f"{base_url}/api/products/{uuid.uuid4()}",
        json={
            "name": "x",
            "category": "x",
            "priceUsd": 1,
            "stockQuantity": 1,
            "marginPercent": 1,
        },
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 404, response.text


def test_product_delete_removes_record(http, base_url, admin_headers, unique_suffix):
    product = _make_product(http, base_url, admin_headers, unique_suffix)
    delete = http.delete(
        f"{base_url}/api/products/{product['id']}",
        headers=admin_headers,
        timeout=30,
    )
    assert delete.status_code in (200, 204), delete.text

    refetch = http.get(
        f"{base_url}/api/products/{product['id']}",
        headers=admin_headers,
        timeout=30,
    )
    assert refetch.status_code == 404


def test_product_delete_unknown_id_returns_404(http, base_url, admin_headers):
    response = http.delete(
        f"{base_url}/api/products/{uuid.uuid4()}",
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 404


# ============================================================================
# Versions: GET /{id}/diff
# ============================================================================


def _seed_version(http, base_url, admin_headers, suffix: str) -> tuple[str, str]:
    """Create + update a campaign to ensure a version-with-previous exists."""
    create = http.post(
        f"{base_url}/api/campaigns",
        json={
            "name": f"version-{suffix}",
            "description": "v1",
            "startUtc": "2024-01-01T00:00:00Z",
            "endUtc": "2030-12-31T00:00:00Z",
            "active": True,
        },
        headers=admin_headers,
        timeout=30,
    )
    assert create.status_code in (200, 201), create.text
    campaign_id = create.json()["id"]

    update = http.put(
        f"{base_url}/api/campaigns/{campaign_id}",
        json={
            "name": f"version-{suffix}",
            "description": "v2",
            "startUtc": "2024-01-01T00:00:00Z",
            "endUtc": "2030-12-31T00:00:00Z",
            "active": True,
        },
        headers=admin_headers,
        timeout=30,
    )
    assert update.status_code in (200, 204), update.text

    listing = http.get(
        f"{base_url}/api/versions?entityType=Campaign&entityId={campaign_id}",
        headers=admin_headers,
        timeout=30,
    )
    assert listing.status_code == 200
    items = listing.json()
    assert items
    # Use the newest snapshot so its diff has a previous version to compare with.
    return campaign_id, items[0]["id"]


def test_versions_diff_returns_diff_payload(http, base_url, admin_headers, unique_suffix):
    campaign_id, version_id = _seed_version(http, base_url, admin_headers, unique_suffix)
    response = http.get(
        f"{base_url}/api/versions/{version_id}/diff",
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 200, response.text
    body = response.json()
    assert body["currentVersionId"] == version_id
    assert body["entityType"] == "Campaign"
    assert body["entityId"] == campaign_id
    assert isinstance(body["entries"], list)


def test_versions_diff_unknown_id_returns_404(http, base_url, admin_headers):
    response = http.get(
        f"{base_url}/api/versions/{uuid.uuid4()}/diff",
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 404, response.text
    assert response.json()["error"] == "version_not_found"


# ============================================================================
# Confirmations: DELETE /{token}
# ============================================================================


def test_confirmation_delete_cancels_valid_token(http, base_url, admin_headers):
    issue = http.post(
        f"{base_url}/api/confirmations",
        json={"actionSignature": "canary.rollback"},
        headers=admin_headers,
        timeout=30,
    )
    assert issue.status_code == 200, issue.text
    token = issue.json()["confirmationToken"]

    cancel = http.delete(
        f"{base_url}/api/confirmations/{token}",
        headers=admin_headers,
        timeout=30,
    )
    assert cancel.status_code == 200, cancel.text
    body = cancel.json()
    assert body["cancelled"] is True
    assert body["actionSignature"] == "canary.rollback"

    # Cancelled tokens are gone, so a second DELETE returns 404.
    again = http.delete(
        f"{base_url}/api/confirmations/{token}",
        headers=admin_headers,
        timeout=30,
    )
    assert again.status_code == 404, again.text


def test_confirmation_delete_unknown_token_returns_404(http, base_url, admin_headers):
    response = http.delete(
        f"{base_url}/api/confirmations/not-a-real-token",
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 404, response.text
    assert response.json()["error"] == "token_unknown_or_expired"


# ============================================================================
# Users: PUT /{id}/role, PUT /{id}/password, POST /{id}/deactivate
# ============================================================================


def _make_analyst_user(http, base_url, admin_headers, suffix: str) -> dict:
    body = {
        "username": f"u-{suffix}-{uuid.uuid4().hex[:6]}",
        "password": "TempPass#1!a",
        "role": "Analyst",
    }
    response = http.post(
        f"{base_url}/api/users",
        json=body,
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code in (200, 201), response.text
    return response.json() | {"username": body["username"], "_password": body["password"]}


def test_user_update_role_persists(http, base_url, admin_headers, unique_suffix):
    user = _make_analyst_user(http, base_url, admin_headers, unique_suffix)
    response = http.put(
        f"{base_url}/api/users/{user['id']}/role",
        json={"role": "Admin"},
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 200, response.text
    body = response.json()
    assert body["id"] == user["id"]
    assert body["role"] == "Admin"


def test_user_update_role_unknown_id_returns_404(http, base_url, admin_headers):
    response = http.put(
        f"{base_url}/api/users/{uuid.uuid4()}/role",
        json={"role": "Admin"},
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 404, response.text


def test_user_reset_password_then_login_with_new(http, base_url, admin_headers, unique_suffix):
    user = _make_analyst_user(http, base_url, admin_headers, unique_suffix)
    new_password = "RotatedPass#2!b"

    reset = http.put(
        f"{base_url}/api/users/{user['id']}/password",
        json={"newPassword": new_password},
        headers=admin_headers,
        timeout=30,
    )
    assert reset.status_code == 200, reset.text
    body = reset.json()
    assert body["id"] == user["id"]

    # Verify the new password actually works against /api/auth/login.
    login = http.post(
        f"{base_url}/api/auth/login",
        json={"username": user["username"], "password": new_password},
        timeout=30,
    )
    assert login.status_code == 200, login.text
    assert "token" in login.json()


def test_user_reset_password_rejects_short_password(http, base_url, admin_headers, unique_suffix):
    user = _make_analyst_user(http, base_url, admin_headers, unique_suffix)
    response = http.put(
        f"{base_url}/api/users/{user['id']}/password",
        json={"newPassword": "short"},
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 400, response.text


def test_user_deactivate_disables_login(http, base_url, admin_headers, unique_suffix):
    user = _make_analyst_user(http, base_url, admin_headers, unique_suffix)
    response = http.post(
        f"{base_url}/api/users/{user['id']}/deactivate",
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 200, response.text
    body = response.json()
    assert body["id"] == user["id"]
    assert body["isActive"] is False

    login = http.post(
        f"{base_url}/api/auth/login",
        json={"username": user["username"], "password": user["_password"]},
        timeout=30,
    )
    # Deactivated account returns 401 (inactive) or 401 (invalid credentials);
    # the contract is "cannot log in".
    assert login.status_code in (401, 423)


def test_user_deactivate_unknown_id_returns_404(http, base_url, admin_headers):
    response = http.post(
        f"{base_url}/api/users/{uuid.uuid4()}/deactivate",
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 404, response.text


# ============================================================================
# Auth logout: POST /api/auth/logout
# ============================================================================


def test_auth_logout_succeeds_then_revokes_token(http, base_url, fresh_admin_token):
    """A logged-out JWT must be rejected by subsequent authenticated calls."""
    headers = {"Authorization": f"Bearer {fresh_admin_token}"}

    # Sanity check: the token is initially valid.
    pre = http.get(f"{base_url}/api/menu", headers=headers, timeout=30)
    assert pre.status_code == 200, pre.text

    logout = http.post(f"{base_url}/api/auth/logout", headers=headers, timeout=30)
    assert logout.status_code == 204, logout.text

    post = http.get(f"{base_url}/api/menu", headers=headers, timeout=30)
    assert post.status_code == 401, post.text


def test_auth_logout_requires_authentication(http, base_url):
    response = http.post(f"{base_url}/api/auth/logout", timeout=30)
    assert response.status_code == 401, response.text
