// Offline browser smoke test. Build orchid first. No live property or guest data.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const { chromium } = require('playwright');

function sample(price="2*30.00 = 60 USD") {
    const lines = [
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
            '<form data-create-reservation><select id="planId"><option value="123">Breakfast · BB v1</option></select>'+
            '<select id="Reservations_ThirdPartyHandlerId"><option value=""></option><option value="1">Ceylon Experiences</option></select>'+
            inputs.map(id=>'<input id="'+id+'">').join('')+
            '<input type=checkbox id=thirdPartyBooking><input type=checkbox id=verified></form>'+
            '<script>window.checkAvailability=()=>window.called=true</script>';
        await page.route('**/*', route=>{
            const url = new URL(route.request().url());
            assert.equal(url.origin,'https://keeper.test');
            assert.equal(route.request().method(),'GET');
            return route.fulfill(url.pathname==='/' ? {contentType:'text/html',body} :
                {contentType:'text/javascript',path:'RazorPagesMovie/wwwroot'+url.pathname});
        });
        await page.goto('https://keeper.test/');
        await page.click('summary');
        await page.setInputFiles('input[type=file]',{name:'test.pdf',mimeType:'application/pdf',buffer:sample()});
        await page.waitForSelector('[data-review]:visible');
        assert.equal(await page.inputValue('[data-payer]'),'false');
        assert.ok(await page.isDisabled('button'));
        assert.equal(await page.inputValue('#Reservations_CustomerName'),'');
        await page.check('[data-confirm]');
        await page.click('button');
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
            await page.selectOption('[data-payer]','true');
        }
        await page.check('[data-confirm]');
        await page.click('button');
        assert.equal(await page.inputValue('#guestPays'),'true');
        assert.equal(await page.inputValue('#priceMode'),'Total');
        assert.equal(await page.inputValue('#priceValues'),'60.01');
    } finally { await browser.close(); }
})();
