const { chromium } = require('playwright');
const assert = require('node:assert/strict');
const dir = 'RazorPagesMovie/wwwroot/';
const dict = require('../../RazorPagesMovie/Languages/si.json');
const repeat = (n, fn) => Array.from({length:n}, (_,i) => fn(i)).join('');
(async () => {
    const browser = await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
    try {
        for (const width of [320,768,1440]) for (const lang of ['en','si']) {
            const page = await browser.newPage({viewport:{width,height:800}});
            page.setDefaultTimeout(5000);
            const errors = [];
            page.on('pageerror',e => errors.push(e.message));
            await page.setContent(`<html lang="${lang}" data-desk-colour="${width === 320 ? '#05624f':'#282828'}">
              <body class="orchid-active" data-orchid="${width === 768 ? 'dark':'light'}">
              ${lang === 'si' ? '<script id="keeper-si" type="application/json">'+JSON.stringify(dict)+'</script>' : ''}
              <main id="keeper-main"><form><div class="table-responsive"><table id="bill">
              <thead><tr><th>Item</th></tr></thead><tbody>${repeat(23,i=>'<tr><td><input name="amount" value="'+i+'" required></td></tr>')}</tbody>
              <tfoot><tr><td>Totals</td></tr></tfoot></table></div></form>
              <section class="care-grid">${repeat(12,i=>'<article class="care-unit">'+i+'</article>')}</section>
              <table id="cal">${repeat(2,i=>'<tbody data-type="'+i+'"><tr><th>Type</th></tr>'+repeat(10,j=>'<tr data-unit><td>'+j+'</td></tr>')+'</tbody>')}</table>
              <table data-server-pages><tr><td>Server</td></tr></table>
              <section id="dynamic"></section></main></body></html>`);
            for (const file of ['desk-colour','staff-tables','sinhala','grid-pages'])
                await page.addStyleTag({path:dir+'css/'+file+'.css'});
            for (const file of ['desk-colour','grid-pages']) await page.addScriptTag({path:dir+'js/'+file+'.js'});
            const nav = page.locator('form .kp-pages');
            assert.equal(await page.locator('.kp-pages').count(),3);
            assert.equal(await page.locator('#bill tbody tr:visible').count(),10);
            await page.locator('#bill input').first().fill('999');
            await nav.getByRole('button',{name:lang==='si'?dict.Next:'Next',exact:true}).click();
            assert.equal(await page.locator('#bill input:visible').first().inputValue(),'10');
            await nav.locator('button[aria-pressed]').click();
            assert.equal(await page.locator('table.kp-compact').count(),1);
            await nav.locator('button').last().click();
            assert.equal(await page.locator('#bill tbody tr:visible').count(),3);
            assert.equal(await page.locator('#bill tfoot:visible').count(),1);
            assert.equal(await page.evaluate(()=>new FormData(document.querySelector('form')).getAll('amount').length),23);
            await page.evaluate(()=>{document.querySelectorAll('#bill input')[2].value='';document.querySelector('form').checkValidity()});
            assert.equal(await page.locator('#bill input:visible').first().inputValue(),'999');
            await nav.locator('select').selectOption('25');
            assert.equal(await page.locator('#bill tbody tr:visible').count(),23);
            assert.equal(await page.locator('#cal tbody:visible').count(),1);
            await page.locator('#cal + nav button').last().click();
            assert.equal(await page.locator('#cal tbody:visible').getAttribute('data-type'),'1');
            await page.evaluate(()=>{document.querySelectorAll('.care-unit').forEach((e,i)=>e.hidden=i<11);
                document.querySelector('#dynamic').innerHTML='<div class="av-grid">'+ '<article>Offer</article>'.repeat(13)+'</div>'});
            await page.locator('#dynamic nav').waitFor();
            assert.equal(await page.locator('.care-unit:visible').count(),1);
            assert.equal(await page.locator('.av-grid article:visible').count(),10);
            assert(await page.evaluate(()=>document.body.scrollWidth<=innerWidth));
            await page.evaluate(() => {
                const groups = document.createElement('section');
                groups.id = 'groups';
                groups.innerHTML = '<table><tbody>' + '<tr><td>Rate</td></tr><tr data-line-detail><td>Breakdown</td></tr>'.repeat(13) + '</tbody></table>' +
                    '<p data-page-row>Group A</p>'.repeat(11) + '<p data-page-secondary>Group B</p>'.repeat(14);
                document.querySelector('main').append(groups);
            });
            await page.locator('#groups table + nav button').last().click();
            assert.equal(await page.locator('#groups tr:visible').count(),6);
            assert.equal(await page.locator('#groups tr[data-line-detail]:visible').count(),3);
            await page.locator('#groups [data-page-row] + nav button').last().click();
            assert.equal(await page.locator('#groups [data-page-row]:visible').count(),1);
            assert.equal(await page.locator('#groups [data-page-secondary]:visible').count(),10);
            await page.emulateMedia({media:'print'});
            assert.equal(await page.locator('#cal tr[data-unit]:visible').count(),20);
            assert.equal(await page.locator('.kp-pages:visible').count(),0);
            assert.deepEqual(errors,[]);
            console.log(width,lang,'passed');
            await page.close();
        }
    } finally {await browser.close();}
})().catch(e=>{console.error(e);process.exitCode=1});
