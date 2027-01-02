import { checkOrchid, checkRoomPlan } from './orchid.mjs';
import { authenticate } from './authenticator.mjs';
import { expect, test } from '@playwright/test';
import { acceptReservationReview, confirmReservation, fillReservation } from './booking.mjs';

// Surface a missing control early so subsequent inventory checks have useful diagnostics.
test.use({ actionTimeout: 15000, navigationTimeout: 15000 });

// The grid is server-rendered. Wait for the saved list, independent of slow page assets.
let prepaidId;
async function submitToGrid(page) {
  const grid = page.locator('#reservationGrid:visible');
  const errors = page.locator('#bookingErrors.validation-summary-errors:visible');
  let outcome = 'No inline booking POST observed';
  const isSave = request => request.method() === 'POST' && request.headers()['x-keeper-booking'] === 'inline';
  let submissions = 0;
  let started;
  let status;
  const sent = request => {
    if (!isSave(request)) return;
    submissions++;
    started = Date.now();
    outcome = 'Booking POST pending';
  };
  const received = response => {
    if (!isSave(response.request())) return;
    status = response.status();
    outcome = 'Booking HTTP ' + status;
    console.log(outcome + ' after ' + (Date.now() - started) + ' ms');
  };
  const failed = request => {
    if (!isSave(request)) return;
    status = 0;
    outcome = 'Booking request failed: ' + request.failure()?.errorText;
  };
  page.on('request', sent);
  page.on('response', received);
  page.on('requestfailed', failed);
  try {
    await confirmReservation(page);
    // Observe one submission. A delayed response may already have committed.
    await expect.poll(async () => submissions > 0 || await errors.isVisible()).toBe(true);
    if (!submissions) throw new Error(await errors.innerText());
    if (status === undefined) {
      const info = test.info();
      if (info.timeout) info.setTimeout(info.timeout + 60_000);
      await expect.poll(() => status, {
        message: 'Waiting for the inline booking response', timeout: 60_000,
        intervals: [50, 100, 250, 500]
      }).toBeDefined();
    }
    if (!status || status >= 500) throw new Error('Save could not be verified');
    await grid.or(errors).waitFor({timeout:15_000});
    expect(submissions, 'Exactly one booking submission').toBe(1);
    if (await errors.isVisible()) throw new Error(await errors.innerText());
    await expect(grid).toBeVisible();
  } catch (error) {
    const elapsed = started ? ' (' + (Date.now() - started) + ' ms since POST)' : '';
    throw new Error(outcome + elapsed + ' at ' + new URL(page.url()).pathname + ' — ' + error.message);
  } finally {
    page.off('request', sent);
    page.off('response', received);
    page.off('requestfailed', failed);
  }
}

// The desk adds a dismiss button to server notices after rendering.
async function noticeText(notice) {
  return notice.evaluate(element => {
    const copy = element.cloneNode(true);
    copy.querySelector('.desk-dismiss')?.remove();
    return copy.textContent.trim();
  });
}

async function login(page) {
  const response = await page.goto('/Identity/Account/Login');
  expect(response?.status(), 'Sign-in page HTTP status').toBe(200);
  const brand = page.getByRole('main').getByText('KEEPER', { exact: true });
  await expect(brand).toBeVisible();
  await expect(page).toHaveTitle('Sign in · KEEPER');
  await signIn(page);
  await expect(page).toHaveURL(/\/Homepage\/?$/i);
}

async function signIn(page) {
  await page.locator('#Input_Email').fill('smoke-admin@example.invalid');
  await page.locator('#Input_Password').fill(process.env.HOTEL_BROWSER_ADMIN_PASSWORD);
  await page.locator('#login-submit').click();
  await authenticate(page);
}

async function desktopDestination(page, section, name) {
  const desktop = page.getByRole('navigation', { name: 'Main navigation' });
  if (process.env.Orchid__Shell === 'true') {
    await desktop.getByRole('button', { name: 'All pages', exact: true }).click();
    const drawer = page.getByRole('dialog', { name: 'All pages' });
    return drawer.locator('section').filter({
      has: page.getByRole('heading', { name: section, exact: true })
    }).getByRole('link', { name, exact: true });
  }
  const group = desktop.locator(`details[data-section="${section}"]`);
  if (await group.getAttribute('open') === null) await group.locator('summary').click();
  return group.getByRole('link', { name, exact: true });
}

test('hotel clock, branding and admin links follow the active property', async ({ browser }) => {
  const page = await browser.newPage({ timezoneId: 'America/Los_Angeles' });
  // Tuesday in Colombo, still Monday afternoon on the browser clock.
  await page.clock.setFixedTime(new Date('2030-01-07T19:45:00Z'));
  await login(page);
  if (process.env.Orchid__Shell === 'true')
    await expect(page.locator('body'), 'Orchid failed to start on Dashboard').toHaveClass(/\borchid-active\b/);
  await expect(page).toHaveTitle('Dashboard - KEEPER');
  await expect(page.locator('.navbar-brand')).toHaveText('First hotel');
  await expect(page.locator('#dateTime')).toContainText(/January 8, 2030.*1:15 AM/);
  await expect(page.locator('.hotel-home, .home-welcome')).toHaveCount(0);
  if(process.env.Orchid__Shell==='true')await expect(page.locator('.orchid-overview #planner')).toBeVisible();

  const desktop = page.getByRole('navigation', { name: 'Main navigation' });
  const rooms = desktop.getByRole('link', { name: 'Rooms', exact: true });
  if (process.env.Orchid__Shell === 'true') {
    const granted = desktop.locator('.keeper-menu a[data-page="/Reserve/Care"]');
    await expect(granted).toHaveCount(1);
    await expect(rooms).toHaveCount(1);
    await expect(rooms).toHaveAttribute('href', await granted.evaluate(a => a.href));
  } else {
    await expect(rooms).toHaveCount(0);
  }
  await (await desktopDestination(page, 'Accommodation', 'Capacity and occupancy')).click();
  await expect(page.locator('body')).toContainText('VISIBLE-101');
  await expect(page.locator('body')).not.toContainText('HIDDEN-202');
  await (await desktopDestination(page, 'Food & beverage', 'Beverages')).click();
  await expect(page.getByRole('heading', { name: 'Beverages' })).toBeVisible();
  await expect(await desktopDestination(page, 'Settings', 'Property settings')).toBeVisible();
  if (process.env.Orchid__Shell === 'true') await page.keyboard.press('Escape');
  await page.setViewportSize({ width: 390, height: 844 });
  const orchid = process.env.Orchid__Shell === 'true';
  await page.locator('#mainnavbar').getByRole('button', {
    name: orchid ? 'All pages' : 'Toggle navigation', exact: true
  }).click();
  const mobile = orchid
    ? page.getByRole('dialog', { name: 'All pages' })
    : page.getByRole('navigation', { name: 'Mobile navigation' });
  await expect(mobile.getByRole('link', { name: 'Beverages' })).toBeVisible();
  await expect(mobile.getByRole('link', {name:'Rooms', exact:true})).toHaveCount(0);
  await mobile.getByRole('link', { name: 'Property settings' }).click();
  const name = page.getByLabel('Property name',{exact:true});
  await expect(name).toHaveValue('First hotel');
  await name.fill('Updated hotel');
  await page.getByRole('button', { name: 'Save Property name', exact: true }).click();
  await page.reload();
  await expect(name).toHaveValue('Updated hotel');
  await expect(page.locator('.navbar-brand')).toHaveText('Updated hotel');
  expect((await page.goto('/UserManagement')).status()).toBe(403);
  await expect(page.getByRole('heading',{name:'Access denied'})).toBeVisible();
  expect((await page.goto('/missing-keeper-page')).status()).toBe(404);
  await expect(page.getByRole('heading',{name:'Page unavailable'})).toBeVisible();
  await page.close();
});

