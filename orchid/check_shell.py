"""Run after npm run build with Python Playwright and Chromium."""
import os
from pathlib import Path
from playwright.sync_api import sync_playwright, expect

assets = Path(__file__).resolve().parent.parent / "RazorPagesMovie/wwwroot/orchid"
html = """
<link rel="stylesheet" href="/navigation.css">
<nav id="mainnavbar"><div data-orchid-theme></div><a id="myHolds" href="/holds">My holds</a></nav>
<div class="keeper-menu"><details open><summary>Workspace</summary>
<a aria-current="page" href="/Calender/CalenderView">Calendar</a>
<a href="/Reserve?arrivals=true">Arrivals</a></details></div>
<div data-orchid-navigation></div><script type="module" src="/navigation.js"></script>
"""


def respond(route):
    url = route.request.url
    if url == "https://example.test/":
        route.fulfill(content_type="text/html", body=html)
    elif url in ("https://example.test/navigation.css", "https://example.test/navigation.js"):
        route.fulfill(path=assets / url.split("/")[-1])
    else:
        route.abort()


with sync_playwright() as pw:
    browser = pw.chromium.launch(executable_path=os.getenv("CHROMIUM_PATH"))
    for width in (390, 1440):
        page = browser.new_page(viewport={"width": width, "height": 800}, color_scheme="light")
        page.route("**/*", respond)
        page.goto("https://example.test/")
        toggle = page.get_by_role("button", name="Dark navigation theme")
        expect(toggle).to_have_attribute("aria-pressed", "false")
        toggle.press("Space")
        expect(page.locator("body")).to_have_attribute("data-orchid", "dark")
        page.reload()
        expect(toggle).to_have_attribute("aria-pressed", "true")
        expect(page.locator("#myHolds")).to_have_attribute("href", "/holds")
        search = page.get_by_role("searchbox")
        search.fill("arr")
        expect(page.locator(".orchid-menu a")).to_have_attribute(
            "href", "https://example.test/Reserve?arrivals=true")
        search.fill("finance")
        expect(page.get_by_role("status")).to_have_text("No matching pages")
        page.get_by_text("Use classic menu").click()
        expect(page.locator(".keeper-menu")).to_be_visible()
        expect(page.locator(".orchid-menu")).to_be_hidden()
        page.close()
        print(width, "passed")
    browser.close()
