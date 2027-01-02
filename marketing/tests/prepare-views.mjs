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

// Use the app's calendar markup and date/booking layout logic. Replace only the
// data-loading preamble with synthetic data. Nothing in this project references EF.
const plan = readFileSync('../RazorPagesMovie/Pages/Shared/_RoomPlan.cshtml', 'utf8').replaceAll('\r\n', '\n')
const start = plan.indexOf('    // Two tracks per day.')
if (start < 0 || !plan.includes('data-plan-tools') || !plan.includes('class="lanes"'))
  throw Error('Review room plan markup')
const body = plan
  .slice(start)
  .replaceAll('~/css/', '/css/')
  .replaceAll('~/js/', '/js/')
  .replaceAll(
    'RazorPagesMovie.Services.HotelClock.Display(h.ExpiresUtc,Db.HotelTimeZoneId)',
    'h.ExpiresUtc.ToString("g")',
  )
writeFileSync(
  dir + 'Plan.cshtml',
  `@model CapturePlan
@{
    var overview = Model.Overview;
    var DeskText = new EnglishLabels();
    var Db = Model.Property;
    string Iso(DateTime date) => date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
    var count = Model.DateRange.Count;
    var move = false;
    var amend = false;
    var versions = new Dictionary<int,long>();
    var channels = new Dictionary<int,CaptureChannel>();
    var groups = Model.Rooms.GroupBy(room => room.Category).OrderBy(g => g.Key).ToList();
    var bookings = Model.ReservationLookup.ToLookup(x => x.RoomId);
    var destinations = new Dictionary<Guid,Guid>();
    var holds = Model.Holds.ToLookup(x => x.RoomId);
    var blocks = Model.Blocks.ToLookup(x => x.RoomId);
    bool Can(string route) => route is "/Reserve/Create" or "/Billing/Index";
` + body,
)
