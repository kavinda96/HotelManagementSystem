import { chromium } from 'playwright'
const browser = await chromium.launch({ executablePath: process.env.CHROMIUM_PATH })
for (const width of [1440, 390, 1024]) {
  const page = await browser.newPage({ viewport: { width, height: 990 }, reducedMotion: 'reduce' })
  page.on('pageerror', console.error)
  await page.goto('http://localhost:3000/')
  await page.evaluate(() => document.fonts.ready)
  await page.screenshot({ path: 'results/' + width + '.png' })
}
await browser.close()
