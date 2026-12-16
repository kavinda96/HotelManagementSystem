import { createHmac } from 'node:crypto';
import { expect } from '@playwright/test';

// One worker and one disposable database per suite. Never persist the fixture key.
let key;
function code() {
  const counter = Buffer.alloc(8);
  counter.writeBigUInt64BE(BigInt(Math.floor(Date.now() / 30000)));
  const digest = createHmac('sha1', key).update(counter).digest();
  return String((digest.readUInt32BE(digest[19] & 15) & 0x7fffffff) % 1000000).padStart(6, '0');
}

export async function authenticate(page) {
  if (!key) {
    await page.waitForURL(/Manage\/EnableAuthenticator|LoginWith2fa/i);
    if (/LoginWith2fa/i.test(new URL(page.url()).pathname))
      throw new Error('The disposable MFA fixture was enrolled by a previous worker. Fix the first failure and rerun on a fresh database.');
    const secret = (await page.locator('kbd').innerText()).replaceAll(' ', '').toUpperCase();
    const bits = [...secret].map(c => 'ABCDEFGHIJKLMNOPQRSTUVWXYZ234567'.indexOf(c)
      .toString(2).padStart(5, '0')).join('');
    key = Buffer.from(bits.match(/.{8}/g).map(b => parseInt(b, 2)));
    const denied = await page.request.get('/Billing', { maxRedirects: 0 });
    expect(denied.status()).toBe(302);
    expect(denied.headers().location).toContain('EnableAuthenticator');
    await page.locator('#Input_Code').fill(code());
    await page.locator('#send-code button').click();
    await expect(page.locator('.recovery-code')).toHaveCount(10);
    await page.context().clearCookies();
    await page.goto('/Identity/Account/Login');
    await page.locator('#Input_Email').fill('smoke-admin@example.invalid');
    await page.locator('#Input_Password').fill(process.env.HOTEL_BROWSER_ADMIN_PASSWORD);
    await page.locator('#login-submit').click();
  }
  await page.waitForURL(/LoginWith2fa/i);
  await page.locator('#Input_TwoFactorCode').fill(code());
  await page.locator('form:has(#Input_TwoFactorCode) button').click();
}
