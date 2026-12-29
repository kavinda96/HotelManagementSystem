"""Run after npm run build with Python Playwright and Chromium."""
import os
from check_management import check_management, capture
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
<a class="orchid-skip" href="#keeper-main">Skip to content</a>
<header><nav id="mainnavbar"><div class="container-fluid">
<button class="navbar-toggler">Menu</button><a class="navbar-brand" href="/">Hotel Example</a>
<div data-orchid-shell="1" data-notifications='{"scope":"demo","items":[{"kind":"checkout","id":"checkout-1","count":1,"title":"Checkout confirmation","description":"#1 · Demo","url":"/Billing?id=1"}]}' data-route="/Calender/CalenderView"></div>
<div class="navbar-nav"><form method="post"><button>Logout</button></form></div>
</div></nav></header>
<nav class="sidebar-left"><div data-orchid-rail></div>
<div class="keeper-menu">
<details class="keeper-new"><summary>+ New reservation</summary>
<a href="/Reserve/Create">Quick booking</a></details>
<details open><summary>Workspace</summary>
<a data-page="/Calender/CalenderView" aria-current="page" href="/Calender/CalenderView">Calendar</a>
<a data-page="/Reserve/Index" data-filter="arrivals" href="/Reserve?arrivals=true">Arrivals</a>
<a data-page="/Reserve/Index" data-filter="departures" href="/Reserve?departures=true">Departures</a>
<a data-page="/Reserve/Index" data-filter="inHouse" href="/Reserve?inHouse=true">In house</a>
<a data-page="/Reserve/Holds" href="/Reserve/Holds">Holds</a>
<a data-page="/Reserve/Tentative" href="/Reserve/Tentative">Tentative</a>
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
    "conditions": [{"number": str(101+i), "state": "Inspected" if i else "Occupied"} for i in range(19)], "total": 19, "care": "/Reserve/Care"
}
overview = f"""
<div class="orchid-overview" hidden>
  <div class="orchid-week"><section id="planner" data-plan-view="overview">
    <header><h1>Room plan</h1><span data-plan-tools></span></header>
    <div class="cal-row"><input id="findRoom" type="search" aria-label="Room or guest"></div>
  </section></div>
  <aside data-desk="{markup_tools.escape(json.dumps(desk))}"></aside>
</div>
<div class="hotel-home">Classic home</div>
"""


