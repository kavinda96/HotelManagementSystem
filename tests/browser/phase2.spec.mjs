import { expect, test } from '@playwright/test';

const adminEmail = 'smoke-admin@example.invalid';
const staffEmail = 'smoke-staff@example.invalid';
const roomNumber = 'DEMO-101';

function hotelDate(offset = 0) {
  return new Date(Date.now() + (330 + offset * 1440) * 60_000).toISOString().slice(0, 10);
}

async function login(page, email, password) {
  expect(password, 'Use the LocalDB test runner to generate credentials').toBeTruthy();
  await page.goto('/Identity/Account/Login');
  await page.locator('#Input_Email').fill(email);
  await page.locator('#Input_Password').fill(password);
  await page.locator('#login-submit').click();
  await expect(page).toHaveURL(/\/Homepage\/?$/i);
  await expect(page.getByRole('heading', { name: /Hotel Management Dashboard/ })).toBeVisible();
}

const loginAdmin = page => login(page, adminEmail, process.env.HOTEL_BROWSER_ADMIN_PASSWORD);

async function fillReservation(page, name, start, end) {
  await page.goto('/Reserve/Create');
  for (const [field, value] of Object.entries({
    CustomerName: name, NIN: 'SMOKE001', Address: '100 Example Street',
    Country: 'Example', Mobile: '+1 202-555-0101', GuestCount: '1',
  })) {
    await page.locator(`[name="Reservations.${field}"]`).fill(value);
  }
  await page.locator('[name="Reservations.SelectedCurrency"]').selectOption('USD');
  await page.locator('#checkInDate').fill(start);
  await page.locator('#checkOutDate').fill(end);
  await page.getByRole('button', { name: 'Check Availability' }).click();
  const room = page.getByText(`Room ${roomNumber} -`).locator('..');
  await room.getByRole('checkbox').check();
}

function bookingRow(page, name) {
  return page.locator('#reservationGrid tr').filter({ hasText: name });
}

async function submitReservation(page, name) {
  await page.getByRole('button', { name: 'Create', exact: true }).click();
  const row = bookingRow(page, name);
  await expect(row).toHaveCount(1);
  return row;
}

async function availability(page, start, end, visible) {
  await page.goto('/Availability');
  await page.locator('#checkInDate').fill(start);
  await page.locator('#checkOutDate').fill(end);
  const response = page.waitForResponse(item => {
    const query = new URL(item.url()).searchParams;
    return query.get('handler') === 'AvailableRooms' &&
      query.get('checkInDate') === start && query.get('checkOutDate') === end;
  });
  await page.getByRole('button', { name: 'Check Availability' }).click();
  expect((await response).ok()).toBeTruthy();
  const rooms = page.locator('#availableRooms');
  if (visible) {
    await expect(rooms).toContainText(roomNumber);
  } else {
    await expect(rooms).toContainText('No rooms available');
    await expect(rooms).not.toContainText(roomNumber);
  }
}

async function calendar(page, start, end, billingHref, expectedNights) {
  await page.goto(`/Calender/CalenderView?startDate=${start}&endDate=${end}`);
  const row = page.getByRole('row').filter({ has: page.getByRole('cell', { name: roomNumber, exact: true }) });
  await expect(row).toHaveCount(1);
  await expect(row.locator(`td.reserved a[href="${billingHref}"]`)).toHaveCount(expectedNights);
}

test('administrator signs in and opens User Management', async ({ page }) => {
  await loginAdmin(page);
  await page.goto('/UserManagement');
  await expect(page.getByRole('heading', { name: 'User Management' })).toBeVisible();
});

