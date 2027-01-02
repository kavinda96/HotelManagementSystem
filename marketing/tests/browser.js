import { chromium } from 'playwright'
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs'
import assert from 'node:assert/strict'
const browser = await chromium.launch({ executablePath: process.env.CHROMIUM_PATH })
const base = 'http://127.0.0.1:3000'
const routes = [
  ...readFileSync('dist/sitemap.xml', 'utf8').matchAll(/<loc>https:\/\/keeper.lk(.*?)<\/loc>/g),
].map((x) => x[1])
const issues = []

const dir = 'results/shots'
mkdirSync(dir, { recursive: true })
const page = await browser.newPage({ reducedMotion: 'reduce' })
page.setDefaultTimeout(5000)
page.on('pageerror', (e) => issues.push(String(e)))
page.on('response', (r) => {
  if (r.status() >= 400) issues.push(r.url())
})
page.on('request', (r) => {
  if (!r.url().startsWith(base) && !r.url().startsWith('blob:')) issues.push(r.url())
})
const go = (path) => page.goto(base + path)
const testLayout = async (w, path) => {
  const bad = await page.evaluate(async () => {
    await document.fonts.ready
    return document.documentElement.scrollWidth > innerWidth + 1
      ? [
          document.documentElement.scrollWidth,
          ...[...document.querySelectorAll('body *')]
            .filter((x) => x.getBoundingClientRect().right > innerWidth + 1 && !x.closest('.tableWrap'))
            .slice(0, 4)
            .map((x) => x.className),
        ]
      : null
  })
  if (bad) issues.push([path, w, bad])
}
try {
  for (const path of process.env.FAST ? [] : routes) {
    const slug = path.replaceAll('/', '-')
    await go(path)
    for (const width of [1440, 1920, 1024, 768, 375, 390]) {
      await page.setViewportSize({ width, height: width < 700 ? 844 : 950 })
      await testLayout(width, path)
      if ([1440, 390].includes(width) || path === '/') {
        await page.evaluate(async () => {
          await Promise.all(
            [...document.images].map((i) => {
              i.loading = 'eager'
              return i.decode().catch(() => null)
            }),
          )
        })
        await page.screenshot({
          path: dir + '/' + width + slug + '.jpg',
          type: 'jpeg',
          quality: 80,
          fullPage: true,
        })
      }
    }
    {
      await page.evaluate(readFileSync('node_modules/axe-core/axe.min.js', 'utf8'))
      const violations = await page.evaluate(async () =>
        (
          await axe.run({ runOnly: { type: 'tag', values: ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa'] } })
        ).violations.map((i) => [i.id, i.nodes.slice(0, 3).map((n) => [n.target, n.failureSummary])]),
      )
      if (violations.length) issues.push([path, violations])
    }
    console.log(path)
  }
  writeFileSync('results/issues.json', JSON.stringify(issues, null, 2))
  const click = (sel) => page.locator(sel).first().click()
  await page.setViewportSize({ width: 390, height: 844 })
  await go('/')
  await page.focus('#toggle')
  await page.keyboard.press('Enter')
  assert.ok(await page.locator('#nav button:focus').count())
  await click('.menu button')
  await page.keyboard.press('Escape')
  assert.equal(await page.locator('.panel:visible').count(), 0)
  await page.keyboard.press('Escape')
  assert.ok(await page.locator('[data-view=overview]').isVisible())
  await click('[data-show=evening]')
  await click('[data-view=evening]')
  await page.locator('dialog[open] img').evaluate((el) => el.decode())
  assert.ok((await page.locator('dialog img').getAttribute('src')).endsWith('evening-mobile.webp'))
  await page.keyboard.press('Escape')
  await click('[data-show=overview]')
  await click('[data-show=try]')
  await click('[data-week="1"]')
  assert.match(await page.innerText('.grid-top'), /9/)
  await click('[data-stay="0"]')
  await click('.detail button')
  await click('[data-new]')
  await click('.newDemo .option:nth-of-type(2)')
  await click('[data-new]')
  assert.equal(await page.locator('.gallery .shot').count(), 12)
  for (const width of [390, 1440]) {
    await page.setViewportSize({ width, height: 900 })
    for (const button of await page.locator('.gallery .shot').all()) {
      const id = await button.getAttribute('data-shot')
      await button.click()
      const img = page.locator('dialog[open] img')
      assert.ok((await img.getAttribute('src')).endsWith(id + (width === 390 ? '-mobile' : '') + '.webp'))
      await img.evaluate((el) => el.decode())
      await page.keyboard.press('Escape')
    }
  }
  await click('.menu button')
  await click('.mega a')
  await page.waitForURL('**/features/reservations/')
  await go('/demo/')
  for (const pick of await page.locator('[data-pick]').all()) {
    await pick.click()
    const id = await pick.getAttribute('data-pick')
    const sim = page.locator('[data-example]:visible .sim')
    const act = (name, key) =>
      sim
        .locator('[data-act="' + name + '"]' + (key == null ? '' : '[data-key="' + key + '"]'))
        .first()
        .click()
    const set = (key, v) => sim.locator('[data-set="' + key + '"]').selectOption(String(v))
    if (id === 'rooms') {
      for (let rank = 0; rank < 9; rank++) await set('rank', rank)
      await set('rank', 2)
      assert.match(await sim.innerText(), /33,000/)
      await set('count', 1)
      assert.match(await sim.innerText(), /No fit/)
      await act('reset')
      await act('edit')
      for (const n of [101, 102, 404, 104, 105]) await act('unit', n)
      assert.match(await sim.locator('.selectedPlan').innerText(), /33,000/)
      await set('nights', 3)
      await set('access', 1)
      assert.ok(await sim.locator('.match').count())
    } else if (id === 'care') {
      const find = sim.getByRole('searchbox')
      await find.fill('bed 2')
      assert.equal(await sim.locator('.careRow:visible').count(), 1)
      await act('clean', 3)
      assert.equal(await find.inputValue(), 'bed 2')
      await find.fill('000')
      assert.ok(await sim.locator('.noRooms').isVisible())
      await find.fill('')
      await act('clean', 0)
      await act('mode', 1)
      await act('inspect', 0)
      await act('mode', 2)
      await act('move')
      assert.match(await sim.innerText(), /Transfer complete/)
      await set('filter', 2)
      assert.match(await sim.innerText(), /101/)
      await act('reset')
    } else if (id === 'voucher') {
      await act('stage', 1)
      await act('duplicate', 1)
      assert.equal(await sim.locator('.next').count(), 0)
      await act('duplicate', 0)
      await set('meal', 0)
      assert.equal(await sim.locator('.next').count(), 0)
      await set('meal', 1)
      await act('stage', 2)
      await sim.locator('.verify input').check()
      await act('stage', 3)
      await act('stage', 4)
      assert.match(await sim.innerText(), /Sample complete/)
    } else if (id === 'split') {
      for (let i = 1; i < 5; i++) await act('stage', i)
      assert.match(await sim.innerText(), /83,000/)
      await act('reset')
    } else if (id === 'villa') {
      await act('bed', 2)
      assert.match(await sim.innerText(), /Whole villa · Blocked/)
      await act('mode', 1)
      assert.equal(await sim.locator('.bedPlan :disabled').count(), 3)
    } else if (await sim.locator('.advance').count()) {
      const n = await sim.locator('.steps i').count()
      for (let i = 1; i <= n; i++) {
        assert.equal(await sim.locator('.done').count(), i)
        await sim.locator('.advance').click()
      }
    } else {
      await sim.locator('[data-value]').nth(1).click()
      const body = await sim.innerText()
      const expected = {
        payer: '82,500',
        external: '10,000',
        finance: '224,000',
        villa: 'Blocked',
        rooms: '33,500',
        web: 'Connect my existing website',
        outlook: '13 of 20',
      }
      if (expected[id]) assert.ok(body.includes(expected[id]), body)
    }
  }
  await go('/help/')
  await click('[data-lang=si]')
  await page.fill('#search', 'පවුලකට')
  assert.equal(await page.locator('.guides details:visible').count(), 1)
  await click('.guides summary:visible')
  assert.ok(await page.locator('ol[lang=si]:visible').count())
  await page.fill('#search', '')
  await page.selectOption('#topic', 'Housekeeping')
  assert.equal(await page.locator('.guides details:visible').count(), 4)
  await go('/solutions/housekeeping/')
  await click('.product a[href*="request-demo"]')
  await page.waitForURL('**/request-demo/?feature=housekeeping*')
  await page.locator('#plan [type=submit]:enabled').waitFor()
  assert.equal(await page.locator('[name=Features]:checked').count(), 4)
  await go('/booking-api/')
  await click('a[href*="option=api"]')
  await page.waitForURL('**/pricing/?option=api')
  await page.locator('#plan [type=submit]:enabled').waitFor()
  const field = (name) => page.locator('[name="' + name + '"]').first()
  assert.equal(await field('Website option').inputValue(), 'api')
  await click('#plan [type=submit]')
  assert.ok(await page.locator('#draft').isHidden())
  for (const [key, value] of Object.entries({
    'Property name': 'Sample Villa',
    Rooms: '4',
    'Contact person': 'Sample',
    'Contact email': 'guest@example.invalid',
    'Contact number': 'not a number',
  }))
    await field(key).fill(value)
  await field('Property type').selectOption('hostels')
  await field('Preferred demo').selectOption('online')
  await field('Features').check()
  assert.equal(
    await page
      .locator('#plan :invalid')
      .evaluateAll((nodes) => nodes.filter((n) => n.tagName === 'INPUT').length),
    2,
  )
  await field('Contact number').fill('+94 77 000 0000')
  await field('Beds').fill('8')
  await click('#plan [type=submit]')
  assert.match(await page.innerText('#draft'), /Booking API only/)
  const download = page.waitForEvent('download')
  await click('#download')
  assert.equal((await download).suggestedFilename(), 'KEEPER-enquiry.txt')
  const mail = page.waitForEvent('download')
  await click('#emailDraft')
  const raw = readFileSync(await (await mail).path(), 'utf8')
  assert.doesNotMatch(raw, /^To:/im)
  assert.match(Buffer.from(raw.split('\r\n\r\n')[1], 'base64').toString(), /Sample Villa/)
  await page.setViewportSize({ width: 375, height: 850 })
  await go('/demo/#care')
  await page.selectOption('[data-tour]', 'rooms')
  await testLayout(375, 'manual plan')
  assert.ok(await page.locator('[data-example=rooms]').isVisible())
  assert.deepEqual(issues, [])
  console.log('Browser checks passed')
} finally {
  writeFileSync('results/issues.json', JSON.stringify(issues, null, 2))
  await browser.close()
}
