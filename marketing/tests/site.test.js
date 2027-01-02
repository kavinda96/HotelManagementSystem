import test from 'node:test'
import assert from 'node:assert/strict'
import { readFileSync, existsSync } from 'node:fs'
import { guestDue, nights, finances, grid } from '../public/demos.js'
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
  assert.match(examples.villa.draw({ mode: 2 }), /Whole villa · Blocked/)
  assert.doesNotMatch(examples.villa.draw({ mode: 1 }), />Open</)
  assert.match(grid(0, 0), /Amelia Clarke/)
})
test('unique metadata, canonical, structured data, internal links and assets', () => {
  const titles = new Set(),
    descs = new Set()
  const urls = [...readFileSync('dist/sitemap.xml', 'utf8').matchAll(/<loc>(.*?)<\/loc>/g)].map((x) => x[1])
  assert.ok(urls.length >= 44)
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
import { examples, initialCare, careChange } from '../public/operations.js'
import { initialFamily, combinations, ranking, changeFamily } from '../public/allocation.js'
import { features, groups, roles, demos } from '../src/content.js'
import { guides } from '../src/guides.js'
test('manual allocation, duplicate voucher and transfer limits', () => {
  assert.match(examples.rooms.draw({ ...initialFamily(), edit: true, manual: [104, 105] }), /33,000/)
  assert.match(examples.voucher.draw({ stage: 1, duplicate: 1 }), /already in use/)
  assert.match(examples.split.draw({ stage: 1 }), /83,000/)
  assert.match(simulation('stock', 2), /28 towels/)
})
test('sitemap, navigation, role topics and bilingual content stay in sync', () => {
  assert.deepEqual(groups.flatMap((g) => g[1]).sort(), features.map((f) => f[0]).sort())
  for (const r of roles) for (const slug of r[5]) assert.ok(features.some((f) => f[0] === slug))
  for (const key in demos) if (key !== 'calendar') assert.ok(simulation(key))
  assert.equal(guides.length, 29)
  for (const g of guides) {
    assert.match(g[3], /[\u0d80-\u0dff]/)
    assert.match(g[4], /[\u0d80-\u0dff]/)
  }
  assert.ok(existsSync('dist/img/social.jpg'))
  assert.ok(existsSync('dist/robots.txt'))
})
test('all nine rankings honour party size, capacity, supervision, rates and access', () => {
  assert.equal(ranking.length, 9)
  for (let rank = 0; rank < 9; rank++)
    for (const kids of [0, 1, 2])
      for (const adults of [2, 4, 6])
        for (const access of [0, 1]) {
          const plans = combinations({ ...initialFamily(), adults, kids, rank, nights: 2, access })
          for (const [i, p] of plans.entries()) {
            const sum = (k) => p.lines.reduce((a, l) => a + l[k], 0)
            assert.equal(sum('a'), adults)
            assert.equal(sum('c'), kids)
            assert.equal(p.total, sum('price') * 2)
            if (i > 0) assert.ok(plans[i - 1].scores[rank] <= p.scores[rank])
            assert.equal(new Set(p.lines.map((l) => l.id)).size, p.lines.length)
            for (const l of p.lines) {
              assert.ok(l.a > 0 && l.a <= l.adults && l.c <= l.kids && l.a + l.c <= l.capacity)
              if (access) assert.ok(l.access)
            }
          }
        }
  assert.equal(combinations(initialFamily())[0].total, 30000)
  assert.equal(combinations({ ...initialFamily(), rank: 2 })[0].total, 33000)
  assert.equal(combinations({ ...initialFamily(), count: 1 }).length, 0)
  assert.equal(changeFamily(initialFamily(), 'edit').manual.length, 3)
})
test('transfer requires a vacant, inspected destination and reception role', () => {
  let s = initialCare()
  assert.equal(careChange(s, 'clean', 1), s)
  assert.equal(careChange(s, 'clean', 4), s)
  assert.equal(careChange(s, 'move'), s)
  s = careChange(s, 'clean', 0)
  assert.equal(careChange(s, 'inspect', 0), s)
  s = careChange(s, 'mode', 2)
  assert.equal(careChange(s, 'move'), s)
  s = careChange(s, 'mode', 1)
  s = careChange(s, 'inspect', 0)
  assert.equal(careChange(s, 'move'), s)
  s = careChange(s, 'mode', 2)
  s = careChange(s, 'move')
  assert.ok(s.units[0].use)
  assert.equal(s.units[1].state, 'Dirty')
  assert.equal(careChange(s, 'move'), s)
})
test('voucher review stops duplicates, missing mappings and unverified prices', () => {
  const { initial, change } = examples.voucher
  const sample = { ...initial(), stage: 1 }
  for (const missing of [{ duplicate: 1 }, { meal: 0 }, { category: 0 }])
    assert.equal(change({ ...sample, ...missing }, 'stage', 2).stage, 1)
  const review = change(sample, 'stage', 2)
  assert.equal(change(review, 'stage', 3).stage, 2)
  assert.equal(change({ ...review, verified: true }, 'stage', 3).stage, 3)
})
