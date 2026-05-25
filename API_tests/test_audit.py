"""Audit log: privileged actions are recorded and queryable by admins."""


def test_admin_action_creates_audit_entry(http, base_url, admin_headers, unique_suffix):
    # Take a baseline count of "Users" resource entries.
    baseline = http.get(f"{base_url}/api/audit?resource=Users&take=200", headers=admin_headers, timeout=30)
    assert baseline.status_code == 200
    base_items = baseline.json()["items"]
    base_count = len(base_items)

    create = http.post(
        f"{base_url}/api/users",
        json={
            "username": f"audited-{unique_suffix}",
            "password": "AuditPass#1!",
            "role": "Analyst",
        },
        headers=admin_headers,
        timeout=30,
    )
    assert create.status_code in (200, 201), create.text

    after = http.get(f"{base_url}/api/audit?resource=Users&take=200", headers=admin_headers, timeout=30)
    assert after.status_code == 200
    items = after.json()["items"]
    assert len(items) > base_count, "Expected a new audit entry after creating a user"

    newest = items[0]
    assert newest["resourceType"] == "Users"
    assert newest["outcome"] == "Success"
    assert "POST" in newest["action"] or "Create" in newest["action"]
