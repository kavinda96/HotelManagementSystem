import { test, expect } from '@playwright/test';
import { execFileSync } from 'node:child_process';
import { writeFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { authenticate } from './authenticator.mjs';
import { confirmReservation, fillReservation } from './booking.mjs';

const db = process.env.KEEPER_WORKLOAD_DB;
const url = process.env.HOTEL_BROWSER_URL;
const number = i => String(i).padStart(3, '0');
const today = Date.now() + 330 * 60000;
const day = i => new Date(today + i * 86400000).toISOString().slice(0, 10);

function snapshot() {
  return JSON.parse(execFileSync('powershell.exe', ['-NoProfile', '-NonInteractive', '-ExecutionPolicy', 'RemoteSigned', '-File',
    fileURLToPath(new URL('./workload-sql.ps1', import.meta.url)), db], { encoding: 'utf8' }));
}

function summary(samples) {
  const sorted = [...samples].sort((a,b) => a-b);
  const percentile = p => Math.round(sorted[Math.ceil(sorted.length*p)-1]);
  return { count: samples.length, medianMs: percentile(.5), p95Ms: percentile(.95), maxMs: percentile(1) };
}

async function measure(operation, concurrency = 1) {
  await operation();
  const samples = [];
  for (let i = 0; i < 20; i += concurrency) {
    await Promise.all(Array.from({length: concurrency}, async () => {
      const start = performance.now();
      await operation();
      samples.push(performance.now() - start);
    }));
  }
  return summary(samples);
}

async function expand(page, previous, size) {
  // The fixture already has one visible legacy room and an inaccessible second hotel.
  for (let i = previous; i < size; i += 50) {
    const rooms = Array.from({length: Math.min(50, size-i)}, (_, k) => number(i+k));
    await page.goto('/Accommodation/Create');
    await page.locator('#Room_RoomType').selectOption({ label: 'Workload Suite' });
    await page.locator('#Room_RoomNo').fill(rooms.join(','));
    await page.locator('#Room_BedsCount').fill('2');
    await page.getByRole('button',{name:'Add rooms'}).click();
    await expect(page).toHaveURL(/\/Accommodation\/Units/i);
  }
  // Price publication alone does not create bookable units.
  await page.goto('/Catalogue');
  const shortcut = page.locator('.cap-switch a[title="Workload Suite"]');
  await shortcut.click();
  await expect(shortcut).toHaveAttribute('aria-current', 'true');
  const mapping = page.locator('.cap-panel:visible form').filter({has: page.locator('input[name=code]')});
  const pending = size - previous;
  for (const [field,value] of Object.entries({code:'WORK', adults:'2', children:'1', layout:'Twin'}))
    await mapping.locator('[name='+field+']').fill(value);
  await mapping.getByRole('button',{name:'Save defaults and map '+pending+' rooms',exact:true})
    .click({noWaitAfter:true});
  await expect(page.locator('main')).toContainText('Newly mapped rooms: '+pending+'.',{timeout:60000});
  if (previous !== 1) return;
  await page.goto('/TypeRates');
  const form = page.locator('section').filter({has:page.getByRole('heading',{name:/Workload Suite/})}).locator('form');
  for (const [key,value] of Object.entries({'Base.USD':100,'Base.LKR':30000,'Bed.USD':20,'Bed.LKR':6000,Decision:'Synthetic workload'}))
    await form.locator('[name="calendar.'+key+'"]').fill(String(value));
  await form.getByRole('button',{name:'Publish type pricing'}).click();
  await expect(page.locator('main')).toContainText('Published pricing');
}

async function contend(page, size, offset) {
  const pages = [page, await page.context().newPage()];
  try {
    await Promise.all(pages.map((p,i) => fillReservation(p,'Race '+size+' '+i,day(offset),day(offset+2),'001')));
    for (const p of pages) {
      const posted = await p.locator('#availableRooms').evaluate(el => {
        const data = new FormData(el.closest('form'));
        const ids = data.getAll('SelectedRoomIds');
        return { count: Array.from(data.keys()).length, selected: ids.length,
          priced: ['preview-USD-', 'preview-LKR-', 'version-'].every(prefix => data.has(prefix + ids[0])) };
      });
      expect(posted.count, 'One-room form must stay independent of inventory size').toBeLessThan(100);
      expect(posted.selected).toBe(1);
      expect(posted.priced).toBe(true);
    }
    const start = performance.now();
    const results = await Promise.all(pages.map(async p => {
      const [response] = await Promise.all([
        p.waitForResponse(r => r.request().method()==='POST' && new URL(r.url()).pathname==='/Reserve/Create'),
        confirmReservation(p)
      ]);
      return response;
    }));
    const elapsed = Math.round(performance.now()-start);
    expect(results.map(r=>r.status()).sort()).toEqual([200,422]);
    await expect(pages[results.findIndex(r=>r.status()===200)].locator('#reservationGrid')).toContainText('Race '+size);
    await expect(pages[results.findIndex(r=>r.status()===422)].locator('#bookingErrors')).toContainText(/no longer available|changed room availability/i);
    return elapsed;
  } finally {
    await pages[1].close();
  }
}

test('synthetic hotel workload', async ({page}, info) => {
  test.setTimeout(20*60_000);
  expect(db).toMatch(/^HotelPhase05Tenancy_[a-f0-9]{32}$/);
  expect(url).toMatch(/^http:\/\/127\.0\.0\.1:\d+$/);
  expect(process.env.ConnectionStrings__RazorPagesMovieContext).toContain('Database='+db+';');
  page.setDefaultTimeout(30000);
  await page.goto('/Identity/Account/Login');
  await page.locator('#Input_Email').fill('smoke-admin@example.invalid');
  await page.locator('#Input_Password').fill(process.env.HOTEL_BROWSER_ADMIN_PASSWORD);
  await page.locator('#login-submit').click();
  await authenticate(page);
  await page.waitForURL(/\/Homepage\/?$/i);
  await page.goto('/Accommodation/Types');
  await page.getByLabel('New room type').fill('Workload Suite');
  await page.getByRole('button',{name:'Add room type'}).click();
  await expect(page.getByLabel('Rename Workload Suite')).toBeVisible();

  const report = [];
  let previous = 1;
  for (const size of [20,100,500]) {
    console.log('Preparing',size,'rooms');
    await expand(page,previous,size);
    await page.goto('/Reserve/Builder');
    await expect(page.locator('#d7 option')).toContainText(['Workload Suite']);
    previous = size;
    const before = snapshot();
    expect(before.rooms).toBe(size);
    const offset = 7 + report.length*4;
    const raceMs = await contend(page,size,offset);
    await page.goto('/Reserve/Builder');
    await page.locator('#d0').fill(day(offset));
    await page.locator('#d1').fill(day(offset+2));
    await page.locator('#d2').fill('4');
    await page.locator('#d6').fill('2');
    await page.locator('#d7').selectOption({label:'Workload Suite'});
    const recommendations = await measure(async () => {
      const [response] = await Promise.all([
        page.waitForResponse(r => r.request().method()==='POST' &&
          new URLSearchParams(r.request().postData()).get('operation')==='recommend'),
        page.locator('#recommend').click()
      ]);
      expect(response.status()).toBe(200);
      expect((await response.json()).choices.length).toBeGreaterThan(0);
      await expect(page.locator('#choices')).toContainText('Use combination');
    });
    const availability = await measure(async () => {
      const r = await page.request.get('/Availability?handler=AvailableRooms&checkInDate='+day(offset)+'&checkOutDate='+day(offset+2));
      try {
        expect(r.status()).toBe(200);
        const html = await r.text();
        expect(html).toContain('Workload Suite');
        expect(html).not.toContain('HIDDEN-202');
        expect(html).not.toContain('Room 001</h3>');
        expect(html).toContain('Room 002</h3>');
      } finally { await r.dispose(); }
    },4);
    const calendar = await measure(async () => {
      await page.goto('/Calender/CalenderView?startDate='+day(5)+'&endDate='+day(19),{waitUntil:'domcontentloaded'});
      await expect(page.locator('tr[data-unit]')).toHaveCount(size);
    });
    const after = snapshot();
    expect(after.assignments-before.assignments).toBe(1);
    const row = {rooms:size, raceMs, availability, calendar, recommendations,
      instanceLockWaitMs:after.lockWaitMs-before.lockWaitMs,
      databaseReads:after.reads-before.reads, databaseWrites:after.writes-before.writes};
    console.log('KEEPER workload',JSON.stringify(row));
    report.push(row);
    writeFileSync(info.outputPath('workload.json'),JSON.stringify(report,null,2));
  }
});
