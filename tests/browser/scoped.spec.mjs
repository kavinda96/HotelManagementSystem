import { expect, test } from '@playwright/test';

test('property admin sees only their rooms and updates their display settings', async ({ page }) => {
  await page.goto('/Identity/Account/Login');
  await page.locator('#Input_Email').fill('smoke-admin@example.invalid');
  await page.locator('#Input_Password').fill(process.env.HOTEL_BROWSER_ADMIN_PASSWORD);
  await page.locator('#login-submit').click();
  await expect(page).toHaveURL(/\/Homepage\/?$/i);

  await page.goto('/Rooms');
  await expect(page.locator('body')).toContainText('VISIBLE-101');
  await expect(page.locator('body')).not.toContainText('HIDDEN-202');
  await page.goto('/PropertySettings');
  const name = page.locator('input[name=value]');
  await expect(name).toHaveValue('First hotel');
  await name.fill('Updated hotel');
  await page.getByRole('button', { name: 'Save', exact: true }).click();
  await page.reload();
  await expect(name).toHaveValue('Updated hotel');
  expect((await page.goto('/UserManagement')).status()).toBe(403);
});