test('scoped booking reaches billing and the operational pages load', async ({ page }) => {
  // One continuous LocalDB journey through operations, booking, billing and refund.
  test.slow();
  await login(page);
  await page.locator('[data-logout] button:visible').first().click();
  const logout = page.getByRole('dialog',{name:'Log out of KEEPER?'});
  await expect(logout).toBeVisible();
  await logout.getByRole('button',{name:'Cancel'}).click();
  await expect(logout).toBeHidden();
  if (process.env.Orchid__Shell === 'true') await checkRoomPlan(page);
  for (const route of ['/Availability', '/Calender/CalenderView', '/Finalized', '/ThirdParty', '/FoodData']) {
    expect((await page.goto(route)).status(), route).toBe(200);
    if (route === '/Calender/CalenderView' && process.env.Orchid__CalendarNavigation === 'true')
      await checkOrchid(page);
    await expect(page.locator('body')).not.toContainText('HIDDEN-202');
  }
  const hotelDate = days => new Date(Date.now() + (330 + days * 1440) * 60000).toISOString().slice(0, 10);
  await page.goto('/TypeRates');
  const season = page.locator('form:has(input[name=usd])');
  await season.locator('[name="calendar.Base.USD"]').fill('1');
  await season.locator('[name="calendar.Base.LKR"]').fill('100');
  await season.locator('[name="calendar.Decision"]').fill('Approved smoke type');
  await season.locator('[name=start]').fill(hotelDate(3));
  await season.locator('[name=end]').fill(hotelDate(4));
  await season.locator('[name=usd]').fill('11');
  await season.locator('[name=lkr]').fill('3300');
  await season.locator('[name=tax]').fill('10');
  await season.getByRole('button').click();
  await expect(page.locator('main')).toContainText('Published pricing');
  await fillReservation(page, 'Scoped Guest', hotelDate(3), hotelDate(4), 'VISIBLE-101');
  await page.locator('#channel').selectOption('BOOKINGCOM');
  await page.locator('#external').fill('BC-1001');
  await page.locator('#priceMethod').selectOption('External');
  await page.locator('#priceValues').fill('9.50');
  await page.locator('#priceReason').fill('External rate confirmation');
  await page.locator('#previewSale').click();
  await expect(page.locator('#saleResult')).toHaveText('Verify the amount against the external confirmation.');
  await expect(page.locator('#saleStamp')).toHaveValue('');
  await page.locator('#verified').check();
  await page.locator('#previewSale').click();
  await expect(page.locator('#saleResult')).toContainText('Agreed USD 9.50');
  await expect(page.locator('#saleStamp')).toHaveValue(/.+/);
  await expect(page.locator('#advanceTotal')).toContainText('USD 9.50');
  await page.locator('#priceMethod').selectOption('Standard');
  await page.locator('#channel').selectOption('DIRECT');
  await page.locator('#holdRooms').click();
  await expect(page.locator('#holdStatus')).toContainText('Rooms held');
  const recovery=await page.context().newPage();
  await recovery.goto('/Reserve/Holds');
  await recovery.reload();
  const quick=recovery.locator('article[data-left]').filter({hasText:'VISIBLE-101'}).first();
  await quick.getByText('Resume booking').click();
  await expect(recovery.locator('#availableRooms')).toContainText('VISIBLE-101');
  await expect(recovery.locator('#holdToken')).toHaveValue(await page.locator('#holdToken').inputValue());
  await expect(recovery.locator('#advanceTotal')).toContainText('USD 11.00');
  await recovery.locator('#takeAdvance').check();
  await recovery.locator('#advanceAmount').fill('4');
  await expect(recovery.locator('#advanceBalance')).toContainText('USD 7.00');
  await recovery.close();
  await page.locator('#holdRooms').click();
  await expect(page.locator('#holdStatus')).toContainText('Hold released');
  await page.locator('#holdRooms').click();
  await expect(page.locator('#holdStatus')).toContainText('Rooms held');
  await expect(page.locator('#stayQuote')).toContainText('USD 11.00');
  await expect(page.locator('#advanceFields')).toBeHidden();
  await page.locator('#takeAdvance').check();
  await page.locator('#advanceAmount').fill('12');
  expect(await page.locator('#advanceAmount').evaluate(el=>el.validity.rangeOverflow)).toBe(true);
  await page.locator('#advanceAmount').fill('1');
  await page.locator('#advanceMethod').selectOption('Bank');
  await page.locator('#advanceReference').fill('Private bank note');
  await expect(page.locator('#advanceBalance')).toContainText('USD 10.00');
  await expect(page.locator('#startShift')).toHaveCount(0);
  await page.locator('#takeAdvance').uncheck();
  expect(await page.locator('#advanceBox').evaluate(el=>new FormData(el.closest('form')).has('Received'))).toBe(false);
  await page.locator('#takeAdvance').check();
  await submitToGrid(page);
  const row = page.locator('#reservationGrid tr').filter({ hasText: 'Scoped Guest' });
  await row.getByRole('link', { name: 'Billing' }).click();
  await expect(page.locator('main')).toContainText('Scoped Guest');
  await expect(page.locator('main')).toContainText('VISIBLE-101');
  const payments=page.getByRole('region',{name:'Payments',exact:true});
  await expect(payments).toBeVisible();
  await expect(payments.locator('summary').first()).toHaveText('Record advance');
  const advanceAction=payments.locator('.pay-tools > details > summary').first();
  if(await page.locator('body[data-orchid]').count()){
    const switchTheme=page.getByRole('button',{name:'Dark navigation theme',exact:true});
    const originalTheme=await page.locator('body').getAttribute('data-orchid');
    for(const mode of ['light','dark',originalTheme]){
      if(await switchTheme.getAttribute('aria-pressed')!==String(mode==='dark')) await switchTheme.click();
      await expect(page.locator('body')).toHaveAttribute('data-orchid',mode);
      await page.mouse.move(0,0);
      await expect(advanceAction).toHaveCSS('color','rgb(255, 255, 255)');
      await expect(advanceAction).toHaveCSS('background-color','rgb(102, 53, 173)');
      await advanceAction.hover();
      await expect(advanceAction).toHaveCSS('color','rgb(255, 255, 255)');
      await expect(advanceAction).toHaveCSS('background-color','rgb(80, 37, 137)');
    }
  }
  await expect(page.locator('#folio [data-payment-lines] tbody')).toContainText('USD 1.00');
  await expect(page.locator('#invoice [data-payment-lines] tbody')).toContainText('Bank');
  await expect(payments.locator('[name="Entry.Kind"][value="Float"]')).toHaveCount(0);
  const billingUrl = page.url();
  await page.clock.install();
  await page.goto('/Reserve');
  await page.clock.fastForward(11 * 60 * 1000);
  await row.getByRole('link', { name: 'Billing' }).click();
  await expect(page).toHaveURL(billingUrl);
  await page.goto('/Reserve');
  await page.context().clearCookies();
  await row.getByRole('link', { name: 'Billing' }).click();
  await expect(page).toHaveURL(/Account\/Login\?/i);
  await signIn(page);
  await expect(page).toHaveURL(billingUrl);
  await expect(page.locator('main')).toContainText('Scoped Guest');
  await page.goto('/TypeRates');
  await page.locator('[name="calendar.Decision"]').fill('End seasonal promotion');
  await page.getByRole('button', { name: 'Retire rate' }).click();
  await page.getByRole('dialog', { name: 'Confirm action' }).getByRole('button', { name: 'Retire rate', exact: true }).click();
  await expect(page.locator('main')).toContainText('Published pricing for 1 type(s). Existing stays retain their terms.');
  await expect(page.getByRole('button', { name: 'Retire rate' })).toHaveCount(0);
  await page.goto('/Reserve/Care');
  const clean=page.getByRole('button',{name:'Mark clean'});
  const approveRoom=page.getByRole('button',{name:'Approve inspection'});
  await expect(clean.first()).toBeVisible();
  while(await clean.count()) {
    const before=await clean.count();
    await clean.first().click();
    await expect.poll(()=>clean.count()).toBeLessThan(before);
  }
  await expect(approveRoom.first()).toBeVisible();
  while(await approveRoom.count()) {
    const before=await approveRoom.count();
    await approveRoom.first().click();
    await expect.poll(()=>approveRoom.count()).toBeLessThan(before);
  }
  await expect(page.locator('main')).toContainText('Inspected');
  await page.goto(billingUrl);
  await expect(page.locator('main')).toContainText('USD 11.00 gross');
  const sections = page.getByRole('navigation', { name: 'Reservation sections' });
  await expect(page.locator('#overview')).toBeVisible();
  await expect(page.locator('.fo-value')).toContainText('USD 11.00');
  await sections.getByText('History', { exact: true }).click();
  await expect(page.locator('#history')).toBeVisible();
  await sections.getByText('Overview', { exact: true }).click();
  async function takeMoney(label,amount,reason) {
    const box=page.locator('section[aria-label="Payments"] details').filter({hasText:label}).first();
    await box.locator('summary').click();
    await box.locator('[name="Entry.Amount"]').fill(amount);
    await box.locator('[name="Entry.Memo"]').fill(reason);
    const payload=await box.locator('form').evaluate(el=>[el.action,Object.fromEntries(new FormData(el))]);
    await box.getByRole('button').click();
    await page.getByRole('button',{name:'Yes, proceed!',exact:true}).click();
    await expect(page.locator('[data-folio] [role=status]').filter({hasText:'recorded'})).toBeVisible();
    return payload;
  }
  const [receiptUrl,receipt]=await takeMoney('Record advance','3.50','Private receipt note');
  await page.request.post(receiptUrl,{form:receipt});
  await page.reload();
  await expect(page.locator('#folio [data-payment-lines] tbody tr')).toHaveCount(2);
  await expect(page.locator('#folio [data-payment-lines] tfoot')).toContainText('4.50');
  await page.locator('a[href="#invoice"]').first().click();
  await expect(page.locator('#invoice')).toContainText('Payment receipt');
  await expect(page.locator('#invoice [data-payment-lines] tfoot')).toContainText('4.50');
  await expect(page.locator('#invoice')).not.toContainText('Private receipt note');
  await expect(page.locator('#printInvoice')).toBeVisible();
  await page.locator('a[href="#overview"]').first().click();
  await page.locator('#checkinBtn').click();
  await page.getByRole('button', { name: 'Yes, proceed!', exact: true }).click();
  await expect(page.locator('main')).toContainText('Arrival is booked for');
  const approve = page.getByRole('button', { name: 'Approve early check-in' });
  const form = approve.locator('..');
  const action = await form.getAttribute('action');
  const post = await form.evaluate(f => Object.fromEntries(new FormData(f)));
  const changed = await page.request.post(action, { form: { ...post, extra: '0' } });
  expect(await changed.text()).toContain('early arrival quote changed');
  await approve.click();
  await page.locator('dialog.keeper-dialog').getByRole('button',{name:'Continue'}).click();
  await expect(page.locator('#invoiceTable')).toContainText('Manager early arrival');
  await expect(approve).toHaveCount(0);
  await sections.getByText('Folio', { exact: true }).click();
  const foodDrawer = page.locator('#foodDrawer');
  const openFoodDrawer = async () => {
    const trigger = page.locator('[data-bs-target="#foodDrawer"]');
    await expect(trigger, 'Food & beverage action on the active folio').toBeVisible();
    await trigger.click({ timeout: 10_000 });
    await expect(foodDrawer).toBeVisible();
  };
  await openFoodDrawer();
  await expect(foodDrawer.locator('[data-pay-choice]')).toHaveValue('room');
  await foodDrawer.locator('.btn-close').click();
  await expect(foodDrawer).toBeHidden();
  for(const [category,menu] of [['1','Sample toast'],['2','Sample tea']]){
    await test.step('Open food drawer for ' + menu, openFoodDrawer);
    await page.locator('#billingCategory').selectOption(category);
    await page.locator('#menuSearch').fill(menu);
    await page.locator('#menuMatches').getByRole('button',{name:new RegExp(menu)}).click();
    await page.locator('#billingForm [data-pay-choice]').selectOption('now');
    await page.locator('#billingForm [name="Collection.Method"]').selectOption('Card');
    await page.locator('#submitBtn').click();
    await expect(page.locator('#invoiceTable tbody tr').filter({hasText:menu})).toContainText('Paid USD');
  }
  const extraForm=page.locator('#additionalChargesForm');
  for (const [item,amount,choice] of [['Laundry','2','now'],['Taxi','3','room']]){
    await page.locator('[data-bs-target="#additionalChargesModal"]').click();
    await extraForm.locator('[name=item]').fill(item);
    await extraForm.locator('[name=amount]').fill(amount);
    await extraForm.locator('[data-pay-choice]').selectOption(choice);
    if(choice==='now'){
      await extraForm.locator('[name="Collection.Method"]').selectOption('Card');
      const [target,data]=await extraForm.evaluate(f=>[f.action,Object.fromEntries(new FormData(f))]);
      const wrong=await page.request.post(target,{form:{...data,'Collection.Expected':'0.01'}});
      expect((await wrong.json()).success).toBe(false);
      const posted=await page.request.post(target,{form:data});
      expect((await posted.json()).success).toBe(true);
      const replay=await page.request.post(target,{form:data});
      expect((await replay.json()).success).toBe(false);
      await page.reload();
    }else{
      await extraForm.locator('#saveAdditionalCharges').click();
      await page.locator('dialog.keeper-dialog').getByRole('button',{name:'Continue'}).click();
    }
    await expect(page.locator('#invoiceTable tbody tr').filter({hasText:item})).toHaveCount(1);
  }
  const taxi=page.locator('#invoiceTable tbody tr').filter({hasText:'Taxi'});
  // Capture the posted line ID before payment removes the collection form.
  const taxiId = await taxi.locator('.item-collect input[name="collectLine"]').inputValue();
  expect(taxiId).toMatch(/^[1-9]\d*$/);
  await taxi.locator('.item-collect summary').click();
  await taxi.locator('[name="Collection.Method"]').selectOption('Bank');
  await taxi.getByRole('button',{name:'Record payment'}).click();
  await page.getByRole('button',{name:'Yes, proceed!',exact:true}).click();
  await expect(taxi).toContainText('Paid USD 3.00');
  await expect(taxi.getByRole('button',{name:'Remove'})).toHaveCount(0);
  await expect(taxi.locator('small').filter({hasText:'Paid USD 3.00'})).toContainText(`Item #${taxiId} · Paid USD 3.00`);
  const voidAttempt=await page.request.post(new URL('/Billing?handler=Deleteddd',page.url()).href,{
    form:{id:taxiId,__RequestVerificationToken:await page.locator('[name="__RequestVerificationToken"]').first().inputValue()}
  });
  expect(await voidAttempt.text()).toContain('Refund this item before removing the charge.');
  await expect(payments).toContainText('Extras paid 8.00');
  await expect(page.locator('#history [data-payment-lines] tbody')).toContainText('Bank transfer');
  await expect(page.locator('#loadingOverlay')).toBeHidden();
  await page.locator('#checkOutBtn').click();
  await page.getByRole('button', { name: 'Yes, proceed!', exact: true }).click();
  await expect(page.locator('#invoiceTable')).toContainText('Checkout:Charges for 4 days stay');
  await expect(page.locator('main')).toContainText('USD 14.00 gross');
  await expect(page.locator('main')).toContainText('1.00 (10');

  await expect(page.locator('#printInvoice')).toBeVisible();
  await expect(page.locator('#invoice [data-payment-lines]')).toContainText('USD 9.50');
  const billingRoot=page.locator('[data-folio]');
  const blockedClose=await page.request.post(new URL(await billingRoot.getAttribute('data-finalize'),page.url()).href,{
    form:{ReservationId:await billingRoot.getAttribute('data-id'),
      __RequestVerificationToken:await page.locator('input[name="__RequestVerificationToken"]').first().inputValue()}
  });
  expect(await blockedClose.json()).toMatchObject({success:false,message:expect.stringContaining('9.50')});
  const settlement=payments.locator('details').filter({hasText:'Receive payment'}).first();
  await expect(settlement.locator('summary')).toHaveCSS('color','rgb(255, 255, 255)');
  await expect(settlement.locator('[name="Entry.Amount"]')).toHaveValue('9.50');
  // The first part fits, the second exceeds the outstanding amount. Neither may persist.
  const [splitUrl,splitForm]=await settlement.locator('form').evaluate(el=>[el.action,Object.fromEntries(new FormData(el))]);
  const over=await page.request.post(splitUrl,{form:{...splitForm,'Entry.Amount':'10.00',secondAmount:'1.00',secondMethod:'Card'}});
  expect(await over.text()).toContain('Payment exceeds the remaining balance');
  await page.reload();
  await expect(settlement.locator('[name="Entry.Amount"]')).toHaveValue('9.50');
  const [payUrl,payForm]=await takeMoney('Receive payment','9.50','Private receipt note');
  await page.request.post(payUrl,{form:payForm});
  await page.reload();
  await expect(page.locator('#folio [data-payment-lines] tbody tr')).toHaveCount(7);
  await expect(payments).toContainText('Balance due 0.00');
  for(const panel of ['#folio','#invoice']) {
    const receipts=page.locator(panel+' [data-payment-lines] tbody tr');
    await expect(receipts.first()).toContainText('Advance');
    await expect(receipts.last()).toContainText('Payment');
    await expect(receipts.last()).toContainText('Cash');
  }

  // Simulate a lost response after the scoped manager's transaction committed.
  let attempts = 0;
  await page.route('**/Billing*handler=BillFinalized*', async route => {
    attempts++;
    const result = await route.fetch();
    expect(result.status()).toBe(200);
    expect((await result.json()).success).toBe(true);
    await route.abort('connectionreset');
  });
  await page.locator('#finalizeBillBtn').click();
  await page.getByRole('button', { name: 'Yes, finalize it!' }).click();
  await expect(page.getByText('Check invoice status', { exact: true })).toBeVisible();
  await page.getByRole('button', { name: 'Reload invoice' }).click();
  await expect(page.getByText('Finalized Invoice', { exact: true }).first()).toBeVisible();
  await expect(page.locator('#finalizeBillBtn')).toBeDisabled();
  await expect(page.locator('#invoiceTable tr').filter({ hasText: 'Checkout:Charges for' })).toHaveCount(1);
  await expect(page.locator('#invoiceTable tr').filter({ hasText: 'Grand Total' })).toContainText('22.00');
  await sections.getByText('Invoice', { exact: true }).click();
  await expect(page.locator('#invoice')).toBeVisible();
  await expect(page.locator('.inv-ref h3')).toHaveText('Invoice');
  await expect(page.locator('.inv-stay')).toContainText('Stay dates');
  await expect(page.locator('[data-invoice-lines] tfoot')).toContainText('22.00');
  await expect(page.locator('#invoice')).not.toContainText('Manager early arrival');
  await expect(page.locator('#invoice form, #sendBillButton, #foodDrawer')).toHaveCount(0);
  const checkoutURL=new URL(page.url());
  checkoutURL.searchParams.set('document','checkout');
  const checkoutPage=await page.context().newPage();
  await checkoutPage.goto(checkoutURL.href);
  const checkoutPaper=checkoutPage.locator('article');
  await expect(checkoutPaper).toContainText('Checkout confirmation');
  await expect(checkoutPaper).toContainText('STAY DATES');
  await expect(checkoutPaper.locator('tfoot').first()).toContainText('22.00');
  await expect(checkoutPaper.locator('tfoot').last()).toContainText('USD 0.00');
  await expect(checkoutPaper).not.toContainText('Private receipt note');
  await checkoutPage.close();
  const invoicePreview=await page.request.get(new URL(await page.locator('#invoice').getByRole('link',{name:'Email invoice'}).getAttribute('href'),page.url()).href);
  expect(invoicePreview.ok()).toBeTruthy();
  const mail=await invoicePreview.text();
  const preview=await page.evaluate(html=>{
    const doc=new DOMParser().parseFromString(html,'text/html');
    return [...doc.querySelectorAll('article tfoot tr')].map(row=>[...row.cells].map(c=>c.textContent));
  },mail);
  expect(preview).toContainEqual(['Total · USD','22.00']);
  expect(preview).toContainEqual(['Balance due · Paid','USD 0.00']);
  expect(mail).toContain('Payment history');
  expect(mail).toContain('Terms and conditions');
  expect(mail).not.toContain('Manager early arrival');
  expect(mail).not.toContain('Send email');
  await expect(page.locator('#invoice [data-payment-lines]')).toContainText('USD 0.00');
  await expect(page.locator('#folio [data-payment-lines] tfoot')).toContainText('Paid');
  await page.getByRole('button',{name:'Payment options'}).click();
  await page.getByRole('button',{name:'Refund payment',exact:true}).click();
  await takeMoney('Refund R','1.00','Private refund note');
  const refundHref=await page.locator('a[href*="document=refund"]').first().getAttribute('href');
  const refundResponse=await page.request.get(new URL(refundHref,page.url()).href);
  expect(refundResponse.ok()).toBeTruthy();
  const refundPaper=await refundResponse.text();
  expect(refundPaper).toContain('Refund receipt');
  expect(refundPaper).toContain('USD -1.00');
  expect(refundPaper).not.toContain('Private refund note');
  const balanceLink=page.locator('.keeper-menu [data-section="Finance"] a[data-filter="balances"]');
  await expect(balanceLink).toHaveCount(2); // desktop and mobile
  for (const link of await balanceLink.all())
    await expect(link).toHaveAttribute('href',/\/Billing(?:\/Index)?\?balances=true$/i);
  const outstanding=await page.request.get(await balanceLink.first().getAttribute('href'));
  expect(outstanding.ok()).toBeTruthy();
  expect(await outstanding.text()).toContain('USD 1.00');
  for(const view of ['#folio','#invoice']) {
    const table=page.locator(view+' [data-payment-lines]');
    await expect(table.locator('tbody tr')).toHaveCount(8);
    await expect(table.locator('tfoot')).toContainText('USD 1.00');
    await expect(table.locator('tbody')).toContainText('Refund');
  }
  await expect(page.locator('#invoice')).not.toContainText('Private');
  await page.emulateMedia({media:'print'});
  await expect(page.locator('#invoice [data-payment-lines]')).toBeVisible();
  await expect(payments).toBeHidden();
  const historyTable=page.locator('#invoice [data-payment-lines]');
  for(const media of ['print','screen']){
    await page.emulateMedia({media});
    await expect(historyTable.locator('thead th').nth(1)).toHaveCSS('text-align','left');
    await expect(historyTable.locator('tbody tr').first().locator('td').nth(1)).toHaveCSS('text-align','left');
    await expect(historyTable.locator('thead th').last()).toHaveCSS('text-align','right');
  }
  expect(attempts).toBe(1);
  await page.goto('/Finalized');
  const opener=page.locator('[data-grid="finalized"] tbody [data-open]').first();
  await opener.click();
  const viewBilling=page.getByRole('dialog',{name:'Reservation details'}).getByRole('link',{name:'View billing'});
  await expect(viewBilling).toBeVisible();
  await expect(viewBilling).toHaveCSS('color','rgb(255, 255, 255)');
  await viewBilling.hover();
  await expect(viewBilling).toHaveCSS('color','rgb(255, 255, 255)');
});

