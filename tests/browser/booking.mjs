export async function fillReservation(page, name, start, end, roomNumber) {
  await page.goto('/Reserve/Create');
  for (const [field, value] of Object.entries({
    CustomerName: name, NIN: 'SMOKE001', Address: '100 Example Street',
    Mobile: '+1 202-555-0101', GuestCount: '1',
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
