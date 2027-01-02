// A static document fixture for the application's own Orchid React entrypoint.
// Load only reviewed markup and local assets. No staff process, auth or API request.
import { readFileSync } from 'node:fs'
import assert from 'node:assert/strict'

const read = (name) =>
  readFileSync('../RazorPagesMovie/Pages/' + name + '.cshtml', 'utf8').replaceAll('\r\n', '\n')
const layout = read('Shared/_Layout')
const destinations = [
  ...read('Shared/_PropertyNavigation').matchAll(/\("([^"]+)","([^"]+)","([^"]+)",null,(?:true|false)\)/g),
]
const methods = [
  ...read('Shared/_NewReservation').matchAll(
    /<a asp-page="([^"]+)" asp-area="">@DeskText\["([^"]+)"\]<\/a>/g,
  ),
]
const logout = layout
  .match(/<button type="submit" class="nav-link btn btn-link text-dark">.*?<\/button>/)[0]
  .replace('@DeskText["Logout"]', 'Logout')
const navbar = layout.match(/<nav class="navbar .*?id="mainnavbar">/)[0]
const sidebar = layout.match(/<nav class="sidebar-left .*?aria-label="Main navigation">/)[0]
const styles = [
  'lib/bootstrap/dist/css/bootstrap.min',
  'css/site',
  'css/layout',
  'orchid/navigation',
  'css/desk-colour',
  'css/staff-tables',
  'css/keeper-dialog',
  'css/desk-ui',
  'css/grid-pages',
  'css/front-desk',
]
const url = (route) => route.replace(/\/Index$/, '')
const encode = (data) => JSON.stringify(data).replaceAll('&', '&amp;').replaceAll('"', '&quot;')
function navigation(route) {
  const main = methods.some(([, path]) => route === path) ? '/Reserve/Index' : route
  const links = destinations.filter(([, group]) =>
    ['Workspace', 'Reservations', 'Guests', 'Housekeeping'].includes(group),
  )
  return (
    '<div class="keeper-menu"><details class="keeper-new"><summary>+ New reservation</summary>' +
    methods.map(([, path, label]) => '<a href="' + path + '">' + label + '</a>').join('') +
    '</details>' +
    [...new Set(links.map(([, group]) => group))]
      .map(
        (name) =>
          '<details data-section="' +
          name +
          '"><summary>' +
          name +
          '</summary>' +
          links
            .filter(([, group]) => group === name)
            .map(
              ([, group, path, label]) =>
                '<a data-page="' +
                path +
                '" href="' +
                url(path) +
                '" ' +
                (main === path ? 'aria-current="page"' : '') +
                '>' +
                label +
                '</a>',
            )
            .join('') +
          '</details>',
      )
      .join('') +
    '</div>'
  )
}

export function orchidDocument(route, body) {
  const extra = route.startsWith('/Reserve/')
    ? 'operations'
    : route.startsWith('/Availability/')
      ? 'availability'
      : route.startsWith('/Homepage/')
        ? 'dashboard'
        : null
  const css = [...styles, ...(extra ? ['css/' + extra] : [])]
    .map((path) => '<link rel="stylesheet" href="/' + path + '.css">')
    .join('')
  const feed = encode({ scope: 'sample', items: [], unavailable: false })
  return (
    '<!doctype html><html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">' +
    css +
    '<script type="module" src="/orchid/navigation.js"></script><script defer src="/js/front-desk.js"></script></head><body>' +
    '<a class="orchid-skip" href="#keeper-main">Skip to content</a><header>' +
    navbar +
    '<div class="container-fluid">' +
    '<a class="navbar-brand" href="/Homepage">' +
    (route === '/Reserve/Create' ? 'Sample Hotel' : 'Palm House') +
    '</a>' +
    '<div data-orchid-shell="1" data-can-bill="yes" data-route="' +
    route +
    '" data-notifications="' +
    feed +
    '"></div>' +
    '<ul class="navbar-nav flex-row ms-auto"><li class="nav-item"><span class="nav-link text-dark d-none d-md-flex staff-greeting"><bdi>Hello!</bdi></span></li>' +
    '<li class="nav-item"><form data-logout="true">' +
    logout +
    '</form></li></ul></div></nav></header>' +
    sidebar +
    '<div data-orchid-rail></div>' +
    navigation(route) +
    '</nav>' +
    '<div class="content keeper-workspace"><main id="keeper-main" tabindex="-1" role="main" class="pb-3">' +
    '<nav class="keeper-trail" aria-label="Breadcrumb" hidden></nav><div data-reservation-tools></div>' +
    body +
    '</main></div><script src="/js/workspace.js"></script></body></html>'
  )
}

// The structure and queue contract come from Homepage/Index.cshtml.
export function overview(plan) {
  const rows = [...plan.matchAll(/<tr data-room-id="(\d+)" data-unit="(\d+)">/g)]
  const stays = [...plan.matchAll(/<a class="stay [^>]+>/g)].map(([item]) => {
    const attr = (name) => item.match(new RegExp('data-' + name + '="([^"]*)"'))?.[1]
    const id = Number(attr('ref'))
    return {
      id,
      guest: attr('guest'),
      rooms: attr('room'),
      url: '/Billing?id=' + id,
      arrival: attr('arrival'),
      departure: attr('departure'),
      state: attr('state'),
    }
  })
  assert.equal(stays.length, 14)
  const today = '2027-02-02'
  const inside = stays.filter((s) => s.state === '1')
  const queue = (label, key, entries) => ({
    label,
    count: entries.length,
    url: '/Reserve?' + key + '=true',
    stays: entries.slice(0, 5),
  })
  const conditions = rows.map(([, , number]) => ({
    number,
    state: inside.some((s) => s.rooms === number)
      ? 'Occupied'
      : number === '101'
        ? 'Dirty'
        : number === '103'
          ? 'Clean'
          : 'Inspected',
  }))
  const data = {
    date: 'Tue, 02 Feb 2027',
    total: conditions.length,
    conditions,
    care: '/Reserve/Care',
    queues: [
      queue(
        'Arrivals',
        'arrivals',
        stays.filter((s) => s.state === '0' && s.arrival === today),
      ),
      queue(
        'Departures',
        'departures',
        inside.filter((s) => s.departure === today),
      ),
      queue('In house', 'inHouse', inside),
    ],
  }
  const markup = read('Homepage/Index').match(/<div class="orchid-overview">[\s\S]*?<\/aside>\s*<\/div>/)[0]
  return markup
    .replace('<partial name="_RoomPlan" model="plan" />', () => plan)
    .replace(/data-desk="[^"]+"/, () => 'data-desk="' + encode(data) + '"')
}

export async function assertOrchid(page, route) {
  await page.locator('body.orchid-active[data-orchid] .orchid-theme').waitFor({ timeout: 5000 })
  const desktop = page.viewportSize().width >= 768
  const rail = page.locator('.orchid-rail')
  assert.equal(await rail.count(), 1)
  assert.equal(await rail.locator('a').count(), 5)
  assert.ok(await page.locator('.keeper-menu').isHidden())
  assert.ok(await page.locator(desktop ? '.orchid-rail' : '.orchid-pages').isVisible())
  assert.ok(await page.locator('.orchid-book').isVisible())
  assert.equal(await page.locator('[data-orchid-shell]').getAttribute('data-route'), route)
  if (route.startsWith('/Reserve/')) {
    assert.equal(await page.locator('#keeper-main.orchid-reservations').count(), 1)
    if (route !== '/Reserve/Care')
      assert.equal(await page.locator('.rs-views a[aria-current=page]').count(), 1)
  }
  if (route === '/Homepage/Index') {
    assert.equal(await page.locator('.orchid-overview .op-switch button').count(), 3)
    assert.equal(await page.locator('.op-guest').count(), 2)
    assert.ok(await page.locator('.op-tiles').isVisible())
  }
  if (route === '/Homepage/Index' || route === '/Calender/CalenderView') {
    assert.equal(await page.locator('body.orchid-planning #planner [data-plan-tools] button').count(), 1)
    assert.equal(await page.locator('#planner [data-unit]').count(), 12)
  }
}
