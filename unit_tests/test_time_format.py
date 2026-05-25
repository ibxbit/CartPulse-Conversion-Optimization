"""12-hour timestamp formatting — verified through audit log + version history."""

import re

TWELVE_HOUR_RE = re.compile(r"^\d{2}:\d{2}:\d{2}\s(AM|PM)$")
DATE_AND_TWELVE_HOUR_RE = re.compile(r"^\d{4}-\d{2}-\d{2}\s\d{2}:\d{2}:\d{2}\s(AM|PM)$")


def test_audit_entries_use_12_hour_format(http, base_url, admin_headers):
    # Trigger an admin action so the audit log has at least one entry.
    list_users = http.get(f"{base_url}/api/users", headers=admin_headers, timeout=30)
    assert list_users.status_code == 200

    response = http.get(
        f"{base_url}/api/audit?take=10",
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 200
    body = response.json()
    assert isinstance(body.get("items"), list)
    assert body["timeFormat"]
    if body["items"]:
        first = body["items"][0]
        assert TWELVE_HOUR_RE.match(first["atServerLocal"]), first["atServerLocal"]
        assert DATE_AND_TWELVE_HOUR_RE.match(first["atServerLocalFull"]), first["atServerLocalFull"]


def test_version_summary_uses_12_hour_format(http, base_url, admin_headers, unique_suffix):
    # Create a campaign to generate a version snapshot.
    create = http.post(
        f"{base_url}/api/campaigns",
        json={
            "name": f"timefmt-{unique_suffix}",
            "description": "test",
            "startUtc": "2024-01-01T00:00:00Z",
            "endUtc": "2030-12-31T00:00:00Z",
            "active": True,
        },
        headers=admin_headers,
        timeout=30,
    )
    assert create.status_code in (200, 201), create.text
    campaign_id = create.json()["id"]

    versions = http.get(
        f"{base_url}/api/versions?entityType=Campaign&entityId={campaign_id}",
        headers=admin_headers,
        timeout=30,
    )
    assert versions.status_code == 200
    rows = versions.json()
    assert rows, "Expected at least one version snapshot"
    assert DATE_AND_TWELVE_HOUR_RE.match(rows[0]["changedAtServerLocal"]), rows[0]["changedAtServerLocal"]
