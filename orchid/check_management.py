"""Synthetic pages for check_shell.py. All network calls are intercepted."""
import os
from pathlib import Path
from playwright.sync_api import expect


def capture(page, name, width, dark):
    folder = os.getenv("ORCHID_FIXTURE_SHOTS")
    if folder:
        label = name.strip("/").replace("/", "-")
        mode = "dark" if dark else "light"
        page.screenshot(path=Path(folder) / str(width) / f"{label}-{mode}.png",
                        full_page=True, animations="disabled")


availability = """
<section class="av" id="inventorySearch" data-today="2026-12-19" data-url="/results">
<form id="avSearch" class="av-panel"><div class="av-fields">
<input id="checkInDate" type="date" value="2026-12-19">
<input id="checkOutDate" type="date" value="2026-12-20">
<select id="avCurrency"><option>USD</option></select><button class="av-action">Find</button>
</div><output id="avNights"></output></form>
<p id="avStatus"></p><div id="avTools" hidden><h2 id="avCount"></h2>
<button id="avCompact">Compact</button><input id="avFind"><select id="avTypes"></select>
<select id="avSort"><option value="0">Default</option></select>
<button id="avReset">Clear</button><p id="avMatches"></p></div><div id="availableRooms"></div></section>"""
results = """<div data-av-results><div class="av-grid">
<article data-room="1" data-label="Suite" data-type="1"><h3>Suite</h3><div class="av-price"><span data-money="USD">USD 90</span></div></article>
<article data-linked="2" data-label="Villa"><h3>Villa</h3><div class="av-price"><span data-money="USD">USD 120</span></div></article>
</div></div>"""
directory = """<section class="ops op-directory"><div class="op-buttons" data-search hidden>
<input type="search"><output role="status"></output></div><div class="table-responsive">
<table class="table"><thead><tr><th>Name</th><th>Actions</th></tr></thead>
<tbody><tr><td>Sample</td><td><a href="/Edit">Edit</a></td></tr></tbody></table></div></section>"""
menu = directory.split('<div class="table-responsive">')[0] + """
<div class="table-responsive menu-items"><table class="table"><thead><tr>
<th>Menu item</th><th class="menu-price">LKR</th><th class="menu-price">USD</th><th>Availability</th><th>Actions</th>
</tr></thead><tbody><tr><td class="menu-name"><strong>Passion fruit and fresh mint</strong>
<small>Beverage · #1023</small><div>House-made cordial, fresh lime and sparkling water</div></td>
<td class="menu-price">12,500.00</td><td class="menu-price">41.25</td>
<td class="menu-status"><span class="op-state" data-available="Yes">Available</span></td>
<td class="menu-actions"><a href="/Edit">Edit</a> <a href="/Details">Details</a> <a href="/Delete">Delete</a></td>
</tr></tbody></table></div></section>"""
panel = """<div class="ops"><nav class="ac-tabs"><a aria-current="page">Overview</a><a>Maintenance blocks</a></nav>
<div class="card"><h2>Availability</h2><input class="form-control"></div><h2>Maintenance</h2></div>"""
record = """<h1>Edit</h1><h4>Food</h4><div class="row"><div class="col-md-4">
<form method="post"><input class="form-control" required></form></div></div>"""


