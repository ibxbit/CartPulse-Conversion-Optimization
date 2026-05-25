"""Low: audit time-format contract is unambiguous.

Storage is UTC ISO-8601; display fields are presentation-only 12-hour
strings. The API must surface both, with explicit metadata so clients
cannot accidentally treat the display string as parseable.
"""

import re
from datetime import datetime


def test_audit_response_advertises_storage_and_display_formats(http, base_url, admin_headers):
    response = http.get(
        f"{base_url}/api/audit?take=10",
        headers=admin_headers,
        timeout=30,
    )
    assert response.status_code == 200
    body = response.json()
    assert body["storageFormat"] == "UTC ISO-8601"
    assert body["displayFormat"] == "12-hour server-local"


def test_audit_items_carry_canonical_utc_and_display_fields(http, base_url, admin_headers):
    response = http.get(
        f"{base_url}/api/audit?take=10",
        headers=admin_headers,
        timeout=30,
    )
    body = response.json()
    if body["count"] == 0:
        return  # nothing to assert on shape

    item = body["items"][0]
    # atUtc is a parseable ISO-8601 timestamp.
    parsed = datetime.fromisoformat(item["atUtc"].replace("Z", "+00:00"))
    assert parsed.year >= 2024

    # New display fields use the 12-hour server-local format.
    assert "atDisplay12h" in item
    assert "atDisplay12hFull" in item
    assert re.match(r"^\d{2}:\d{2}:\d{2}\s(AM|PM)$", item["atDisplay12h"])
    assert re.match(r"^\d{4}-\d{2}-\d{2}\s\d{2}:\d{2}:\d{2}\s(AM|PM)$", item["atDisplay12hFull"])

    # Deprecated aliases are still present for back-compat — but flagged in docs.
    assert item["atServerLocal"] == item["atDisplay12h"]
    assert item["atServerLocalFull"] == item["atDisplay12hFull"]
