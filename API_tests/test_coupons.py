"""Coupon redemption: per-campaign per-visitor purchase limit + blacklist precedence."""

from conftest import make_campaign


def test_per_campaign_purchase_limit_enforced(http, base_url, admin_headers, unique_suffix):
    campaign_id = make_campaign(http, base_url, admin_headers, f"limit-{unique_suffix}")
    code = f"LIMIT-{unique_suffix}"
    visitor = f"vis-{unique_suffix}"

    create = http.post(
        f"{base_url}/api/coupons",
        json={
            "code": code,
            "type": "DollarOff",
            "amount": 5,
            "campaignId": campaign_id,
            "perVisitorPurchaseLimit": 1,
            "validFromUtc": "2024-01-01T00:00:00Z",
            "validToUtc": "2030-12-31T00:00:00Z",
            "active": True,
        },
        headers=admin_headers,
        timeout=30,
    )
    assert create.status_code in (200, 201), create.text

    first = http.post(
        f"{base_url}/api/coupons/{code}/redeem",
        json={"visitorId": visitor, "orderSubtotalUsd": 100},
        headers=admin_headers,
        timeout=30,
    )
    assert first.status_code == 200, first.text
    assert first.json()["success"] is True

    second = http.post(
        f"{base_url}/api/coupons/{code}/redeem",
        json={"visitorId": visitor, "orderSubtotalUsd": 100},
        headers=admin_headers,
        timeout=30,
    )
    assert second.status_code == 422, second.text
    assert second.json()["reason"] == "LimitReached"


def test_redeem_outside_validity_window_rejected(http, base_url, admin_headers, unique_suffix):
    campaign_id = make_campaign(http, base_url, admin_headers, f"expired-{unique_suffix}")
    code = f"EXP-{unique_suffix}"
    create = http.post(
        f"{base_url}/api/coupons",
        json={
            "code": code,
            "type": "PercentOff",
            "amount": 10,
            "campaignId": campaign_id,
            "perVisitorPurchaseLimit": 5,
            "validFromUtc": "2000-01-01T00:00:00Z",
            "validToUtc": "2000-12-31T00:00:00Z",
            "active": True,
        },
        headers=admin_headers,
        timeout=30,
    )
    assert create.status_code in (200, 201), create.text

    redeem = http.post(
        f"{base_url}/api/coupons/{code}/redeem",
        json={"visitorId": f"vis-{unique_suffix}", "orderSubtotalUsd": 50},
        headers=admin_headers,
        timeout=30,
    )
    assert redeem.status_code == 422
    assert redeem.json()["reason"] == "NotInValidWindow"
