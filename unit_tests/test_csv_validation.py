"""CSV row validation contract — exercised through the import endpoints."""

import io


def _csv_bytes(text: str) -> bytes:
    return text.encode("utf-8")


def test_product_import_partial_success_skips_invalid_rows(http, base_url, admin_headers, unique_suffix):
    csv = (
        "Sku,Name,Category,PriceUsd,StockQuantity,MarginPercent\n"
        f"SKU-OK-{unique_suffix},Valid Widget,Gadgets,9.99,10,15\n"
        f",Missing Sku,Gadgets,1.0,1,5\n"
        f"SKU-BAD-{unique_suffix},Bad Price,Gadgets,not-a-number,1,5\n"
    )
    files = {"file": ("products.csv", io.BytesIO(_csv_bytes(csv)), "text/csv")}
    response = http.post(
        f"{base_url}/api/products/import",
        headers=admin_headers,
        files=files,
        timeout=30,
    )
    assert response.status_code == 200, response.text
    body = response.json()
    assert body["totalRows"] == 3
    assert body["inserted"] >= 1
    error_fields = [e["field"] for e in body["errors"]]
    assert "Sku" in error_fields
    assert "PriceUsd" in error_fields


def test_session_import_rejects_bad_timestamp(http, base_url, admin_headers, unique_suffix):
    csv = (
        "VisitorId,Timestamp,PagesViewed,CartAdditions,CartRemovals,DwellTimePerPage,ExitPage\n"
        f"vis-{unique_suffix},NOT-A-DATE,/home,0,0,5,/home\n"
    )
    files = {"file": ("sessions.csv", io.BytesIO(_csv_bytes(csv)), "text/csv")}
    response = http.post(
        f"{base_url}/api/sessions/import",
        headers=admin_headers,
        files=files,
        timeout=30,
    )
    assert response.status_code == 200, response.text
    body = response.json()
    assert body["inserted"] == 0
    assert body["skipped"] == 1
    assert any(err["field"] == "Timestamp" for err in body["errors"])
