"""Intervention DSL bounds: discount 5–25, priority 1–10, cooldown 1–24, countdown fixed at 15."""

import pytest


def _intervention(unique_suffix, **overrides):
    base = {
        "name": f"iv-{unique_suffix}",
        "type": "PercentageDiscount",
        "priority": 5,
        "cooldownHours": 4,
        "discountPercent": 10,
        "active": True,
        "variants": [],
    }
    base.update(overrides)
    return base


@pytest.mark.parametrize("discount", [4, 26])
def test_discount_outside_5_to_25_is_rejected(http, base_url, admin_headers, unique_suffix, discount):
    body = _intervention(f"{unique_suffix}-d{discount}", discountPercent=discount)
    response = http.post(f"{base_url}/api/interventions", json=body, headers=admin_headers, timeout=30)
    assert response.status_code == 400, response.text


@pytest.mark.parametrize("priority", [0, 11])
def test_priority_outside_1_to_10_is_rejected(http, base_url, admin_headers, unique_suffix, priority):
    body = _intervention(f"{unique_suffix}-p{priority}", priority=priority)
    response = http.post(f"{base_url}/api/interventions", json=body, headers=admin_headers, timeout=30)
    assert response.status_code == 400, response.text


@pytest.mark.parametrize("cooldown", [0, 25])
def test_cooldown_outside_1_to_24_is_rejected(http, base_url, admin_headers, unique_suffix, cooldown):
    body = _intervention(f"{unique_suffix}-c{cooldown}", cooldownHours=cooldown)
    response = http.post(f"{base_url}/api/interventions", json=body, headers=admin_headers, timeout=30)
    assert response.status_code == 400, response.text


def test_countdown_offer_normalised_to_15_minutes(http, base_url, admin_headers, unique_suffix):
    body = _intervention(f"{unique_suffix}-cd", type="CountdownOffer", discountPercent=None)
    response = http.post(f"{base_url}/api/interventions", json=body, headers=admin_headers, timeout=30)
    assert response.status_code in (200, 201), response.text
    assert response.json()["countdownMinutes"] == 15


def test_countdown_offer_rejects_other_durations(http, base_url, admin_headers, unique_suffix):
    body = _intervention(
        f"{unique_suffix}-cd9",
        type="CountdownOffer",
        countdownMinutes=9,
        discountPercent=None,
    )
    response = http.post(f"{base_url}/api/interventions", json=body, headers=admin_headers, timeout=30)
    assert response.status_code == 400, response.text


def test_valid_intervention_round_trip(http, base_url, admin_headers, unique_suffix):
    body = _intervention(
        f"{unique_suffix}-ok",
        discountPercent=15,
        variants=[
            {"variantTag": "A", "weightPercent": 50, "payload": "ten percent A"},
            {"variantTag": "B", "weightPercent": 50, "payload": "ten percent B"},
        ],
    )
    response = http.post(f"{base_url}/api/interventions", json=body, headers=admin_headers, timeout=30)
    assert response.status_code in (200, 201), response.text
    payload = response.json()
    assert payload["priority"] == 5
    assert payload["cooldownHours"] == 4
    assert len(payload["variants"]) == 2
