// Compile only the presentation fragments. Supply synthetic records instead of any request handler or DB.
import { readFileSync, writeFileSync, mkdirSync } from 'node:fs'
const dir = 'tests/capture/Views/'
mkdirSync(dir, { recursive: true })
for (const view of ['Care', 'Blocks']) {
  const raw = readFileSync('../RazorPagesMovie/Pages/Reserve/' + view + '.cshtml', 'utf8')
  const section =
    view === 'Care'
      ? raw.split('<section class="ops care">')[1]?.split('</section>')[0]
      : raw.split('<div class="ops">')[1]?.split('@foreach(var group')[0]
  if (!section || !section.includes(view === 'Care' ? 'class="care-grid"' : 'Hold group'))
    throw Error('Review ' + view + ' fragment')
  const markup = section
    .replaceAll(/@DeskText\["([^"]+)"\]/g, '$1')
    .replace('<partial name="_ScheduledMoves" />', '')
    .replace('@PropertyClock.HotelTimeZoneId', 'Asia/Colombo')
  const html =
    view === 'Care'
      ? '<section class="ops care">' + markup + '</section>'
      : '<div class="ops">' + markup + '</div>'
  writeFileSync(dir + view + '.cshtml', '@model Capture' + view + '\n' + html)
}
