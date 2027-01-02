// Figures in these examples are whole LKR only. No operational API calls.
export const money = (n) => 'LKR ' + n.toLocaleString('en-US')
export const guestDue = (partner) => (partner ? 0 : 80000) + 4500 - 2000
export const nights = (external) => (external ? [5000, 5000] : [6500, 6500])
export const available = (selection) =>
  Array.from({ length: 5 }, (_, i) => selection === 0 || (selection !== 1 && i !== 0 && selection !== i + 1))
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
  switch (id) {
    case 'rooms': {
      const plans = [
        [
          '101 + 203 + 205',
          'Three doubles · two floors',
          '2 adults / 1 adult + 1 child / 1 adult + 1 child',
          30000,
        ],
        ['201 + 202', 'Family suite and twin · floor 2', '2 adults + 2 children / 2 adults', 33500],
        ['102 + 103', 'Two triples · floor 1', '2 adults + 1 child in each', 35000],
      ]
      const rank = Math.floor(s / 10),
        chosen = s % 10
      if (rank === 2) {
        const selected =
          chosen === 3 ? ['102 + 204', 32500, 'Different floors'] : ['102 + 103', 35000, 'Same floor']
        return (
          '<div class="switch">' +
          action(0, 'Lowest price', false) +
          action(11, 'Fewest rooms', false) +
          action(22, 'Manual choice', true) +
          '</div>' +
          note(
            'Keep Room 102 for two adults and one child. Choose a second triple for the other three guests.',
          ) +
          action(22, row('Room 103 · floor 1', money(17500)), chosen === 2, 'option') +
          action(23, row('Room 204 · floor 2', money(15000)), chosen === 3, 'option') +
          row(selected[0], selected[2]) +
          total('Selected', money(selected[1])) +
          note('Both fit the sample limits. Check the actual layout and supervision policy before saving.')
        )
      }
      const order = [
        [0, 1, 2],
        [1, 2, 0],
        [2, 1, 0],
      ][rank]
      return (
        '<div class="switch">' +
        ['Lowest price', 'Fewest rooms', 'Manual choice']
          .map((v, i) => action(i * 10 + [0, 1, 2][i], v, i === rank))
          .join('') +
        '</div>' +
        note('4 adults · 2 children · 1 night. Select an option to review.') +
        order
          .map((i) =>
            action(
              rank * 10 + i,
              row(plans[i][0], money(plans[i][3])) + '<small>' + plans[i][1] + '</small>',
              chosen === i,
              'option',
            ),
          )
          .join('') +
        total('Selected', money(plans[chosen][3])) +
        note(plans[chosen][2] + '. Check room limits and approvals before saving.')
      )
    }
    case 'split':
      return sequence(
        s,
        [
          [
            'No room covers 4–12 February',
            'Room 101 is free for five nights. Room 103 is free for the last three. One adult party can move once if enabled.',
            'Find a split stay',
          ],
          [
            'Move on 9 February',
            'Check both segments and get the guest’s agreement before booking. One stay keeps a single bill.',
            'Review move day',
          ],
          [
            'Room 103 inspected',
            'Housekeeping has checked the destination. Confirm only after the guests move.',
            'Confirm room change',
          ],
          [
            'Move complete',
            'Room 101 needs cleaning. The same reservation continues in 103 until 12 February.',
          ],
        ],
        '<div class="route"><b>Feb</b>' +
          [4, 5, 6, 7, 8, 9, 10, 11].map((n) => '<small>' + n + '</small>').join('') +
          '<b>101</b><span class="leg ' +
          (s ? 'on' : '') +
          '">5 nights</span><b>103</b><span class="leg last ' +
          (s ? 'on' : '') +
          '">3 nights</span></div>' +
          (s ? row('5 × 10,000 + 3 × 11,000', money(83000)) : note('Shaded nights are available.')),
      )
    case 'voucher':
      if (s === 5)
        return (
          heading('Reference already used') +
          note(
            'A reservation already uses IT-042 for this partner. Check the existing stay with the partner before continuing. No room has been held.',
          ) +
          action(0, 'Reset sample', null, 'advance')
        )
      return (
        sequence(
          s,
          [
            [
              'Text PDF received',
              'One room, adults only. In KEEPER the PDF is read locally. This example uses preset fields.',
              'Review sample PDF',
            ],
            [
              'Check the original',
              'Verify Cove Villa, the guest, dates, room and breakfast plan. Check for an existing partner reference.',
              'Check reference & rooms',
            ],
            [
              'No duplicate found',
              'Standard AC and breakfast match the saved labels. Room 104 is available. Check the two USD 30 nights against the partner total.',
              'Prepare booking',
            ],
            [
              'Ready for staff review',
              'Check the payer, guest details and available room once more. Staff confirmation is required.',
              'Confirm example',
            ],
            ['Example complete', 'The total is USD 60 for two nights. No live reservation was made.'],
          ],
          '<div class="paper">' +
            row('Island Travel', 'IT-042.pdf') +
            (s
              ? row('Guest', 'Sam Lee · 2 adults') +
                row('4–6 Feb', 'Standard AC · BB') +
                row('Reference IT-042', 'USD 60')
              : '') +
            '</div>',
        ) + (s === 1 ? action(5, 'Try a duplicate reference', null, 'more') : '')
      )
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
    case 'villa':
      return (
        options(s, 'All open', 'Sell villa', 'Sell Room 1') +
        '<div class="villa">' +
        available(s)
          .map(
            (v, i) =>
              `<div class="${v ? 'free' : ''}">${i ? 'Room ' + i : 'Whole villa'}<b>${v ? 'Open' : i + 1 === s ? 'Sold' : 'Blocked'}</b></div>`,
          )
          .join('') +
        '</div>' +
        note(
          [
            'Every bedroom is free for 4–6 February.',
            'All four bedrooms are blocked for these dates.',
            'Three bedrooms remain open. The villa is unavailable for overlapping nights.',
          ][s],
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
      const f = finances(s)
      return (
        options(s, 'January', 'February') +
        ['Finalised sales', 'Cash received', 'Cash paid', 'Operating costs']
          .map((n, i) => {
            const value = [f.sales, f.received, f.paid, f.costs][i]
            return row(n, money(value)) + `<div class="bar"><i style="width:${value / 6000}%"></i></div>`
          })
          .join('') +
        row('Open guest balances', money(f.open)) +
        row('Net cash movement', money(f.net)) +
        total('Operating profit', money(f.profit)) +
        note(
          'Sales at checkout less operating costs. Cash movement follows actual receipts and payments. Each sample month stands alone.',
        )
      )
    }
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
    case 'care':
      return sequence(
        s,
        [
          ['Guest departed', 'Room 103 needs cleaning before the next arrival.', 'Mark clean'],
          [
            'Cleaning complete',
            'A manager checks the room before reception can use it.',
            'Complete inspection',
          ],
          ['Ready for arrival', 'Reception can now check the arriving guest into the inspected room.'],
        ],
        '<div class="villa"><div class="' +
          (s === 2 ? 'free' : '') +
          '">Room 103<b>' +
          ['Dirty', 'Clean', 'Inspected'][s] +
          '</b></div></div>',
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
