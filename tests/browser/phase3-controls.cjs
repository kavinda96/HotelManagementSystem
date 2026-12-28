const { chromium } = require('playwright');
const assert = require('node:assert/strict');

(async () => {
    const browser = await chromium.launch(process.env.CHROMIUM_PATH ? { executablePath: process.env.CHROMIUM_PATH } : {});
    try {
        const page = await browser.newPage({viewport:{width:320,height:760}});
        const base = 'RazorPagesMovie/wwwroot/';
        const errors = [];
        page.on('pageerror', e => errors.push(e.message));
        await page.setContent('<div class="quick"><form data-create-reservation><nav class="booking-steps" hidden></nav>' +
            '<section class="op-panel"><input id="checkInDate" type="date" required><input type="date" id="checkOutDate"></section>' +
            '<section class="op-panel"><input type="checkbox" name="SelectedRoomIds" value="4"><output id="stayQuote"></output></section>' +
            '<section class="op-panel"><div id="saleResult"></div></section><section class="op-panel"></section><div class="op-buttons"></div></form></div>');
        await page.addStyleTag({path:base+'css/operations.css'});
        await page.addScriptTag({path:base+'js/quick-steps.js'});
        await page.locator('.booking-next').first().click();
        assert.equal(await page.evaluate(()=>document.activeElement.id),'checkInDate');
        await page.fill('#checkInDate','2027-01-01');
        await page.fill('#checkOutDate','2027-01-03');
        await page.locator('.booking-next').first().click();
        assert.match(await page.innerText('[aria-current=step]'), /Rooms/);
        await page.check('[name=SelectedRoomIds]');
        await page.evaluate(()=>document.querySelector('#stayQuote').textContent='Estimated USD 50');
        assert.match(await page.innerText('.booking-summary'), /Estimated USD 50/);
        await page.evaluate(()=>document.querySelector('#saleResult').innerHTML='Agreed USD 45<details>More</details>');
        assert.match(await page.innerText('.booking-summary b'), /^Agreed USD 45$/);
        assert.equal(await page.evaluate(()=>new FormData(document.forms[0]).get('SelectedRoomIds')),'4');

        await page.setContent('<section id="planner" data-plan-view="calendar"><form id="dates"><input type="date" name="startDate" value="2027-01-01"><input type="date" name="endDate" value="2027-01-07"></form>' +
            '<input id="findRoom"><select id="category"><option></option></select><div class="night-summary"></div><table><tbody><tr data-unit="003"><td data-open-night="yes">' +
            '<a href="https://example.test/Billing?id=1" data-guest="Example" data-room="003" data-ref="1">Guest</a></td></tr></tbody></table>' +
            '<p id="noRooms"></p><button id="expand"></button><dialog><button>Close</button><span class="kg-lead"></span><div class="kg-rooms"></div><a id="openStay"></a><a id="inspectStay" href="https://example.test/Reserve/Details"></a></dialog></section>');
        await page.addStyleTag({path:base+'css/calender.css'});
        await page.addScriptTag({path:base+'js/calendar.js'});
        await page.fill('#findRoom','004');
        assert.match(await page.innerText('.night-summary'), /0 open/);
        await page.fill('#findRoom','003');
        assert.match(await page.innerText('.night-summary'), /1 open/);
        await page.hover('a[data-ref]');
        assert.match(await page.innerText('.plan-preview'), /Example/);
        await page.click('a[data-ref]');
        assert.equal(await page.isVisible('dialog'),true);
        assert.match(await page.getAttribute('#inspectStay','href'), /Details\?id=1/);
        assert.deepEqual(errors,[]);
        console.log('Booking steps and calendar controls passed');
    } finally { await browser.close(); }
})().catch(error=>{console.error(error);process.exitCode=1;});
