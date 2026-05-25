"""CSV import partial-success + row caps for products and sessions."""

import io


def _csv(text: str):
    return io.BytesIO(text.encode("utf-8"))


def test_product_import_upserts_on_sku(http, base_url, admin_headers, unique_suffix):
    sku = f"UPSERT-{unique_suffix}"
    csv_a = (
        "Sku,Name,Category,PriceUsd,StockQuantity,MarginPercent\n"
        f"{sku},Widget v1,Gadgets,1.00,5,10\n"
    )
    csv_b = (
        "Sku,Name,Category,PriceUsd,StockQuantity,MarginPercent\n"
        f"{sku},Widget v2,Gadgets,2.00,7,15\n"
    )
    a = http.post(
        f"{base_url}/api/products/import",
        headers=admin_headers,
        files={"file": ("a.csv", _csv(csv_a), "text/csv")},
        timeout=30,
    )
    assert a.status_code == 200
    assert a.json()["inserted"] == 1

    b = http.post(
        f"{base_url}/api/products/import",
        headers=admin_headers,
        files={"file": ("b.csv", _csv(csv_b), "text/csv")},
        timeout=30,
    )
    assert b.status_code == 200
    body = b.json()
    assert body["updated"] >= 1
    assert body["inserted"] == 0


def test_product_import_rejects_more_than_1000_rows(http, base_url, admin_headers, unique_suffix):
    rows = [f"SKU-MAX-{unique_suffix}-{i},Widget,Gadgets,1.0,1,5" for i in range(1001)]
    csv = "Sku,Name,Category,PriceUsd,StockQuantity,MarginPercent\n" + "\n".join(rows) + "\n"
    response = http.post(
        f"{base_url}/api/products/import",
        headers=admin_headers,
        files={"file": ("big.csv", _csv(csv), "text/csv")},
        timeout=60,
    )
    assert response.status_code == 200
    body = response.json()
    assert body["inserted"] == 0
    assert body["updated"] == 0
    assert any("exceeds maximum" in e["message"] for e in body["errors"])


def test_session_import_rejects_more_than_2000_rows(http, base_url, admin_headers, unique_suffix):
    rows = []
    for i in range(2001):
        rows.append(f"vis-{unique_suffix}-{i},2024-01-01T00:00:00Z,/home,0,0,1,/home")
    csv = (
        "VisitorId,Timestamp,PagesViewed,CartAdditions,CartRemovals,DwellTimePerPage,ExitPage\n"
        + "\n".join(rows)
        + "\n"
    )
    response = http.post(
        f"{base_url}/api/sessions/import",
        headers=admin_headers,
        files={"file": ("big.csv", _csv(csv), "text/csv")},
        timeout=60,
    )
    assert response.status_code == 200
    body = response.json()
    assert body["inserted"] == 0
    assert any("exceeds maximum" in e["message"] for e in body["errors"])