test('manager adds a batch and books the same inventory by type and number', async ({ page }) => {
  await login(page);
  await page.goto('/Rooms');
  await page.getByRole('navigation', { name: 'Accommodation sections' }).getByRole('link', {name:'Types', exact:true}).click();
  const addType = async name => {
    await page.getByLabel('New room type').fill(name);
    await page.getByRole('button', { name: 'Add room type' }).click();
  };
  await addType('Garden Suite');
  await expect(page.getByLabel('Rename Garden Suite')).toBeVisible();
  await addType('garden suite');
  await expect(page.locator('main')).toContainText('already exists');
  const settings = page.locator('form:has([name="typeName"])').first();
  const token = await settings.locator('[name="__RequestVerificationToken"]').inputValue();
  const foreign = await page.request.post('/Accommodation/Types?handler=RoomType', {
    form: { __RequestVerificationToken: token, code: 'private', typeName: 'Wrong hotel' }
  });
  expect(foreign.status()).toBe(404);
  await page.goto('/Accommodation/Create');
  await expect(page.locator('#Room_RoomType option')).toHaveCount(3);
  await expect(page.locator('#Room_RoomType')).not.toContainText('Hidden Lodge');
  await page.locator('#Room_RoomType').selectOption({ label: 'Garden Suite' });
  await page.locator('#Room_RoomNo').fill('007, 008');
  await page.locator('#Room_BedsCount').fill('2');
  const batch = await page.locator('form:has(#Room_RoomNo)').evaluate(el => Object.fromEntries(new FormData(el)));
  await page.getByRole('button', { name: 'Add rooms' }).click();
  await expect(page.locator('tbody')).toContainText('007');
  const retried = await page.request.post('/Accommodation/Create', { form: batch, maxRedirects: 0 });
  expect(retried.status()).toBe(302);
  await expect(page.locator('tbody')).toContainText('008');
  await page.goto('/Accommodation/Types');
  await page.getByLabel('Rename Garden Suite').fill('Courtyard Suite');
  await page.getByLabel('Rename Garden Suite').locator('..').getByRole('button', { name: 'Rename', exact: true }).click();
  await expect(page.getByLabel('Rename Courtyard Suite')).toBeVisible();
  await expect(page.getByRole('button', { name: 'Remove', exact: true })).toHaveCount(0);
  await page.goto('/Accommodation/Create');
  await page.locator('#Room_RoomType').selectOption({ label: 'Courtyard Suite' });
  await page.locator('#Room_RoomNo').fill('008, 009');
  await page.locator('#Room_BedsCount').fill('2');
  await page.getByRole('button', { name: 'Add rooms' }).click();
  await expect(page.locator('main')).toContainText('No rooms were added');
  const day = n => new Date(Date.now() + n * 86400000).toISOString().slice(0, 10);
  await expect(page.locator('#Room_Price,#Room_PriceUSD')).toHaveCount(0);
  await page.goto('/TypeRates');
  const tariff = page.locator('section').filter({has:page.getByRole('heading',{name:/Courtyard Suite/})}).locator('form');
  for (const [field, amount] of Object.entries({'Base.USD':100,'Base.LKR':30000,'Bed.USD':20,'Bed.LKR':6000}))
    await tariff.locator('[name="calendar.'+field+'"]').fill(String(amount));
  await tariff.locator('[name="calendar.Decision"]').fill('Approved suite pricing');
  await tariff.getByRole('button',{name:'Publish type pricing'}).click();
  await expect(page.locator('main')).toContainText('Published pricing');
  await fillReservation(page, 'Type Guest', day(20), day(22), '008', 2);
  await expect(page.locator('#availableRooms')).not.toContainText('Room 009 -');
  const group = page.locator('[data-room-group]').filter({ hasText: 'Room 008 -' });
  await expect(group).toContainText('Courtyard Suite');
  const count = group.locator('select[data-room-count]');
  await expect(count).toHaveValue('1');
  await count.selectOption('2');
  await expect(group.locator(':checked[type=checkbox]')).toHaveCount(2);
  const allocations = page.locator('input[name^="roomGuests-"]');
  await expect(allocations).toHaveCount(2);
  for (const allocation of await allocations.all()) await expect(allocation).toHaveValue('1');
  await expect(page.locator('#stayQuote')).toContainText('USD 400.00');
  await submitToGrid(page);
  const row = page.locator('#reservationGrid tr').filter({ hasText: 'Type Guest' });
  await expect(row).toContainText('007');
  await expect(row).toContainText('008');
  if (process.env.Orchid__Shell === 'true') {
    await row.getByRole('button', {name:'Type Guest'}).click();
    const drawer = page.locator('#stay-drawer');
    const wrongHotel = new URL(await drawer.getAttribute("data-url"),page.url());
    wrongHotel.searchParams.set("id", await row.getAttribute("data-stay-id"));
    wrongHotel.searchParams.set("hotel", "00000000-0000-0000-0000-000000000001");
    const denied = await page.request.get(wrongHotel.href,{maxRedirects:0});
    expect([302,403]).toContain(denied.status());
    expect(await denied.text()).not.toContain("Type Guest");
    await expect(drawer.locator('.kg-rooms')).toContainText('007');
    await expect(drawer.locator('.kg-rooms')).toContainText('008');
    await expect(drawer.locator('.stay-money')).toContainText('USD 400.00');
    await drawer.getByRole('button', {name:'Actions'}).click();
    await expect(drawer.getByRole('link', {name:'Cancel reservation'})).toBeVisible();
    await expect(drawer.getByRole('link', {name:'Mark no-show'})).toHaveCount(0);
    await drawer.getByRole('button', {name:'Extend stay'}).click();
    await expect(drawer.locator('[name=Direction]')).toHaveValue('Extend');
    await expect(drawer.locator('[name=Departure]')).toBeVisible();
    await page.keyboard.press('Escape');
    await expect(drawer).toBeHidden();
    const stayId = await row.getAttribute('data-stay-id');
    await page.goto('/Reserve/Details?id='+stayId);
    await expect(page).toHaveURL(/openStay=\d+/);
    await expect(drawer.locator('.kg-lead')).toContainText('Type Guest');
    await expect(drawer.locator('a[href*="/Reserve/Details"]')).toHaveCount(0);
    await page.goto('/Calender/CalenderView?startDate='+day(20)+'&endDate='+day(23));
    await page.locator('#planner a[data-ref="'+stayId+'"]').first().click();
    await expect(drawer.locator('.kg-lead')).toContainText('Type Guest');
    await expect(drawer.locator('.stay-money')).toContainText('USD 400.00');
    await drawer.getByRole('link',{name:'View billing'}).click();
    await page.locator('[data-folio] [data-actions][data-open-stay]').click();
    await expect(drawer.locator('.stay-actions')).toBeVisible();
    await expect(drawer.getByRole('link',{name:'Cancel reservation'})).toBeVisible();
  }
});

test('catalogue preview, replay, stale edits, overrides and retirement', async ({ page }) => {
  await login(page);
  await page.goto('/Catalogue');
  const shortcut = page.locator('.cap-switch a[title="Courtyard Suite"]');
  await shortcut.click();
  await expect(shortcut).toHaveAttribute('aria-current','true');
  await expect(page.locator('.cap-panel:visible')).toHaveCount(1);
  const form = page.locator('section').filter({ hasText: 'Courtyard Suite' }).locator('form').first();
  await form.locator('[name=code]').fill('COURT');
  await form.locator('[name=adults]').fill('2');
  await form.locator('[name=children]').fill('1');
  await form.locator('[name=layout]').fill('Twin');
  const date = n => new Date(Date.now() + n * 86400000).toISOString().slice(0, 10);
  await form.locator('[name=activeUntil]').fill(date(30));
  const original = await form.evaluate(el => Object.fromEntries(new FormData(el)));
  await form.getByRole('button', { name: 'Save defaults and map 2 rooms' }).click();
  await expect(page.locator('main')).toContainText('Newly mapped rooms: 2');
  const replay = await page.request.post('/Catalogue', { form: original });
  expect(await replay.text()).toContain('Already saved');
  const stale = await page.request.post('/Catalogue', {
    form: { ...original, requestId: '44fff1cb-8cee-4e6f-9233-d893de6accfa' }
  });
  expect(await stale.text()).toContain('Catalogue changed');
  await page.reload();
  await expect(page.locator('.cap-switch a[aria-current]')).toContainText('COURT');
  await page.locator('.cap-panel:visible').getByText('Edit type defaults',{exact:true}).click();
  await form.locator('[name=activeUntil]').fill(date(10));
  await form.getByRole('button', { name: 'Save defaults and map 0 rooms' }).click();
  await expect(page.locator('main')).toContainText('Active dates would exclude');
  const query = async n => (await page.request.get('/Reserve/Create?handler=AvailableRooms&checkInDate=' +
    date(n) + '&checkOutDate=' + date(n + 1))).text();
  expect(await query(29)).toContain('Room 007 -');
  expect(await query(30)).not.toContain('Room 007 -');
  const room = page.locator('.cap-panel:visible [data-page-row]').filter({
    has: page.locator('strong').filter({ hasText: /^Room 007$/ })
  });
  const overrides = room.locator(':scope > details');
  const toggle = overrides.locator(':scope > summary');
  await expect(toggle).toHaveText('Advanced room overrides and retirement');
  await toggle.click();
  await overrides.locator('[name=amenities]').fill('Garden terrace');
  await overrides.getByRole('button', { name: 'Save overrides' }).click();
  await expect(room).toContainText('Garden terrace');
  await toggle.click();
  await overrides.getByRole('button', { name: 'Retire room' }).click();
  await page.locator('dialog.keeper-dialog').getByRole('button',{name:'Continue'}).click();
  await expect(page.locator('main')).toContainText('Release holds or reassign active stays');
  await page.goto('/Accommodation/Types');
  await page.getByLabel('Rename Courtyard Suite').fill('Updated Suite');
  await page.getByLabel('Rename Courtyard Suite').locator('..').getByRole('button', { name: 'Rename', exact: true }).click();
  await expect(page.getByLabel('Rename Updated Suite')).toBeVisible();
  await page.goto('/Reserve');
  await page.locator('#reservationGrid tr').filter({ hasText: 'Type Guest' })
    .getByRole('link', { name: 'Billing' }).click();
  await expect(page.locator('details table').first()).toContainText('Courtyard Suite');
});

test('linked offers share availability with rooms, holds and maintenance', async ({ page }) => {
  await login(page);
  await page.goto('/Inventory');
  const bed = page.locator('form:has(select[name=bed])');
  for (const n of [1, 2]) {
    await bed.locator('[name=name]').fill('Shared ' + n);
    await bed.locator('[name=bed]').selectOption({ label: '007 · Bed ' + n });
    await bed.getByRole('button').click();
    await expect(page.locator('main')).toContainText('Shared ' + n);
  }
  await page.getByLabel('Group name').fill('Garden Villa');
  await page.getByRole('checkbox', {name:'007'}).check();
  await page.getByRole('checkbox', {name:'008'}).check();
  await page.getByRole('button', {name:'Publish group'}).click();
  await expect(page.locator('main')).toContainText('Garden Villa');
  const day = n => new Date(Date.now() + n * 86400000).toISOString().slice(0, 10);
  const query = async n => (await page.request.get('/Reserve/Create?handler=AvailableRooms&checkInDate=' +
    day(n) + '&checkOutDate=' + day(n+1))).text();
  const availability = await page.request.get('/Availability?handler=AvailableRooms&checkInDate=' + day(5) + '&checkOutDate=' + day(7));
  expect(await availability.text()).toMatch(/Shared 1[\s\S]*?USD 40.00/);
  await fillReservation(page, 'Bed Guest', day(5), day(7), '007');
  await page.getByRole('radio', {name:/Shared 1/}).check();
  await expect(page.locator('#stayQuote')).toContainText('USD 40.00');
  await page.locator('#holdRooms').click();
  await expect(page.locator('#holdStatus')).toContainText('Rooms held');
  const second = await page.context().newPage();
  try {
    await second.goto('/Reserve/Create');
    await second.locator('#checkInDate').fill(day(5));
    await second.locator('#checkOutDate').fill(day(7));
    await second.getByRole('button', { name: 'Check Availability' }).click();
    const results = second.locator('#availableRooms');
    await expect(results.getByRole('radio', { name: /Shared 2/ })).toBeVisible();
    await expect(results.getByText('Room 008 -')).toBeVisible();
    for (const unavailable of ['Shared 1', 'Room 007 -', 'Garden Villa'])
      await expect(results).not.toContainText(unavailable);
  } finally {
    await second.close();
  }
  await submitToGrid(page);
  await expect(page.locator('#reservationGrid')).toContainText('Shared 1');
  const occupied = await query(6);
  expect(occupied).toContain('Shared 2');
  expect(occupied).not.toContain('Shared 1');
  expect(occupied).not.toContain('Room 007 -');
  expect(occupied).not.toContain('Garden Villa');
  expect(await query(7)).toContain('Garden Villa');
  await page.goto('/Inventory');
  await page.getByRole('navigation', { name: 'Accommodation sections' }).getByText('Maintenance blocks').click();
  await expect(page.getByRole('heading', { name: 'Maintenance blocks', exact: true })).toBeVisible();
  const block = page.locator('form:has(select[name=roomId])');
  await block.locator('select[name=roomId]').selectOption({ label: '007' });
  await block.locator('[name=start]').fill(day(5));
  await block.locator('[name=end]').fill(day(8));
  await block.locator('[name=name]').fill('Inspection');
  await block.getByRole('button').click();
  await expect(page.locator('main')).toContainText('already booked');
  await block.locator('select[name=roomId]').selectOption({ label: '007' });
  await block.locator('[name=start]').fill(day(7));
  await block.locator('[name=end]').fill(day(8));
  await block.locator('[name=name]').fill('Inspection');
  await block.getByRole('button').click();
  await expect(page.locator('main')).toContainText('Inspection');
  const blocked = await query(7);
  expect(blocked).not.toContain('Shared 2');
  expect(blocked).not.toContain('Garden Villa');
  await page.getByRole('button', {name:'Release block'}).click();
  await expect(page.locator('main')).not.toContainText('Inspection');
  await fillReservation(page, 'Villa Guest', day(7), day(8), '007');
  await page.getByRole('radio', {name:/Garden Villa/}).check();
  await expect(page.locator('#stayQuote')).toContainText('USD 200.00');
  await submitToGrid(page);
  await expect(page.locator('#reservationGrid')).toContainText('Garden Villa');
  const exclusive = await query(7);
  for (const label of ['Shared 1', 'Shared 2', 'Room 007 -', 'Room 008 -', 'Garden Villa'])
    expect(exclusive).not.toContain(label);
});

test('mixed plan nights, stale terms, capacity and original contract', async ({page}) => {
  await login(page);
  const day = n => new Date(Date.now() + n * 86400000).toISOString().slice(0, 10);
  await page.goto('/Catalogue');
  await page.locator('.cap-switch a').filter({hasText:'COURT'}).click();
  const policy = page.locator('.cap-panel:visible details[id^="limits-"]');
  await policy.locator(':scope > summary').click();
  await policy.locator('[name="Rules.Normal"]').fill('3');
  await policy.locator('[name="Rules.Physical"]').fill('3');
  await policy.locator('[name="Rules.Evidence"]').fill('Training property family capacity');
  await policy.getByRole('button',{name:'Publish policy'}).click();
  await expect(page.locator('main')).toContainText('New policy published');
  await page.goto('/RatePlans');
  await expect(page.locator('[name="Terms.ChildThrough"]')).toHaveCount(0);
  for (const [field, value] of Object.entries({
    Code: 'FLEX', Terms_Name: 'Garden flexible', Terms_Meals: 'Breakfast',
    Terms_Cancellation: 'Free up to two days', Terms_Deposit: 'One night',
    Terms_Nightly_USD: '10', Terms_Seasonal_USD: '25', Terms_Child_USD: '5',
    Terms_From: day(13), Terms_Until: day(16)
  })) await page.locator('#' + field).fill(value);
  await page.locator('[name="Terms.Types"]').first().check();
  await page.getByRole('button', {name:'Publish version'}).click();
  await expect(page.locator('main')).toContainText('Saved FLEX version 1');
  const manager = await page.context().newPage();
  const revise = async version => {
    await manager.goto('/RatePlans');
    await manager.getByText('Revise FLEX').click();
    await manager.locator('#Terms_Deposit').fill('Policy ' + version);
    await manager.getByRole('button', {name:'Publish version'}).click();
    await expect(manager.locator('main')).toContainText('Saved FLEX version ' + version);
  };
  const search = async () => {
    await fillReservation(page, 'Plan Guest', day(12), day(14), '008');
    await page.locator('#planId').selectOption({index:1});
    await page.locator('#Reservations_GuestCount').fill('3');
    const check = page.getByRole('button', {name:'Check Availability'});
    await check.click();
    await expect(page.locator('#availableRooms')).toContainText('No rooms available');
    await page.locator('#ages').fill('8');
    await check.click();
    await page.getByText('Room 008 -').locator('..').getByRole('checkbox').check();
    await expect(page.locator('#stayQuote')).toContainText('USD 245.00');
  };
  await search();
  await revise(2);
  await confirmReservation(page);
  await expect(page.locator('main')).toContainText('Plan changed or unavailable');
  await search();
  await submitToGrid(page);
  const row = page.locator('#reservationGrid tr').filter({hasText:'Plan Guest'});
  await expect(row).toBeVisible();
  await revise(3);
  await manager.close();
  await row.getByRole('link', {name:'Billing'}).click();
  await expect(page.locator('main')).toContainText('USD 245.00 gross');
  await expect(page.locator('main')).toContainText('Policy 2');
  await expect(page.locator('main')).not.toContainText('Policy 3');
});

test('type preview without allocation, revised prices and a same-type move', async ({page}) => {
  await login(page);
  const day = n => new Date(Date.now() + n * 86400000).toISOString().slice(0, 10);
  await page.goto('/TypeRates');
  const preview = page.locator('form:has(select[name=plan])');
  await preview.locator('select[name=key]').selectOption({label:'Updated Suite'});
  await preview.locator('[name=start]').fill(day(12));
  await preview.locator('[name=end]').fill(day(14));
  await preview.getByRole('button').click();
  await expect(page.locator('main')).toContainText('Total USD 200.00');
  await preview.locator('[name=plan]').selectOption({index:1});
  await preview.locator('[name=guests]').fill('3');
  await preview.getByRole('button').click();
  await expect(page.locator('main')).toContainText('Type capacity is');
  await expect(preview.locator('[name=start]')).toHaveValue(day(12));
  await expect(preview.locator('[name=guests]')).toHaveValue('3');
  await preview.locator('[name=ages]').fill('8');
  await preview.getByRole('button').click();
  await expect(page.locator('main')).toContainText('Total USD 245.00');
  const tariff = page.locator('section').filter({has:page.getByRole('heading',{name:/Updated Suite/})}).locator('form');
  await tariff.locator('[name="calendar.Base.USD"]').fill('175');
  await tariff.locator('[name="calendar.Decision"]').fill('Future rate test');
  const stale = await tariff.evaluate(el => Object.fromEntries(new FormData(el)));
  await tariff.getByRole('button',{name:'Publish type pricing'}).click();
  await expect(page.locator('main')).toContainText('Published pricing');
  expect((await page.request.post('/TypeRates',{form:stale})).status()).toBe(409);
  await page.goto('/Reserve');
  const guest = page.locator('#reservationGrid tr').filter({hasText:'Plan Guest'});
  await guest.getByRole('link',{name:'Move',exact:true}).click();
  await page.locator('select[name=target]').selectOption({label:'007'});
  await page.getByRole('button',{name:'Confirm move'}).click();
  await expect(guest).toContainText('007');
  await guest.getByRole('link',{name:'Billing'}).click();
  await expect(page.locator('main')).toContainText('Reassign · USD 245.00 gross');
  const revisions = page.locator('details details').filter({has:page.locator('table')});
  await expect(revisions.first().locator('th').nth(1)).toHaveText('Room No.');
  await expect(revisions.first().locator('tbody td:nth-child(2)')).toHaveText(['007','007']);
  await expect(revisions.last().locator('tbody td:nth-child(2)')).toHaveText(['008','008']);
  await expect(page.locator('main')).toContainText('Policy 2');
});

