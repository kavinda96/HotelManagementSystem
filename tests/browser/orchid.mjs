import { expect } from '@playwright/test';

// Run within the normal authenticated scoped journey, preserving its audit assertions.
export async function checkOrchid(page) {
  const classic = page.locator('body > nav.sidebar-left > .keeper-menu');
  const rail = page.locator('.orchid-rail');
  await expect(rail).toBeVisible();
  await expect(classic).toBeHidden();
  const hrefs = links => links.evaluateAll(nodes => nodes.map(a => a.href).sort());
  const allowed = await hrefs(classic.locator('details[data-section] a'));
  const booking = await hrefs(classic.locator('.keeper-new a'));
  for (const href of await hrefs(rail.locator('a'))) expect(allowed).toContain(href);
  const panel = page.getByRole('dialog', { name: 'All pages' });
  const find = page.getByRole('button', { name: 'Find a page', exact: true });
  await find.click();
  await expect(panel.getByRole('searchbox')).toBeFocused();
  expect(await hrefs(panel.locator('a'))).toEqual(allowed);
  await page.keyboard.press('Escape');
  await expect(find).toBeFocused();
  const create = page.getByRole('button', { name: 'New reservation', exact: true });
  await expect(create).toHaveCount(booking.length ? 1 : 0);
  if (booking.length) {
    await create.click();
    expect(await hrefs(page.locator('dialog.orchid-drawer a'))).toEqual(booking);
    await page.keyboard.press('Escape');
  }
  await find.click();
  await panel.getByRole('button', { name: 'Use classic menu' }).click();
  await expect(classic).toBeVisible();
  await expect(rail).toHaveCount(0);
}
