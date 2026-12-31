// Offline browser smoke test. Build orchid first. No live property or guest data.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const { chromium } = require('playwright');

function sample(price="2*30.00 = 60 USD") {
    const lines = price==='flexible' ? ['Partner: Ceylon Experiences','Property: Sample Hotel',
        'Confirmation number: EX-100','Check-in: 2027-01-01','Departure: 2027-01-03',
        'Lead guest: Example Guest','Pax: 2','Board: Breakfast','Room: Twin','Total: LKR 12,500.00'] : [
        'NEW RESERVATION Hotel: Sample Hotel Firm: Address: Ceylon Experiences',
        '1 room(s) Room: Res.No: 999 Reservation date: 12/12/2026',
        'Check-in date: Check-out date: Market: 01.01.2027 03.01.2027',
        'Meal: BB Nights: 2 Standard A/C 1Adl Accom.type: Net price: '+price,
        'Res.No Age Clients names 999 SAMPLE GUEST 30 01.01.1997 MR Pax: 1'
    ];
    const stream = 'BT /F1 10 Tf 30 700 Td 14 TL ' + lines.map(s => '('+s+') Tj T*').join(' ') + ' ET';
    const objects = [
        '<< /Type /Catalog /Pages 2 0 R >>',
        '<< /Type /Pages /Kids [3 0 R] /Count 1 >>',
        '<< /Type /Page /Parent 2 0 R /MediaBox [0 0 600 800] /Resources << /Font << /F1 4 0 R >> >> /Contents 5 0 R >>',
        '<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>',
        '<< /Length '+stream.length+' >>\nstream\n'+stream+'\nendstream'
    ];
    let pdf = '%PDF-1.4\n', table = 'xref\n0 6\n0000000000 65535 f \n';
    objects.forEach((o,i) => {
        table += String(pdf.length).padStart(10,'0')+' 00000 n \n';
        pdf += (i+1)+' 0 obj\n'+o+'\nendobj\n';
    });
    return Buffer.from(pdf+table+'trailer\n<< /Root 1 0 R /Size 6 >>\nstartxref\n'+pdf.length+'\n%%EOF');
}

