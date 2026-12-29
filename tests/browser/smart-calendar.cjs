const {chromium}=require('playwright');
const assert=require('node:assert/strict');
(async()=>{
    const browser=await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
    try {
        const page=await browser.newPage();
        const errors=[];
        page.on('pageerror',error=>errors.push(error.message));
        let version=8;
        await page.route('https://example.test/plan',route=>route.fulfill({contentType:'text/html',body:`
          <section id="planner" data-plan-view="calendar" data-watch="yes">
          <form id="dates"><input type="date" name="startDate" value="2027-01-01"><input type="date" name="endDate" value="2027-01-07"></form>
          <input id="findRoom"><select id="category"><option></option></select><table><tbody>
          <tr data-room-id="3" data-unit="003"><td><a class="stay" draggable="true" href="/Billing?id=1"
          data-version="${version}" data-ref="1" data-guest="Example" data-room="003" data-departure="2027-01-03"
          data-move="/Reserve/Edit?handler=Move&id=1&fromRoom=3&expected=8" data-amend="yes">Guest</a></td></tr>
          <tr data-room-id="4" data-unit="004"><td id="target">Vacant</td></tr>
          <tr data-room-id="5" data-unit="005"><td><a id="closed" data-ref="2" href="/Billing?id=2" data-room="005">Closed</a></td></tr>
          </tbody></table><p id="noRooms"></p><button id="expand"></button><button id="planRefresh" hidden>Refresh</button>
          <dialog><button>Close</button><span class="kg-lead"></span><div class="kg-rooms"></div>
          <a id="moveStay">Move</a><form id="amendStay"><input name="Id"><input name="Revision"><input type="date" name="Departure"></form><a id="stayHistory">History</a></dialog></section>`}));
        await page.goto('https://example.test/plan');
        await page.evaluate(()=>{window.setInterval=fn=>{window.poll=fn;}});
        await page.addScriptTag({path:'RazorPagesMovie/wwwroot/js/calendar.js'});
        await page.click('.stay',{button:'right'});
        assert.deepEqual(await page.locator('#amendStay').evaluate(f=>Object.fromEntries(new FormData(f))),
            {Id:'1',Revision:'8',Departure:'2027-01-03'});
        assert.match(await page.getAttribute('#stayHistory','href'),/id=1#history/);
        await page.keyboard.press('Escape');
        await page.click('#closed');
        assert.equal(await page.isVisible('#moveStay'),false);
        assert.equal(await page.isVisible('#amendStay'),false);
        await page.keyboard.press('Escape');
        await page.evaluate(()=>window.poll());
        assert.equal(await page.isVisible('#planRefresh'),false);
        version++;
        await page.evaluate(()=>window.poll());
        assert.equal(await page.isVisible('#planRefresh'),true);
        await page.route('**/Reserve/Edit?*',route=>route.fulfill({body:'Review'}));
        await Promise.all([page.waitForURL('**/Reserve/Edit?*'),page.dragAndDrop('.stay','#target')]);
        const params=new URL(page.url()).searchParams;
        assert.deepEqual(Object.fromEntries(params),{handler:'Move',id:'1',fromRoom:'3',expected:'8',destination:'4'});
        assert.deepEqual(errors,[]);
        console.log('Review links, disabled actions, update notice and drag passed');
    } finally {await browser.close();}
})().catch(error=>{console.error(error);process.exitCode=1;});