test('shared booking fields use the same labels',async({page})=>{
  await login(page);
  const fields=[
    ['checkInDate','d0'],['checkOutDate','d1'],['planId','d8'],
    ['Reservations_SelectedCurrency','d5'],['Reservations_ThirdPartyHandlerId','source'],
    ['Reservations_BookingReference','reference'],['Reservations_CustomerName','leadName'],
    ['Reservations_NIN','leadDocument'],['Reservations_Country','leadCountry'],
    ['Reservations_Address','leadAddress'],['Reservations_Mobile','leadMobile'],['Reservations_Email','leadEmail']
  ];
  async function labels(path,index){
    await page.goto('/Reserve/'+path);
    const country=page.locator(index===0?'#Reservations_Country':'#leadCountry');
    await expect(country.locator('option')).toHaveCount(250);
    await expect(country).toHaveValue('');
    await expect(country.locator('option[value="Sri Lanka"]')).toHaveCount(1);
    if(index===0){
      await country.selectOption('Sri Lanka');
      await expect(country).toHaveValue('Sri Lanka');
    }
    return page.evaluate(ids=>ids.map(id=>{
      const label=document.getElementById(id)?.labels?.[0];
      if(!label) throw Error('Missing label for '+id);
      return [...label.childNodes].filter(n=>n.nodeType===Node.TEXT_NODE).map(n=>n.textContent.trim()).join('');
    }),fields.map(row=>row[index]));
  }
  const quick=await labels('Create',0);
  expect(quick.every(Boolean)).toBeTruthy();
  expect(await labels('Builder',1)).toEqual(quick);
});

test('tentative rooms remain protected until release',async({page})=>{
  const day=n=>new Date(Date.now()+n*86400000).toISOString().slice(0,10);
  await login(page);
  await page.goto('/Reserve/Builder');
  await page.locator('#d0').fill(day(24));
  await page.locator('#d1').fill(day(27));
  await page.locator('#d2').fill('4');
  await page.locator('#d6').fill('2');
  await page.locator('#d7').selectOption({label:'Updated Suite'});
  await page.locator('#recommend').click();
  await expect(page.locator('#choices')).toContainText('USD 1050.00');
  await page.getByText('Use combination').first().click();
  await expect(page.locator('#lines fieldset')).toHaveCount(2);
  await page.locator('#priceMethod').selectOption('Negotiated');
  await page.locator('#priceMode').selectOption('Rooms');
  await page.locator('#priceValues').fill('500,499.99');
  await page.locator('#priceReason').fill('Two rooms together');
  await page.locator('#quote').click();
  await expect(page.locator('#review')).toContainText('Agreed USD 999.99');
  await page.locator('#priceMethod').selectOption('Standard');
  await page.locator('#lines fieldset').first().getByLabel('Assignment').selectOption({label:'007'});
  await page.locator('#quote').click();
  await expect(page.locator('#review')).toContainText('Exact 007');
  const cutoff=hours=>new Date(Date.now()+(hours+5.5)*3600000).toISOString().slice(0,16);
  await page.locator('#pendingStay summary').click();
  await page.locator('#pendingGuest').fill('Tentative guest');
  await page.locator('#pendingContact').fill('1234567890');
  await page.locator('#pendingReason').fill('Waiting for call');
  const expiry=page.locator('#pendingDeadline');
  await expect(expiry).toHaveValue(await expiry.getAttribute('max'));
  await expiry.fill(cutoff(3));
  await page.locator('#savePending').click();
  await expect(page.locator('main article').first()).toContainText('Tentative guest');
  await expect(page.locator('main article').first()).toContainText(/USD 1,?050\.00/);
  await page.goto('/Calender/CalenderView?startDate='+day(24)+'&endDate='+day(27));
  await expect(page.locator('.stay.tentative')).toHaveCount(2);
  await page.goto('/Reserve/Tentative');
  const card=page.locator('main article').first();
  await card.locator('summary.tent-row').click();
  await card.getByText('Change deadline or release').click();
  await card.locator('input[name=deadline]').fill(cutoff(6));
  await card.getByText('Extend hold').click();
  await expect(page.locator('main')).toContainText('Deadline extended');
  await card.locator('summary.tent-row').click();
  await card.getByText('Change deadline or release').click();
  await card.getByLabel('Release all rooms').check();
  await card.getByText('Release hold').click();
  await expect(card).toContainText('Released');
  await page.getByLabel('Filter holds').selectOption('Held');
  await expect(card).toBeHidden();
  await page.getByLabel('Filter holds').selectOption('Released');
  await page.getByLabel('Search holds').fill('007');
  await expect(card).toBeVisible();
});

let multiRoomBilling;
test('compare four adults, customise, hold and confirm two rooms',async({page})=>{
  test.setTimeout(90_000);
  const day=n=>new Date(Date.now()+n*86400000).toISOString().slice(0,10);
  await login(page);
  await page.goto('/Reserve/Builder');
  await page.locator('#d0').fill(day(24));
  await page.locator('#d1').fill(day(27));
  await page.locator('#d2').fill('4');
  await page.locator('#d6').fill('2');
  await page.locator('#d7').selectOption({label:'Updated Suite'});
  await page.locator('#recommend').click();
  await expect(page.locator('#choices')).toContainText('USD 1050.00');
  await page.getByText('Use combination').first().click();
  await expect(page.locator('#lines fieldset')).toHaveCount(2);
  await page.locator('#priceMethod').selectOption('Negotiated');
  await page.locator('#priceMode').selectOption('Rooms');
  await page.locator('#priceValues').fill('500,499.99');
  await page.locator('#priceReason').fill('Two rooms together');
  await page.locator('#quote').click();
  await expect(page.locator('#review')).toContainText('Agreed USD 999.99');
  await page.locator('#priceMode').selectOption('Nights');
  await page.locator('#priceValues').fill('170,175,180,168,177,180');
  await page.locator('#lines fieldset').first().getByLabel('Assignment').selectOption({label:'007'});
  await page.locator('#quote').click();
  await expect(page.locator('#review')).toContainText('Exact 007');
  await page.locator('#pendingStay summary').click();
  await expect(page.locator('#savePending')).toBeVisible();
  await page.locator('#pendingStay summary').click();
  await page.getByRole('button',{name:'Hold all rooms',exact:true}).click();
  await expect(page.locator('#checkout')).toBeVisible();
  await expect(page.locator('#heldStatus')).toContainText('Held until');
  await expect(page.locator('#bookingPath [aria-current]')).toContainText('Guest & confirm');
  await expect(page.locator('#review')).not.toContainText('Rooms are not reserved yet');
  await page.reload();
  await page.locator('#myHolds').click();
  await page.locator('article[data-left]').filter({hasText:'007'}).first().getByText('Resume booking').click();
  await expect(page.locator('#review')).toContainText('Exact 007');
  await expect(page.locator('#review')).toContainText('USD 168.00');
  await expect(page.locator('#review')).toContainText('Agreed USD 1050.00');
  for(const [key,value] of Object.entries({Name:'Desk Party',Document:'TEST12',Address:'1 Road',Mobile:'1234567890'}))
    await page.locator('#lead'+key).fill(value);
  await page.locator('#leadCountry').selectOption('Sri Lanka');
  await page.locator('#takeAdvance').check();
  await page.locator('#advanceAmount').fill('10');
  await page.locator('#advanceMethod').selectOption('Card');
  await expect(page.locator('#advanceBalance')).toContainText('USD 1040.00');
  await page.locator('#confirm').click();
  const reviewDialog = page.getByRole('dialog', { name: 'Confirm reservation?', exact: true });
  await expect(reviewDialog).toContainText('Desk Party');
  await expect(reviewDialog).toContainText('USD 1050.00');
  // Observe the single confirmation POST without retrying a financial operation.
  const [confirmation] = await Promise.all([
    page.waitForResponse(response => {
      const request = response.request();
      return request.method() === 'POST' && new URL(response.url()).pathname === '/Reserve/Builder'
        && new URLSearchParams(request.postData()).get('operation') === 'confirm';
    }, { timeout: 30_000 }),
    acceptReservationReview(page),
  ]);
  expect(confirmation.status(), 'Booking confirmation HTTP status').toBe(200);
  const { reservationId } = await confirmation.json();
  expect(reservationId).toBeGreaterThan(0);
  await expect(page.locator('#message')).toContainText('Confirmed reservation #' + reservationId);
  await page.getByRole('link',{name:'View reservations'}).click();
  await page.locator('#reservationGrid tr').filter({hasText:'Desk Party'}).getByRole('link',{name:'Billing'}).click();
  multiRoomBilling=page.url();
  const history=page.locator('details').filter({hasText:'Reservation history'}).first();
  await expect(page.locator('#folio [data-payment-lines] tbody')).toContainText('USD 10.00');
  await expect(page.locator('#invoice [data-payment-lines] tbody')).toContainText('Card');
  await page.getByRole('button',{name:'Payment options'}).click();
  await page.getByRole('button',{name:'Refund payment',exact:true}).click();
  const credit=page.locator('section[aria-label="Payments"] details').filter({hasText:'Refund R'}).first();
  await credit.locator('summary').click();
  await credit.locator('[name="Entry.Amount"]').fill('10');
  await credit.locator('[name="correction"]').check();
  await credit.locator('[name="Entry.Memo"]').fill('Duplicate advance entry');
  await credit.getByRole('button').click();
  await page.getByRole('button',{name:'Yes, proceed!',exact:true}).click();
  await expect(page.locator('#folio [data-payment-lines] tbody')).toContainText('Payment correction');
  await expect(page.locator('a[href*="document=refund"]')).toHaveCount(0);
  const correctionURL=new URL(page.url());
  correctionURL.searchParams.set('document','refund');
  expect((await page.request.get(correctionURL.href)).status()).toBe(404);
  await expect(history).toContainText('Exact · Room 007');
  await expect(history).toContainText('Type booking · Room 008');
  await expect(history).toContainText('UTC+05:30');
  await expect(history).not.toContainText('Room ID');
  await page.goto('/Reserve');
  const group=page.locator('#reservationGrid tr').filter({hasText:'Desk Party'});
  await expect(group.locator('.kg-numbers > span').filter({hasText:'008'}).locator('abbr')).toHaveText('PRV');
  await expect(group.locator('.kg-numbers abbr')).toHaveAttribute('title','Provisional room assignment');
  await group.getByRole('link',{name:'Move',exact:true}).click();
  await expect(page.locator('main')).toContainText('Room 007 · Confirmed and locked');
  const [assignment] = await Promise.all([
    page.waitForResponse(response => {
      const request = response.request();
      return request.isNavigationRequest() && request.method() === 'POST' &&
        request.frame() === page.mainFrame();
    }, { timeout: 30_000 }),
    page.getByRole('button', { name: 'Confirm assignment · 008' }).click().then(() =>
      page.locator('dialog.keeper-dialog').getByRole('button',{name:'Continue'}).click())
  ]);
  expect(assignment.status(), 'Room assignment should redirect to reservations').toBe(302);
  await expect(page.locator('#reservationGrid')).toBeVisible({ timeout: 30_000 });
  await expect(group).toContainText('008');
  await expect(group.locator('.kg-numbers abbr')).toHaveCount(0);
});

test('review, extend and restore a direct two-room departure',async({page})=>{
  await login(page);
  for(const offset of [28,27]){
    await page.goto('/Reserve');
    await page.locator('#reservationGrid tr').filter({hasText:'Desk Party'}).getByRole('link',{name:'Move',exact:true}).click();
    await page.getByRole('link',{name:'Review departure change'}).click();
    await page.locator('#Departure').fill(new Date(Date.now()+offset*86400000).toISOString().slice(0,10));
    await page.getByRole('button',{name:'Review nights'}).click();
    const form = page.locator('form.departure-form');
    if(offset===28){
      await expect(form.locator('h2')).toContainText('Guest pays · Additional nights 1');
      await form.locator('select[name=PriceMode]').selectOption('Published');
      await form.getByRole('button',{name:'Review nights'}).click();
    }
    const nights = form.locator('[data-page-row]');
    await expect(nights).toHaveCount(4);
    await expect(nights.filter({hasText:'Retained'})).toHaveCount(3);
    await expect(nights.last()).toContainText(offset===28?'Added':'Removed');
    await form.locator('input[type=checkbox][name=Reviewed]').check();
    await page.getByRole('button',{name:'Accept departure and total'}).click();
    await expect(page.locator('#reservationGrid')).toContainText('Desk Party');
  }
});

test('authorised policy publication and quote-specific review',async({page})=>{
  const day=n=>new Date(Date.now()+n*86400000).toISOString().slice(0,10);
  await login(page);
  await page.goto('/Accommodation/Occupancy');
  await page.getByRole('link',{name:/COURT ·/}).click();
  for (const [key,value] of Object.entries({Normal:2,Physical:3,ExtraBeds:1,Evidence:'Training property permit'}))
    await page.locator('#Rules_'+key).fill(String(value));
  await page.locator('#Rules_OccupancyApproval').check();
  await page.getByText('Publish policy',{exact:true}).click();
  await expect(page.locator('main')).toContainText('New policy published');
  const equipment = page.locator('main a[href*="pricing=true"]').filter({hasText:'Extra bed and cot prices'}).last();
  await equipment.click();
  await expect(page.locator('#Rules_Physical')).toHaveCount(0);
  await page.locator('#Rules_Extra_USD').fill('15');
  await page.locator('#Rules_Extra_LKR').fill('4500');
  await page.getByRole('button',{name:'Publish prices'}).click();
  await page.locator('main').getByText('Edit occupancy rules',{exact:true}).click();
  await expect(page.locator('#Rules_Physical')).toHaveValue('3');
  await expect(page.locator('#Rules_OccupancyApproval')).toBeChecked();
  await page.getByText('Publish policy',{exact:true}).click();
  await equipment.click();
  await expect(page.locator('#Rules_Extra_USD')).toHaveValue(/^15(\.00)?$/);
  await expect(page.locator('#Rules_Extra_LKR')).toHaveValue(/^4500(\.00)?$/);
  await page.goto('/Reserve/Builder');
  await page.locator('#d0').fill(day(16));
  await page.locator('#d1').fill(day(18));
  await page.locator('#d2').fill('3');
  await page.locator('#d7').selectOption({label:'Updated Suite'});
  await page.locator('#add').click();
  for (const box of await page.locator('#lines input[type=checkbox]').all()) await box.check();
  await page.locator('#quote').click();
  await expect(page.locator('#message')).toContainText('Physical maximum');
  await page.getByLabel('Extra beds',{exact:true}).fill('1');
  await page.locator('#quote').click();
  await expect(page.locator('#review')).toContainText('USD 380.00');
  await page.locator('#review').getByLabel('Reason').fill('Third adult');
  await page.getByRole('button',{name:'Requested',exact:true}).click();
  await expect(page.locator('#message')).toContainText('Decision recorded');
  await page.locator('#audit').click();
  await page.locator('#history').getByLabel('Reason').fill('Physical limit verified');
  await page.getByRole('button',{name:'Approved',exact:true}).click();
  await expect(page.locator('#message')).toContainText('Decision recorded');
  await page.getByRole('button',{name:'Hold all rooms',exact:true}).click();
  await expect(page.locator('#checkout')).toBeVisible();
  await page.locator('#release').click();
  await expect(page.locator('#message')).toContainText('Hold released');
});

