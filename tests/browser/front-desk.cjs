const assert = require('node:assert/strict');
const { chromium } = require('playwright');
const dir = 'RazorPagesMovie/wwwroot/';
(async () => {
  const browser = await chromium.launch({executablePath: process.env.CHROMIUM_PATH});
  try {
    const page = await browser.newPage({viewport:{width:320,height:740}});
    page.setDefaultTimeout(5000);
    const errors = [];
    page.on('pageerror', e => errors.push(e.message));
    const fixture = '<main id="keeper-main" data-preferences="hotel-a"><section id="hotel-brand"><form>' +
      '<input name="value" type="hidden" value="keep"><img hidden><input type="file"><button type="button">Remove</button>' +
      '<p role="status"></p><button type="submit">Save</button></form></section>' +
      '<table><tbody>' + '<tr><td>Demo</td></tr>'.repeat(13) + '</tbody></table></main>';
    await page.route('https://desk.test/**',route=>route.fulfill({contentType:'text/html',body:fixture}));
    async function load(scope) {
      await page.goto('https://desk.test/desk');
      await page.locator('main').evaluate((el,id)=>el.dataset.preferences=id,scope);
      for(const name of ['front-desk','grid-pages']) {
        await page.addStyleTag({path:dir+'css/'+name+'.css'});
        await page.addScriptTag({path:dir+'js/'+name+'.js'});
      }
    }
    await load('a');
    const input = page.locator('input[type=file]');
    await input.setInputFiles({name:'bad.png',mimeType:'image/png',buffer:Buffer.from('bad')});
    await page.waitForSelector('[role=status]:not(:empty)');
    await page.waitForFunction(()=>document.querySelector('[role=status]').textContent.startsWith('Select'));
    assert.equal(await page.locator('[name=value]').inputValue(),'keep');
    const png = await page.evaluate(()=>document.createElement('canvas').toDataURL().split(',')[1]);
    await input.setInputFiles({name:'mark.png',mimeType:'image/png',buffer:Buffer.from(png,'base64')});
    await page.waitForSelector('img:visible');
    assert.equal((await page.locator('[name=value]').inputValue()).length,49152);
    await page.getByText('Remove',{exact:true}).click();
    assert.equal(await page.locator('[name=value]').inputValue(),'remove');
    await page.locator('.kp-pages select').selectOption('5');
    await page.locator('[aria-pressed]').click();
    await load('a');
    assert.equal(await page.locator('tr:visible').count(),5);
    assert.equal(await page.locator('table.kp-compact').count(),1);
    await load('b');
    assert.equal(await page.locator('tr:visible').count(),10);
    assert.equal(await page.locator('table.kp-compact').count(),0);
    assert.deepEqual(errors,[]);
    console.log('Brand preview and preference isolation passed');
  } finally {await browser.close();}
})().catch(e=>{console.error(e);process.exitCode=1});
