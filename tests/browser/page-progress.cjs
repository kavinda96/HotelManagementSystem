// Run with node tests/browser/page-progress.cjs from the repository root.
const { chromium } = require('playwright');
const assert = require('node:assert/strict');
const fs = require('node:fs/promises');

(async () => {
    const browser = await chromium.launch(process.env.CHROMIUM_PATH
        ? { executablePath: process.env.CHROMIUM_PATH } : {});
    try {
        const page = await browser.newPage({ reducedMotion: 'reduce' });
        const root = 'RazorPagesMovie/';
        const layout = await fs.readFile(root + 'Pages/Shared/_Layout.cshtml', 'utf8');
        const occasions = await fs.readFile(root + 'Pages/Occasions.cshtml', 'utf8');
        const bar = layout.match(/<div id="loadingOverlay"[^]*?<\/div>/)[0];
        const form = occasions.match(/<form [^>]*data-keeper-confirm="Retire[^>]*>/)[0];
        await page.setContent(bar + form + '<button name="retire" value="7">Retire</button></form>');
        await page.addScriptTag({ path: root + 'wwwroot/js/keeper-dialog.js' });
        await page.addStyleTag({ path: root + 'wwwroot/css/site.css' });
        await page.addScriptTag({ path: root + 'wwwroot/js/site.js' });
        const progress = page.locator('#loadingOverlay');
        const visible = async expected => {
            await page.waitForTimeout(260);
            assert.equal(await progress.isVisible(), expected);
        };
        await page.evaluate(() => {
            window.attempts = [];
            document.addEventListener('submit', e => {
                e.preventDefault();
                attempts.push(e.submitter.value);
            }, {once: true});
        });
        await page.click('form button');
        await page.keyboard.press('Escape');
        await visible(false);
        assert.deepEqual(await page.evaluate(() => attempts), []);
        await page.click('form button');
        await page.click('dialog[open] button:last-child');
        await visible(false);
        assert.deepEqual(await page.evaluate(() => attempts), ['7']);
        await page.evaluate(() => {
            document.querySelector('form').removeAttribute('data-keeper-confirm');
        });
        await page.evaluate(() => {
            const form = document.querySelector('form');
            form.dispatchEvent(new SubmitEvent('submit', { bubbles: true, cancelable: true }));
        });
        await visible(true);
        assert.equal(await progress.evaluate(el => getComputedStyle(el, '::after').animationName), 'none');
        await page.evaluate(() => dispatchEvent(new PageTransitionEvent('pageshow', { persisted: true })));
        await visible(false);
        await page.evaluate(() => {
            const first = pageProgress.begin();
            window.finish = pageProgress.begin();
            first();
            first();
        });
        await visible(true);
        await page.evaluate(() => finish());
        await visible(false);
        await page.clock.install();
        await page.evaluate(() => pageProgress.begin());
        await page.clock.fastForward(31000);
        assert.equal(await progress.isVisible(), false);
        console.log('Page progress checks passed');
    } finally {
        await browser.close();
    }
})().catch(error => { console.error(error); process.exitCode = 1; });