test('preview, publish and retire a property occasion without copying defaults',async({page})=>{
  await login(page);
  await page.goto('/RatePlans');
  await page.getByRole('main').getByRole('link',{name:'Seasonal occasions'}).click();
  await page.locator('#Title').fill('Festival');
  await page.locator('#Start').fill('2031-12-20');
  await page.locator('#End').fill('2031-12-27');
  await page.locator('#All').check();
  await page.locator('#Percent').fill('20');
  await page.getByRole('button',{name:'Preview prices'}).click();
  const row=page.locator('tbody tr').filter({hasText:'Updated Suite'});
  await expect(row).toContainText('175.00');
  await expect(row).toContainText('210.00');
  await page.getByRole('button',{name:'Publish occasion'}).click();
  await expect(page.locator('main')).toContainText('Published occasion for');
  await page.getByRole('button',{name:'Retire occasion'}).click();
  await page.locator('dialog.keeper-dialog').getByRole('button',{name:'Continue'}).click();
  await expect(page.locator('main')).toContainText('Retired occasion for');
});

test('recheck a suggested linked group and exclude sold components',async({page})=>{
  await login(page);
  await page.goto('/Reserve/Builder');
  const day=n=>new Date(Date.now()+n*86400000).toISOString().slice(0,10);
  await page.getByText('Individual beds and exclusive groups',{exact:true}).click();
  await page.locator('#d0').fill(day(24));
  await page.locator('#d1').fill(day(27));
  await page.locator('#findLinked').click();
  await expect(page.locator('#linkedResults')).toContainText('No matching linked offers');
  await page.locator('#d0').fill(day(28));
  await page.locator('#d1').fill(day(29));
  await page.locator('#findLinked').click();
  await page.locator('#linkedResults p').filter({hasText:'Garden Villa'}).getByRole('link').click();
  await expect(page.getByRole('radio',{name:/Garden Villa/})).toBeChecked();
  await expect(page.locator('#Reservations_GuestCount')).toHaveValue('2');
});

test('manager reviews scheduled room nights by property date', async({page})=>{
  await login(page);
  await page.goto('/Reserve');
  await (await desktopDestination(page, 'Reports', 'Daily reconciliation')).click();
  await page.locator('#BusinessDate').fill(new Date(Date.now()+24*86400000).toISOString().slice(0,10));
  await page.getByRole('button',{name:'Review day'}).click();
  await expect(page.locator('main')).toContainText('Assigned room nights');
  await expect(page.locator('tbody tr')).not.toHaveCount(0);
});

test('cancel one Standard room while preserving the remaining price',async({page})=>{
  await login(page);
  await page.goto('/Reserve');
  const row=page.locator('#reservationGrid tr').filter({hasText:'Desk Party'});
  await row.getByRole('link',{name:'Move',exact:true}).click();
  await page.getByText('Separate or cancel one room and its guests',{exact:true}).click();
  const form=page.locator('form').filter({hasText:'Cancel room 008'});
  await expect(form).toContainText('Remaining USD 525.00');
  await form.getByRole('checkbox').check();
  await form.getByRole('button',{name:'Cancel room 008'}).click();
  await page.locator('dialog.keeper-dialog').getByRole('button',{name:'Continue'}).click();
  await expect(row).toContainText('007');
  await row.getByRole('link',{name:'Billing'}).click();
  await expect(page.locator('main')).toContainText('CancelLine');
  await expect(page.locator('main')).toContainText('USD 525.00 gross');
});

test('property guest directory confirms potential duplicates before saving',async({page})=>{
  await login(page);
  await page.goto('/Reserve');
  await (await desktopDestination(page, 'Guests', 'Guest directory')).click();
  await page.locator('[name="fullName"]').fill('Visitor Example');
  await page.getByRole('button',{name:'Save profile'}).click();
  await expect(page.getByRole('heading',{name:'Register Visitor Example'})).toBeVisible();
  await page.getByRole('link',{name:'New profile'}).click();
  await page.locator('[name="fullName"]').fill('Visitor Example');
  await page.getByRole('button',{name:'Save profile'}).click();
  await expect(page.locator('main')).toContainText('Review possible duplicates');
  await page.locator('[name="term"]').fill('Visitor');
  await page.getByRole('button',{name:'Search profiles'}).click();
  await page.getByRole('link',{name:'Visitor Example'}).click();
  await expect(page.getByRole('heading',{name:'Stay history'})).toBeVisible();
});

test('manager can review group inventory and agreements',async({page})=>{
  await login(page);
  await page.goto('/Reserve/Blocks');
  await expect(page.getByRole('button',{name:'Hold group'})).toBeVisible();
  await page.goto('/Reserve/Agreements');
  await expect(page.getByRole('button',{name:'Publish agreement'})).toBeVisible();
});

test('mixed booking reviews and releases linked and private inventory',async({page})=>{
  await login(page);
  await page.goto('/Reserve/Mixed');
  const day=n=>new Date(Date.now()+86400000*n).toISOString().slice(0,10);
  await page.locator('[name=start]').fill(day(28));
  await page.locator('[name=end]').fill(day(29));
  await page.getByRole('checkbox',{name:'Bed Shared 1'}).check();
  await page.getByRole('checkbox',{name:'Room 008'}).check();
  await page.getByRole('button',{name:/Hold for 10 minutes/}).click();
  await expect(page.locator('main')).toContainText('Total USD');
  await page.getByLabel('I verified this selection').check();
  await page.getByRole('button',{name:'Release all items'}).click();
  await expect(page.locator('main')).toContainText('Released');
});

