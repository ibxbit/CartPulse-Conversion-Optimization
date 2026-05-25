"""Confirmation-token enforcement on critical mutations.

Both `POST /api/versions/{id}/revert` and `POST /api/rules/bulk-delete` are
gated by `[RequiresConfirmation]`. Each must:
  * 412 with `error=confirmation_required` when no `X-Confirmation-Token` header is sent
  * 412 with `error=confirmation_required` when the token is malformed/unknown
  * 412 when the token's action signature does not match the route's signature
  * 200 (or business 4xx that is NOT 412/401/403) when a freshly-issued, signature-matched token is sent
"""

import uuid

import pytest


CONFIRMATION_HEADER = "X-Confirmation-Token"


# ---------- helpers ---------------------------------------------------------

def _issue_token(http, base_url, admin_headers, action_signature: str) -> str:
    response = http.post(
        f"{base_url}/api/confirmations",
        json={"actionSignature": action_signature},
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 200, response.text
    return response.json()["confirmationToken"]


def _create_rule(http, base_url, admin_headers, name: str) -> str:
    response = http.post(
        f"{base_url}/api/rules",
        json={
            "name": name,
            "category": "PriceSensitivity",
            # AbandonmentRuleService rejects a rule that has neither a
            # CartValueThreshold nor an IdleSecondsThreshold — supplying one
            # keeps this fixture focused on the confirmation gate it tests.
            "cartValueThreshold": 25,
            "operator": "AND",
            "active": True,
        },
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code in (200, 201), response.text
    return response.json()["id"]


def _seed_version(http, base_url, admin_headers, unique_suffix) -> str:
    """Create + update a campaign so the versions table has at least one history row to revert."""
    create = http.post(
        f"{base_url}/api/campaigns",
        json={
            "name": f"version-seed-{unique_suffix}",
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
            "name": f"version-seed-{unique_suffix}",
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
    assert listing.status_code == 200, listing.text
    items = listing.json()
    assert items, "expected at least one persisted version row"
    return items[-1]["id"]   # oldest first; revert to the original to ensure something to apply


# ---------- versions revert -------------------------------------------------

class TestVersionsRevertConfirmation:

    def test_missing_token_returns_412(self, http, base_url, admin_headers, unique_suffix):
        version_id = _seed_version(http, base_url, admin_headers, unique_suffix)
        response = http.post(
            f"{base_url}/api/versions/{version_id}/revert",
            json={"note": "no token"},
            headers=admin_headers,
            timeout=30,
        )
        assert response.status_code == 412, response.text
        body = response.json()
        assert body["error"] == "confirmation_required"
        assert body["actionSignature"] == "versions.revert"
        assert body["header"] == CONFIRMATION_HEADER
        assert body["reason"] == "Missing"

    def test_malformed_token_returns_412(self, http, base_url, admin_headers, unique_suffix):
        version_id = _seed_version(http, base_url, admin_headers, unique_suffix)
        response = http.post(
            f"{base_url}/api/versions/{version_id}/revert",
            json={"note": "bogus"},
            headers={**admin_headers, CONFIRMATION_HEADER: "totally-not-a-real-token"},
            timeout=30,
        )
        assert response.status_code == 412, response.text
        body = response.json()
        assert body["error"] == "confirmation_required"
        assert body["reason"] in ("Unknown", "Expired")

    def test_token_with_wrong_action_signature_returns_412(
        self, http, base_url, admin_headers, unique_suffix
    ):
        """Token issued for canary.rollback must NOT satisfy the versions.revert gate."""
        version_id = _seed_version(http, base_url, admin_headers, unique_suffix)
        wrong_token = _issue_token(http, base_url, admin_headers, "canary.rollback")
        response = http.post(
            f"{base_url}/api/versions/{version_id}/revert",
            json={"note": "wrong sig"},
            headers={**admin_headers, CONFIRMATION_HEADER: wrong_token},
            timeout=30,
        )
        assert response.status_code == 412, response.text
        assert response.json()["reason"] == "ActionMismatch"

    def test_valid_token_passes_the_gate(self, http, base_url, admin_headers, unique_suffix):
        version_id = _seed_version(http, base_url, admin_headers, unique_suffix)
        token = _issue_token(http, base_url, admin_headers, "versions.revert")
        response = http.post(
            f"{base_url}/api/versions/{version_id}/revert",
            json={"note": "valid"},
            headers={**admin_headers, CONFIRMATION_HEADER: token},
            timeout=30,
        )
        # The gate passed, so we should not see a 412 / 401 / 403 here.
        assert response.status_code not in (401, 403, 412), response.text
        # The route then responds 200 with the revert outcome envelope.
        assert response.status_code == 200, response.text
        assert "applied" in response.json()

    def test_token_is_single_use(self, http, base_url, admin_headers, unique_suffix):
        version_id = _seed_version(http, base_url, admin_headers, unique_suffix)
        token = _issue_token(http, base_url, admin_headers, "versions.revert")

        first = http.post(
            f"{base_url}/api/versions/{version_id}/revert",
            json={"note": "first"},
            headers={**admin_headers, CONFIRMATION_HEADER: token},
            timeout=30,
        )
        assert first.status_code == 200

        second = http.post(
            f"{base_url}/api/versions/{version_id}/revert",
            json={"note": "second"},
            headers={**admin_headers, CONFIRMATION_HEADER: token},
            timeout=30,
        )
        assert second.status_code == 412, second.text
        assert second.json()["reason"] == "Unknown"


# ---------- rules bulk-delete -----------------------------------------------

class TestRulesBulkDeleteConfirmation:

    def test_missing_token_returns_412(self, http, base_url, admin_headers, unique_suffix):
        rule_id = _create_rule(http, base_url, admin_headers, f"bulkdel-{unique_suffix}")
        response = http.post(
            f"{base_url}/api/rules/bulk-delete",
            json={"ruleIds": [rule_id]},
            headers=admin_headers,
            timeout=30,
        )
        assert response.status_code == 412, response.text
        body = response.json()
        assert body["error"] == "confirmation_required"
        assert body["actionSignature"] == "rules.bulk-delete"
        assert body["reason"] == "Missing"

    def test_malformed_token_returns_412(self, http, base_url, admin_headers, unique_suffix):
        rule_id = _create_rule(http, base_url, admin_headers, f"bulkdel-{unique_suffix}")
        response = http.post(
            f"{base_url}/api/rules/bulk-delete",
            json={"ruleIds": [rule_id]},
            headers={**admin_headers, CONFIRMATION_HEADER: "garbage-token"},
            timeout=30,
        )
        assert response.status_code == 412, response.text
        assert response.json()["reason"] in ("Unknown", "Expired")

    def test_token_with_wrong_action_signature_returns_412(
        self, http, base_url, admin_headers, unique_suffix
    ):
        rule_id = _create_rule(http, base_url, admin_headers, f"bulkdel-{unique_suffix}")
        wrong_token = _issue_token(http, base_url, admin_headers, "versions.revert")
        response = http.post(
            f"{base_url}/api/rules/bulk-delete",
            json={"ruleIds": [rule_id]},
            headers={**admin_headers, CONFIRMATION_HEADER: wrong_token},
            timeout=30,
        )
        assert response.status_code == 412, response.text
        assert response.json()["reason"] == "ActionMismatch"

    def test_valid_token_passes_the_gate(self, http, base_url, admin_headers, unique_suffix):
        rule_id = _create_rule(http, base_url, admin_headers, f"bulkdel-{unique_suffix}")
        token = _issue_token(http, base_url, admin_headers, "rules.bulk-delete")
        response = http.post(
            f"{base_url}/api/rules/bulk-delete",
            json={"ruleIds": [rule_id]},
            headers={**admin_headers, CONFIRMATION_HEADER: token},
            timeout=30,
        )
        assert response.status_code == 200, response.text
        body = response.json()
        assert body["deleted"] >= 1

    def test_empty_request_after_passing_gate_yields_400_not_silently_ok(
        self, http, base_url, admin_headers
    ):
        """Even with a valid token, the body validation still applies — the gate is
        not a free pass to skip business validation."""
        token = _issue_token(http, base_url, admin_headers, "rules.bulk-delete")
        response = http.post(
            f"{base_url}/api/rules/bulk-delete",
            json={"ruleIds": []},
            headers={**admin_headers, CONFIRMATION_HEADER: token},
            timeout=30,
        )
        assert response.status_code == 400, response.text
        assert response.json()["error"] == "rule_ids_required"


# ---------- analyst denial cross-check --------------------------------------

@pytest.fixture()
def analyst_token_local(http, base_url, admin_headers):
    """Provision an analyst that we can use for denial checks here."""
    username = f"confirm-deny-{uuid.uuid4().hex[:8]}"
    password = "ConfirmDeny#1!"
    response = http.post(
        f"{base_url}/api/users",
        json={"username": username, "password": password, "role": "Analyst"},
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code in (200, 201), response.text
    login = http.post(
        f"{base_url}/api/auth/login",
        json={"username": username, "password": password},
        timeout=30,
    )
    login.raise_for_status()
    return login.json()["token"]


def test_analyst_cannot_issue_confirmation_token(http, base_url, analyst_token_local):
    """The token issuer is admin-only — an analyst gets 403."""
    response = http.post(
        f"{base_url}/api/confirmations",
        json={"actionSignature": "rules.bulk-delete"},
        headers={"Authorization": f"Bearer {analyst_token_local}"},
        timeout=30,
    )
    assert response.status_code == 403, response.text


def test_analyst_cannot_call_rules_bulk_delete_even_with_valid_token(
    http, base_url, admin_headers, analyst_token_local, unique_suffix
):
    """RBAC fires before the confirmation filter — analyst gets 403, never 412."""
    rule_id = _create_rule(http, base_url, admin_headers, f"bulkdel-deny-{unique_suffix}")
    admin_token = _issue_token(http, base_url, admin_headers, "rules.bulk-delete")

    response = http.post(
        f"{base_url}/api/rules/bulk-delete",
        json={"ruleIds": [rule_id]},
        headers={
            "Authorization": f"Bearer {analyst_token_local}",
            CONFIRMATION_HEADER: admin_token,
        },
        timeout=30,
    )
    assert response.status_code == 403, response.text