def respond(route):
    url = route.request.url
    if url.startswith("https://example.test/?"):
        markup = html
        if url.endswith("?si"):
            labels = (assets.parents[1] / "Languages/si.json").read_text()
            markup = '<html lang="si"><meta charset="utf-8"><script type="application/json" id="keeper-si">' + labels + '</script>' + html
        cases = {
            "Index": '<form class="kg-tools"><select name="state"><option value="">All</option><option value="0">Booked</option></select></form>',
            "Create": '<div class="quick"><form><section class="op-panel"><h2>Dates</h2><input type="date" id="checkInDate" value="2026-12-18"><input type="date" id="checkOutDate" value="2026-12-20"></section><section class="op-panel"><h2>Rooms</h2><div id="availableRooms"><input type="checkbox" name="SelectedRoomIds"></div></section></form></div>',
            "Holds": '<article data-left="60" data-urgency="soon"></article>',
            "Tentative": '<article data-state="Held" data-urgent="true"></article>',
            "Care": '<div class="ops care"><div class="care-grid">' + ''.join(
                f'<article class="care-unit" data-state="{state}"><span class="care-state">{state}</span><form><button class="btn btn-outline-secondary">Reset</button></form></article>'
                for state in ("Dirty", "Clean", "Inspected")) + '</div></div>',
            "Builder": '<div class="ops"><div id="lines"></div></div>',
            "Blocks": '<progress class="keeper-pickup" hidden max="4" value="2"></progress>'
        }
        tabs = ("overview", "folio", "guest", "notes", "history", "invoice")
        cases.update({
            "Guests": '<div class="ops"><form><label>Guest<input name="term"></label></form><h2>Matches</h2><div class="row g-4"><section class="col-lg-6"><h2>Profile</h2><input type="checkbox" required></section></div></div>',
            "Day": '<form><input type="date"></form><div class="table-responsive"><table class="table"><tr><td>Overdue</td></tr></table></div>',
            "/Finance": '<section class="ops"><section class="op-panel"><h2>Daily operations</h2></section><section class="op-panel"><h2>Journal</h2><details><summary>Record</summary>USD</details></section></section>',
            "/Billing/Index": '<div class="folio" data-folio data-state="0" data-page="/Billing"><input type="hidden" name="__RequestVerificationToken" value="fixture"><nav class="fo-nav">' +
                ''.join(f'<a href="#{tab}">{tab}</a>' for tab in tabs) + '</nav><div class="fo-layout"><div class="fo-main">' +
                ''.join(f'<section data-panel id="{tab}"><h2>{tab}</h2></section>' for tab in tabs) +
                '</div><aside><div class="fo-total">USD 50</div></aside></div></div><div class="fo-drawer">Charges</div>'
        })
        cases["Agreements"] = '<nav class="op-tabs"><a href="/ThirdParty">Partner directory</a><a aria-current="page" href="/Reserve/Agreements">Trade agreements</a></nav>'
        cases["Mixed"] = "<h1>Mixed booking</h1>"
        for screen in ("Edit", "Amend", "Delete", "Details", "/Finalized/Index"):
            cases[screen] = f'<h1>{screen}</h1><section class="op-panel"><a href="/Reserve">Reservations</a></section>'
        for name, content in cases.items():
            if route.request.url.endswith("?case=" + name):
                markup = html.replace("/Calender/CalenderView", name if name.startswith("/") else "/Reserve/" + name, 1).replace(
                    "<main>Calendar", "<main><div data-reservation-tools></div>" + content)
        if "calendar-test" in url:
            stays = "".join(f'<a class="stay {kind}" href="#">{kind}</a>' for kind in
                            ("away", "held", "party", "down", "tentative", "booked", "inside"))
            markup = html.replace("<main>Calendar", '<main><section id="planner" data-plan-view="calendar">'
                '<span data-plan-tools></span><div class="cal-scroll">' + stays + '</div></section>')
        if "overview" in url:
            markup = html.replace("<main>Calendar", "<main>" + overview)
        if "restricted" in url:
            markup = html.split('<details class="keeper-new">')[0] + html.split("</details>", 1)[1]
        if "invalid" in url:
            markup = html.replace('href="/Reserve"', 'href="https://other.invalid/"')
        if "blocked" in url:
            markup = html.replace('href="/navigation.css"', 'href="/blocked.css"')
        route.fulfill(content_type="text/html", body=markup.replace("<main>", '<main id="keeper-main" tabindex="-1">'))
    elif url in ("https://example.test/navigation.css", "https://example.test/navigation.js"):
        route.fulfill(path=assets / url.split("/")[-1])
    else:
        route.abort()


