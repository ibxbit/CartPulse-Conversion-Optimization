"""Per-session rate limit: 120 requests/minute → 121st gets 429."""


def test_rate_limit_returns_429_after_cap(http, base_url, fresh_admin_token):
    # Use a brand-new JWT (jti) so the limiter starts at zero for this test.
    headers = {"Authorization": f"Bearer {fresh_admin_token}"}
    last_status = None
    for i in range(125):
        response = http.get(f"{base_url}/api/menu", headers=headers, timeout=30)
        last_status = response.status_code
        if last_status == 429:
            assert int(response.headers.get("Retry-After", "0")) >= 1
            assert response.json()["error"] == "rate_limit_exceeded"
            assert response.json()["limit"] == 120
            return
    raise AssertionError(f"Did not hit 429 within 125 requests; last status was {last_status}")
