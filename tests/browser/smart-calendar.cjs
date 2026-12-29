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
          <section id="planner" data-plan-view="calendar" data-watch="yes" data-today="2027-01-01">
          <form id="dates"><input type="date" name="startDate" value="2027-01-01"><input type="date" name="endDate" value="2027-01-07"></form>
          <input id="findRoom"><select id="category"><option></option></select><table><tbody>
          <tr data-room-id="3" data-unit="003"><td><a class="stay" draggable="true" href="/Billing?id=1"
          data-version="${version}" data-ref="1" data-guest="Example" data-room="003" data-arrival="2027-01-01" data-departure="2027-01-03" data-source="Booking.com" data-partner="yes"
          data-move="/Reserve/Edit?handler=Move&id=1&fromRoom=3&expected=8" data-amend="yes">Guest</a></td></tr>
          <tr data-room-id="4" data-unit="004"><td id="target">Vacant</td></tr>
          <tr data-room-id="5" data-unit="005"><td><a id="closed" data-ref="2" href="/Billing?id=2" data-room="005">Closed</a></td></tr>
          </tbody></table><p id="noRooms"></p><button id="expand"></button><button id="planRefresh" hidden>Refresh</button>
          <dialog><button>Close</button><span class="kg-lead"></span><div class="kg-rooms"></div>
          <a id="moveStay">Move</a><div id="partnerWarning"><span data-key="source"></span></div>
          <button data-direction="Extend">Extend</button><button data-direction="Shorten">Shorten</button>
          <form id="amendStay"><input name="Direction"><label><select name="Payer" required>
          <option value=""></option><option value="Guest">Guest</option><option value="Partner">Partner</option><option value="Free">Free</option>
          </select></label><label><input name="Reason"></label><input name="Id"><input name="Revision"><input type="date" name="Departure"></form><a id="stayHistory">History</a></dialog></section>`}));
        await page.goto('https://example.test/plan');
        await page.evaluate(()=>{window.setInterval=fn=>{window.poll=fn;}});
        await page.addScriptTag({path:'RazorPagesMovie/wwwroot/js/calendar.js'});
        await page.click('.stay',{button:'right'});
        assert.equal(await page.innerText('#partnerWarning'),'Booking.com');
        await page.click('[data-direction=Extend]');
        assert.equal(await page.inputValue('[name=Departure]'),'2027-01-04');
        assert.equal(await page.inputValue('[name=Payer]'),'');
        await page.selectOption('[name=Payer]','Partner');
        assert.equal(await page.locator('#amendStay').evaluate(f=>f.checkValidity()),false);
        await page.fill('[name=Reason]','REF-123');
        assert.deepEqual(await page.locator('#amendStay').evaluate(f=>Object.fromEntries(new FormData(f))),
            {Id:'1',Revision:'8',Departure:'2027-01-04',Direction:'Extend',Payer:'Partner',Reason:'REF-123'});
        await page.click('[data-direction=Shorten]');
        assert.equal(await page.inputValue('[name=Departure]'),'2027-01-02');
        assert.equal(await page.isVisible('[name=Payer]'),false);
        assert.match(await page.getAttribute('#stayHistory','href'),/id=1#history/);
        await page.keyboard.press('Escape');
        await page.locator('.stay').first().evaluate(el=>Object.assign(el.dataset,{partner:'no',source:'Direct'}));
        await page.locator('.stay').first().click();
        await page.click('[data-direction=Extend]');
        assert.equal(await page.inputValue('[name=Payer]'),'Guest');
        assert.equal(await page.locator('[name=Payer] option[value=Partner]').evaluate(option=>option.disabled),true);
        assert.equal(await page.isVisible('[name=Reason]'),false);
        assert.equal(await page.isVisible('#partnerWarning'),false);
        await page.keyboard.press('Escape');
        await page.click('#closed');
        assert.equal(await page.getAttribute('#moveStay','aria-disabled'),'true');
        assert.equal(await page.isDisabled('[data-direction=Extend]'),true);
        assert.equal(await page.isVisible('#partnerWarning'),false);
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
        for(const partnerPays of [true,false]){
            await page.setContent(`<form class="departure-form">
                ${partnerPays?'<input type="hidden" name="PriceMode" value="Agreed">':'<select name="PriceMode"><option>Published</option><option>Agreed</option></select>'}
                <div id="extensionAmount"><input name="AgreedTotal" type="number" step="0.01" min="0.01"></div></form>`);
            await page.addScriptTag({path:'RazorPagesMovie/wwwroot/js/extension-price.js'});
            if(!partnerPays){
                assert.equal(await page.isVisible('#extensionAmount'),false);
                await page.selectOption('select','Agreed');
            }
            assert.equal(await page.isVisible('#extensionAmount'),true);
            assert.equal(await page.evaluate(()=>document.forms[0].checkValidity()),false);
            await page.fill('[name=AgreedTotal]','100');
            assert.equal(await page.evaluate(()=>document.forms[0].checkValidity()),true);
            if(!partnerPays){
                await page.selectOption('select','Published');
                assert.equal(await page.evaluate(()=>new FormData(document.forms[0]).has('AgreedTotal')),false);
            }
        }
        assert.deepEqual(errors,[]);
        console.log('Review links, disabled actions, update notice and drag passed');
    } finally {await browser.close();}
})().catch(error=>{console.error(error);process.exitCode=1;});
