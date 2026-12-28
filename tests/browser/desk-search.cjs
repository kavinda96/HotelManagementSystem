// Run from the repository root. All requests are intercepted in Chromium.
const { chromium } = require('playwright');
const assert = require('node:assert/strict');

(async () => {
    const browser = await chromium.launch(process.env.CHROMIUM_PATH
        ? { executablePath: process.env.CHROMIUM_PATH } : {});
    try {
        const page = await browser.newPage({ reducedMotion:'reduce' });
        page.setDefaultTimeout(5000);
        const requests = [];
        await page.route('**/*', route => {
            if (route.request().isNavigationRequest()) return route.fulfill({
                contentType:'text/html',
                body:`<body class="orchid-active"><main id="keeper-main">
                    <div id="loadingOverlay" hidden></div>
                    <section class="kg" data-grid="test">
                      <form class="kg-tools"><input name="q"><select name="pageSize"></select></form>
                      <div data-results>Initial</div>
                      <dialog><button data-dismiss>Close</button><div data-detail></div></dialog>
                    </section></main></body>`
            });
            requests.push(route);
        });
        await page.goto('https://keeper.test/Reserve');
        const root = 'RazorPagesMovie/wwwroot/';
        await page.addStyleTag({path:root+'css/desk-ui.css'});
        for (const file of ['site','keeper-grid']) await page.addScriptTag({path:root+'js/'+file+'.js'});
        const busy = page.locator('[data-results]');
        for (const query of ['first','second']) {
            await Promise.all([
                page.waitForRequest(r => r.url().includes('q='+query)),
                page.fill('[name=q]',query)
            ]);
            await page.waitForSelector('#loadingOverlay:not([hidden])', {state:'attached'});
            assert.equal(await busy.getAttribute('aria-busy'),'true');
            assert.equal(await busy.evaluate(el => getComputedStyle(el,'::after').animationName),'none');
        }
        await requests[1].fulfill({body:'<div data-results><footer><span>Latest</span></footer></div>'});
        await page.waitForSelector('[data-results]:not([inert]):not([aria-busy])');
        await requests[0].fulfill({body:'<div data-results><footer><span>Old</span></footer></div>'});
        assert.equal(await busy.innerText(),'Latest');
        assert.equal(await page.locator('#loadingOverlay').evaluate(el => el.hidden),true);
        console.log('Overlapping reservation search checks passed');
    } finally {
        await browser.close();
    }
})().catch(error => { console.error(error); process.exitCode = 1; });
