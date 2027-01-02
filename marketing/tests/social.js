import { chromium } from 'playwright'
const browser = await chromium.launch({ executablePath: process.env.CHROMIUM_PATH })
const page = await browser.newPage({ viewport: { width: 1200, height: 630 }, reducedMotion: 'reduce' })
await page.goto('http://127.0.0.1:3000/')
await page.addStyleTag({
  content:
    '.productPreview,.cal,nav,.actions,.topBtn,.heroSlide{display:none} .heroPhoto,.stage{height:630px} .intro{padding-top:185px} header{border:none!important}',
})
await page.evaluate(() => document.fonts.ready)
await page.screenshot({ path: 'public/img/social.jpg', quality: 88 })
await browser.close()
