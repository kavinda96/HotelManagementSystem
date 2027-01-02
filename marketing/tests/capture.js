// Offline captures only. Never take a URL, staff session, or database as input.
import { combinations, initialFamily } from '../public/allocation.js'
import { chromium } from 'playwright'
import { readFileSync as read } from 'node:fs'
import { execFileSync } from 'node:child_process'
const browser = await chromium.launch({ executablePath: process.env.CHROMIUM_PATH })
const file = (path) => read(path, 'utf8')
const root = '../RazorPagesMovie/wwwroot/'
const razor = (name) =>
  file('../RazorPagesMovie/Pages/' + name + '.cshtml').replaceAll(/@DeskText\["([^"]+)"\]/g, '$1')
for (const width of [1280, 390]) {
  const p = await browser.newPage({ viewport: { width, height: 800 } })
  let html
  await p.route('**/*', async (r) => {
    const u = new URL(r.request().url())
    if (u.origin !== 'https://example.invalid') return r.abort()
    if (u.pathname === '/' && !u.search) return r.fulfill({ contentType: 'text/html', body: html })
    if (u.pathname.startsWith('/media/')) return r.fulfill({ path: 'public/img/' + u.pathname.slice(7) })
    if (u.search === '?handler=Voucher')
      return r.fulfill({
        json: {
          duplicate: false,
          types: [{ id: '123', code: 'AC' }],
          manager: true,
          revision: 1,
          mapping: { category: '123', meal: 'BB' },
          routes: [],
        },
      })
    if (/^\/(guest|js|orchid)\//.test(u.pathname)) return r.fulfill({ path: root + u.pathname })
    return r.abort()
  })
  async function snap(name, locator = p) {
    const dest = 'public/previews/' + name + (width < 500 ? '-mobile' : '') + '.webp'
    await p.evaluate(() => document.fonts.ready)
    execFileSync('convert', ['png:-', '-quality', '90', dest], { input: await locator.screenshot() })
  }
  for (const theme of ['ocean', 'garden']) {
    html = file('tests/capture/results/' + theme + '.html')
    await p.goto('https://example.invalid')
    await snap(theme)
  }
  // English Razor fragments with fixture values, without Razor handlers or authentication.
  async function mount(body) {
    html =
      '<!doctype html><meta charset=utf-8><body class="orchid-active" data-orchid="light"><main id="keeper-main" class="container p-3"><section class="ops">' +
      body +
      '</section></main></body>'
    await p.goto('https://example.invalid')
    for (const path of [
      'lib/bootstrap/dist/css/bootstrap.min.css',
      'orchid/navigation.css',
      'css/operations.css',
      'css/availability.css',
      'css/desk-ui.css',
    ])
      await p.addStyleTag({ path: root + path })
  }
  let fragment = razor('Reserve/Builder')
    .split('<section class="ops"')[1]
    .split('<partial')[0]
    .replace(/@if.*|@Html.*/g, '')
    .replace('@arrivalIso', '2027-02-04')
    .replace('@departureIso', '2027-02-12')
  await mount('<section class="ops"' + fragment + '</div></fieldset></section>')
  await p.evaluate(() =>
    ['LKR', 'Any', 'Standard', 'Fewest rooms', 'Any', 'Direct'].forEach((v, i) =>
      document.querySelector('#' + ['d5', 'd7', 'd8', 'd9', 'preferred', 'source'][i]).add(new Option(v)),
    ),
  )
  await snap('builder', p.locator('main'))
  fragment = razor('Availability/_Combinations')
    .replace('@start', '2027-02-04')
    .replace('@end', '2027-02-12')
    .split('<summary>')[1]
    .split('</form>')[0]
    .replace(
      /@Input\("([^"]+)".*?\)/g,
      (_, key) => ({ start: '2027-02-04', end: '2027-02-12', adults: '2', minimum: '1' })[key] || '',
    )
  await mount(
    '<section class="av"><details class="av-panel" open><summary>' + fragment + '</form></details></section>',
  )
  await snap('search', p.locator('main'))
  fragment = razor('Reserve/_VoucherImport').split('id="voucherImport"')[1].replace('~/', '/')
  await mount(
    '<details id="voucherImport" data-hotel="Sample Hotel" ' +
      fragment +
      '<form data-create-reservation hidden><input name=__RequestVerificationToken value=test><select id="planId"><option value="123">Breakfast · BB v1</option></select><select id="Reservations_ThirdPartyHandlerId"><option value=""></option><option value="1">Ceylon Experiences</option></select></form>',
  )
  await p.click('summary')
  await snap('import', p.locator('main'))
  const test = file('../tests/browser/voucher-import.cjs')
  const sample = test.slice(test.indexOf('function sample'), test.indexOf('(async()=>'))
  const buffer = execFileSync(process.execPath, ['-e', sample + ';process.stdout.write(sample())'])
  await p.setInputFiles('input[type=file]', { name: 'example.pdf', mimeType: 'application/pdf', buffer })
  await p.waitForSelector('[data-review]:visible', { timeout: 4000 })
  await p.waitForFunction(() => document.querySelector('[data-key=category]').value === '123', null, {
    timeout: 4000,
  })
  await snap('voucher', p.locator('main'))
  await mount(file('tests/capture/results/Care.html'))
  await p.addScriptTag({ path: root + 'js/housekeeping.js' })
  await p.locator('.care-tools output').filter({ hasText: '8 of 8 shown' }).waitFor({ timeout: 2000 })
  await snap('care', p.locator('main'))
  await mount(file('tests/capture/results/Blocks.html'))
  for (const [name, value] of Object.entries({
    label: 'Garden wedding',
    start: '2027-02-04',
    end: '2027-02-06',
    hotelCutoff: '2027-01-29T12:00',
    adults: '2',
  }))
    await p.fill('[name=' + name + ']', value)
  await p.selectOption('[name=currency]', 'LKR')
  for (const room of [101, 102, 103]) await p.check('[name=units][value="' + room + '"]')
  await snap('blocks', p.locator('main'))

  // Exercise the actual quote renderer, isolated from the application's request handlers.
  const desk = file(root + 'js/desk.js').replaceAll('\r\n', '\n')
  function between(start, end) {
    const from = desk.indexOf(start),
      to = desk.indexOf(end, from)
    if (from < 0 || to < 0) throw Error('Review the room comparison renderer.')
    return desk.slice(from, to)
  }
  const choices = razor('Reserve/Builder').match(/<div id="choices"[^>]*><\/div>/)[0]
  await mount(choices)
  await p.addScriptTag({
    content: [
      "const value = i => ({2:'4',3:'6,9',4:'0'})[i];",
      between('function node(', 'function options('),
      between('function ages()', 'function remaining('),
      between('function render(parent,q)', "$('findLinked').onclick"),
    ].join('\n'),
  })
  const quotes = [2, 1].map((rank) => {
    const plan = combinations({ ...initialFamily(), rank })[0]
    let adult = 0,
      child = 4
    return {
      total: plan.total,
      request: { currency: 'LKR', rank: 'Nearby' },
      lines: plan.lines.map((r) => ({
        name: r.name,
        number: r.id,
        zone: String(r.floor),
        total: r.price,
        version: 1,
        warnings: [],
        input: {
          room: r.id,
          slots: [
            ...Array.from({ length: r.a }, () => ++adult),
            ...Array.from({ length: r.c }, () => ++child),
          ],
          beds: 0,
          cots: 0,
        },
        nights: [{ date: '2027-02-04', gross: r.price, includedTax: 0, supplement: 0, tariffVersion: 1 }],
      })),
    }
  })
  await p.evaluate((data) => {
    const target = document.querySelector('#choices')
    for (const q of data) button(render(target, q), 'Use combination', null)
  }, quotes)
  await snap('suggestions', p.locator('main'))
  await p.close()
}
await browser.close()