test('hold a group, pick up one room, release the other and verify the day',async({page})=>{
  await login(page);
  const day=n=>new Date(Date.now()+86400000*n).toISOString().slice(0,10);
  await page.goto('/Reserve/Blocks');
  for(const [name,value] of Object.entries({label:'Training wedding',start:day(28),end:day(29),hotelCutoff:day(26)+'T12:00'}))
    await page.locator('[name='+name+']').fill(value);
  for(const room of ['007','008']) await page.getByRole('checkbox',{name:room,exact:true}).check();
  await page.getByRole('button',{name:'Hold group'}).click();
  await expect(page.locator('main')).toContainText('12:00 UTC+05:30');
  await expect(page.locator('main')).toContainText('Training wedding · 0 of 2 picked up');
  const picks=page.locator('main details');
  await picks.first().locator('summary').click();
  for(const [field,value] of Object.entries({guest:'Group visitor',document:'TEST12',address:'1 Road',country:'LK',phone:'1234567890'}))
    await picks.first().locator('[name='+field+']').fill(value);
  await picks.first().getByRole('checkbox').check();
  await picks.first().getByRole('button',{name:'Confirm reservation'}).click();
  await expect(page.locator('main')).toContainText('Training wedding · 1 of 2 picked up');
  const id=(await page.locator('main [role=status]').innerText()).match(/#(\d+)/)[1];
  await expect(picks).toHaveCount(1);
  await picks.locator('summary').click();
  await picks.getByRole('checkbox').check();
  await picks.getByRole('button',{name:'Release without booking'}).click();
  await expect(picks).toHaveCount(0);
  await expect(page.locator('main')).toContainText('Released');
  await page.goto('/Reserve/Day?BusinessDate='+day(28));
  const row=page.locator('tbody tr').filter({has:page.getByRole('rowheader',{name:'#'+id,exact:true})});
  await expect(row).toContainText('Arrival');
  await expect(row).toContainText(/USD [1-9]/);
  await page.goto('/Reserve/Guests');
  await page.locator('[name=fullName]').fill('Group visitor');
  await page.getByRole('button',{name:'Save profile'}).click();
  await page.locator('[name=stay]').fill(id);
  await page.locator('[name=slot]').fill('1');
  await page.getByLabel('I verified the booking and guest').check();
  await page.getByRole('button',{name:'Register guest'}).click();
  await expect(page.locator('main')).toContainText('#'+id+' · Guest 1');
  await page.getByLabel('Incorrect registration').check();
  await page.getByRole('button',{name:'Unlink guest'}).click();
  await expect(page.locator('main')).toContainText('Registration updated');
  await expect(page.locator('main')).not.toContainText('#'+id+' · Guest 1');
});

test('publish an agreement, select it by source in the builder and retire it',async({page})=>{
  await login(page);
  await page.goto('/ThirdParty/Create');
  for(const [field,value] of Object.entries({CompanyName:'Training Agency',Address:'1 Road',ContactNo:'1234567890',Email:'agency@example.invalid'}))
    await page.locator('#ThirdPartyHandlers_'+field).fill(value);
  await page.locator('input[type=submit]').click();
  await expect(page.locator('main')).toContainText('Training Agency');
  await page.goto('/Reserve/Agreements');
  await page.locator('[name=partner]').selectOption({label:'Training Agency'});
  await page.locator('[name=plan]').selectOption({label:'FLEX'});
  for(const [name,value] of Object.entries({code:'AGENT10',starts:'2025-01-01',ends:'2035-01-01',commission:'10'}))
    await page.locator('[name='+name+']').fill(value);
  await page.getByRole('button',{name:'Publish agreement'}).click();
  await expect(page.locator('main')).toContainText('Agreement published');
  await page.goto('/Reserve/Builder');
  await page.locator('#source').selectOption({label:'Training Agency'});
  await expect(page.locator('#agreement option:checked')).toHaveText('AGENT10');
  await expect(page.locator('#d8 option:checked')).toContainText('FLEX');
  await page.goto('/Reserve/Create');
  await page.locator('#thirdPartyBooking').check();
  await page.locator('#Reservations_ThirdPartyHandlerId').selectOption({label:'Training Agency'});
  await expect(page.locator('#contractId option:checked')).toHaveText('AGENT10');
  await page.goto('/Reserve/Agreements');
  await page.locator('form').filter({hasText:'AGENT10'}).getByRole('button',{name:'Retire'}).click();
  await page.getByRole('dialog', { name: 'Confirm action' }).getByRole('button', { name: 'Retire agreement', exact: true }).click();
  await expect(page.locator('main')).toContainText('Agreement retired');
});

test('manager merges matching profiles and resets optional contact consent',async({page})=>{
  await login(page);
  for(const name of ['Synthetic Visitor','Synthetic Visitor Two']){
    await page.goto('/Reserve/Guests');
    await page.locator('[name=fullName]').fill(name);
    await page.locator('[name=contact]').fill('shared@example.invalid');
    await page.locator('[name=consent]').check();
    await page.getByRole('button',{name:'Save profile'}).click();
    if(name.endsWith('Two')){
      await expect(page.locator('main')).toContainText('Review possible duplicates');
      await page.locator('[name=reviewed]').check();
      await page.getByRole('button',{name:'Save profile'}).click();
    }
    await expect(page.getByRole('heading',{name:'Register '+name,exact:true})).toBeVisible();
  }
  await page.getByText('Merge into this match',{exact:true}).click();
  await page.locator('details [name=confirmed]').check();
  await page.getByRole('button',{name:'Confirm merge'}).click();
  await expect(page.locator('main')).toContainText('Profiles merged');
  await expect(page.locator('[name=consent]')).not.toBeChecked();
  await page.locator('[name=term]').fill('shared@example.invalid');
  await page.getByRole('button',{name:'Search profiles'}).click();
  await expect(page.getByRole('link',{name:'Synthetic Visitor',exact:true})).toBeVisible();
  await expect(page.getByRole('link',{name:'Synthetic Visitor Two'})).toHaveCount(0);
});

test('finance reconciles a drawer and rejects changed replay and property mismatch', async ({page}) => {
  await login(page);
  await page.goto('/Finance');
  await page.goto('/Reports');
  await expect(page.getByRole('heading',{name:'Management overview'})).toBeVisible();
  await expect(page.locator('.rp-bars > div')).toHaveCount(7);
  await page.goto('/Finance');
  const form = page.locator('form:has(#Entry_Kind)');
  async function submit(kind, amount='0') {
    await page.locator('#Entry_Kind').selectOption(kind);
    await page.locator('#Entry_Currency').selectOption('LKR');
    if (kind !== 'Open') await page.locator('#Entry_Amount').fill(amount);
    await page.locator('#Entry_Memo').fill('Synthetic '+kind);
    const payload = await form.evaluate(el => Object.fromEntries(new FormData(el)));
    await form.getByRole('button',{name:'Record transaction'}).click();
    await page.locator('dialog.keeper-dialog').getByRole('button',{name:'Continue'}).click();
    await expect(page.getByRole('status').filter({hasText:kind+' recorded'})).toBeVisible();
    return payload;
  }
  await submit('Open');
  async function changeMode(kind) {
    const control = page.locator('details').filter({has:page.locator('input[name="Entry.Kind"][value="'+kind+'"]')});
    await control.locator('summary').click();
    await control.locator('input[name="Entry.Memo"]').fill('Synthetic reconciliation');
    const request = await control.locator('form').evaluate(el => Object.fromEntries(new FormData(el)));
    await control.getByRole('button',{name:kind+' accounting'}).click();
    await page.locator('dialog.keeper-dialog').getByRole('button',{name:'Continue'}).click();
    await expect(page.getByRole('status').filter({hasText:kind+' recorded'})).toBeVisible();
    return request;
  }
  const pause = await changeMode('Pause');
  await expect(page.getByText(/Accounting paused/)).toBeVisible();
  await expect(form).toHaveCount(0);
  const replay = await page.request.post('/Finance',{form:pause});
  expect(await replay.text()).toContain('Already recorded');
  const version = await page.locator('input[name="Entry.Version"]').inputValue();
  const forged = await page.request.post('/Finance',{form:{...pause,
    'Entry.Version':version,'Entry.RequestId':'11111111-1111-4111-8111-111111111111','Entry.Kind':'Float'}});
  expect(await forged.text()).toContain('Accounting is paused');
  await changeMode('Resume');
  await page.getByText('Opening trial balance · rehearsal only',{exact:true}).click();
  await page.locator('#Entry_OpeningLines').fill('-,Safe,100\n-,Opening equity,-100');
  await submit('CarryForward','100');
  await expect(page.locator('#Entry_OpeningLines')).toHaveCount(0);
  await submit('Float','100');
  const expense = await submit('Expense','20');
  for (const [override, message] of [
    [{}, 'Already recorded'],
    [{'Entry.Amount':'21'}, 'Request reused with different details'],
    [{'Entry.HotelId':'00000000-0000-0000-0000-000000000001'}, 'Property changed']
  ]) {
    const response=await page.request.post('/Finance',{form:{...expense,...override}});
    expect(await response.text()).toContain(message);
  }
  await submit('Count','80');
  await submit('Reconcile','80');
  const balance=page.getByRole('row').filter({hasText:'LKR · Cash'});
  await expect(balance.getByRole('cell').last()).toHaveText(/80[.,]00/);
  const check=page.locator('details').filter({has:page.locator('summary').filter({hasText:'· Reconcile ·'})});
  await check.locator('summary').click();
  await expect(check).toContainText(/Safe\s*· Expected 80[.,]00\s*· Observed 80[.,]00\s*· Difference 0[.,]00/);
  await expect(page.locator('summary').filter({hasText:'· Expense ·'})).toHaveCount(1);
  await expect(page.locator('summary').filter({hasText:'· Count ·'})).toHaveCount(1);
  await page.goto('/Reserve/Create');
  await expect(page.getByLabel('Amount received',{exact:true})).toHaveValue('');
  await page.goto('/Transactions');
  await page.locator('.rp-grid a').filter({hasText:'Expenses'}).click();
  await expect(page.locator('.rp tbody tr')).toHaveCount(1);
  await expect(page.locator('.rp tbody')).toContainText(/LKR -20[.,]00/);
  await page.goto('/Reserve/Create');
  await expect(page.locator('select[name=Method]')).toHaveValue('Cash');
  await page.goto(multiRoomBilling);
  const advance=page.locator('section[aria-label="Payments"] details').filter({hasText:'Record advance'});
  await advance.locator('summary').click();
  await advance.locator('[name="Entry.Amount"]').fill('10');
  await advance.locator('[name="Entry.Rate"]').fill('300');
  await advance.locator('[name="Entry.StartShift"]').check();
  await advance.getByRole('button').click();
  await page.getByRole('button',{name:'Yes, proceed!',exact:true}).click();
  await expect(page.locator('#invoice [data-payment-lines] tfoot')).toContainText('10.00');
  await expect(page.locator('[name="Entry.Rate"]')).toHaveCount(0);
  const arrival=n=>new Date(Date.now()+n*86400000).toISOString().slice(0,10);
  await fillReservation(page,'Quick Shift',arrival(55),arrival(56),'VISIBLE-101');
  await page.locator('#Reservations_SelectedCurrency').selectOption('LKR');
  await page.locator('#takeAdvance').check();
  await page.locator('#advanceAmount').fill('10');
  await page.locator('#startShift').check();
  await page.locator('#advanceReference').fill('Private shift note');
  await submitToGrid(page);
  await page.locator('#reservationGrid tr').filter({hasText:'Quick Shift'}).getByRole('link',{name:'Billing'}).click();
  for(const view of ['#folio','#invoice'])
    await expect(page.locator(view+' [data-payment-lines] tbody')).toContainText('LKR 10.00');
  await expect(page.locator('#invoice')).not.toContainText('Private shift note');
  const dueText=await page.locator('.pay-strip strong').filter({hasText:'Est. remaining'}).innerText();
  const remainder=Number(dueText.split('remaining').at(-1).trim().replaceAll(',',''));
  expect(remainder).toBeGreaterThan(0);
  const full=page.locator('.pay-strip details').filter({hasText:'Record advance'}).first();
  await full.locator('summary').click();
  await full.locator('[name="Entry.Amount"]').fill(remainder.toFixed(2));
  await full.locator('[data-split]').check();
  await full.locator('[name=secondAmount]').fill('0.01');
  await full.locator('[name=thirdAmount]').fill('0.02');
  const [partsUrl,parts]=await full.locator('form').evaluate(el=>[el.action,Object.fromEntries(new FormData(el))]);
  await full.getByRole('button').click();
  await page.getByRole('button',{name:'Yes, proceed!',exact:true}).click();
  await expect(page.locator('#invoice')).toContainText('Paid in full for current booking');
  prepaidId=new URL(page.url()).searchParams.get('id');
  const splitReplay=await page.request.post(partsUrl,{form:parts});
  expect(await splitReplay.text()).toContain('Already recorded');
  const changedSplit=await page.request.post(partsUrl,{form:{...parts,secondAmount:'0.02',thirdAmount:'0.01'}});
  expect(await changedSplit.text()).toContain('Request reused with different details');
  await page.reload();
  await page.getByRole('navigation',{name:'Reservation sections'}).getByText('Receipt',{exact:true}).click();
  await expect(page.locator('#invoice [data-payment-lines] tbody tr')).toHaveCount(4);
  await expect(page.locator('#invoice [data-payment-lines] tbody')).toContainText('Bank transfer');
  const single=await page.locator('#folio a[aria-label^="Print receipt"]').first().getAttribute('href');
  const proof=await page.request.get(single);
  expect(proof.ok()).toBeTruthy();
  expect(await proof.text()).toContain('LKR 10.00');
  const printView=await page.context().newPage();
  await printView.emulateMedia({media:'print'});
  await printView.goto(new URL(single,page.url()).href);
  await expect(printView.locator('.fo-paper [data-payment-lines] tbody tr')).toHaveCount(1);
  await expect(printView.locator('.fo-paper [data-invoice-head]')).toBeVisible();
  await expect(printView.locator('.fo-paper [data-invoice-terms]')).toBeVisible();
  await printView.close();
  expect(await proof.text()).not.toContain('Private shift note');
  expect((await page.request.get(single.replace(/payment=[RJ]\d+/,'payment=R999999999'))).status()).toBe(404);
  await page.evaluate(()=>{ window.print=()=>document.body.dataset.printed='yes'; });
  await page.locator('#printInvoice').click();
  await expect(page.locator('body')).toHaveAttribute('data-printed','yes');
  await page.emulateMedia({media:'print'});
  await expect(page.locator('#invoice .fo-paper')).toBeVisible();
  await expect(page.locator('#invoice')).not.toContainText('Private shift note');
});

test('channel adjustment, confirmation, duplicate prevention and manual follow-up',async({page})=>{
  test.setTimeout(90000);
  const day=n=>new Date(Date.now()+n*86400000).toISOString().slice(0,10);
  await login(page);
  await page.goto('/Reserve/Agreements');
  const sources=page.getByText('Booking sources & partner profiles',{exact:true});
  await sources.click();
  // The new-source editor follows all existing channels in the paged list.
  const addSource=page.getByText('Add source or partner settings',{exact:true});
  if(!await addSource.isVisible())
    await sources.locator('..').getByRole('button',{name:'Last',exact:true}).click();
  await addSource.click();
  const settings=addSource.locator('..').locator('form');
  await expect(settings.locator('[name=sourceKey]')).toBeEditable();
  await settings.locator('[name=sourceKey]').fill('WEBTEST');
  await settings.locator('[name=label]').fill('Test portal');
  await settings.locator('[name=adjustment]').fill('10');
  await settings.locator('[name=manual]').check();
  await settings.getByRole('button').click();
  await expect(page.locator('main')).toContainText('Source saved');
  await fillReservation(page,'Channel guest',day(65),day(66),'VISIBLE-101');
  const base=Number((await page.locator('#advanceTotal').innerText()).split('USD ')[1]);
  expect(base).toBeGreaterThan(0);
  await page.locator('#channel').selectOption('WEBTEST');
  await page.locator('#external').fill('Ref-109');
  await page.locator('#previewSale').click();
  await expect(page.locator('#saleResult')).toContainText('Source rate USD '+(Math.round(base*110)/100).toFixed(2));
  await page.locator('#priceMethod').selectOption('External');
  await page.locator('#priceValues').fill('44.50');
  await page.locator('#priceReason').fill('Confirmed portal amount');
  await page.locator('#verified').check();
  await page.locator('#previewSale').click();
  await expect(page.locator('#saleResult')).toContainText('Agreed USD 44.50');
  await expect(page.locator('#saleStamp')).toHaveValue(/.+/);
  await submitToGrid(page);
  const channelRow=page.locator('#reservationGrid tr').filter({hasText:'Channel guest'});
  await expect(channelRow).toContainText('Test portal');
  await expect(channelRow).toContainText('USD 44.50');
  await fillReservation(page,'Duplicate guest',day(68),day(69),'VISIBLE-101');
  await page.locator('#channel').selectOption('WEBTEST');
  await page.locator('#external').fill(' ref-109 ');
  await page.locator('#previewSale').click();
  await expect(page.locator('#saleResult')).toContainText('already has a reservation');
  await page.goto('/Reserve/Agreements');
  await page.locator('summary').filter({hasText:'Manual channel updates'}).click();
  await expect(page.locator('main')).toContainText('Test portal · Create');
  await page.locator('[data-page-row]').filter({hasText:'Test portal · Create'}).getByRole('button',{name:'Confirm manual update'}).click();
  await expect(page.locator('main')).toContainText('Confirmed by');
  await page.locator('summary').filter({hasText:'Booking price history'}).click();
  await page.locator('summary').filter({hasText:'Test portal · USD 44.50'}).click();
  const change=page.locator('form:visible').filter({has:page.locator('[name=newAmount]')});
  await change.locator('[name=newAmount]').fill('42');
  await change.locator('[name=reason]').fill('Correction from portal');
  await change.getByRole('button').click();
  await expect(page.locator('main')).toContainText('Original and revised prices retained');
  await expect(page.locator('main')).toContainText('Correction from portal');
});

// Only collect synthetic staff screens on the disposable scoped LocalDB host.
if (process.env.KEEPER_VISUAL_REVIEW === '1') {
  test('capture granted Orchid pages in both themes', async ({ page }, info) => {
    test.setTimeout(15 * 60_000);
    const origin = new URL(process.env.HOTEL_BROWSER_URL);
    expect(origin.hostname).toBe('127.0.0.1');
    expect(process.env.Orchid__Shell).toBe('true');
    expect(process.env.ConnectionStrings__RazorPagesMovieContext?.includes('Database=HotelPhase05Tenancy_')).toBe(true);
    await login(page);
    const links = page.locator('body > nav.sidebar-left .keeper-menu a[href]');
    const destinations = [...new Set(await links.evaluateAll(items => items.map(a => a.href)))];
    expect(destinations.length).toBeGreaterThan(0);
    for (const [index, href] of destinations.entries()) {
      const url = new URL(href);
      expect(url.origin).toBe(origin.origin);
      await test.step(url.pathname + ' #' + index, async () => {
        for (const width of [1440, 820, 390]) {
          await page.setViewportSize({ width, height: 900 });
          const response = await page.goto(href);
          expect(response?.status()).toBe(200);
          const theme = page.getByRole('button', { name: 'Dark navigation theme', exact: true });
          await expect(theme).toBeVisible();
          for (const mode of ['light', 'dark']) {
            if (await theme.getAttribute('aria-pressed') !== String(mode === 'dark')) await theme.click();
            await expect(page.locator('body')).toHaveAttribute('data-orchid', mode);
            await page.evaluate(() => document.fonts.ready.then(() => window.scrollTo(0, 0)));
            const name = index + '-' + url.pathname.replace(/[^a-z0-9]+/gi, '-') + '-' + width + '-' + mode;
            await page.screenshot({ path: info.outputPath(name + '.png'), fullPage: true, animations: 'disabled' });
            expect.soft(await page.evaluate(() => document.documentElement.scrollWidth), name).toBeLessThanOrEqual(width);
            // Report only structural identifiers, never field values or guest text.
            const issues = await page.locator('main').evaluate(main => {
              const failures = [];
              for (const row of main.querySelectorAll('.rs-views,.ac-tabs,.op-tabs,.fo-nav')) {
                const current = row.querySelector('a[aria-current="page"]');
                if (!current?.offsetWidth || current.offsetWidth > row.clientWidth) continue;
                const item = current.getBoundingClientRect();
                const box = row.getBoundingClientRect();
                if (item.left < box.left - 1 || item.right > box.right + 1)
                  failures.push(row.classList[0] + ' selected link clipped');
              }
              if (document.body.dataset.orchid === 'dark') {
                const panels = ['.op-panel', '.op-card', '.av-panel', '.care-unit', '.kg-scroll',
                  '.table-responsive', '.ac-empty', '#availableRooms fieldset', '#lines fieldset'];
                for (const selector of panels) {
                  const white = [...main.querySelectorAll(selector)].some(panel => {
                    if (panel.offsetWidth < 100 || panel.offsetHeight < 40) return false;
                    const style = getComputedStyle(panel);
                    if (style.visibility !== 'visible' || !style.backgroundColor.startsWith('rgb(')) return false;
                    return style.backgroundColor.match(/\d+/g).every(channel => Number(channel) >= 230);
                  });
                  if (white) failures.push(selector + ' light panel in dark theme');
                }
              }
              return failures;
            });
            expect.soft(issues, name).toEqual([]);
          }
        }
      });
    }
  });
}

// Last test only. Opt in after the legacy compatibility journeys on this disposable database.
if (process.env.KEEPER_ACCESS_FIXTURE) {
  test('staff ownership, invitation rotation, direct denials and revocation', async ({page,browser,baseURL}) => {
    // Multiple staff sessions, account setup, revocation and audit review.
    test.slow();
    const { execFileSync } = await import('node:child_process');
    const { fileURLToPath } = await import('node:url');
    await login(page);
    execFileSync('powershell.exe',['-NoProfile','-NonInteractive', '-ExecutionPolicy', 'RemoteSigned', '-File',
      fileURLToPath(new URL('./enable-owner.ps1',import.meta.url)),process.env.KEEPER_ACCESS_FIXTURE]);
    await page.goto('/Staff');
  // Compare the displayed amounts in cents, independently of server-side totals.
  const readReport=async(view,table)=>{
    const rows=[];
    for(let number=1;number<=20;number++){
      const response=await page.goto('/Reports?analytics=true&view='+view+'&table='+table+'&size=100&number='+number);
      expect(response.status()).toBe(200);
      await expect(page.locator('#results table')).toBeVisible();
      rows.push(...await page.locator('#results tbody tr').evaluateAll(trs=>trs.map(tr=>Array.from(tr.cells,c=>c.textContent.trim()))));
      if(!await page.locator('#results').getByRole('link',{name:'Next',exact:true}).count())return rows;
    }
    throw Error('Unexpectedly large synthetic report');
  };
  const cents=s=>Math.round(Number(s.replaceAll(',',''))*100);
  await page.goto('/Expenses?tab=Suppliers');
  const supplier15=page.locator('.costs form').filter({has:page.locator('input[value="Supplier"]')});
  await supplier15.locator('[name=Name]').fill('Synthetic supply');
  await supplier15.locator('button').click();
  await expect(page.locator('.costs')).toContainText('Synthetic supply');
  // Check accrual and cash independently on the disposable property.
  await page.goto('/Expenses');
  await page.getByText('＋ Add expense',{exact:true}).click();
  const costForm=page.locator('.cost-panel form').first();
  await costForm.locator('[name=Name]').fill('Synthetic utilities');
  await costForm.locator('[name=Supplier]').selectOption({label:'Synthetic supply'});
  await costForm.locator('[name=Amount]').fill('123.45');
  await costForm.getByText('Save expense').click();
  const billPanel=page.locator('details.cost-panel').filter({hasText:'Synthetic utilities'}).last();
  await billPanel.locator('summary').click();
  await billPanel.locator('input[name=Amount]').fill('23.45');
  await billPanel.getByText('Record payment').click();
  await expect(page.locator('details.cost-panel summary').filter({hasText:'Synthetic utilities'})).toContainText('Part paid');
  await expect(billPanel.locator('summary .figure').last()).toContainText('100.00');
  const priorSize=page.viewportSize();
  for(const width of [390,820,1440]){
    await page.setViewportSize({width,height:900});
    await expect(billPanel.locator('.pill')).toBeVisible();
    expect(await billPanel.evaluate(el=>el.scrollWidth<=el.clientWidth+1)).toBeTruthy();
  }
  if(priorSize) await page.setViewportSize(priorSize);
  await page.goto('/Stock');
  const stock15=page.locator('.stock');
  async function recordStock15(op, fields){
    const form=stock15.locator('form').filter({has:page.locator('input[name=Action][value="'+op+'"]')}).first();
    for(const [name,val] of Object.entries(fields))await form.locator('[name="'+name+'"]').fill(val);
    await form.locator('button').click();
    if(op==='Receive') await expect(stock15.locator('p.desk-notice[role=status]')).toContainText('GRN-');
    else await expect.poll(()=>noticeText(stock15.locator('p.desk-notice[role=status]'))).toBe('Stock record saved.');
  }
  await stock15.locator('.add summary').click();
  await recordStock15('Item',{Name:'Test towels',Quantity:'2'});
  await page.goto('/Stock?tab=Orders');
  await stock15.locator('.add summary').click();
  await recordStock15('Order',{Quantity:'3',Price:'41.15'});
  await stock15.locator('summary').filter({hasText:'Test towels'}).click();
  await stock15.locator('select[name=Bill]').selectOption({index:1});
  await recordStock15('Receive',{Quantity:'3',Note:'Batch A'});
  await page.goto('/Stock?tab=Lots');
  await stock15.locator('summary').filter({hasText:'Batch A'}).click();
  await stock15.getByText('Transfer stock',{exact:true}).click();
  await recordStock15('Transfer',{Quantity:'1',Note:'Kitchen'});
  await expect(stock15.locator(':scope > details > summary')).toHaveCount(2);
  await page.goto('/Stock?tab=Reports');
  await expect(stock15).toContainText('123.45');
  const original15=page.viewportSize();
  for(const width of [390,820,1440]){
    await page.setViewportSize({width,height:900});
    expect(await stock15.evaluate(el=>el.scrollWidth<=el.clientWidth+1)).toBeTruthy();
  }
  if(original15)await page.setViewportSize(original15);
  expect((await page.request.get('/Stock?export=xlsx')).headers()['content-type']).toContain('spreadsheetml');
  await page.goto('/Stock?tab=Orders');
  await stock15.locator('.add summary').click();
  await recordStock15('Order',{Quantity:'2',Price:'15.50'});
  await stock15.locator('summary').filter({hasText:'Test towels'}).first().click();
  const delivery15=stock15.locator('form.receive');
  await expect(delivery15.locator('.total')).toContainText('31.00');
  await delivery15.locator('[name=Settlement]').selectOption('Partial');
  await recordStock15('Receive',{Note:'New delivery',InvoiceNumber:'AUTO-15',PaidNow:'11.50'});
  await expect(stock15.locator('p.desk-notice[role=status]')).toContainText('Part paid');
  await stock15.locator('summary').filter({hasText:'Test towels'}).first().click();
  await stock15.locator('a.linked').filter({hasText:'AUTO-15'}).click();
  await expect(page.locator('.bill-row[open]')).toContainText('19.50');
  await expect(page.locator('.bill-row[open] .linked')).toContainText('GRN-');
  const expenseRows=await readReport('profit','breakdown');
  expect(expenseRows.some(row=>cents(row[5])===0&&cents(row[6])===2345)).toBeTruthy();
  const totals=await readReport('overview','totals');
  const results14=await readReport('profit','profit');
  const movement14=await readReport('profit','flow');
  expect(results14.some(r=>r[0]==='LKR')).toBeTruthy();
  for(const [code,sales14,cost,result] of results14){
    const base=totals.find(r=>r[0]===code);
    const rows14=expenseRows.filter(r=>r[4]===code);
    expect(cents(sales14)).toEqual(cents(base?.[1]??'0'));
    expect(cents(cost)).toEqual(rows14.reduce((a,r)=>a+cents(r[5]),0));
    expect(cents(result)).toEqual(cents(sales14)-cents(cost));
    const [,received,out,net14]=movement14.find(r=>r[0]===code);
    expect(cents(received)).toEqual(cents(base?.[4]??'0'));
    expect(cents(out)).toEqual(rows14.reduce((a,r)=>a+cents(r[6]),0));
    expect(cents(net14)).toEqual(cents(received)-cents(out));
  }
  expect(await readReport('revenue','totals')).toEqual(totals);
  console.log('Report currencies checked:',totals.length);
  const invoices=await readReport('revenue','invoices');
  const receipts=await readReport('revenue','payments');
  const staffOptions=await page.locator('[data-reports] select[name=staff] option').allTextContents();
  for(const name of [...staffOptions,...receipts.map(row=>row[7])])
    expect(name).not.toMatch(/[a-f0-9]{32}|[a-f0-9]{8}-(?:[a-f0-9]{4}-){3}[a-f0-9]{12}/i);
  const balances=await readReport('revenue','balances');
  for(const [currency,sales,collected,refunds,net,debt,credit] of totals){
    const sum=(rows,idx,f)=>rows.filter(r=>r[idx]===currency).reduce((v,r)=>v+f(r),0);
    expect(sum(invoices,3,r=>cents(r[8]))).toEqual(cents(sales));
    expect(sum(receipts,5,r=>cents(r[6]))).toEqual(cents(net));
    expect(cents(collected)+cents(refunds)).toEqual(cents(net));
    expect(sum(balances,2,r=>Math.max(0,cents(r[3]))+Math.max(0,cents(r[4])))).toEqual(cents(debt));
    expect(sum(balances,2,r=>Math.max(0,-cents(r[3])))).toEqual(cents(credit));
  }
  const typeRows=await readReport('overview','types');
  const typeLabels=await page.locator('[data-reports] select[name=type] option').allTextContents();
  expect(typeLabels.length).toBeGreaterThan(1);
  for(const label of typeLabels)expect(label).not.toMatch(/[a-f0-9]{32}|[a-f0-9]{8}-(?:[a-f0-9]{4}-){3}[a-f0-9]{12}/i);
  for(const [label] of typeRows)expect(typeLabels).toContain(label);
  const inventory=await readReport('forecast','occupancy');
  expect(inventory).toHaveLength(30);
  // A filter excluding every sales record must never create extra inventory.
  const filteredInventory=await readReport('forecast','occupancy&source=__unmatched_test_source__');
  expect(filteredInventory).toEqual(inventory);
  for(const [,capacity,stayed,held,free] of inventory)
    expect(Number(stayed)+Number(held)+Number(free)).toBe(Number(capacity));
  for(const view of ['overview','daily','stays','revenue','sources','guests','operations','forecast','delivery']){
    const response=await page.goto('/Reports?analytics=true&view='+view);
    expect(response.status(),view).toBe(200);
    await expect(page.locator('[data-reports] h1')).toBeVisible();
    if(view!=='delivery'){
      await expect(page.locator('#results table')).toBeVisible();
      const buttons=page.locator('.table-actions .exports > *');
      await expect(buttons).toHaveCount(4);
      const boxes=await buttons.evaluateAll(nodes=>nodes.map(n=>n.getBoundingClientRect().toJSON()));
      expect(boxes.every(b=>b.height===44),view).toBeTruthy();
      if(page.viewportSize()?.width>=1024)expect(new Set(boxes.map(b=>Math.round(b.top))).size,view).toBe(1);
    }
  }
  await page.locator('[data-reports] [name=recipient]').fill('manager@example.invalid');
  await page.locator('[data-reports] [name=hour]').selectOption('7');
  await page.locator('[data-reports] [name=enabled]').check();
  const [scheduleResponse]=await Promise.all([page.waitForResponse(r=>r.request().method()==='POST'&&r.url().includes('/Reports')),page.getByRole('button',{name:'Save schedule'}).click()]);
  expect(scheduleResponse.status(),'Schedule save '+scheduleResponse.status()+' '+(scheduleResponse.headers().location||'')).toBe(302);
  await expect(page.locator('[data-reports] [name=enabled]')).toBeChecked();
  await page.locator('[data-reports] [name=enabled]').uncheck();
  await page.getByRole('button',{name:'Save schedule'}).click();
  await expect(page.locator('[data-reports] [name=enabled]')).not.toBeChecked();
  for(const format of ['csv','xlsx','pdf']){
    const response=await page.request.get('/Reports?analytics=true&view=daily&download='+format);
    expect(response.status(),format).toBe(200);
    expect(response.headers()['content-disposition']).toContain('.'+format);
  }
    await page.goto('/Staff');
    const accessTabs=page.getByRole('navigation',{name:'Access sections'});
    const openSection=async name=>{
      await accessTabs.getByRole('link',{name,exact:true}).click();
      await expect(accessTabs.locator('[aria-current]')).toHaveText([name]);
      await expect(page.locator('.staff-box')).toHaveCount(1);
    };
    await expect(accessTabs.locator('[aria-current]')).toHaveText(['Staff directory']);
    for(const name of ['Roles','Approvals','Access history','Invitations']) await openSection(name);
    await page.goto('/BookingRequests');
    await expect(page.getByRole('heading',{name:'Booking requests',exact:true})).toBeVisible();
    await page.getByRole('link',{name:'Online bookings',exact:true}).click();
    await expect(page).toHaveURL(/PropertySettings\?tab=online/);
    await expect(page.locator('#Policy_Enabled')).not.toBeChecked();
    await expect(page.locator('#Policy_Mode')).toHaveValue('Request');
    await page.locator('#Policy_Contact').fill('reservations@example.invalid');
    await page.getByRole('button',{name:'Save booking policy'}).click();
    await expect.poll(()=>noticeText(page.locator('.direct [role=status]'))).toBe('Booking policy saved.');
    await expect(page.locator('[aria-label="Settings sections"] [aria-current]')).toHaveText('Online bookings');
    await expect(page.locator('#Policy_Contact')).toHaveValue('reservations@example.invalid');
    await expect(page.locator('#Policy_Enabled')).not.toBeChecked();
    await page.locator('#Policy_Enabled').check();
    await page.locator('#Policy_Currency').selectOption('USD');
    await page.getByRole('button',{name:'Save booking policy'}).click();
    await expect.poll(()=>noticeText(page.locator('.direct [role=status]'))).toBe('Booking policy saved.');
    await page.goto('/BookingRequests');
    await page.getByRole('link',{name:'Booking simulator'}).click();
    const simulator=page.url();
    const nextDay=n=>new Date(Date.now()+n*86400000).toISOString().slice(0,10);
    const choices=await page.locator('select[name=room] option').allTextContents();
    expect(choices.length).toBeGreaterThan(0);
    for(let i=0;i<choices.length;i++){
      await page.locator('select[name=room]').selectOption({index:i});
      await page.locator('input[name=arrival]').fill(nextDay(8));
      await page.locator('input[name=departure]').fill(nextDay(9));
      const posted=page.waitForResponse(res=>res.request().method()==='POST' && res.url().includes('/BookingRequests'));
      await page.locator('button[value=quote]').click();
      const response=await posted;
      expect(response.status(),'Simulator quote response').toBe(302);
      await expect(page.locator('.direct')).toContainText('Try a direct booking');
      if(await page.locator('.direct [role=status]').count())
        console.log('Quote validation',i,await page.locator('.direct [role=status]').innerText());
      if(await page.locator('button[value=submit]').count())break;
    }
    await expect(page.locator('.direct')).toContainText('Request Booking');
    await page.locator('button[value=submit]').click();
    await expect(page.locator('.direct')).toContainText('Awaiting Confirmation');
    await expect(page.locator('.direct details summary')).toHaveCount(2);
    await page.locator('.direct details summary').first().click();
    await expect(page.locator('.direct iframe').first()).toHaveAttribute('srcdoc',/Reservations/);
    const staffUrl=await page.getByRole('link',{name:/Review as staff/}).getAttribute('href');
    await page.goto(staffUrl);
    await page.getByText('Change dates, offer alternative rooms or refresh pricing',{exact:true}).click();
    await page.locator('input[name=arrival]').fill(nextDay(10));
    await page.locator('input[name=departure]').fill(nextDay(11));
    await page.locator('button[value=revise]').click();
    await expect(page.locator('.direct')).toContainText('Review new offer');
    await page.goto(simulator);
    await page.getByRole('button',{name:'Accept revised offer'}).click();
    await expect(page.locator('.direct')).toContainText('Awaiting Confirmation');
    await page.goto(staffUrl);
    await page.getByRole('button',{name:'Confirm without payment'}).click();
    await expect(page.locator('.direct')).toContainText('View reservation #');
    await page.goto(simulator);
    await expect(page.locator('.direct')).toContainText('Your reservation is confirmed.');
    await expect(page.locator('.direct')).toContainText('Preview · Booking confirmed');
    await page.goto('/PropertySettings?tab=website');
    await page.locator('[data-web-target=domain]').click();
    await page.locator('[name=hostname]').fill('https://bad.invalid/path');
    await page.getByRole('button',{name:'Save domain'}).click();
    const domainError=page.getByRole('status').filter({hasText:'Enter a hostname such as'});
    await expect(domainError).toHaveCount(1);
    await expect(domainError).toBeVisible();
    await page.locator('[name=hostname]').fill('WWW.Example.invalid');
    await page.getByRole('button',{name:'Save domain'}).click();
    await expect(page.getByText('_keeper.www.example.invalid',{exact:true})).toBeVisible();
    await page.locator('[data-web-target=rooms]').click();
    const editor=page.locator('[data-site-room]').first();
    await editor.locator('summary').first().click();
    await editor.locator('[type=checkbox]').check();
    await page.locator('[name=webRoom0]').fill('Courtyard Suite');
    await page.locator('[data-web-target=content]').click();
    await page.locator('[name=webPhone]').fill('+94 77 123 4567');
    await page.locator('[name=webEmail]').fill('site@example.invalid');
    await page.locator('[name=webTitle]').fill('Coast & garden');
    await page.locator('[name=webFacilities]').fill('Bike storage, Reading room');
    await page.locator('[name=webGuestInfo]').fill('Ask for directions at reception.');
    await page.locator('[name=webMapAddress]').fill('Sample Road & Lane');
    await page.locator('[name=webWhatsApp]').fill('+94770000000');
    for(const theme of ['garden','ocean']){
      await page.locator('[name=webTheme]').selectOption(theme);
      await page.getByRole('button',{name:'Save website draft'}).click();
      await expect(page.getByRole('status').filter({hasText:'Website draft saved'})).toBeVisible();
      await page.goto('/PropertySettings?tab=website&preview=1');
      await expect(page.locator('body')).toHaveClass(theme);
      await expect(page.locator('h1')).toHaveText('Coast & garden');
      await expect(page.locator('.visit')).toContainText('Bike storage');
      await expect(page.locator('.visit')).toContainText('Ask for directions');
      await expect(page.locator('.visit a').last()).toHaveAttribute('href','https://wa.me/94770000000');
      await expect(page.locator('.visit a').first()).toHaveAttribute('href',/Sample%20Road%20%26%20Lane/);
      await expect(page.locator('article h3').first()).toHaveText('Courtyard Suite');
      for(const width of [320,390,820,1440]){
        await page.setViewportSize({width,height:844});
        expect(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth)).toBeTruthy();
      }
      await page.getByRole('link',{name:'සිංහල'}).click();
      await expect(page.locator('html')).toHaveAttribute('lang','si');
      await page.goto('/PropertySettings?tab=website');
    }
    await page.locator('[data-web-target=domain]').click();
    await expect(page.getByText('_keeper.www.example.invalid',{exact:true})).toBeVisible();
    await page.locator('[data-web-target=publish]').click();
    for(const [action,result] of [['Publish saved draft','Published for the configured website host.'],['Withdraw website','Website withdrawn.'],['Restore previous draft','Previous version copied to draft.']]){
      await page.getByRole('button',{name:action,exact:true}).click();
      await page.getByRole('button',{name:'Continue',exact:true}).click();
      await expect(page.getByRole('status').filter({hasText:result})).toBeVisible();
    }
    await page.goto('/BookingRequests?customer=true');
    await page.setViewportSize({width:390,height:844});
    await expect(page.locator('#booking #stay')).toBeVisible();
    await expect(page.locator('#rooms .option[aria-pressed=true]')).toHaveCount(1);
    await page.locator('#rooms .counter button').nth(1).click();
    await expect(page.locator('#details')).toContainText('2 guest');
    await page.locator('#rooms .counter button').first().click();
    expect(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth)).toBeTruthy();
    const childButtons=page.locator('#rooms .counter').nth(1).locator('button');
    await childButtons.last().click();
    await page.locator('.ages input').first().fill('6');
    await childButtons.last().click();
    await expect(page.locator('.ages input').first()).toHaveValue('6');
    await childButtons.first().click();
    await childButtons.first().click();
    await page.locator('#departure').fill(nextDay(10));
    await page.locator('#arrival').fill(nextDay(8));
    await expect(page.locator('#departure')).toHaveValue(nextDay(10));
    await page.locator('#departure').fill(nextDay(9));
    await page.getByRole('button',{name:'Check availability'}).click();
    await expect(page.locator('#contact')).toBeVisible();
    await page.locator('#full').fill('Maya Sample');
    await page.locator('#email').fill('maya.test@example.invalid');
    await page.locator('#phone').fill('123');
    await page.locator('#notes').fill('Quiet room requested');
    await page.locator('.agree input').check();
    await page.locator('#submit').click();
    await expect(page.locator('[role=alert]')).toContainText('phone number');
    await page.locator('#phone').fill('+94 77 123 4567');
    await page.locator('#submit').click();
    await expect(page.locator('#status')).toHaveText('Awaiting Confirmation');
    expect(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth)).toBeTruthy();
    const reference=(await page.locator('#ref').innerText()).split(' · ')[1];
    await page.setViewportSize({width:1440,height:900});
    await page.goto('/BookingRequests?reference='+reference);
    for(const detail of ['Maya Sample','maya.test@example.invalid','+94 77 123 4567','Quiet room requested'])
      await expect(page.locator('.direct')).toContainText(detail);
    await page.goto('/Staff?tab=invites');
    const email='cleaner@example.invalid';
    const invite=page.locator('form').filter({has:page.getByRole('button',{name:'Invite staff'})});
    await invite.locator('[name=email]').fill(email);
    await invite.locator('[name=role]').selectOption({label:'Housekeeper'});
    await invite.locator('[name=reason]').fill('Start shift');
    await invite.getByRole('button').click();
    const token=async()=> (await noticeText(page.locator('.staff [role=status]'))).split(/\s+/).at(-1);
    const old=await token();
    const resend=page.locator('form').filter({has:page.getByRole('button',{name:'Resend'})});
    await resend.locator('[name=reason]').fill('Replace invitation');
    await resend.getByRole('button',{name:'Resend'}).click();
    // Wait for the replacement without exposing either activation code in diagnostics.
    await expect.poll(async () => (await token()) !== old).toBe(true);
    const code=await token();
    const guest=await browser.newPage({baseURL});
    const join=async value=>{
      await guest.goto('/Join');
      await guest.getByLabel('Full name').fill('Alex Silva');
      await guest.locator('[name=code]').fill(value);
      await guest.locator('[name=password]').first().fill(process.env.HOTEL_BROWSER_STAFF_PASSWORD);
      await guest.getByRole('button',{name:'Activate account'}).click();
    };
    await join(old);
    await expect(guest).toHaveURL(/\/Join$/);
    await join(code);
    await expect(guest).toHaveURL(/Account\/Login/);
    await join(code);
    await expect(guest).toHaveURL(/\/Join$/);
    await openSection('Staff directory');
    const employee=page.locator('[data-person="cleaner@example.invalid"]');
    await employee.locator('summary').first().click();
    await employee.locator('[name=mfa]').uncheck();
    await employee.locator('[name=reason]').fill('Basic access');
    await employee.getByRole('button',{name:'Save access'}).click();
    await guest.goto('/Identity/Account/Login?returnUrl=%2FReserve%2FCare');
    await guest.locator('#Input_Email').fill(email);
    await guest.locator('#Input_Password').fill(process.env.HOTEL_BROWSER_STAFF_PASSWORD);
    await guest.locator('#login-submit').click();
    await expect(guest).toHaveURL(/\/Reserve\/Care/);
    await expect(guest.locator('#mainnavbar .staff-greeting bdi')).toHaveText('Hello, Alex');
    await expect(guest.locator('#mainnavbar')).not.toContainText(email);
    expect((await guest.request.get('/Reserve/Care')).status()).toBe(200);
    await expect(guest.getByText(/No active rooms are assigned to you/)).toBeVisible();
    await expect(guest.locator('.care-unit')).toHaveCount(0);
    for(const path of ['/Staff','/Finance','/Reserve','/Reports','/Reports?analytics=true&view=revenue&download=xlsx','/PropertySettings','/Billing'])
      expect((await guest.request.get(path,{maxRedirects:0})).status(),path).toBe(403);
    // The legacy admin role policy runs before hotel middleware for non-admins.
    const denied=await guest.request.get('/UserManagement',{maxRedirects:0});
    expect(denied.status()).toBe(302);
    const location=new URL(denied.headers().location,baseURL);
    expect(location.origin).toBe(new URL(baseURL).origin);
    expect(location.pathname).toBe('/Identity/Account/AccessDenied');
    expect(location.searchParams.get('ReturnUrl')).toBe('/UserManagement');
    await employee.locator('summary').first().click();
    await employee.locator('[name=reason]').fill('End shift');
    await employee.getByRole('button',{name:'Suspend'}).click();
    await expect.poll(()=>noticeText(page.locator('.staff [role=status]'))).toBe('Saved.');
    expect((await guest.request.get('/Reserve/Care',{maxRedirects:0})).status()).toBe(403);
    for (const [view,title] of Object.entries({late:'Overdue arrivals',pending:'Pending approval',missed:'No-shows',cancelled:'Cancelled'})) {
      await page.goto('/Reserve/Delete?view='+view);
      if (process.env.Orchid__Shell === 'true') {
        const tabs=page.getByRole('navigation',{name:'Reservation views',exact:true});
        await expect(tabs.locator('[aria-current=page]')).toHaveText([title]);
        await expect(tabs.getByRole('link',{name:'All stays',exact:true})).toHaveCount(1);
        await expect(page.locator('[data-release-tabs]')).toBeHidden();
        expect(await tabs.evaluate(nav=>new Set([...nav.children].map(a=>a.offsetTop)).size)).toBe(1);
      }
      await expect(page.getByRole('heading',{name:title,exact:true})).toBeVisible();
    }
    await page.goto('/Staff');
    await openSection('Invitations');
    await invite.locator('[name=email]').fill('desk1@staff.invalid');
    await invite.locator('[name=role]').selectOption({label:'Receptionist'});
    await invite.locator('[name=reason]').fill('Local desk login');
    await invite.getByRole('button').click();
    await expect(page.locator('.staff [role=status]')).toContainText('private code');
    const desk=await token();
    await guest.context().clearCookies();
    await join(desk);
    await expect(guest).toHaveURL(/Identity\/Account\/Login/);
    await guest.locator('#Input_Email').fill('desk1@staff.invalid');
    await guest.locator('#Input_Password').fill(process.env.HOTEL_BROWSER_STAFF_PASSWORD);
    await guest.locator('#login-submit').click();
    await authenticate(guest,true);
    expect(prepaidId).toMatch(/^\d+$/);
    await page.goto('/Reserve/Edit?id='+prepaidId+'&reschedule=true');
    await expect(page.getByRole('heading',{name:'Reschedule reservation #'+prepaidId})).toBeVisible();
    await expect(page.getByLabel('New arrival')).toBeVisible();
    await page.goto('/PropertySettings');
    const settingsNav=page.getByRole('navigation',{name:'Settings sections'});
    await expect(settingsNav.getByRole('link')).toHaveText([
      'Property and address','Workspace language','Branding and colour','Smart room suggestions',
      'Cancellation policy','Online bookings','Website','Guest messages','Email settings','Cashier shifts','Audit & Recovery'
    ]);
    for (const [label,selector] of [
      ['Workspace language','#desk-language'],['Branding and colour','#hotel-brand'],
      ['Branding and colour','#desk-colour'],['Smart room suggestions','#smart-mode'],
      ['Audit & Recovery','.settings-recovery input[type=checkbox]'],['Cashier shifts','#cashier-shifts']
    ]) {
      await settingsNav.getByRole('link',{name:label,exact:true}).click();
      await expect(settingsNav.locator('[aria-current=page]')).toHaveText(label);
      await expect(page.locator(selector)).toBeVisible();
    }
    const shifts=page.locator('#cashier-shifts');
    for(const mode of ['automatic','manual']){
      await shifts.getByRole('combobox').selectOption(mode);
      await shifts.getByRole('button',{name:'Save shift settings'}).click();
      await expect(page.locator('main')).toContainText('Shift settings saved.');
      await page.reload();
      await expect(shifts.getByRole('combobox')).toHaveValue(mode);
      if(mode==='automatic'){
        await page.goto('/Reserve/Create');
        await expect(page.locator('#advanceBox')).toHaveAttribute('data-lkr','open');
        await expect(page.locator('#advanceBox')).toHaveAttribute('data-usd','open');
        await page.goto('/PropertySettings?tab=shifts');
      }
    }
    await expect(page.locator('.stay-index')).toHaveCount(0);
    await settingsNav.getByRole('link',{name:'Email settings',exact:true}).click();
    const emailSettings=page.locator('#email-configuration');
    await expect(emailSettings).toContainText('Sending is disabled');
    await expect(emailSettings.locator('[name="delivery.Password"]')).toHaveValue('');
    await expect(emailSettings.locator('[name="delivery.Automatic"]')).toHaveCount(9);
    for(const kind of ['checkin','checkout'])
      await expect(emailSettings.locator('[name="delivery.Automatic"][value="'+kind+'"]')).not.toBeChecked();
    await expect(emailSettings.locator('[name="delivery.Host"]')).toHaveValue('smtp.gmail.com');
    const bookingMail=emailSettings.getByLabel('Send booking request emails');
    await expect(bookingMail).not.toBeChecked();
    await emailSettings.locator('[name="delivery.Enabled"]').check();
    await bookingMail.check();
    await emailSettings.getByRole('button',{name:'Save email settings'}).click();
    await expect(emailSettings.getByRole('alert')).toContainText('full sender email');
    await emailSettings.locator('[name="delivery.Host"]').fill(' SMTP.GMAIL.COM ');
    await emailSettings.locator('[name="delivery.Sender"]').fill('hotel@example.invalid');
    await emailSettings.locator('[name="delivery.Password"]').fill('test test test test');
    await emailSettings.getByRole('button',{name:'Save email settings'}).click();
    await expect(page.locator('main')).toContainText('Email settings saved.');
    await expect(bookingMail).toBeChecked();
    await expect(emailSettings.locator('[name="delivery.Automatic"]:checked')).toHaveCount(0);
    await expect(emailSettings.locator('[name="delivery.Host"]')).toHaveValue('smtp.gmail.com');
    await emailSettings.locator('[name="delivery.Enabled"]').uncheck();
    await emailSettings.locator('[name="delivery.Sender"]').fill('hotel@example.invalid');
    await emailSettings.locator('[name="delivery.Password"]').fill('synthetic-test-secret');
    await emailSettings.locator('[value="invoice"]').check();
    await emailSettings.getByRole('button',{name:'Save email settings'}).click();
    await expect(page.locator('main')).toContainText('Email settings saved.');
    await expect(emailSettings.locator('[name="delivery.Password"]')).toHaveValue('');
    await expect(emailSettings.locator('[value="invoice"]')).toBeChecked();
    await expect(emailSettings.locator('[name="delivery.Enabled"]')).not.toBeChecked();
    await expect(bookingMail).not.toBeChecked();
    await page.getByRole('link',{name:'Delivery history',exact:true}).click();
    await expect(emailSettings).toHaveCount(0);
    await expect(page.getByText('No email activity yet.')).toBeVisible();
    await settingsNav.getByRole('link',{name:'Guest messages'}).click();
    const messages=page.locator('#guest-messages');
    await messages.locator('[name="terms.Welcome"]').fill('Welcome {guest} to booking {number}');
    await messages.getByRole('button',{name:'Save guest settings'}).click();
    await expect(page.locator('main')).toContainText('Guest settings saved.');
    const policy=page.locator('#reservation-policies');
    await expect(policy).toHaveCount(0);
    await settingsNav.getByRole('link',{name:'Cancellation policy'}).click();
    await expect(messages).toHaveCount(0);
    await policy.locator('[name="terms.Cancellation"]').fill('20');
    await policy.getByRole('button',{name:'Save cancellation policy'}).click();
    await expect(page.locator('main')).toContainText('Cancellation policy saved.');
    await expect(policy.locator('[name="terms.Cancellation"]')).toHaveValue(/^20(\.0+)?$/);
    expect((await page.request.get('/Billing?id='+prepaidId+'&document=invoice')).status()).toBe(404);
    for(const kind of ['confirmation','arrival','receipt']){
      await page.goto('/Billing?id='+prepaidId+'&document='+kind);
      await expect(page.locator('article')).toContainText('Reservation #'+prepaidId);
      if(kind==='confirmation') await expect(page.locator('article')).toContainText('Welcome Quick Shift');
      if(kind==='receipt'){
        await expect(page.locator('article')).toContainText('Paid in full for current booking');
        await expect(page.locator('article')).toContainText('Bank transfer');
      }
      await expect(page.locator('article')).not.toContainText('Private shift note');
      await expect(page.getByRole('button',{name:'Send email',exact:true})).toHaveCount(0);
    }
    const review='/Reserve/Delete?id='+prepaidId;
    await guest.goto(review);
    const request=guest.locator('form:has([name=decision])');
    await request.locator('[name=reason]').fill('Guest requested cancellation');
    const fields=await request.evaluate(el=>Object.fromEntries(new FormData(el)));
    expect((await guest.request.post(review,{form:{...fields,decision:'release'},maxRedirects:0})).status()).toBe(403);
    await request.getByRole('button',{name:'Request approval'}).click();
    if(process.env.Orchid__Shell==='true'){
      await page.goto('/Homepage');
      await expect(page.locator('.guest-queue,.desk-notices')).toHaveCount(0);
      await page.getByRole('button',{name:'Notifications',exact:true}).click();
      const notices=page.getByRole('navigation',{name:'Needs attention'});
      for(const name of [/Booking requests/,/Pending approvals/])
        await expect(notices.getByRole('link',{name}).locator('b')).toHaveText(/^[1-9]\d*$/);
      for(const queue of [/Pending approvals/,/Booking requests/]){
        await notices.getByRole('link',{name:queue}).locator('..').getByRole('button',{name:'Clear',exact:true}).click();
        await expect(notices.getByRole('link',{name:queue})).toHaveCount(0);
        await page.getByRole('button',{name:/^Cleared ·/}).click();
        await page.getByRole('navigation',{name:'Cleared alerts'}).getByRole('link',{name:queue}).locator('..').getByRole('button',{name:'Restore'}).click();
        await page.getByRole('button',{name:/^Pending ·/}).click();
      }
      await notices.getByRole('link',{name:/Booking requests/}).locator('..').getByRole('button',{name:'Clear',exact:true}).click();
      await expect(notices.getByRole('link',{name:/Booking requests/})).toHaveCount(0);
      await page.getByRole('button',{name:/^Cleared ·/}).click();
      await page.getByRole('navigation',{name:'Cleared alerts'}).getByRole('button',{name:'Restore'}).click();
      await page.getByRole('button',{name:/^Pending ·/}).click();
      await expect(notices.getByRole('link',{name:/Booking requests/})).toBeVisible();
      await notices.getByRole('link',{name:/Pending approvals/}).click();
    }else await page.goto('/Reserve/Delete?view=pending');
    await page.getByRole('row').filter({hasText:'Quick Shift'}).getByRole('link',{name:'Review'}).click();
    await expect(page.locator('main')).toContainText('Guest requested cancellation');
    const reviewForm=page.locator('form:has([name=decision])');
    const advance=Number(await reviewForm.locator('[name=paid]').inputValue());
    expect(advance).toBeGreaterThan(0);
    expect(Number(await reviewForm.locator('[name=fee]').inputValue())).toBeCloseTo(advance*.2,2);
    await reviewForm.locator('[name=reason]').fill('Verified with guest');
    await page.getByRole('button',{name:'Approve and release rooms'}).click();
    await expect(page).toHaveURL(/Billing/i);
    await page.goto('/Billing?id='+prepaidId+'&document=cancel');
    await expect(page.locator('article')).toContainText('Estimated refund remaining');
    expect((await page.request.get('/Billing?id='+prepaidId+'&document=confirmation')).status()).toBe(404);
    await page.goto('/Reserve/Delete?view=cancelled');
    await expect(page.getByRole('row').filter({hasText:'Quick Shift'})).toHaveCount(1);
    if (process.env.Orchid__Shell === 'true') {
      await page.getByRole('row').filter({hasText:'Quick Shift'}).locator('[data-open-stay]').click();
      const released = page.locator('#stay-drawer');
      await expect(released.locator('.kg-badge')).toHaveText('Cancelled');
      await expect(released.locator('[data-change],[data-stay-move],a[href*="/Reserve/Delete"],a[href*="checkinBtn"]')).toHaveCount(0);
      await released.locator('[data-dismiss]').click();
    }
    expect((await guest.request.get('/BookingRequests?simulator=true',{maxRedirects:0})).status()).toBe(403);
    expect((await guest.request.get('/BookingRequests',{maxRedirects:0})).status()).toBe(403);
    expect((await guest.request.get('/Staff?audit=true',{maxRedirects:0})).status()).toBe(403);
    await page.goto('/Staff');
    await page.getByRole('link',{name:'Audit log',exact:true}).click();
    const activity=page.getByRole('table',{name:'Hotel activity'});
    const auditPages=page.getByRole('navigation',{name:'Audit log pages'});
    await auditPages.getByRole('link',{name:'Next'}).click();
    await expect(auditPages).toContainText('2 /');
    await auditPages.getByRole('link',{name:'Previous'}).click();
    await expect(auditPages).toContainText('1 /');
    await page.getByLabel('Rows',{exact:true}).selectOption('50');
    await expect(page).toHaveURL(/pageSize=50/);
    await expect(activity).toContainText('desk1@staff.invalid');
    await page.locator('select[name=kind]').selectOption('confirmed');
    await page.locator('input[name=find]').fill('Reservation #'+prepaidId);
    await page.getByRole('button',{name:'Filter',exact:true}).click();
    for(const label of ['Reservation created','Advance received','Cancellation requested','Reservation cancelled'])
      await expect(activity.getByRole('row').filter({hasText:label}).first()).toContainText('Reservation #'+prepaidId);
    await expect(activity.getByRole('row').filter({hasText:'Advance received'}).first()).toContainText(/Receipt R\d+|Journal J\d+/);
    for(const action of ['Guest profile created','Marked clean','Inspection completed']){
      await page.locator('input[name=find]').fill(action);
      await page.getByRole('button',{name:'Filter',exact:true}).click();
      await expect(activity).toContainText(action);
      await expect(activity).not.toContainText('Visitor Example');
    }
    await page.locator('select[name=kind]').selectOption('issues');
    await page.locator('input[name=find]').fill('/Reserve/Delete');
    await page.getByRole('button',{name:'Filter',exact:true}).click();
    await expect(activity).toContainText('Access denied');
    await expect(activity).toContainText('403');
    await expect(activity).toContainText('Receptionist');
    await expect(activity).not.toContainText('Guest requested cancellation');
    await activity.locator('summary').first().click();
    await activity.getByText('Trace request').first().click();
    await expect(activity).toContainText('OnPostAsync');
    await openSection('Access history');
    await page.getByLabel('Rows',{exact:true}).selectOption('25');
    await expect(page).toHaveURL(/pageSize=25/);
    await expect(page.getByRole('table',{name:'Access history'})).toBeVisible();
    await guest.close();
  });
}

test('staff login has accessible controls and private reports require authentication', async ({page})=>{
  await page.setViewportSize({width:390,height:844});
  await page.goto('/Identity/Account/Login');
  for(const selector of ['#Input_Email','#Input_Password','#login-submit']){
    const control=page.locator(selector);
    await expect(control).toBeVisible();
    await expect(control).toHaveAccessibleName(/\S/);
  }
  await page.locator('#Input_Email').focus();
  await page.keyboard.press('Tab');
  await expect(page.locator('#Input_Password')).toBeFocused();
  for(const path of ['/Finance','/Reports','/Staff','/Expenses','/Stock']){
    const response=await page.request.get(path,{maxRedirects:0});
    expect([302,401,403]).toContain(response.status());
    if(response.status()===302)expect(response.headers().location).toContain('/Identity/Account/Login');
  }
});
