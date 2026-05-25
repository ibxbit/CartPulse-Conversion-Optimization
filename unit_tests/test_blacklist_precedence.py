"""Coupon eligibility — blacklist must override whitelist (questions.md #8)."""

from conftest import make_campaign


def test_blacklist_overrides_whitelist(http, base_url, admin_headers, unique_suffix):
    campaign_id = make_campaign(http, base_url, admin_headers, f"blacklist-{unique_suffix}")
    code = f"BL-{unique_suffix}"
    visitor = f"vis-{unique_suffix}"

    create = http.post(
        f"{base_url}/api/coupons",
        json={
            "code": code,
            "type": "PercentOff",
            "amount": 10,
            "campaignId": campaign_id,
            "perVisitorPurchaseLimit": 5,
            "whitelist": [visitor],
            "blacklist": [visitor],
            "validFromUtc": "2024-01-01T00:00:00Z",
            "validToUtc": "2030-12-31T00:00:00Z",
            "active": True,
        },
        headers=admin_headers,
        timeout=30,
    )
    assert create.status_code in (200, 201), create.text

    redeem = http.post(
        f"{base_url}/api/coupons/{code}/redeem",
        json={"visitorId": visitor, "orderSubtotalUsd": 100},
        headers=admin_headers,
        timeout=30,
    )
    assert redeem.status_code == 422, redeem.text
    assert redeem.json()["reason"] == "Blacklisted"
