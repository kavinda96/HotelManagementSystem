const { chromium } = require('playwright');
const assert = require('node:assert/strict');
const fs = require('node:fs');

(async () => {
    const browser = await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
    try {
        const page = await browser.newPage();
        const errors = [];
        page.on('pageerror', e => errors.push(e.message));
        await page.route('https://keeper.test/**', route => route.fulfill({contentType:'text/html',body:'<main>Reservations</main>'}));
        await page.goto('https://keeper.test/Reserve/Create');
        await page.setContent(`<main id="keeper-main"><form method="post" data-create-reservation>
          <div id="bookingErrors" tabindex="-1"></div>
          <input name="Reservations.Mobile" value="-"><span data-valmsg-for="Reservations.Mobile"></span>
          <input name="Reservations.CustomerName" value="Test guest">
          <nav class="booking-steps"></nav>
          <section class="op-panel">
            <input id="Reservations_GuestCount" value="3"><input id="checkInDate" value="2026-12-01"><input id="checkOutDate" value="2026-12-03">
            <input name="Reservations.SelectedCurrency" id="Reservations_SelectedCurrency" value="LKR">
          </section>
          <section class="op-panel">
            <div id="availableRooms"><input type="checkbox" name="SelectedRoomIds" value="12" checked data-lkr="13000"></div>
            <output id="stayQuote"></output>
          </section>
          <section class="op-panel">
            <input type="checkbox" id="thirdPartyBooking"><input id="Reservations_ThirdPartyHandlerId">
            <input id="Reservations_BookingReference"><div id="commercialPrice">
            <div id="contractBox"></div><select id="contractId"></select>
            <div id="payerBox"></div><input id="guestPays">
            <select id="channel"><option>DIRECT</option><option>OTA</option></select>
            <div id="externalBox"><input id="external"></div>
            <select id="priceMethod"><option>Standard</option><option value="External">External</option><option>Negotiated</option></select>
            <div id="priceException"><label><input id="priceMode" name="priceMode" value="Total"></label>
            <label><input id="priceValues" name="priceValues"></label><span id="amountHint"></span>
            <input id="priceReason"><label><input id="verified" type="checkbox"></label></div>
            <input type="hidden" id="saleStamp" name="saleStamp"><button type="button" id="previewSale">Preview accommodation price</button>
            <output id="saleResult"></output></div>
          </section>
          <section class="op-panel"></section>
          <div id="advanceBox"><input type="checkbox" id="takeAdvance"><span id="advanceTotal"></span>
            <fieldset id="advanceFields"><input id="advanceAmount"><input id="advanceMethod"><input id="advanceReference">
            <span id="advanceBalance"></span></fieldset></div>
          <div class="op-buttons"><button id="create">Create</button></div></form></main>`);
        await page.evaluate(() => {
            window.submitted=[];
            window.fetch = async (_, {body,headers}) => {
                if(headers?.['X-Keeper-Booking']==='inline'){
                    window.submitted.push(body.get('saleStamp'));
                    return {status:422,json:async()=>({errors:[{field:'Reservations.Mobile',message:'Invalid phone'}]})};
                }
                if(body.getAll('SelectedRoomIds').length===2){
                    const standard=!body.get('priceValues');
                    return {json:async()=>({original:32000,basis:32000,total:standard?32000:26000,
                        stamp:'split-'+body.get('roomGuests-12')+'-'+body.get('roomGuests-14'),lines:[]})};
                }
                const value = body.get('priceValues');
                if (value === '9000') return {json:async()=>({error:'Approval required'})};
                if (value !== '10000' || body.get('priceMode') !== 'Total') throw Error('Unexpected input');
                return {json:async()=>({original:13000,basis:13000,total:10000,stamp:'reviewed',
                    lines:[{gross:5000},{gross:5000}]})};
            };
        });
        if (process.argv.includes('--scheduled-move')) {
            await page.evaluate(() => {
                document.getElementById('availableRooms').innerHTML =
                    '<input type="hidden" name="SelectedRoomIds" value="12">'+
                    '<input type="hidden" name="SelectedRoomIds" value="14">'+
                    '<input type="hidden" name="splitMove" value="2026-12-02">'+
                    '<input type="checkbox" required name="guestAccepted" value="yes">';
                document.getElementById('stayQuote').remove();
            });
            for (const file of ['desk-controls','booking-advance','sale-price','quick-steps','keeper-dialog'])
                await page.addScriptTag({path:'RazorPagesMovie/wwwroot/js/'+file+'.js'});
            assert.equal(await page.locator('[name^=roomGuests]').count(),0);
            assert.equal(await page.getByText('Open Multi Booking').isVisible(),false);
            await page.click('#create');
            assert.equal(await page.locator('.keeper-dialog[open]').count(),0);
            await page.check('[name=guestAccepted]');
            await page.click('#create');
            await page.waitForSelector('.keeper-dialog[open]');
            assert.match(await page.textContent('#keeper-message'),/LKR 32000\.00/);
            await page.click('.keeper-dialog[open] footer button:last-child');
            await page.waitForSelector('#bookingErrors li',{timeout:3000});
            assert.deepEqual(await page.evaluate(()=>window.submitted),['split-null-null']);
            assert.equal(await page.inputValue('[name=splitMove]'),'2026-12-02');
            assert.equal(await page.locator('[name=SelectedRoomIds]').count(),2);
            assert.equal(await page.inputValue('[name="Reservations.CustomerName"]'),'Test guest');
            assert.deepEqual(errors,[]);
            console.log('Split stay confirmation and validation recovery passed');
            return;
        }
        const partial = fs.readFileSync('RazorPagesMovie/Pages/Reserve/_StayQuote.cshtml','utf8');
        await page.addScriptTag({content:partial.split('<script>')[1].split('</script>')[0]});
        for (const file of ['desk-controls','booking-advance','sale-price','quick-steps','keeper-dialog'])
            await page.addScriptTag({path:'RazorPagesMovie/wwwroot/js/'+file+'.js'});
        await page.evaluate(()=>{
            const extra=document.querySelector('[name=SelectedRoomIds]').cloneNode();
            extra.value='14';
            document.querySelector('#availableRooms').append(extra);
            extra.dispatchEvent(new Event('change',{bubbles:true}));
        });
        const transfer=page.getByText('Open Multi Booking');
        const url=new URL(await transfer.getAttribute('href'),page.url());
        assert.deepEqual(url.searchParams.getAll('unit'),['12','14']);
        assert.equal(url.searchParams.get('adults'),'3');
        assert.equal(url.searchParams.get('allocate'),'1');
        assert.equal(await page.inputValue('[name="roomGuests-12"]'),'2');
        assert.equal(await page.inputValue('[name="roomGuests-14"]'),'1');
        await page.click('#previewSale');
        assert.equal(await page.inputValue('#saleStamp'),'split-2-1');
        assert.match(await page.textContent('.booking-summary b'),/32000.00/);
        await page.fill('[name="roomGuests-12"]','1');
        assert.equal(await page.inputValue('#saleStamp'),'');
        assert.equal(await page.evaluate(()=>document.querySelector('form').checkValidity()),false);
        await page.fill('[name="roomGuests-14"]','2');
        await page.selectOption('#priceMethod','Negotiated');
        await page.fill('#priceValues','26000');
        await page.fill('#priceReason','Agreed total');
        await page.click('#previewSale');
        assert.equal(await page.inputValue('#saleStamp'),'split-1-2');
        assert.match(await page.textContent('.booking-summary b'),/26000.00/);
        await page.selectOption('#priceMethod','Standard');
        await page.uncheck('[value="14"]');
        assert.equal(await page.locator('#roomAllocation input').count(),0);
        assert.ok(await transfer.isHidden());
        const external = page.locator('#priceMethod option[value="External"]');
        assert.ok(await external.isDisabled());
        assert.ok(await external.evaluate(option => option.hidden));
        await page.selectOption('#priceMethod','Negotiated');
        assert.equal(await page.inputValue('#priceMethod'),'Negotiated');
        await page.selectOption('#priceMethod','Standard');
        await page.selectOption('#channel','OTA');
        assert.ok(await external.isEnabled());
        assert.match(await page.textContent('#stayQuote'),/13000/);
        await page.selectOption('#priceMethod','External');
        await page.click('#create');
        await page.waitForSelector('dialog[open] #keeper-message');
        assert.match(await page.textContent('#keeper-message'),/booking reference/);
        await page.keyboard.press('Escape');
        await page.fill('#external','TEST');
        await page.fill('#priceValues','10000');
        await page.fill('#priceReason','External confirmation');
        await page.click('#previewSale');
        assert.equal(await page.textContent('#saleResult'),'Verify the amount against the external confirmation.');
        assert.equal(await page.inputValue('#saleStamp'),'');
        await page.check('#verified');
        // Submit before the automatic preview timer runs.
        await page.evaluate(() => {
            document.querySelector('#priceReason').dispatchEvent(new Event('input',{bubbles:true}));
            document.querySelector('#create').click();
        });
        await page.waitForSelector('dialog[open] #keeper-message');
        assert.match(await page.textContent('#keeper-message'),/LKR 10000\.00/);
        await page.keyboard.press('Escape');
        await page.waitForFunction(() => document.querySelector('#saleStamp').value === 'reviewed',null,{timeout:3000});
        for (const selector of ['#stayQuote','.booking-summary b','#advanceTotal','#advanceBalance'])
            assert.match(await page.textContent(selector),/LKR 10000\.00$/);
        assert.equal(await page.getAttribute('#advanceAmount','max'),'10000.00');
        await page.check('#takeAdvance');
        await page.fill('#advanceAmount','2000');
        await page.click('#create');
        assert.match(await page.textContent('#keeper-message'),/LKR 10000\.00/);
        await page.click('.keeper-dialog[open] footer button:last-child');
        await page.waitForSelector('#bookingErrors li',{timeout:3000});
        assert.deepEqual(await page.evaluate(()=>window.submitted),['reviewed']);
        assert.equal(await page.evaluate(()=>document.activeElement.name),'Reservations.Mobile');
        assert.equal(await page.textContent('[data-valmsg-for]'),'Invalid phone');
        assert.ok(await page.isChecked('[name=SelectedRoomIds]'));
        assert.equal(await page.inputValue('#priceValues'),'10000');
        assert.equal(await page.inputValue('#external'),'TEST');
        assert.equal(await page.inputValue('#advanceAmount'),'2000');
        assert.equal(await page.inputValue('[name="Reservations.CustomerName"]'),'Test guest');
        assert.equal(await page.inputValue('#saleStamp'),'reviewed');
        await page.fill('#priceValues','9000');
        assert.equal(await page.inputValue('#saleStamp'),'');
        assert.equal(await page.isChecked('#verified'),false);
        await page.check('#verified');
        await page.waitForSelector('.booking-summary b:text("Approval required")',{timeout:3000});
        for (const selector of ['#stayQuote','.booking-summary b','#advanceTotal','#advanceBalance'])
            assert.doesNotMatch(await page.textContent(selector),/13000|10000|9000/);
        await page.selectOption('#channel','DIRECT');
        assert.equal(await page.inputValue('#priceMethod'),'Standard');
        assert.equal(await page.inputValue('#priceValues'),'');
        assert.ok(await external.isDisabled());
        await page.check('#thirdPartyBooking');
        await page.fill('#Reservations_ThirdPartyHandlerId','42');
        await page.dispatchEvent('#Reservations_ThirdPartyHandlerId','change');
        assert.ok(await external.isEnabled());
        await page.selectOption('#priceMethod','External');
        await page.uncheck('#thirdPartyBooking');
        assert.equal(await page.inputValue('#priceMethod'),'Standard');
        assert.ok(await external.isDisabled());
        await page.fill('[name="Reservations.Mobile"]','0771234567');
        const dialogs = [];
        page.on('dialog', async dialog => {dialogs.push(dialog.type());await dialog.accept();});
        await page.evaluate(()=>{
            window.fetch=async()=>Response.json({redirect:'/Reserve'});
        });
        const { confirmReservation } = await import('./booking.mjs');
        await confirmReservation(page);
        await page.waitForURL('https://keeper.test/Reserve',{timeout:5000});
        assert.deepEqual(dialogs,[]);
        assert.deepEqual(errors,[]);
        console.log('Quick booking external whole-stay total passed');
    } finally { await browser.close(); }
})();