with sync_playwright() as pw:
    browser = pw.chromium.launch(executable_path=os.getenv("CHROMIUM_PATH"))
    for width in (320, 1440):
        page = browser.new_page(viewport={"width":width, "height":800})
        page.route("**/*", respond)
        page.goto("https://example.test/?si")
        page.add_style_tag(path=assets.parent / "css/sinhala.css")
        page.add_style_tag(path=assets.parent / "css/front-desk.css")
        expect(page.locator(".orchid-book")).to_have_attribute("aria-label", "නව වෙන්කිරීම")
        page.locator(".desk-actions").click()
        expect(page.locator(".quick-desk a[href*=Create]")).to_have_count(1)
        expect(page.locator(".quick-desk a[href*=Billing]")).to_have_count(0)
        page.keyboard.press("Escape")
        page.get_by_role("button", name="දැනුම්දීම්", exact=True).click()
        page.get_by_role("searchbox", name="දැනුම්දීම් සොයන්න").fill("පිටත්වීම")
        expect(page.locator(".nc-row")).to_contain_text("පිටත්වීම තහවුරු කිරීම")
        expect(page.locator(".nc-row")).to_contain_text("#1 · Demo")
        page.keyboard.press("Escape")
        page.add_script_tag(path=assets.parent / "js/keeper-dialog.js")
        page.evaluate("() => { window.reviewBooking('Room', '2026-12-01', '2026-12-02'); }")
        expect(page.locator("#keeper-title")).to_have_text("වෙන්කිරීම තහවුරු කරන්නද?")
        expect(page.locator("#keeper-message")).to_contain_text("Room")
        assert page.evaluate("document.body.scrollWidth <= innerWidth")
        page.close()
    for width in (320, 390, 820, 1440):
        page = browser.new_page(viewport={"width": width, "height": 800}, color_scheme="light")
        page.route("**/*", respond)
        page.goto("https://example.test/?desk")
        toggle = page.get_by_role("button", name="Dark navigation theme")
        expect(toggle).to_have_attribute("aria-pressed", "false")
        page.keyboard.press("Tab")
        expect(page.locator(".orchid-skip")).to_be_focused()
        page.keyboard.press("Enter")
        expect(page.locator("main")).to_be_focused()
        toggle.press("Space")
        expect(page.locator("body")).to_have_attribute("data-orchid", "dark")
        expect(page.locator(".keeper-workspace main")).to_have_css("background-color", "rgb(36, 32, 54)")
        if width < 768:
            page.evaluate("""document.body.insertAdjacentHTML('beforeend',
                '<div id="sidebarOffcanvas"><nav class="sidebar-left"><div class="keeper-menu"></div></nav></div>')""")
            for _ in range(2):
                dark = toggle.get_attribute("aria-pressed") == "true"
                expect(page.locator("#sidebarOffcanvas .keeper-menu")).to_have_css("background-color",
                    "rgb(36, 32, 54)" if dark else "rgb(255, 255, 255)")
                toggle.click()
        page.reload()
        expect(toggle).to_have_attribute("aria-pressed", "true")
        expect(page.locator("#mainnavbar #myHolds")).to_have_count(0)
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
        bell = page.get_by_role("button", name="Notifications", exact=True)
        page.keyboard.press("Control+Shift+k")
        expect(page.get_by_role("searchbox",name="Filter navigation")).to_be_focused()
        page.keyboard.press("Escape")
        bell.click()
        notification_filter = page.get_by_role("searchbox",name="Filter notifications")
        notification_filter.fill("no-match-123")
        expect(page.locator(".nc-row")).to_have_count(0)
        notification_filter.fill("")
        expect(page.locator(".nc-row")).to_have_count(1)
        page.get_by_role("button",name="Dismiss",exact=True).click()
        expect(bell.locator("b")).to_have_count(0)
        page.get_by_role("button",name="Cleared · 1").click()
        page.get_by_role("button",name="Restore",exact=True).click()
        expect(bell.locator("b")).to_have_text("1")
        page.keyboard.press("Escape")
        expect(bell).to_be_focused()
        find = page.locator("#mainnavbar").get_by_role("button", name="All pages" if width < 768 else "Universal search")
        find.click()
        search = page.get_by_role("searchbox")
        expect(search).to_be_focused()
        assert search.evaluate("e => getComputedStyle(e, '::placeholder').color") == "rgb(199, 191, 220)"
        expect(page.locator("html")).to_have_css("overflow-y", "hidden")
        search.fill("arr")
        expect(page.locator("dialog a")).to_have_attribute("href", "https://example.test/Reserve?arrivals=true")
        search.fill("finance")
        expect(page.get_by_role("status")).to_have_text("No matching pages" if width < 768 else "No matches found")
        expect(page.get_by_text("Use classic menu")).to_have_count(0)
        page.keyboard.press("Escape")
        expect(find).to_be_visible()
        page.goto("https://example.test/?restricted")
        expect(find).to_be_visible()
        expect(book).to_have_count(0)
        for scenario in ("invalid", "blocked"):
            page.goto("https://example.test/?" + scenario)
            expect(find).to_have_count(0)
            expect(page.locator(".keeper-menu" if width >= 768 else ".navbar-toggler")).to_be_visible()
        page.goto("https://example.test/?calendar-test")
        page.add_style_tag(path=assets.parent / "css/calender.css")
        for _ in range(2):
            dark = toggle.get_attribute("aria-pressed") == "true"
            expect(page.locator("#planner")).to_have_css("background-color",
                "rgb(36, 32, 54)" if dark else "rgb(255, 255, 255)")
            capture(page, "Calendar", width, dark)
            if dark:
                expect(page.locator("#planner")).to_have_css("color-scheme", "dark")
            for color in page.locator(".stay").evaluate_all("els => els.map(e => getComputedStyle(e).backgroundColor)"):
                assert color.startswith("rgb(") and (int(color[4:].split(",")[0]) < 128) == dark, color
            toggle.click()
        page.goto("https://example.test/?overview")
        expect(page.locator(".orchid-overview")).to_be_visible()
        for _ in range(2):
            dark = toggle.get_attribute("aria-pressed") == "true"
            for surface in ("#planner", ".op-card"):
                expect(page.locator(surface).first).to_have_css("background-color",
                    "rgb(36, 32, 54)" if dark else "rgb(255, 255, 255)")
            capture(page, "Dashboard", width, dark)
            expect(page.locator(".hotel-home")).to_be_hidden()
            toggle.click()
        expect(page.locator(".op-guest")).to_contain_text("Guest <example>")
        tiles = page.locator(".op-tiles button")
        expect(tiles).to_have_count(10)
        page.locator(".op-card .kp-pages button").last.click()
        expect(tiles).to_have_count(9)
        expect(tiles.last).to_contain_text("119")
        page.locator(".op-filters").get_by_text("Occupied").click()
        expect(tiles).to_have_count(1)
        expect(page.locator(".op-occupancy strong")).to_have_text("5.3%")
        expect(page.locator(".op-occupancy small")).to_have_text("1 of 19 active rooms occupied")
        tiles.first.click()
        expect(page.locator("#findRoom")).to_have_value("101")
        tiles.first.click()
        expect(page.locator("#findRoom")).to_have_value("")
        page.locator(".op-filters button").first.click()
        expect(tiles).to_have_count(10)
        page.get_by_role("button", name="Departures 0").click()
        expect(page.locator(".op-card").first).to_contain_text("No reservations")
        page.get_by_role("button", name="Compact").click()
        expect(page.locator("#planner")).not_to_have_class("op-compact")
        assert page.evaluate("document.body.scrollWidth <= innerWidth")
        find.click()
        expect(page.get_by_text("Use classic menu")).to_have_count(0)
        page.keyboard.press("Escape")
        expect(page.locator(".hotel-home")).to_be_hidden()
        expect(page.locator(".orchid-overview")).to_be_visible()
        def visit(name):
            page.goto("https://example.test/?case=" + name)
            expect(page.locator("main.orchid-reservations")).to_be_visible()
        for screen in ("Index", "Create", "Builder", "Mixed", "Blocks", "Holds", "Tentative",
                       "Care", "Agreements", "Edit", "Amend", "Delete", "Details", "/Finalized/Index"):
            visit(screen)
            for _ in range(2):
                dark = toggle.get_attribute("aria-pressed") == "true"
                expect(page.locator("body")).to_have_css("background-color",
                    "rgb(23, 20, 36)" if dark else "rgb(246, 245, 250)")
                assert page.evaluate("document.body.scrollWidth <= innerWidth"), (screen, width, dark)
                capture(page, screen, width, dark)
                toggle.click()
                expect(toggle).to_have_attribute("aria-pressed", "false" if dark else "true")
        visit("Agreements")
        expect(page.locator(".rs-views")).to_have_count(0)
        expect(page.locator(".op-tabs a")).to_have_text(["Partner directory", "Trade agreements"])
        for booking in ("Create", "Builder", "Mixed", "Blocks"):
            visit(booking)
            expect(page.locator(".rs-views a")).to_have_text("Quick booking")
        visit("Index")
        expect(page.locator(".rs-views a")).to_have_text(["All stays", "Arrivals", "Departures", "In house", "Holds", "Tentative"])
        page.locator(".kg-tools").evaluate("form => form.onsubmit = e => { e.preventDefault(); form.dataset.sent = form.elements.state.value }")
        page.locator(".rs-status button").last.click()
        expect(page.locator(".kg-tools")).to_have_attribute("data-sent", "0")
        visit("Create")
        expect(page.locator(".rs-summary")).to_contain_text("2 nights")
        page.locator("#checkOutDate").fill("2026-12-19")
        page.add_style_tag(content=".text-muted{color:#6c757d!important} fieldset{background:#f8f9fa}")
        page.locator("#availableRooms").evaluate("""node => node.innerHTML =
          '<fieldset data-room-group><legend>Double</legend><strong>USD 50</strong><p class="text-muted">1 available</p><label class="border"><input type="checkbox" name="SelectedRoomIds">101</label></fieldset>'""")
        if toggle.get_attribute("aria-pressed") == "false":
            toggle.click()
        card = page.locator("[data-room-group]")
        expect(card).to_have_css("background-color", "rgb(23, 20, 36)")
        expect(card.locator("legend")).to_have_css("color", "rgb(250, 247, 255)")
        expect(card.locator(".text-muted")).to_have_css("color", "rgb(199, 191, 220)")
        page.locator("[name=SelectedRoomIds]").check()
        expect(card.locator("label")).to_have_css("background-color", "rgb(66, 48, 95)")
        toggle.click()
        expect(card).to_have_css("background-color", "rgb(246, 245, 250)")
        expect(page.locator(".rs-summary")).to_have_text("1 night · 1 selected")
        page.locator(".rs-path button").last.click()
        expect(page.locator("h2").last).to_be_focused()
        visit("Builder")
        page.add_style_tag(content=".ops #lines fieldset{background:#f7fafc}")
        page.locator("#lines").evaluate("""node => node.innerHTML =
          '<fieldset class="border"><legend>Room 1</legend></fieldset>'""")
        if toggle.get_attribute("aria-pressed") == "false":
            toggle.click()
        expect(page.locator("#lines fieldset")).to_have_css("background-color", "rgb(23, 20, 36)")
        expect(page.locator("#lines legend")).to_have_css("color", "rgb(250, 247, 255)")
        operations = (assets.parent / "css/operations.css").read_text(encoding="utf-8-sig")
        page.add_style_tag(content=operations)
        page.locator(".ops").evaluate("""node => node.insertAdjacentHTML('beforeend',
            '<article class="border rounded">Suggested rooms</article><p class="op-hint">Choose a plan</p>')""")
        expect(page.locator("article.border")).to_have_css("background-color", "rgb(36, 32, 54)")
        expect(page.locator(".op-hint")).to_have_css("background-color", "rgb(23, 20, 36)")
        visit("Care")
        page.add_style_tag(content=operations)
        expect(page.locator(".rs-views")).to_have_count(0)
        for state, color in zip(("Dirty", "Clean", "Inspected"), ("64, 42, 41", "34, 46, 73", "23, 62, 61")):
            unit = page.locator(f'.care-unit[data-state="{state}"]')
            expect(unit).to_have_css("background-color", f"rgb({color})")
            expect(unit.locator("button")).to_have_css("background-color", "rgb(36, 32, 54)")
        toggle.click()
        expect(page.locator(".care-unit").first).to_have_css("background-color", "rgb(255, 240, 219)")
        for name in ("Holds", "Tentative"):
            visit(name)
            current = page.locator(".rs-views [aria-current]")
            expect(current).to_have_text(name)
            expect(current).to_be_in_viewport(ratio=0.99)
            expect(page.locator(".rs-deadlines")).to_contain_text("1 expiring")
            page.locator("article").evaluate("a => { a.dataset.urgency='expired'; a.dataset.state='Expired' }")
            expect(page.locator(".rs-deadlines")).to_contain_text("0 active")
        visit("Holds")
        page.locator("article").evaluate("""el => {el.dataset.left='0'; el.innerHTML='<span data-timer></span>'}""")
        page.add_script_tag(path=assets.parent / "js/my-holds.js")
        expect(page.locator("[data-timer]")).to_have_text("Expired")
        visit("Blocks")
        expect(page.locator(".keeper-pickup")).to_be_visible()
        for case in ("Guests", "Day", "/Finance", "/Billing/Index"):
            visit(case)
            page.add_style_tag(content=operations)
            if case == "/Billing/Index":
                page.add_style_tag(path=assets.parent / "css/folio.css")
                page.locator("#notes").evaluate("el=>el.innerHTML='<div id=notesList></div>'")
                page.locator("#invoice").evaluate("el=>el.innerHTML='<div class=fo-paper><p>Invoice</p></div>'")
                page.locator(".folio").evaluate("""el => {
                    for (const name of ['Check in','Check out']) {
                        el.insertAdjacentHTML('afterbegin', '<form method="post" data-confirm="'+name+'?"><button class="btn btn-primary" disabled data-await-confirm>'+name+'</button></form>')
                    }
                }""")
                page.add_style_tag(path=assets.parent / "css/keeper-dialog.css")
                page.add_script_tag(path=assets.parent / "js/keeper-dialog.js")
                page.add_script_tag(path=assets.parent / "js/folio.js")
                surface = page.locator(".fo-nav")
            else:
                surface = page.locator({"Guests": ".col-lg-6", "Day": ".table-responsive", "/Finance": ".op-panel"}[case]).first
            for dark in (False, True):
                if toggle.get_attribute("aria-pressed") != str(dark).lower():
                    toggle.click()
                color = "rgb(36, 32, 54)" if dark else "rgb(255, 255, 255)"
                expect(surface).to_have_css("background-color", color)
                if case == "/Billing/Index":
                    dialog = page.locator("dialog.keeper-dialog[aria-labelledby=keeper-title]")
                    for action in ("Check in", "Check out"):
                        page.get_by_role("button", name=action, exact=True).click()
                        expect(dialog).to_be_visible()
                        expect(dialog).to_have_css("background-color", color)
                        expect(dialog.locator("p")).to_have_text(action + "?")
                        dialog.get_by_role("button", name="Cancel").click()
                        expect(dialog).to_be_hidden()
                    for tab in ("overview", "folio", "guest", "notes", "history", "invoice"):
                        page.locator(f'.fo-nav a[href="#{tab}"]').click()
                        expect(page.locator("#" + tab)).to_be_visible()
                        expect(page.locator("#" + tab)).to_have_css("background-color", color)
                    expect(page.locator(".fo-drawer")).to_have_css("background-color", color)
                    expect(page.locator(".fo-paper p")).to_have_css("color", "rgb(199, 191, 220)" if dark else "rgb(101, 92, 120)")
                if case in ("Guests", "/Finance"):
                    page.locator(".stay-index button").last.click()
                    expect(page.locator("main h2").last).to_be_focused()
                capture(page, case, width, dark)
                assert page.evaluate("document.body.scrollWidth <= innerWidth"), (case, width, dark)
        def restricted_finance(route):
            markup = html.replace("/Calender/CalenderView", "/Finance", 1).replace(
                "<main>Calendar", '<main><div data-reservation-tools></div><section class="ops"><h2>Daily operations</h2></section>')
            route.fulfill(content_type="text/html", body=markup)
        page.route("**/*limited", restricted_finance)
        page.goto("https://example.test/?limited")
        expect(page.locator('main[data-stay="finance"]')).to_be_visible()
        expect(page.locator(".stay-index,main form,main button")).to_have_count(0)
        check_management(page, html, assets, width)
        page.close()
        print(width, "passed")
    browser.close()
