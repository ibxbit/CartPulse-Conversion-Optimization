"""Reporting Center: 90-day window cap + ≤20-chart cap + warning surface."""


def test_window_over_90_days_is_rejected(http, base_url, admin_headers):
    response = http.post(
        f"{base_url}/api/reports/export",
        json={
            "from": "2024-01-01T00:00:00Z",
            "to": "2024-05-01T00:00:00Z",
        },
        headers=admin_headers,
        timeout=60,
    )
    assert response.status_code == 400, response.text
    assert response.json()["error"] == "window_too_large"


def test_export_within_window_returns_pdf_metadata(http, base_url, admin_headers):
    response = http.post(
        f"{base_url}/api/reports/export",
        json={
            "from": "2024-01-01T00:00:00Z",
            "to": "2024-01-31T00:00:00Z",
        },
        headers=admin_headers,
        timeout=120,
    )
    assert response.status_code == 200, response.text
    body = response.json()
    assert body["chartCount"] <= 20
    assert body["chartCap"] == 20
    assert body["fileSizeBytes"] > 0
    assert body["downloadUrl"].startswith("/api/reports/download/")

    download = http.get(f"{base_url}{body['downloadUrl']}", headers=admin_headers, timeout=60)
    assert download.status_code == 200
    assert download.headers["Content-Type"].startswith("application/pdf")


def test_export_truncates_chart_set_when_more_than_cap(http, base_url, admin_headers):
    # No abandonmentType filter and no productCategory means the renderer emits
    # 6 base + 5 per-category + up to 10 per-product charts = up to 21 → expects truncation
    # if there are products in scope. Even with zero products, the response shape must include
    # the deterministic cap values.
    response = http.post(
        f"{base_url}/api/reports/export",
        json={
            "from": "2024-01-01T00:00:00Z",
            "to": "2024-01-31T00:00:00Z",
        },
        headers=admin_headers,
        timeout=120,
    )
    assert response.status_code == 200, response.text
    body = response.json()
    assert body["chartCount"] <= body["chartCap"] == 20
    if body["chartsTruncated"]:
        assert body["warning"], "warning message must be set when charts are truncated"
        assert "20" in body["warning"]
