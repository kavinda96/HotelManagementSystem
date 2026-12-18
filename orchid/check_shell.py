"""Run after npm run build with Python Playwright and Chromium."""
import os
import html as markup_tools
import json
from pathlib import Path
from playwright.sync_api import sync_playwright, expect

assets = Path(__file__).resolve().parent.parent / "RazorPagesMovie/wwwroot/orchid"
html = """
<link rel="stylesheet" href="/navigation.css">
<style>
* { box-sizing:border-box } body { margin:0 }
.container-fluid {display:flex; align-items:center; justify-content:space-between}
.sidebar-left { position:fixed; top:120px }
@media(max-width:767px){.sidebar-left{display:none}}
@media(min-width:768px){.navbar-toggler{display:none}}
</style>
<header><nav id="mainnavbar"><div class="container-fluid">
<button class="navbar-toggler">Menu</button><a class="navbar-brand" href="/">Hotel Example</a>
<div data-orchid-shell="1" data-route="/Calender/CalenderView"></div>
<a id="myHolds" href="/holds">My holds</a><form method="post"><button>Logout</button></form>
</div></nav></header>
<nav class="sidebar-left"><div data-orchid-rail></div>
<div class="keeper-menu">
<details class="keeper-new"><summary>+ New reservation</summary>
<a href="/Reserve/Create">Quick booking</a></details>
<details open><summary>Workspace</summary>
<a data-page="/Calender/CalenderView" aria-current="page" href="/Calender/CalenderView">Calendar</a>
<a data-page="/Reserve/Index" data-filter="arrivals" href="/Reserve?arrivals=true">Arrivals</a>
<a data-page="/Reserve/Index" href="/Reserve">All Reservations</a>
</details></div></nav>
<div class="keeper-workspace"><main>Calendar</main></div>
<script type="module" src="/navigation.js"></script>
"""


desk = {
    "date": "Fri, 18 Dec 2026",
    "queues": [
        {"label": "Arrivals", "count": 1, "url": "/Reserve?arrivals=true",
         "stays": [{"guest": "Guest <example>", "rooms": "101", "url": "/Billing?id=1"}]},
        {"label": "Departures", "count": 0, "url": "/Reserve?departures=true", "stays": []},
        {"label": "In house", "count": 0, "url": "/Reserve?inHouse=true", "stays": []}
    ],
    "conditions": [{"number": "101", "state": "Inspected"}], "total": 1, "care": "/Reserve/Care"
}
overview = f"""
<div class="orchid-overview" hidden>
  <div class="orchid-week"><section id="planner" data-plan-view="overview">
    <header><h1>Room plan</h1><span data-plan-tools></span></header>
  </section></div>
  <aside data-desk="{markup_tools.escape(json.dumps(desk))}"></aside>
</div>
<div class="hotel-home">Classic home</div>
"""


def respond(route):
    url = route.request.url
    if url.startswith("https://example.test/?"):
        markup = html
        if "overview" in url:
            markup = html.replace("<main>Calendar", "<main>" + overview)
        if "restricted" in url:
            markup = html.split('<details class="keeper-new">')[0] + html.split("</details>", 1)[1]
        if "invalid" in url:
            markup = html.replace('href="/Reserve"', 'href="https://other.invalid/"')
        if "blocked" in url:
            markup = html.replace('href="/navigation.css"', 'href="/blocked.css"')
        route.fulfill(content_type="text/html", body=markup)
    elif url in ("https://example.test/navigation.css", "https://example.test/navigation.js"):
        route.fulfill(path=assets / url.split("/")[-1])
    else:
        route.abort()


with sync_playwright() as pw:
    browser = pw.chromium.launch(executable_path=os.getenv("CHROMIUM_PATH"))
    for width in (320, 390, 820, 1440):
        page = browser.new_page(viewport={"width": width, "height": 800}, color_scheme="light")
        page.route("**/*", respond)
        page.goto("https://example.test/?desk")
        toggle = page.get_by_role("button", name="Dark navigation theme")
        expect(toggle).to_have_attribute("aria-pressed", "false")
        toggle.press("Space")
        expect(page.locator("body")).to_have_attribute("data-orchid", "dark")
        page.reload()
        expect(toggle).to_have_attribute("aria-pressed", "true")
        expect(page.locator("#myHolds")).to_have_attribute("href", "/holds")
        expect(page.locator("form")).to_have_attribute("method", "post")
        assert page.evaluate("document.body.scrollWidth <= innerWidth")
        if width >= 768:
            expect(page.locator(".orchid-rail a[aria-current]")).to_have_text("Calendar")
            expect(page.locator(".orchid-rail a").last).to_have_attribute("href", "https://example.test/Reserve")
            assert page.locator(".keeper-workspace").bounding_box()["x"] == 104
        book = page.get_by_role("button", name="New reservation")
        book.click()
        expect(page.locator("dialog a")).to_have_attribute("href", "https://example.test/Reserve/Create")
        page.keyboard.press("Escape")
        expect(book).to_be_focused()
        find = page.get_by_role("button", name="Find a page")
        find.click()
        search = page.get_by_role("searchbox")
        expect(search).to_be_focused()
        search.fill("arr")
        expect(page.locator("dialog a")).to_have_attribute("href", "https://example.test/Reserve?arrivals=true")
        search.fill("finance")
        expect(page.get_by_role("status")).to_have_text("No matching pages")
        page.get_by_text("Use classic menu").click()
        expect(page.locator(".orchid-rail")).to_have_count(0)
        expect(page.locator(".keeper-menu" if width >= 768 else ".navbar-toggler")).to_be_visible()
        page.goto("https://example.test/?restricted")
        expect(find).to_be_visible()
        expect(book).to_have_count(0)
        for scenario in ("invalid", "blocked"):
            page.goto("https://example.test/?" + scenario)
            expect(find).to_have_count(0)
            expect(page.locator(".keeper-menu" if width >= 768 else ".navbar-toggler")).to_be_visible()
        page.goto("https://example.test/?overview")
        expect(page.locator(".orchid-overview")).to_be_visible()
        expect(page.locator(".hotel-home")).to_be_hidden()
        expect(page.locator(".op-guest")).to_contain_text("Guest <example>")
        expect(page.locator(".op-tiles")).to_contain_text("Inspected")
        page.get_by_role("button", name="Departures 0").click()
        expect(page.locator(".op-card").first).to_contain_text("No reservations")
        page.get_by_role("button", name="Compact").click()
        expect(page.locator("#planner")).not_to_have_class("op-compact")
        assert page.evaluate("document.body.scrollWidth <= innerWidth")
        find.click()
        page.get_by_text("Use classic menu").click()
        expect(page.locator(".hotel-home")).to_be_visible()
        expect(page.locator(".orchid-overview")).to_be_hidden()
        page.close()
        print(width, "passed")
    browser.close()
