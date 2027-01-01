import { expect } from '@playwright/test';

async function verifyBookingShell(page) {
  if (process.env.PropertyScope__ReservationsEnabled === 'true' && process.env.Orchid__Shell === 'true')
    await expect(page.locator('body'), 'Orchid failed to start on Quick Booking').toHaveClass(/\borchid-active\b/);
}

export async function fillReservation(page, name, start, end, roomNumber, guestCount = 1) {
  await page.goto('/Reserve/Create');
  await verifyBookingShell(page);
  for (const [field, value] of Object.entries({
    CustomerName: name, NIN: 'SMOKE001', Address: '100 Example Street',
    Mobile: '+1 202-555-0101', GuestCount: String(guestCount),
  })) {
    await page.locator(`[name="Reservations.${field}"]`).fill(value);
  }
  await page.locator('[name="Reservations.Country"]').selectOption('Sri Lanka');
  await page.locator('[name="Reservations.SelectedCurrency"]').selectOption('USD');
  await page.locator('#checkInDate').fill(start);
  await page.locator('#checkOutDate').fill(end);
  await page.getByRole('button', { name: 'Check Availability' }).click();
  const room = page.getByText(`Room ${roomNumber} -`).locator('..');
  await room.getByRole('checkbox').check();
}

// Create opens a review dialog. Only the second click submits the booking.
export async function confirmReservation(page) {
  await verifyBookingShell(page);
  await page.getByRole('button', { name: 'Create', exact: true }).click();
  await acceptReservationReview(page);
}

export async function acceptReservationReview(page) {
  await page.getByRole('dialog', { name: 'Confirm reservation?', exact: true })
    .getByRole('button', { name: 'Create reservation', exact: true }).click({ timeout: 10000 });
}