(async()=>{
    const browser = await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
    try {
        const page = await browser.newPage();
        const inputs = ['checkInDate','checkOutDate','Reservations_GuestCount','Reservations_SelectedCurrency',
            'contractId','Reservations_BookingReference','Reservations_CustomerName','guestPays','priceMethod',
            'priceMode','priceValues','priceReason'];
        const body = fs.readFileSync('RazorPagesMovie/Pages/Reserve/_VoucherImport.cshtml','utf8').replace('~/','/')+
            '<form data-create-reservation><input name=__RequestVerificationToken value=test><select id="planId"><option value="123">Breakfast · BB v1</option></select>'+
            '<select id="Reservations_ThirdPartyHandlerId"><option value=""></option><option value="1">Ceylon Experiences</option></select>'+
            inputs.map(id=>'<input id="'+id+'">').join('')+
            '<input type=checkbox id=thirdPartyBooking><input type=checkbox id=verified></form>'+
            '<script>window.checkAvailability=()=>window.called=true</script>';
        await page.context().route('**/*', route=>{
            const url = new URL(route.request().url());
            assert.equal(url.origin,'https://keeper.test');
            if(url.search==='?handler=Voucher'){
                const params=new URLSearchParams(route.request().postData());
                assert.equal(params.get('__RequestVerificationToken'),'test');
                assert.equal(params.has('guest'),false);
                if(params.get('remember')==='true'){
                    assert.equal(params.get('category'),'123');
                    return route.fulfill({json:{saved:true}});
                }
                return route.fulfill({json:{duplicate:params.get('reference')==='USED',types:[{id:'123',code:'AC'}],
                    manager:true,revision:1,mapping:{category:'123',meal:'BB'},routes:[{first:'004',category:'Twin',second:'101',next:'Double',units:'4,7',move:'2027-01-02'}]}});
            }
            assert.equal(route.request().method(),'GET');
            const split = url.searchParams.has('splitMove') ? body.replace('</form>',
                '<input name="splitMove" value="2027-01-02"><input name="SelectedRoomIds" value="4">'+
                '<input name="SelectedRoomIds" value="7"><input type="checkbox" name="guestAccepted"></form>')
                .replace('id="checkInDate"','id="checkInDate" value="2027-01-01"')
                .replace('id="checkOutDate"','id="checkOutDate" value="2027-01-03"')
                .replace('id="Reservations_GuestCount"','id="Reservations_GuestCount" value="'+url.searchParams.get('adults')+'"') : body;
            return route.fulfill(url.pathname==='/' ? {contentType:'text/html',body:split} :
                {contentType:'text/javascript',path:'RazorPagesMovie/wwwroot'+url.pathname});
        });
        await page.goto('https://keeper.test/');
        await page.click('summary');
        await page.setInputFiles('input[type=file]',{name:'test.pdf',mimeType:'application/pdf',buffer:sample()});
        await page.waitForSelector('[data-review]:visible');
        assert.equal(await page.inputValue('[data-payer]'),'false');
        await page.waitForSelector('[data-routes] a');
        assert.equal(await page.inputValue('[data-key=category]'),'123');
        await page.selectOption('[data-partner]','');
        await page.click('[data-check]');
        assert.equal(await page.evaluate(()=>document.activeElement.matches('[data-partner]')),true);
        assert.match(await page.textContent('[role=status]'),/Select the booking source.*Ceylon Experiences/);
        assert.ok(await page.isDisabled('[data-confirm]'));
        await page.selectOption('[data-partner]','1');
        await page.fill('[data-key=reference]','');
        await page.click('[data-check]');
        assert.equal(await page.evaluate(()=>document.activeElement.dataset.key),'reference');
        assert.ok(await page.isDisabled('[data-confirm]'));
        await page.fill('[data-key=reference]','USED');
        await page.click('[data-check]');
        await page.getByText('This source already has a reservation with that reference.').waitFor();
        assert.ok(await page.isDisabled('[data-confirm]'));
        await page.fill('[data-key=reference]','999');
        await page.click('[data-check]');
        assert.ok(await page.isDisabled('[data-fill]'));
        assert.equal(await page.inputValue('#Reservations_CustomerName'),'');
        await page.check('[data-confirm]');
        await page.click('[data-fill]');
        assert.equal(await page.inputValue('#guestPays'),'false');
        assert.equal(await page.inputValue('#priceValues'),'30.00,30.00');
        assert.equal(await page.inputValue('#Reservations_CustomerName'),'SAMPLE GUEST');
        assert.equal(await page.isChecked('#verified'),false);
        assert.equal(await page.isChecked('#thirdPartyBooking'),true);
        assert.equal(await page.evaluate(()=>window.called),true);
        await page.goto('https://keeper.test/');
        await page.click('summary');
        for (const name of ['first.pdf','second.pdf']) {
            await page.setInputFiles('input[type=file]',{name,mimeType:'application/pdf',buffer:sample('60.01 USD')});
            await page.waitForSelector('[data-review]:visible');
            assert.equal(await page.inputValue('[data-payer]'),'false');
            await page.waitForSelector('[data-routes] a');
            await page.selectOption('[data-payer]','true');
            await page.click('[data-check]');
            await page.waitForSelector('[data-routes] a');
        }
        await page.check('[data-confirm]');
        await page.click('[data-fill]');
        assert.equal(await page.inputValue('#guestPays'),'true');
        assert.equal(await page.inputValue('#priceMode'),'Total');
        assert.equal(await page.inputValue('#priceValues'),'60.01');
        await page.goto('https://keeper.test/');
        await page.click('summary');
        await page.setInputFiles('input[type=file]',{name:'flexible.pdf',mimeType:'application/pdf',buffer:sample('flexible')});
        await page.waitForSelector('[data-routes] a');
        await page.click('[data-save]');
        await page.getByText('Partner mapping saved.').waitFor();
        await page.fill('[data-key=guest]','Edited guest');
        assert.ok(await page.isDisabled('[data-confirm]'));
        await page.click('[data-check]');
        async function openSplit() {
            const opened=page.context().waitForEvent('page');
            await page.click('[data-routes] a');
            const split=await opened;
            await split.waitForSelector('[data-review]:visible');
            assert.equal(await split.inputValue('[data-key=guest]'),'Edited guest');
            assert.ok(!split.url().includes('Edited') && !split.url().includes('EX-100'));
            return split;
        }
        const pending=await openSplit();
        assert.equal(await pending.inputValue('#Reservations_CustomerName'),'');
        await pending.close();
        await page.check('[data-confirm]');
        const split=await openSplit();
        await split.waitForFunction(()=>document.getElementById('Reservations_CustomerName').value==='Edited guest');
        assert.equal(await split.inputValue('#Reservations_BookingReference'),'EX-100');
        assert.equal(await split.inputValue('#priceValues'),'12500.00');
        assert.equal(await split.inputValue('#guestPays'),'false');
        assert.equal(await split.isChecked('[name=guestAccepted]'),false);
        assert.equal(await split.isChecked('#verified'),false);
        await split.close();
        await page.check('[data-confirm]');
        await page.click('[data-fill]');
        assert.equal(await page.inputValue('#Reservations_CustomerName'),'Edited guest');
        assert.equal(await page.inputValue('#Reservations_SelectedCurrency'),'LKR');
        assert.equal(await page.inputValue('#priceValues'),'12500.00');
    } finally { await browser.close(); }
})();
