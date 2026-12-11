import { expect, test } from '@playwright/test';

test('anonymous visitors are redirected from protected routes', async ({ page }) => {
  for (const path of ['/BeverageData/Create', '/Identity/Account/Register', '/UserManagement', '/Billing']) {
    const response = await page.request.get(path, { maxRedirects: 0 });
    expect(response.status(), path).toBe(302);
    const destination = new URL(response.headers().location, response.url());
    expect(destination.pathname).toBe('/Identity/Account/Login');
    expect(destination.searchParams.get('ReturnUrl')).toBe(path);
  }
});
