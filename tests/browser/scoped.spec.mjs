import { authenticate } from './authenticator.mjs';
import { expect, test } from '@playwright/test';
import { fillReservation } from './booking.mjs';

async function login(page) {
  await page.goto('/Identity/Account/Login');
  await expect(page.locator('.navbar-brand')).toHaveText('KEEPER');
  await expect(page).toHaveTitle(/ - KEEPER$/);
  await page.locator('#Input_Email').fill('smoke-admin@example.invalid');
  await page.locator('#Input_Password').fill(process.env.HOTEL_BROWSER_ADMIN_PASSWORD);
  await page.locator('#login-submit').click();
  await authenticate(page);
  await expect(page).toHaveURL(/\/Homepage\/?$/i);
}

test('hotel clock, branding and admin links follow the active property', async ({ browser }) => {
  const page = await browser.newPage({ timezoneId: 'America/Los_Angeles' });
  // Tuesday in Colombo, still Monday afternoon on the browser clock.
  await page.clock.setFixedTime(new Date('2030-01-07T19:45:00Z'));
  await login(page);
  await expect(page).toHaveTitle('Dashboard - KEEPER');
  await expect(page.locator('.navbar-brand')).toHaveText('First hotel');
  await expect(page.locator('#dateTime')).toContainText(/January 8, 2030.*1:15 AM/);
  await expect(page.locator('#greetingMessage')).toHaveText('Good Morning');

  const desktop = page.getByRole('navigation', { name: 'Main navigation' });
  await desktop.getByRole('link', { name: 'Rooms', exact: true }).click();
  await expect(page.locator('body')).toContainText('VISIBLE-101');
  await expect(page.locator('body')).not.toContainText('HIDDEN-202');
  await desktop.getByRole('link', { name: 'Beverages' }).click();
  await expect(page.getByRole('heading', { name: 'Beverages' })).toBeVisible();
  await expect(desktop.getByRole('link', { name: 'Property Settings' })).toBeVisible();
  await page.setViewportSize({ width: 390, height: 844 });
  await page.getByRole('button', { name: 'Toggle navigation' }).click();
  const mobile = page.getByRole('navigation', { name: 'Mobile navigation' });
  await expect(mobile.getByRole('link', { name: 'Beverages' })).toBeVisible();
  await mobile.getByRole('link', { name: 'Property Settings' }).click();
  const name = page.locator('input[name=value]');
  await expect(name).toHaveValue('First hotel');
  await name.fill('Updated hotel');
  await page.getByRole('button', { name: 'Save', exact: true }).click();
  await page.reload();
  await expect(name).toHaveValue('Updated hotel');
  await expect(page.locator('.navbar-brand')).toHaveText('Updated hotel');
  expect((await page.goto('/UserManagement')).status()).toBe(403);
  await page.close();
});

test('scoped booking reaches billing and the operational pages load', async ({ page }) => {
  await login(page);
  for (const route of ['/Availability', '/Calender/CalenderView', '/Finalized', '/ThirdParty', '/FoodData']) {
    expect((await page.goto(route)).status(), route).toBe(200);
    await expect(page.locator('body')).not.toContainText('HIDDEN-202');
  }
  const hotelDate = days => new Date(Date.now() + (330 + days * 1440) * 60000).toISOString().slice(0, 10);
  await fillReservation(page, 'Scoped Guest', hotelDate(3), hotelDate(4), 'VISIBLE-101');
  await expect(page.locator('#stayQuote')).toContainText('USD 1.00');
  await page.getByRole('button', { name: 'Create', exact: true }).click();
  const row = page.locator('#reservationGrid tr').filter({ hasText: 'Scoped Guest' });
  await row.getByRole('link', { name: 'Billing' }).click();
  await expect(page.locator('main')).toContainText('Scoped Guest');
  await expect(page.locator('main')).toContainText('VISIBLE-101');
  await page.locator('#checkinBtn').click();
  await page.getByRole('button', { name: 'Yes, proceed!', exact: true }).click();
  await expect(page.locator('main')).toContainText('Arrival is booked for');
  const approve = page.getByRole('button', { name: 'Approve early check-in' });
  const form = approve.locator('..');
  const action = await form.getAttribute('action');
  const post = await form.evaluate(f => Object.fromEntries(new FormData(f)));
  const changed = await page.request.post(action, { form: { ...post, extra: '0' } });
  expect(await changed.text()).toContain('early arrival quote changed');
  page.once('dialog', dialog => dialog.accept());
  await approve.click();
  await expect(page.locator('#invoiceTable')).toContainText('Manager early arrival');
  await expect(approve).toHaveCount(0);
  await page.locator('#checkOutBtn').click();
  await page.getByRole('button', { name: 'Yes, proceed!', exact: true }).click();
  await expect(page.locator('#invoiceTable')).toContainText('Checkout:Charges for 4 days stay');
});
