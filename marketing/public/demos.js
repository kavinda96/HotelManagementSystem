import { examples } from './operations.js'
// Figures in these examples are whole LKR only. No operational API calls.
export const money = (n) => 'LKR ' + n.toLocaleString('en-US')
export const guestDue = (partner) => (partner ? 0 : 80000) + 4500 - 2000
export const nights = (external) => (external ? [5000, 5000] : [6500, 6500])
export function finances(month) {
  const [sales, received, paid, costs, open] = month
    ? [540000, 430000, 290000, 316000, 110000]
    : [460000, 435000, 320000, 304000, 25000]
  return { sales, received, paid, costs, open, profit: sales - costs, net: received - paid }
}
const action = (v, label, pressed, extra = '') =>
  `<button type="button" data-value="${v}" class="${extra}" ${pressed == null ? '' : 'aria-pressed="' + pressed + '"'}>${label}</button>`
const options = (s, ...labels) =>
  '<div class="switch">' + labels.map((l, i) => action(i, l, i === s)).join('') + '</div>'
const row = (name, value) => `<div class="line"><span>${name}</span><b>${value}</b></div>`
const total = (name, value) => `<div class="sum">${row(name, value)}</div>`
const heading = (t) => '<h3>' + t + '</h3>'
const note = (t) => '<p class="hint">' + t + '</p>'
function sequence(s, steps, visual = '') {
  const [title, body, next] = steps[s]
  return (
    `<div class="steps" role="group" aria-label="Step ${s + 1} of ${steps.length}">${steps.map((_, i) => `<i class="${i <= s ? 'done' : ''}"></i>`).join('')}</div>` +
    visual +
    heading(title) +
    note(body) +
    '<div class="stepBtns">' +
    action((s + 1) % steps.length, next || 'Start again', null, 'advance') +
    (s ? action(s - 1, 'Back') : '') +
    '</div>'
  )
}
const people = [
  'Amelia Clarke',
  'Nimal Perera',
  'Sofia Evans',
  'Ishan Silva',
  'Oliver Chen',
  'Lara Wilson',
  'Maya Patel',
  'Alex Martin',
  'Noah Reyes',
]
const rooms = ['Deluxe King', 'Garden Suite', 'Ocean View', 'Standard Twin', 'Family Suite']
const bookings = [
  [0, 1, 3, 0],
  [0, 5, 3, 1],
  [1, 2, 4, 2],
  [1, 7, 2, 3],
  [2, 1, 2, 4],
  [2, 4, 4, 5],
  [3, 3, 3, 6],
  [4, 1, 4, 7],
  [4, 6, 3, 8],
]
const states = ['Checked in', 'Confirmed', 'Pending']
export function grid(week = 0, selected = -1) {
  const date = (i) =>
    new Date(Date.UTC(2027, 1, 1 + week * 7 + i)).toLocaleDateString('en-GB', {
      day: 'numeric',
      month: 'short',
      timeZone: 'UTC',
    })
  const offset = (((week * 4) % 9) + 9) % 9
  const guests = bookings.map(([r, start, len, i]) => [
    r,
    start,
    len,
    people[(i + offset) % 9],
    week !== 0 ? 1 : [0, 1, 2, 1, 1, 2, 1, 0, 1][i],
  ])
  const [r, start, len, name, status] = guests[selected] || []
  return (
    `<div class="week"><div class="grid-top"><strong>Rooms</strong>${['Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat', 'Sun', 'Mon'].map((d, i) => `<div class="${i === 1 ? 'activeDay' : ''}">${d} <b>${date(i).split(' ')[0]}</b></div>`).join('')}</div>${rooms.map((type, k) => `<div class="grid-row"><div><b>${101 + k}</b> ${type}</div>${'<i></i>'.repeat(8)}${guests.map(([room, start, len, n, state], i) => (room === k ? `<button type="button" data-stay="${i}" aria-label="${n}, Room ${101 + k}, ${date(start - 1)} to ${date(start + len - 1)}, ${states[state]}" class="stay s${state}" style="grid-column:${start + 1}/span ${len};--delay:${i * 50}ms"><i></i>${n}</button>` : '')).join('')}</div>`).join('')}</div>` +
    (name
      ? `<div class="key detail"><b>${name}</b> Room ${101 + r} · ${date(start - 1)} – ${date(start + len - 1)} · ${len} nights · ${states[status]} <button data-stay="-1">Close</button></div>`
      : `<div class="key">${states.map((x, i) => `<span class="s${i}"><i></i>${x}</span>`).join('')}<small>Interactive illustration · Sample data</small></div>`)
  )
}
export function simulation(id, s = 0) {
  if (examples[id]) return examples[id].draw(examples[id].initial())
  switch (id) {
    case 'payer':
      return (
        options(s, 'Partner pays', 'Guest pays') +
        row('Accommodation', money(80000)) +
        row('Guest extras', money(4500)) +
        row('Guest advance', '− ' + money(2000)) +
        row('Billed to partner', money(s ? 0 : 80000)) +
        total('Guest owes', money(guestDue(!s))) +
        note(
          s
            ? 'The guest pays for the room and extras, less the advance.'
            : 'The partner covers the room. The advance reduces the guest’s extras.',
        )
      )
    case 'external':
      return (
        options(s, 'Standard rate', 'External total') +
        row('Published · two nights', money(13000)) +
        row('Agreed · whole stay', money(10000)) +
        nights(s)
          .map((n, i) => row('Night ' + (i + 1), money(n)))
          .join('') +
        total('Accommodation', money(nights(s).reduce((a, b) => a + b))) +
        note('Verify the partner reference and amount. A whole-stay total applies once across both nights.')
      )
    case 'finance': {
      const f = finances(s),
        delta = f.profit - finances(1 - s).profit
      return (
        options(s, 'January', 'February') +
        '<div class="profitSpot"><span>Operating profit</span><b>' +
        money(f.profit) +
        '</b><span>' +
        (delta > 0 ? '+' : '−') +
        money(Math.abs(delta)) +
        ' vs ' +
        (s ? 'January' : 'February') +
        '</span></div>' +
        [
          ['Finalised sales', f.sales],
          ['Operating costs', f.costs],
          ['Cash received', f.received],
          ['Cash paid', f.paid],
        ]
          .map(
            ([n, v], i) =>
              row(n, money(v)) +
              '<div class="bar ' +
              (i % 2 ? 'out' : '') +
              '"><i style="width:' +
              v / 6000 +
              '%"></i></div>',
          )
          .join('') +
        row('Open guest balances', money(f.open)) +
        row('Net cash movement', money(f.net)) +
        note(
          'Sales less operating costs gives profit. Receipts less payments gives cash movement. These sample months are independent.',
        )
      )
    }
    case 'metrics': {
      const [sold, sales, costs] = s ? [80, 960000, 520000] : [60, 660000, 390000]
      const capacity = 100
      return (
        options(s, 'Garden rooms', 'Ocean rooms') +
        '<div class="meter"><div style="--pct:' +
        sold +
        '%"><b>' +
        sold +
        '%</b></div><span><b>' +
        sold +
        ' of 100</b><small>Room nights occupied</small></span></div>' +
        row('Room revenue', money(sales)) +
        row('Operating costs', money(costs)) +
        row('Average daily rate', money(sales / sold)) +
        row('Revenue per available room', money(sales / capacity)) +
        row('Cost per occupied room', money(costs / sold)) +
        total('Profit per available room', money((sales - costs) / capacity)) +
        note(
          'Two simplified properties, each with one room category and no extra sales. Each has 100 available room nights. Costs apply to the whole property.',
        )
      )
    }
    case 'group':
      return sequence(
        s,
        [
          ['Wedding party · 2 rooms', 'Set a cutoff for the unused rooms in hotel time.', 'Hold both rooms'],
          [
            'Held until 2 February, noon',
            'The creating manager rechecks rates and availability and enters the first guest’s details.',
            'Confirm room 101',
          ],
          [
            'One of two rooms taken',
            'The other guest declines. Release Room 102 early or let the cutoff reopen it.',
            'Release room 102',
          ],
          ['One reservation retained', 'The unused room is available for a different enquiry.'],
        ],
        row('Room 101', s > 1 ? 'Confirmed' : s ? 'Held' : 'Available') +
          row('Room 102', s === 1 || s === 2 ? 'Held' : 'Available'),
      )
    case 'guests':
      return sequence(
        s,
        [
          ['Returning guest', 'Find a matching profile before starting a new one.', 'Look up profile'],
          [
            'One possible match',
            'Check the details with the guest. A similar name alone is insufficient to merge records.',
            'Use verified profile',
          ],
          [
            'Profile linked',
            'The guest’s previous stays and recorded preferences can help staff prepare for arrival.',
          ],
        ],
        '<div class="paper">' +
          row('Sample guest', 'Ravi Silva') +
          (s ? row('Previous visits', '2') + row('Preference', 'Quiet room') : '') +
          '</div>',
      )
    case 'extras':
      return (
        options(s, 'Charge to room', 'Paid now') +
        row('Breakfast × 2', money(3000)) +
        row('Fresh juice × 2', money(1200)) +
        row('Payment recorded', money(s ? 4200 : 0)) +
        total('Unpaid extras', money(s ? 0 : 4200)) +
        note('Record a payment only after receiving the money. Both choices retain the charge on the folio.')
      )
    case 'partner': {
      const sales = s ? 160000 : 180000,
        fee = s ? 16000 : 45000
      return (
        options(s, 'Partner A', 'Partner B') +
        row('Finalised sales', money(sales)) +
        row('Stored commission', money(fee)) +
        total('Estimated net', money(sales - fee)) +
        note(
          'Partner B brings in fewer gross sales but retains LKR 9,000 more after commission. Check unpaid balances separately.',
        )
      )
    }
    case 'alerts':
      return (
        options(s, 'Front desk', 'Finance', 'Stores') +
        [
          ['Overdue arrival', 'Request deadline'],
          ['Expense awaiting approval', 'Overdue supplier bill'],
          ['Low stock', 'Expiry within 30 days'],
        ][s]
          .map((n, i) =>
            row(
              n,
              [
                [2, 1],
                [3, 2],
                [5, 1],
              ][s][i],
            ),
          )
          .join('') +
        note(
          [
            'Check for late arrivals and review outstanding requests before deadlines.',
            'Check the bill and approval rights before recording a payment.',
            'Check affected lots and reorder quantities before placing an order.',
          ][s],
        )
      )
    case 'reconcile':
      return (
        options(s, 'Before review', 'After review') +
        row('101 · matched', money(15000)) +
        row('102 · matched', money(13000)) +
        row('103 · ' + (s ? 'matched' : 'needs review'), s ? money(11000) : 'Excluded') +
        total('Reconciled gross', money(s ? 39000 : 28000)) +
        note(
          'A mismatch stays outside the total until resolved. Accepted nightly charges and money collected can differ.',
        )
      )
    case 'mail':
      return (
        options(s, 'Before arrival', 'At checkout', 'After refund') +
        '<div class="paper">' +
        row('Guest document', ['Arrival reminder', 'Final invoice', 'Refund receipt'][s]) +
        row('Booking', 'CV-042') +
        row(['Arrival', 'Finalised total', 'Refunded'][s], ['4 February', money(35000), money(2500)][s]) +
        '</div>' +
        note(
          'Illustrative document summary. Delivery needs a configured sender, the appropriate permissions and a checked recipient. No message is sent.',
        )
      )
    case 'direct':
      return sequence(s, [
        ['Hotel website', 'A guest checks dates on the hotel’s existing site.', 'Check availability'],
        [
          'KEEPER Booking API',
          'A server quote prices two nights. A short hold can protect inventory during submission.',
          'Submit request',
        ],
        [
          'KEEPER reservations',
          'The request enters the hotel inbox. A request alone is not confirmation.',
          'Start staff review',
        ],
        [
          'Staff review',
          'Check the request. Staff can revise the offer, decline or approve under property policy.',
          'Approve example',
        ],
        ['Guest confirmation', 'The booking can be retrieved. Guest messages depend on configuration.'],
      ])
    case 'web':
      return (
        options(s, 'I need a site', 'I have a site') +
        heading(s ? 'Booking API only' : 'Hotel website + API') +
        row('Design', s ? 'Keep your site' : 'Ocean or Garden') +
        row('Integration', s ? 'Your developer' : 'Included booking flow') +
        row('Domain', s ? 'Keep existing' : 'Configure custom domain') +
        row('Booking policy', 'Staff review by default') +
        `<a class="btn" href="/pricing/?option=${s ? 'api' : 'website'}">${s ? 'Connect my existing website' : 'I need a hotel website'} →</a>`
      )
    case 'stock':
      return sequence(
        s,
        [
          ['Order placed', 'A supplier has 40 towels on order.', 'Receive 40'],
          [
            'Delivery recorded',
            'Stores receives a lot against the order and checks the supplier invoice.',
            'Transfer 12',
          ],
          [
            'Housekeeping supplied',
            'A transfer keeps total quantity and value unchanged. Issue towels separately for consumption.',
          ],
        ],
        ['Supplier', 'Hotel stores', 'Housekeeping']
          .map(
            (v, i) =>
              row(
                v,
                [
                  [40, 0, 0],
                  [0, 40, 0],
                  [0, 28, 12],
                ][s][i] + ' towels',
              ) +
              '<div class="bar"><i style="width:' +
              [
                [40, 0, 0],
                [0, 40, 0],
                [0, 28, 12],
              ][s][i] *
                2.5 +
              '%"></i></div>',
          )
          .join(''),
      )
    case 'outlook': {
      const values = [11, 13, 16, 14, 19, 20, 15]
      return (
        '<div class="bars">' +
        values
          .map((n, i) =>
            action(
              i,
              `<b>${n}</b><i style="height:${n * 7}px"></i>${['Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat', 'Sun'][i]}`,
              i === s,
            ),
          )
          .join('') +
        '</div>' +
        total('Rooms with bookings', values[s] + ' of 20') +
        note('Confirmed and in-house stays by physical room. These are current bookings, not a prediction.')
      )
    }
    case 'hours':
      return (
        options(s, '07:00', '12:00', '18:00') +
        row('Hotel hours', '08:00 – 16:00') +
        row('Housekeeper · cleaning', s === 1 ? 'Allowed' : 'Outside shift') +
        row('Housekeeper · inspection', 'Restricted') +
        row('Supervisor · inspection', s === 1 ? 'Allowed' : 'Outside shift') +
        note('Both staff members have the same sample hours. Only the supervisor has inspection rights.')
      )
    case 'access':
      return (
        options(s, 'Owner', 'Reception', 'Housekeeping') +
        ['Property policy', 'Review stays', 'Take payments', 'Update cleaning']
          .map((v, i) => row(v, [true, i > 0, i === 3][s] ? 'Allowed' : 'Restricted'))
          .join('') +
        note('Illustrative property grants. Review permissions individually with the property owner.')
      )
  }
}
