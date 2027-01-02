import { mkdirSync, writeFileSync } from 'node:fs'
import { fileURLToPath } from 'node:url'
import { join } from 'node:path'

export function requireFixture() {
  const env = process.env
  const database = env.KEEPER_ACCESS_FIXTURE
  if (
    process.platform !== 'win32' ||
    !/^HotelPhase05Tenancy_[a-f0-9]{32}$/.test(database) ||
    env.ConnectionStrings__RazorPagesMovieContext !==
      'Server=(localdb)\\MSSQLLocalDB;Database=' +
        database +
        ';Integrated Security=True;MultipleActiveResultSets=True' ||
    env.DOTNET_ENVIRONMENT !== 'Development' ||
    env.ASPNETCORE_ENVIRONMENT !== 'Development' ||
    env.EmailSettings__Enabled !== 'false' ||
    env.ExchangeRates__Enabled !== 'false' ||
    env.Direct__Simulator !== 'true' ||
    env.Orchid__Shell !== 'true' ||
    env.PropertyScope__ReservationsEnabled !== 'true' ||
    !/^http:\/\/127\.0\.0\.1:\d+$/.test(env.HOTEL_BROWSER_URL)
  )
    throw new Error('Use npm run capture:windows with the disposable scoped LocalDB runner.')
  return env.HOTEL_BROWSER_URL
}

const output = fileURLToPath(new URL('../../results/review-' + Date.now() + '/', import.meta.url))
const seen = new Set()
export async function capture(page, name) {
  if (seen.has(name)) return
  const origin = requireFixture()
  const original = page.viewportSize()
  try {
    for (const [width, height] of [
      [1440, 960],
      [390, 844],
    ]) {
      await page.setViewportSize({ width, height })
      await page.evaluate(async () => {
        await document.fonts.ready
        await new Promise(requestAnimationFrame)
      })
      const url = new URL(page.url())
      if (
        url.origin !== origin ||
        /identity|login|invitation|token|secret/i.test(url.pathname + url.search) ||
        (await page.locator('input[type=password]:visible, [autocomplete=one-time-code]:visible').count())
      )
        throw new Error('Unexpected screenshot surface. Check the disposable test fixture.')
      // A printable checkout document has no navigation. Reject a classic fallback on staff pages.
      if (name !== 'checkout') {
        await page.locator('body.orchid-active[data-orchid] .orchid-theme').waitFor({ timeout: 5000 })
        if (
          !(await page.locator(width >= 768 ? '.orchid-rail' : '.orchid-pages').isVisible()) ||
          (await page.locator('body > .sidebar-left .keeper-menu').isVisible())
        )
          throw new Error('Expected Orchid navigation on ' + name)
      }
      const pixels = await page.screenshot({
        animations: 'disabled',
        caret: 'hide',
        timeout: 8000,
        mask: [
          page.locator(
            'input:is([type=email],[type=tel],[name*=password i],[name*=token i],[name*=phone i],[name*=email i],[name*=document i],[name*=address i],[name*=secret i],[name*=key i]):visible, [data-logout]',
          ),
        ],
      })
      if (page.url() !== url.href) throw new Error('Navigation during screenshot')
      mkdirSync(output, { recursive: true })
      writeFileSync(join(output, name + '-' + width + '.png'), pixels, { flag: 'wx' })
    }
    seen.add(name)
  } finally {
    if (original) await page.setViewportSize(original)
  }
}
