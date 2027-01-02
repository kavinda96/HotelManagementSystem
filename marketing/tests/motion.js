import { chromium } from 'playwright'
import assert from 'node:assert/strict'
const browser = await chromium.launch({ executablePath: process.env.CHROMIUM_PATH })
try {
  for (const reducedMotion of ['no-preference', 'reduce']) {
    const page = await browser.newPage({ reducedMotion, viewport: { width: 1440, height: 900 } })
    await page.goto('http://127.0.0.1:3000/')
    const result = await page.evaluate(async () => {
      const start = performance.now()
      let t = start,
        frames = []
      const animation = getComputedStyle(document.querySelector('.stay')).animationName
      while (t < start + 1100) {
        const next = await new Promise(requestAnimationFrame)
        frames.push(next - t)
        t = next
      }
      return { animation, frames: frames.length, delaysOver50ms: frames.filter((v) => v > 50).length }
    })
    console.log(reducedMotion, result)
    assert.equal(result.animation, reducedMotion === 'reduce' ? 'none' : 'reveal')
    await page.click('.heroSlide button:last-child')
    assert.match(await page.locator('.heroPhoto img').evaluate((el) => el.currentSrc), /room.webp/)
    await page.click('.heroSlide button:first-of-type')
    await page.click('.intro .outline')
    await page.waitForTimeout(1100)
    assert.ok((await page.locator('#experience').boundingBox()).y < 140)
    await page.close()
  }
} finally {
  await browser.close()
}