test('booking rejects a stale room selection, then cancellation releases the room', async ({ page, context }) => {
  await loginAdmin(page);
  const other = await context.newPage();
  const start = hotelDate(7);
  const end = hotelDate(9);
  const first = 'Browser Cancellation Guest';
  const rival = 'Browser Overlap Guest';

  await test.step('create a reservation and reject the second overlapping submission', async () => {
    await fillReservation(page, first, start, end);
    await fillReservation(other, rival, start, end);
    const row = await submitReservation(page, first);
    await other.getByRole('button', { name: 'Create', exact: true }).click();
    try {
      await expect(other.getByText('One or more selected rooms are no longer available.', { exact: false })).toBeVisible();
    } catch (error) {
      await test.info().attach('overlapping reservation page', {
        body: await other.screenshot(), contentType: 'image/png',
      });
      throw error;
    }
    await expect(row).toHaveCount(1);
  });

  const billingLink = await bookingRow(page, first).getByRole('link', { name: 'Billing' }).getAttribute('href');
  const billingHref = `/Billing?id=${new URL(billingLink, page.url()).searchParams.get('id')}`;
  await test.step('check nightly availability and calendar boundaries', async () => {
    await availability(page, start, end, false);
    await availability(page, end, hotelDate(10), true);
    await calendar(page, start, end, billingHref, 2);
  });

  await test.step('cancel and verify the booking disappears and availability returns', async () => {
    await page.goto('/Reserve');
    await bookingRow(page, first).locator('a.delete-button').click();
    await page.getByRole('button', { name: 'Delete', exact: true }).click();
    await page.getByRole('button', { name: 'Yes, proceed!' }).click();
    await expect(page).toHaveURL(/\/Reserve(?:\/Index)?\/?$/i);
    await expect(bookingRow(page, first)).toHaveCount(0);
    await expect(bookingRow(page, rival)).toHaveCount(0);
    await availability(page, start, end, true);
    await calendar(page, start, end, billingHref, 0);
  });
});

test('check-in, checkout, checkout replay and invoice finalization', async ({ page }) => {
  await loginAdmin(page);
  const name = 'Browser Billing Guest';
  await fillReservation(page, name, hotelDate(), hotelDate(1));
  const row = await submitReservation(page, name);
  await row.getByRole('link', { name: 'Billing' }).click();

  await test.step('check in and check out', async () => {
    await page.locator('#checkinBtn').click();
    await page.getByRole('button', { name: 'Yes, proceed!', exact: true }).click();
    await expect(page.locator('#invoiceTable')).toContainText('Check In : Date:');
    await page.locator('#checkOutBtn').click();
    await page.getByRole('button', { name: 'Yes, proceed!', exact: true }).click();
    await expect(page.locator('#invoiceTable')).toContainText('Checkout:Charges for 1 days stay');
  });

  const charges = page.locator('#invoiceTable tbody tr').filter({ hasText: 'Checkout:Charges for' });
  await test.step('replay checkout through the authenticated browser session', async () => {
    const form = page.locator('#checkOutForm');
    const action = await form.getAttribute('action');
    const token = await form.locator('[name="__RequestVerificationToken"]').inputValue();
    const sid = await form.locator('[name="sid"]').inputValue();
    const response = await page.request.post(action, { form: { sid, __RequestVerificationToken: token } });
    expect(response.ok()).toBeTruthy();
    await page.reload();
    await expect(charges).toHaveCount(1);
    await expect(charges).toContainText(/50(?:[.,]00)?/);
  });

  await test.step('finalize and check the invoice total', async () => {
    const finalize = page.locator('#finalizeBillBtn');
    await expect(finalize).toBeEnabled();
    await finalize.click();
    await page.getByRole('button', { name: 'Yes, finalize it!' }).click();
    await expect(page.getByText('The bill has been finalized.')).toBeVisible();
    await page.getByRole('button', { name: 'OK', exact: true }).click();
    await expect(page.getByText('Finalized Invoice', { exact: true }).first()).toBeVisible();
    const total = page.locator('#invoiceTable tr').filter({ hasText: 'Grand Total' });
    await expect(total).toContainText(/\b50(?:[.,]00)?\b/);
    await expect(charges).toHaveCount(1);
    await page.goto('/Finalized');
    const finalized = bookingRow(page, name);
    await expect(finalized.getByRole('cell', { name: /^50(?:[.,]00)?$/ })).toBeVisible();
  });
});

test('staff can sign in but cannot access account administration', async ({ page, browser }) => {
  await loginAdmin(page);
  await page.goto('/Identity/Account/Register');
  const password = process.env.HOTEL_BROWSER_STAFF_PASSWORD;
  await page.locator('#Input_Email').fill(staffEmail);
  await page.locator('#Input_Password').fill(password);
  await page.locator('#Input_ConfirmPassword').fill(password);
  await page.locator('#registerSubmit').click();
  await expect(page).toHaveURL(/\/UserManagement(?:\/Index)?\/?$/i);

  const staff = await browser.newContext();
  const staffPage = await staff.newPage();
  try {
    await login(staffPage, staffEmail, password);
    for (const path of ['/UserManagement', '/Identity/Account/Register']) {
      await staffPage.goto(path);
      await expect(staffPage).toHaveURL(/\/Identity\/Account\/AccessDenied/i);
    }
  } catch (error) {
    await test.info().attach('staff browser', { body: await staffPage.screenshot(), contentType: 'image/png' });
    throw error;
  } finally {
    await staff.close();
  }
});
