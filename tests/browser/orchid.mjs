import { expect } from '@playwright/test';

// Run within the normal authenticated scoped journey, preserving its audit assertions.
export async function checkOrchid(page) {
  const classic = page.locator('body > nav.sidebar-left > .keeper-menu');
  const rail = page.locator('.orchid-rail');
  await expect(rail).toBeVisible();
  await expect(classic).toBeHidden();
  await page.locator('.orchid-skip').press('Enter');
  await expect(page.locator('#keeper-main')).toBeFocused();
  const theme = page.getByRole('button', { name: 'Dark navigation theme' });
  const initialTheme = await theme.getAttribute('aria-pressed');
  for (const state of [initialTheme === 'true' ? 'false' : 'true', initialTheme]) {
    await theme.click();
    await expect(theme).toHaveAttribute('aria-pressed', state);
    await expect(page.locator('body')).toHaveCSS('background-color',
      state === 'true' ? 'rgb(23, 20, 36)' : 'rgb(246, 245, 250)');
    await expect(classic).toBeHidden();
  }
  const hrefs = links => links.evaluateAll(nodes => nodes.map(a => a.href).sort());
  const allowed = await hrefs(classic.locator('details[data-section] a'));
  const booking = await hrefs(classic.locator('.keeper-new a'));
  for (const href of await hrefs(rail.locator('a'))) expect(allowed).toContain(href);
  const panel = page.getByRole('dialog', { name: 'All pages' });
  const find = rail.getByRole('button', { name: 'All pages', exact: true });
  await find.click();
  await expect(panel.getByRole('searchbox')).toBeFocused();
  const menu = [...allowed, ...booking].sort();
  expect(await hrefs(panel.locator('.pm-groups a'))).toEqual(menu);
  for (const href of await hrefs(panel.locator('a'))) expect(menu).toContain(href);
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
  await expect(panel.getByRole('button', { name: 'Use classic menu' })).toHaveCount(0);
  await page.keyboard.press('Escape');
  await expect(classic).toBeHidden();
  await expect(rail).toBeVisible();
}

export async function checkRoomPlan(page) {
  const overview = page.locator('.orchid-overview');
  await expect(overview).toBeVisible();
  await expect(page.locator('.hotel-home')).toBeHidden();
  await expect(overview.locator('[data-unit="VISIBLE-101"]')).toHaveCount(1);
  await expect(overview.locator('[data-unit="HIDDEN-202"]')).toHaveCount(0);
  await expect(overview.locator('thead th')).toHaveCount(8);
  await expect(overview.locator('.op-switch button')).toHaveCount(3);
  await expect(overview.locator('.op-tiles')).not.toContainText('HIDDEN-202');
  await overview.getByRole('button', { name: /^Departures/ }).click();
  await expect(overview.locator('.op-switch [aria-pressed=true]')).toContainText('Departures');
  const initial = await overview.locator('[name=startDate]').inputValue();
  await overview.getByRole('button', { name: 'Next period' }).click();
  await expect(overview.locator('[name=startDate]')).not.toHaveValue(initial);
  const start = await overview.locator('[name=startDate]').inputValue();
  const end = await overview.locator('[name=endDate]').inputValue();
  await overview.locator('.orchid-open').click();
  const calendar = page.locator('#planner[data-plan-view="calendar"]');
  await expect(calendar.locator('[name=startDate]')).toHaveValue(start);
  await expect(calendar.locator('[name=endDate]')).toHaveValue(end);
  await expect(calendar.locator('[data-unit="HIDDEN-202"]')).toHaveCount(0);
  await expect(calendar.locator('[data-unit="VISIBLE-101"]')).toHaveCount(1);
}