def check_management(page, html, assets, width):
    web = assets.parent
    cases = {"/Availability/Index": availability}
    for name in ("Catalogue", "Inventory", "RatePlans", "TypeRates", "Occasions", "PropertySettings",
                 "Accommodation/Units", "Accommodation/Types", "Accommodation/Occupancy",
                 "Accommodation/Facilities", "Accommodation/Create", "Accommodation/Edit"):
        cases["/" + name] = panel
    for name in ("FoodData", "BeverageData", "ThirdParty"):
        cases["/" + name + "/Index"] = directory if name == "ThirdParty" else menu
        for action in ("Create", "Edit", "Delete", "Details"):
            cases["/" + name + "/" + action] = record.replace("Edit", action)

    def serve(route):
        key = route.request.url.split("/demo", 1)[1]
        markup = html.replace("/Calender/CalenderView", key, 1).replace(
            "<main>Calendar", "<main><div data-reservation-tools></div>" + cases[key])
        route.fulfill(content_type="text/html", body=markup)

    page.route("**/demo/**", serve)
    page.route("**/results?*", lambda r: r.fulfill(content_type="text/html", body=results))
    toggle = page.get_by_role("button", name="Dark navigation theme")
    for key, content in cases.items():
        page.goto("https://example.test/demo" + key)
        expect(page.locator("main[data-stay]")).to_be_visible()
        page.add_style_tag(path=web / "css/operations.css")
        if content == availability:
            page.add_style_tag(path=web / "css/availability.css")
            page.add_script_tag(path=web / "js/availability.js")
            expect(page.locator("#avCount")).to_contain_text("1 linked offer")
            surface = page.locator("article[data-linked]")
        elif content in (directory, menu):
            page.add_script_tag(path=web / "js/operations-list.js")
            surface = page.locator("tbody tr") if content == menu and width <= 820 else page.locator(".table-responsive")
        elif content == panel:
            surface = page.locator(".card")
        else:
            surface = page.locator("main > .row")
            expect(page.locator(".mg-back")).to_have_count(0)
            page.locator("main input").fill("Draft")
        for dark in (False, True):
            if toggle.get_attribute("aria-pressed") != str(dark).lower():
                toggle.click()
            expect(surface).to_have_css("background-color", "rgb(36, 32, 54)" if dark else "rgb(255, 255, 255)")
            capture(page, key, width, dark)
            if content == availability:
                page.locator("#avTypes").select_option("linked")
                expect(page.locator("article[data-room]")).to_be_hidden()
                page.locator("#avReset").click()
                expect(page.locator("article[data-room]")).to_be_visible()
                page.locator("#avCompact").click()
            elif content in (directory, menu):
                if content == menu:
                    if width == 1440:
                        assert page.locator(".menu-items tbody tr").bounding_box()["height"] <= 52
                    expect(page.locator(".menu-actions a")).to_have_text(["Edit", "Details", "Delete"])
                    assert page.locator(".menu-items").evaluate("el => el.scrollWidth <= el.clientWidth + 1"), (width, dark)
                    page.locator("[data-search] input").fill("1023")
                    expect(page.locator("tbody tr")).to_be_visible()
                page.locator("[data-search] input").fill("absent")
                expect(page.locator("tbody tr")).to_be_hidden()
                page.locator("[data-search] input").fill("")
                expect(page.locator("tbody tr")).to_be_visible()
            elif content != panel:
                expect(page.locator("main input")).to_have_value("Draft")
            if key == "/Inventory":
                expect(page.locator(".stay-index")).to_have_count(0)
                expect(page.locator(".ac-tabs")).to_be_visible()
            if key == "/PropertySettings":
                page.locator(".stay-index button").last.click()
                expect(page.locator("main h2").last).to_be_focused()
            assert page.evaluate("document.body.scrollWidth <= innerWidth"), (width, key, dark)

    for account in ("staff", "register"):
        body = '<table class="table"><tr><td>Staff</td><td><button class="btn btn-outline-danger">Delete</button></td></tr></table>' if account == "staff" else '<form id="registerForm"><input class="form-control"></form>'
        page.route("**/account-" + account, lambda r: r.fulfill(content_type="text/html",
                   body='<nav class="keeper-menu"><a aria-current="page" href="#">Staff</a></nav><main><button hidden data-account-theme-toggle>Dark theme</button>' + body + '</main>'))
        page.goto("https://example.test/account-" + account)
        page.add_style_tag(path=web / "css/account-theme.css")
        page.add_script_tag(path=web / "js/account-theme.js")
        page.evaluate("document.dispatchEvent(new Event('DOMContentLoaded'))")
        for _ in range(2):
            page.locator("[data-account-theme-toggle]").click()
            dark = page.locator("html").get_attribute("data-account-theme") == "dark"
            expect(page.locator("main")).to_have_css("background-color", "rgb(36, 32, 54)" if dark else "rgb(255, 255, 255)")
            expect(page.locator(".keeper-menu a")).to_have_css("background-color", "rgb(103, 54, 176)")
            expect(page.locator(".table button, #registerForm input")).to_have_css("min-height", "44px")
            capture(page, account, width, dark)
