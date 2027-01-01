const { chromium } = require('playwright');
const assert = require('node:assert/strict');
const fs = require('node:fs');

(async () => {
    const browser = await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
    try {
        const page = await browser.newPage();
        page.setDefaultTimeout(3000);
        const errors = [];
        page.on('pageerror', e => errors.push(e.message));
        const markup = fs.readFileSync('RazorPagesMovie/Pages/Reserve/Builder.cshtml','utf8');
        const controls = fragment => Array.from(fragment.matchAll(/<(\w+)[^>]*?\bid="(\w+)"/g), ([,tag,id]) =>
            ['deskData','resumeDesk','editor','desk','confirm'].includes(id) ? '' : '<'+tag+' id="'+id+'"></'+tag+'>').join('');
        const config = {units:[{id:12,type:'D',name:'012'},{id:14,type:'D',name:'014'}],sources:[{id:1,name:'Agency'}],agreements:[],plans:[],types:[{id:'D',name:'Double',adults:2,children:1}]};
        const line = {input:{slots:[],beds:0,cots:0},total:5000,warnings:[],
            nights:[{date:'2026-12-01',gross:5000,includedTax:0,supplement:0}]};
        const saved = {id:'test',expiresUtc:new Date(Date.now()+600000).toISOString(),
            quote:{request:{arrival:'2026-12-01',departure:'2026-12-02',currency:'LKR',ages:[],adults:2,infants:0},
                total:10000,lines:[line,line]}};
        const html = `<main id="desk" data-zone="UTC"><fieldset id="editor">${controls(markup.split('</fieldset>')[0])}
          <select id="channel"><option>DIRECT</option><option>OTA</option></select>
          <select id="priceMethod"><option>Standard</option><option value="External" hidden disabled>External</option><option>Negotiated</option></select>
          <div id="externalBox"><input id="external"></div><div id="payerBox"><input id="guestPays"></div>
          <div id="priceException"><label><input id="priceMode"></label><label><input id="priceValues"></label>
          <input id="priceReason"><label><input type="checkbox" id="verified"></label><span id="amountHint"></span></div>
          </fieldset>${controls(markup.split('</fieldset>')[1])}
          <input name="__RequestVerificationToken" value="test">
          <div id="advanceBox"><input type="checkbox" id="takeAdvance"><span id="advanceTotal"></span>
          <fieldset id="advanceFields"><input id="advanceAmount"><input id="advanceMethod"><input id="advanceReference">
          <span id="advanceBalance"></span></fieldset></div><button id="confirm">Confirm booking</button><script type="application/json" id="deskData">${JSON.stringify(config)}</script></main>`;
        await page.route('https://keeper.test/**',route=>route.fulfill({contentType:'text/html',body:'<main></main>'}));
        await page.goto('https://keeper.test/Reserve/Builder?fromAvailability=1&allocate=1&arrival=2026-12-01&departure=2026-12-02&currency=LKR&adults=4&unit=12&unit=14');
        for (const resume of [false,true]) {
            await page.setContent(html+(resume ? `<script type="application/json" id="resumeDesk">${JSON.stringify(saved)}</script>` : ''));
            for (const name of ['sale-price','booking-advance','desk'])
                await page.addScriptTag({path:'RazorPagesMovie/wwwroot/js/'+name+'.js'});
            assert.deepEqual(errors,[]);
            if (resume) {
                const { acceptReservationReview } = await import('./booking.mjs');
                await page.addScriptTag({path:'RazorPagesMovie/wwwroot/js/keeper-dialog.js'});
                await page.evaluate(()=>{
                    window.attempts=[];
                    window.fetch=async (_,options)=>{
                        const request=JSON.parse(options.body.get('payload'));
                        window.attempts.push(request);
                        return Response.json(request.contact.Mobile==='-' ?
                            {field:'Mobile',error:'Invalid phone'} : {error:'Check the advance amount.'},{status:400});
                    };
                });
                await page.click('#confirm');
                const review = page.getByRole('dialog', {name:'Confirm reservation?', exact:true});
                assert.match(await review.innerText(), /LKR 10000\.00/);
                await review.getByRole('button',{name:'Cancel'}).click();
                assert.equal(await page.evaluate(()=>window.attempts.length),0);
                await page.fill('#leadName','Test guest');
                await page.fill('#leadDocument','TEST');
                await page.fill('#leadMobile','-');
                await page.check('#takeAdvance');
                await page.fill('#advanceAmount','2000');
                await page.fill('#advanceReference','TEST-PAY');
                await page.click('#confirm');
                await acceptReservationReview(page);
                await page.waitForSelector('#leadMobileError');
                assert.equal(await page.evaluate(()=>document.activeElement.id),'leadMobile');
                assert.equal(await page.inputValue('#leadName'),'Test guest');
                assert.equal(await page.inputValue('#leadDocument'),'TEST');
                assert.equal(await page.inputValue('#advanceAmount'),'2000');
                assert.equal(await page.inputValue('#advanceReference'),'TEST-PAY');
                await page.fill('#leadMobile','0771234567');
                await page.click('#confirm');
                await acceptReservationReview(page);
                await page.waitForSelector('#message:text("Check the advance amount.")');
                const attempts=await page.evaluate(()=>window.attempts);
                assert.equal(attempts.length,2);
                assert.equal(attempts[0].id,saved.id);
                assert.deepEqual(attempts[1],{...attempts[0],contact:{...attempts[0].contact,Mobile:'0771234567'}});
                assert.ok((await page.textContent('#review')).includes('2 room(s) · LKR 10000.00'));
                assert.ok(await page.isChecked('#takeAdvance'));
                break;
            }
            assert.deepEqual(await page.evaluate(()=>[...document.querySelector('#lines').children].map(box=>box.read().room)),[12,14]);
            assert.equal(await page.inputValue('#d2'),'4');
            assert.equal(await page.inputValue('#d5'),'LKR');
            const external = page.locator('#priceMethod option[value="External"]');
            assert.ok(await external.isDisabled());
            await page.selectOption('#priceMethod','Negotiated');
            await page.selectOption('#source','1');
            assert.ok(await external.isEnabled());
            await page.selectOption('#priceMethod','External');
            await page.check('#verified');
            await page.fill('#reference','AGENCY-1');
            assert.equal(await page.isChecked('#verified'),false);
            await page.fill('#priceValues','10000');
            await page.check('#verified');
            await page.evaluate(()=>document.querySelector('#review').textContent='Old quote');
            await page.selectOption('#source','');
            assert.equal(await page.textContent('#review'),'');
            assert.equal(await page.inputValue('#priceMethod'),'Standard');
            assert.equal(await page.inputValue('#priceValues'),'');
            assert.ok(await external.isDisabled());
            await page.selectOption('#channel','OTA');
            assert.ok(await external.isEnabled());
            await page.selectOption('#priceMethod','External');
            await page.selectOption('#channel','DIRECT');
            assert.ok(await external.isDisabled());
            assert.equal(await page.inputValue('#priceMethod'),'Standard');
        }
        assert.deepEqual(errors,[]);
        console.log('Multi Booking source controls and held total passed');
    } finally {await browser.close();}
})();
