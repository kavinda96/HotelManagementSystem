import test from 'node:test'
import assert from 'node:assert/strict'
import { readFileSync, existsSync } from 'node:fs'
import { guestDue, nights, finances, available, grid } from '../public/demos.js'
test('separate balances and whole-stay total', () => {
  assert.equal(guestDue(true), 2500)
  assert.equal(guestDue(false), 82500)
  assert.equal(
    nights(true).reduce((a, b) => a + b),
    10000,
  )
  assert.equal(
    nights(false).reduce((a, b) => a + b),
    13000,
  )
  assert.equal(finances(1).profit, 224000)
  assert.equal(finances(0).net, 115000)
})
test('linked availability and calendar', () => {
  assert.deepEqual(available(2), [false, false, true, true, true])
  assert.ok(available(1).every((x) => !x))
  assert.match(grid(0, 0), /Amelia Clarke/)
})
test('unique metadata, canonical, structured data, internal links and assets', () => {
  const titles = new Set(),
    descs = new Set()
  const urls = [...readFileSync('dist/sitemap.xml', 'utf8').matchAll(/<loc>(.*?)<\/loc>/g)].map((x) => x[1])
  assert.ok(urls.length >= 30)
  for (const url of urls) {
    const html = readFileSync('dist' + new URL(url).pathname + 'index.html', 'utf8')
    assert.ok(html.includes('rel="canonical" href="' + url + '"'))
    assert.equal(html.match(/<h1>/g).length, 1)
    titles.add(html.match(/<title>(.*?)<\/title>/)[1])
    descs.add(html.match(/name="description" content="(.*?)"/)[1])
    JSON.parse(html.match(/ld\+json">(.*?)<\/script>/)[1])
    for (const [, v] of html.matchAll(/(?:href|src)="([^"]+)"/g)) {
      const u = new URL(v, url)
      const file = 'dist' + u.pathname + (u.pathname.endsWith('/') ? 'index.html' : '')
      assert.ok(existsSync(file), file)
      if (u.hash) assert.ok(readFileSync(file, 'utf8').includes('id="' + u.hash.slice(1) + '"'))
    }
  }
  assert.equal(titles.size, urls.length)
  assert.equal(descs.size, urls.length)
})
import { simulation } from '../public/demos.js'
test('manual allocation, duplicate voucher and transfer limits', () => {
  assert.match(simulation('rooms', 23), /32,500/)
  assert.match(simulation('voucher', 5), /already used/)
  assert.match(simulation('split', 1), /83,000/)
  assert.match(simulation('stock', 2), /28 towels/)
})
