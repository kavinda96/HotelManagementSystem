// Exercise the real controller and CSS against a synthetic read-only server response.
const { chromium } = require('playwright');
const assert = require('node:assert/strict');
const path = require('node:path');
const asset = name => path.join(__dirname, '../../RazorPagesMovie/wwwroot', name);

(async () => {
  const browser = await chromium.launch({ executablePath: process.env.CHROMIUM_PATH });
  try {
    const page = await browser.newPage();
    const errors = [];
    page.on('pageerror', error => errors.push(error.message));
    await page.route('http://localhost/**', route => {
      const id = new URL(route.request().url()).searchParams.get('id');
      if (!id) return route.fulfill({contentType:'text/html',body:`
        <style>*{box-sizing:border-box} body,button{font:16px sans-serif}</style>
        <button data-open-stay="42">Guest</button><button data-open-stay="43">Other guest</button>
        <div class="kg"><dialog id="stay-drawer" data-url="/Reserve?handler=Drawer" data-failure="Unavailable" data-retry="Retry">
        <div class="kg-bar">Reservation details<button data-dismiss>Close</button></div>
        <div data-detail></div></dialog></div>`});
      if (id !== '42') return route.fulfill({status:403});
      return route.fulfill({contentType:'text/html',body:`
        <div data-stay-card="42">
          <div class="stay-scroll">
            <section class="kg-lead"><h2>Test guest</h2></section>
            <div style="height:1200px"></div>
            <form class="stay-change" hidden><input name="Direction" type="hidden">
              <input type="date" name="Departure">
              <label><select name="Payer" required><option value="">Choose</option><option value="Partner">Partner</option><option value="Guest">Guest</option></select></label>
              <label><input name="Reason"></label>
            </form>
          </div>
          <div class="stay-actions" hidden id="stay-options">
            <button data-change="Extend" data-min="2027-01-06" data-max="2028-01-01">Extend stay</button>
            <button data-change="Shorten" data-min="2027-01-02" data-max="2027-01-04">Shorten stay</button>
          </div>
          <div class="stay-bar"><button aria-controls="stay-options" aria-expanded="false">Actions</button>
          <a href="#billing" aria-label="View billing">Billing</a><a href="#checkout">Check out</a></div>
        </div>`});
    });
    await page.goto('http://localhost/');
    for (const name of ['keeper-grid','stay-drawer']) await page.addStyleTag({path:asset('css/'+name+'.css')});
    await page.addScriptTag({path:asset('js/stay-drawer.js')});
    for (const [width, height, theme] of [[320,568,'light'],[390,770,'dark'],[1280,720,'light'],[1440,900,'dark']]) {
      await page.setViewportSize({width,height});
      await page.evaluate(t => document.body.dataset.orchid=t,theme);
      await page.click('[data-open-stay="42"]');
      const actions = page.locator('[aria-controls="stay-options"]');
      await actions.waitFor();
      assert(await page.locator('.stay-bar').evaluate(b => b.getBoundingClientRect().bottom <= innerHeight && b.scrollWidth <= b.clientWidth));
      await actions.click();
      await page.keyboard.press('Escape');
      assert(await actions.evaluate(b => b === document.activeElement));
      await actions.click();
      await page.click('[data-change=Extend]');
      assert.equal(await page.inputValue('[name=Departure]'),'2027-01-06');
      assert.equal(await page.inputValue('[name=Payer]'),'');
      assert(await page.locator('[name=Reason]').evaluate(i => i.required));
      await actions.click();
      await page.click('[data-change=Shorten]');
      assert.equal(await page.inputValue('[name=Departure]'),'2027-01-04');
      assert.equal(await page.inputValue('[name=Payer]'),'Guest');
      await page.keyboard.press('Escape');
      await page.locator('dialog').waitFor({state:'hidden'});
      await page.click('[data-open-stay="43"]');
      await page.getByText('Retry').waitFor();
      assert.equal(await page.locator('[data-stay-card]').count(),0);
      await page.click('[data-dismiss]');
      console.log(width,theme,'passed');
    }
    assert.deepEqual(errors,[]);
  } finally { await browser.close(); }
})().catch(error => {console.error(error);process.exitCode=1;});
