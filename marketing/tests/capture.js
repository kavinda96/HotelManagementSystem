// Offline captures only. Never take a URL, staff session, or database as input.
import { orchidDocument, overview, assertOrchid } from './orchid-fixture.js'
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
  const errors = []
  p.on('pageerror', (e) => errors.push(e.message))
  p.setDefaultTimeout(5000)
  await p.clock.setFixedTime(new Date('2027-02-02T04:15:00Z'))
  let html, route
  await p.route('**/*', async (r) => {
    const u = new URL(r.request().url())
    if (u.origin !== 'https://example.invalid') return r.abort()
    if (r.request().isNavigationRequest() && !u.search)
      return r.fulfill({ contentType: 'text/html', body: html })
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
    if (/^\/(guest|js|orchid|css|lib)\//.test(u.pathname)) return r.fulfill({ path: root + u.pathname })
    return r.abort()
  })
  async function snap(name) {
    if (route) {
      await assertOrchid(p, route)
      if (errors.length) throw Error(errors.join(' · '))
      await p.mouse.move(0, 0)
      await p.evaluate(() => window.scrollTo(0, 0))
      if (width > 767) {
        const height = await p.evaluate(() => document.documentElement.scrollHeight)
        if (height > p.viewportSize().height) await p.setViewportSize({ width, height })
      }
      await p.waitForFunction(
        () =>
          parseInt(getComputedStyle(document.documentElement).getPropertyValue('--bar')) ===
          document.querySelector('#mainnavbar').offsetHeight,
      )
      await p.evaluate(() => new Promise((done) => requestAnimationFrame(() => requestAnimationFrame(done))))
      if (
        await p.evaluate(
          () =>
            document.querySelector('#mainnavbar').getBoundingClientRect().bottom >
            document.querySelector('#keeper-main').getBoundingClientRect().top + 1,
        )
      )
        throw Error('Header covers ' + name)
    }
    console.log(name, width)
    const dest = 'public/previews/' + name + (width < 500 ? '-mobile' : '') + '.webp'
    await p.evaluate(() => document.fonts.ready)
    execFileSync('convert', ['png:-', '-quality', '90', dest], {
      input: await p.screenshot({ animations: 'disabled', caret: 'hide', fullPage: !!route }),
    })
  }
  for (const theme of ['ocean', 'garden']) {
    html = file('tests/capture/results/' + theme + '.html')
    await p.goto('https://example.invalid')
    await snap(theme)
  }
  // The actual React entrypoint must mount. No preset body classes or styles.
  async function mount(path, body) {
    await p.setViewportSize({ width, height: width < 768 ? 844 : path === '/Homepage/Index' ? 1090 : 800 })
    route = path
    html = orchidDocument(route, body)
    await p.goto('https://example.invalid' + route.replace(/\/Index$/, ''))
    await assertOrchid(p, route)
  }
  await mount('/Homepage/Index', overview(file('tests/capture/results/Overview.html')))
  await snap('overview')
  await p.locator('.orchid-theme').click()
  await p.locator('body[data-orchid=dark]').waitFor()
  await snap('evening')
  await p.locator('.orchid-theme').click()
  await p.locator('body[data-orchid=light]').waitFor()
  await mount('/Calender/CalenderView', file('tests/capture/results/Calendar.html'))
  await snap('calendar')
  let fragment = razor('Reserve/Builder')
    .split('<section class="ops"')[1]
    .split('<partial')[0]
    .replace(/@if.*|@Html.*/g, '')
    .replace('@arrivalIso', '2027-02-04')
    .replace('@departureIso', '2027-02-12')
  const builder = '<section class="ops"' + fragment.replace('@PropertyClock.HotelTimeZoneId', 'Asia/Colombo')
  await mount('/Reserve/Builder', builder + '</div></fieldset></section>')
  await p.evaluate(() =>
    ['LKR', 'Any', 'Standard', 'Fewest rooms', 'Any', 'Direct'].forEach((v, i) =>
      document.querySelector('#' + ['d5', 'd7', 'd8', 'd9', 'preferred', 'source'][i]).add(new Option(v)),
    ),
  )
  await snap('builder')
  fragment = razor('Availability/_Combinations')
    .replace('@start', '2027-02-04')
    .replace('@end', '2027-02-12')
    .split('<summary>')[1]
    .split('</form>')[0]
    .replace(
      /@Input\("([^"]+)".*?\)/g,
      (_, key) => ({ start: '2027-02-04', end: '2027-02-12', adults: '2', minimum: '1' })[key] || '',
    )
  const av = razor('Availability/Index')
  const avHeading = av.match(/<header class="av-row">[\s\S]*?<\/header>/)[0].replace(/@if.*|[{}]/g, '')
  const avForm = av
    .split('<form id="avSearch"')[1]
    .split('<partial')[0]
    .replaceAll('@today', '2027-02-02')
    .replaceAll('@tomorrow', '2027-02-03')
  await mount(
    '/Availability/Index',
    '<section class="av" id="inventorySearch">' +
      avHeading +
      '<details class="av-panel" open><summary>' +
      fragment +
      '</form></details><form id="avSearch"' +
      avForm +
      '</form></section>',
  )
  await snap('search')
  fragment = razor('Reserve/_VoucherImport').split('id="voucherImport"')[1].replace('~/', '/')
  const quick = razor('Reserve/Create')
    .match(/<header class="op-head">[\s\S]*?<\/header>/)[0]
    .replace(/@if.*|[{}]/g, '')
  const fields = razor('Reserve/Create')
    .split('<form method="post" data-create-reservation>')[1]
    .split('@if(Model.Split==null)')[0]
    .replaceAll('readonly="@(Model.Split!=null)"', '')
    .replace('id="checkInDate"', 'type="date" id="checkInDate" value="2027-02-04"')
    .replace('id="checkOutDate"', 'type="date" id="checkOutDate" value="2027-02-06"')
    .replace('<input asp-for="Reservations.GuestCount"', '<input type="number" value="2"')
  await mount(
    '/Reserve/Create',
    '<div class="ops quick">' +
      quick +
      '<details id="voucherImport" data-hotel="Sample Hotel" ' +
      fragment +
      '<form data-create-reservation>' +
      fields +
      '</section><div hidden><input name=__RequestVerificationToken value=test><select id="planId"><option value="123">Breakfast · BB v1</option></select><select id="Reservations_ThirdPartyHandlerId"><option value=""></option><option value="1">Ceylon Experiences</option></select></div></form></div>',
  )
  await p.click('#voucherImport summary')
  await snap('import')
  const test = file('../tests/browser/voucher-import.cjs')
  const sample = test.slice(test.indexOf('function sample'), test.indexOf('(async()=>'))
  const buffer = execFileSync(process.execPath, ['-e', sample + ';process.stdout.write(sample())'])
  await p.setInputFiles('input[type=file]', { name: 'example.pdf', mimeType: 'application/pdf', buffer })
  await p.waitForSelector('[data-review]:visible', { timeout: 4000 })
  await p.waitForFunction(() => document.querySelector('[data-key=category]').value === '123', null, {
    timeout: 4000,
  })
  await snap('voucher')
  await mount('/Reserve/Care', file('tests/capture/results/Care.html'))
  await p.addScriptTag({ path: root + 'js/housekeeping.js' })
  await p.locator('.care-tools output').filter({ hasText: '8 of 8 shown' }).waitFor({ timeout: 2000 })
  await snap('care')
  await mount('/Reserve/Blocks', file('tests/capture/results/Blocks.html'))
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
  await snap('blocks')

  // Exercise the actual quote renderer, isolated from the application's request handlers.
  const desk = file(root + 'js/desk.js').replaceAll('\r\n', '\n')
  function between(start, end) {
    const from = desk.indexOf(start),
      to = desk.indexOf(end, from)
    if (from < 0 || to < 0) throw Error('Review the room comparison renderer.')
    return desk.slice(from, to)
  }
  const choices = razor('Reserve/Builder').match(/<div id="choices"[^>]*><\/div>/)[0]
  const top = builder
    .split('<fieldset')[0]
    .replace('aria-current="step"', 'class="passed"')
    .replace('<li>Choose rooms', '<li aria-current="step">Choose rooms')
  await mount('/Reserve/Builder', top + choices + '</section>')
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
  await snap('suggestions')
  await p.close()
}
await browser.close()
