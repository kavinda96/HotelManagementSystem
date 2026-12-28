// Shared UI fixtures only. No guest data, credentials or live requests.
const { chromium } = require('playwright');
const assert = require('node:assert/strict');
const assets = 'RazorPagesMovie/wwwroot/';

(async () => {
    const browser = await chromium.launch(process.env.CHROMIUM_PATH
        ? { executablePath: process.env.CHROMIUM_PATH } : {});
    try {
        for (const width of [320, 768, 1440]) for (const theme of ['light', 'dark']) {
            const page = await browser.newPage({ viewport: { width, height: 800 } });
            page.setDefaultTimeout(4000);
            const errors = [];
            page.on('pageerror', error => errors.push(error.message));
            await page.route('https://desk.test/**', route => route.fulfill({ contentType: 'text/html', body:
                '<html data-desk-colour="#05624f"><body class="orchid-active" data-orchid="' + theme + '">' +
                '<link rel="alternate" href="/desk-ui.css"><main id="keeper-main">' +
                '<p class="alert-success">Saved</p><form method="post">' +
                '<label for="room">Room</label><select id="room" class="form-select" name="room">' +
                Array.from({ length: 10 }, (_, i) => '<option>Unit ' + i + '</option>').join('') +
                '<optgroup disabled label="Off"><option>Unit 90</option></optgroup></select>' +
                '<input type="date" min="2026-01-01"><textarea></textarea><button>Save</button></form></main>' +
                '<aside id="desk-idle" hidden data-login="/login" data-timeout="40000">Idle</aside></body></html>' }));
            await page.goto('https://desk.test/Billing?id=42');
            await page.clock.install();
            for (const path of ['orchid/navigation.css', assets + 'css/desk-colour.css', assets + 'css/desk-ui.css'])
                await page.addStyleTag({ path });
            for (const file of ['desk-colour','desk-controls','keeper-dialog','desk-idle'])
                await page.addScriptTag({ path: assets + 'js/' + file + '.js' });
            assert.equal(await page.locator('.desk-toast').count(), 1);
            await page.getByText('Find', { exact: true }).click();
            await page.locator('.desk-options input').fill('Unit 9');
            assert.equal(await page.locator('.desk-options div button').count(), 1);
            assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth));
            await page.keyboard.press('Enter');
            assert.equal(await page.locator('#room').inputValue(), 'Unit 9');
            const dirty = () => page.evaluate(() => !dispatchEvent(new Event('beforeunload', { cancelable: true })));
            assert.equal(await dirty(), true);
            await page.evaluate(() => document.forms[0].reset());
            assert.equal(await dirty(), false);
            assert.deepEqual(await page.evaluate(() => {
                const post = () => document.forms[0].dispatchEvent(new SubmitEvent('submit', { bubbles:true, cancelable:true }));
                const pair = [post(), post()];
                dispatchEvent(new PageTransitionEvent('pageshow', { persisted:true }));
                return [...pair, post()];
            }), [true,false,true]);
            await page.clock.fastForward(31000);
            assert.equal(await page.isVisible('#desk-idle'), true);
            await page.keyboard.press('Shift');
            assert.equal(await page.isVisible('#desk-idle'), false);
            await page.fill('textarea','Unsaved');
            await page.clock.fastForward(41000);
            await page.waitForURL('**/login?*');
            assert.equal(new URL(page.url()).searchParams.get('returnUrl'), '/Billing?id=42');
            // A confirmed POST must carry the clicked handler without a leave prompt.
            if (width === 1440) {
                await page.addScriptTag({ path: assets + 'js/desk-controls.js' });
                await page.addScriptTag({ path: assets + 'js/keeper-dialog.js' });
                await page.evaluate(() => {
                    const form = document.forms[0];
                    form.dataset.keeperConfirm = 'Save changes?';
                    form.insertAdjacentHTML('beforeend','<input type="hidden" name="target" value="42">');
                    Object.assign(form.querySelector(':scope > button'), { name:'save', value:'yes' });
                });
                await page.fill('textarea', 'Edit');
                await page.getByText('Save', { exact:true }).click();
                await page.keyboard.press('Escape');
                assert.equal(await dirty(), true);
                await page.getByText('Save', { exact:true }).click();
                const post = page.waitForRequest(req => req.method() === 'POST');
                await page.locator('dialog[open] button:last-child').click();
                assert.equal(new URLSearchParams((await post).postData()).get('save'), 'yes');
            }
            assert.deepEqual(errors, []);
            console.log(width, theme, 'passed');
            await page.close();
        }
    } finally { await browser.close(); }
})().catch(error => { console.error(error); process.exitCode = 1; });
