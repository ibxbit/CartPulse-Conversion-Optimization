"""Funnel page-to-stage mapping — exercised by importing scripted sessions."""

import io
from datetime import datetime, timezone


def _import(http, base_url, admin_headers, csv: str):
    files = {"file": ("sessions.csv", io.BytesIO(csv.encode("utf-8")), "text/csv")}
    return http.post(
        f"{base_url}/api/sessions/import",
        headers=admin_headers,
        files=files,
        timeout=30,
    )


def _stage_for(http, base_url, admin_headers, visitor_id: str, pages_pipe: str, exit_page: str, cart_adds: int = 0):
    ts = datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")
    csv = (
        "VisitorId,Timestamp,PagesViewed,CartAdditions,CartRemovals,DwellTimePerPage,ExitPage\n"
        f"{visitor_id},{ts},{pages_pipe},{cart_adds},0,{ '|'.join(['1'] * len(pages_pipe.split('|')))},{exit_page}\n"
    )
    response = _import(http, base_url, admin_headers, csv)
    assert response.status_code == 200, response.text

    listing = http.get(
        f"{base_url}/api/sessions?visitorId={visitor_id}",
        headers=admin_headers,
        timeout=30,
    )
    assert listing.status_code == 200
    items = listing.json()
    assert len(items) >= 1
    return items[0]["deepestStageReached"]


def test_funnel_browse(http, base_url, admin_headers, unique_suffix):
    stage = _stage_for(http, base_url, admin_headers, f"funnel-browse-{unique_suffix}", "/home", "/home")
    assert stage == "Browse"


def test_funnel_product_view(http, base_url, admin_headers, unique_suffix):
    stage = _stage_for(http, base_url, admin_headers, f"funnel-pdp-{unique_suffix}", "/home|/product/sku123", "/product/sku123")
    assert stage == "ProductView"


def test_funnel_add_to_cart(http, base_url, admin_headers, unique_suffix):
    stage = _stage_for(http, base_url, admin_headers, f"funnel-cart-{unique_suffix}", "/home|/cart", "/cart", cart_adds=1)
    assert stage == "AddToCart"


def test_funnel_checkout(http, base_url, admin_headers, unique_suffix):
    stage = _stage_for(http, base_url, admin_headers, f"funnel-co-{unique_suffix}", "/home|/cart|/checkout", "/checkout")
    assert stage == "Checkout"


def test_funnel_complete(http, base_url, admin_headers, unique_suffix):
    stage = _stage_for(
        http, base_url, admin_headers,
        f"funnel-done-{unique_suffix}",
        "/home|/cart|/checkout|/confirmation",
        "/confirmation",
    )
    assert stage == "CheckoutComplete"
