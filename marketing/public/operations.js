import { choose, initialFamily, changeFamily, family } from './allocation.js'
const button = (action, text, key = '', cls = '') =>
  `<button class="${cls}" data-act="${action}" data-key="${key}">${text}</button>`
const segment = (s, labels, k = 'mode') =>
  `<div class="switch">${labels.map((v, i) => `<button data-act="${k}" data-key="${i}" aria-pressed="${s === i}">${v}</button>`).join('')}</div>`
const pill = (value, ok = false) => `<span class="state ${ok ? 'ready' : ''}">${value}</span>`
const note = (text) => '<div class="guideNote">' + text + '</div>'
const row = (title, value) => `<div class="line"><span>${title}</span><b>${value}</b></div>`
const foot = (s, steps) =>
  `<div class="simFoot">${s > 0 ? button('stage', 'Back', s - 1) : ''}${button('reset', 'Start again')}${steps[s] ? button('stage', steps[s], s + 1, 'next') : ''}</div>`
const progress = (s, labels) =>
  `<div class="trail">${labels.map((l, i) => `<span class="${i <= s ? 'past' : ''}" ${i === s ? 'aria-current="step"' : ''}>${l}</span>`).join('')}</div>`
const staff = ['Housekeeper', 'Supervisor', 'Reception']
export const initialCare = () => ({
  mode: 0,
  filter: 0,
  moved: false,
  log: ['Room 103 · Departure recorded'],
  units: [
    { id: '103', state: 'Dirty', use: false },
    { id: '101', state: 'Inspected', use: true },
    { id: '201 · Bed 1', state: 'Inspected', use: true },
    { id: '201 · Bed 2', state: 'Dirty', use: false },
    { id: '205', state: 'Unverified', use: false, blocked: true },
  ],
})
export function careChange(state, act, key) {
  const s = structuredClone(state)
  const [dest, source] = s.units
  if (act === 'mode') {
    s.mode = +key
    s.filter = 0
    return s
  }
  if (act === 'filter') {
    s.filter = +key
    return s
  }
  if (act === 'move') {
    if (s.mode !== 2 || s.moved || dest.state !== 'Inspected' || dest.use || dest.blocked) return state
    s.moved = true
    dest.use = true
    source.use = false
    source.state = 'Dirty'
    s.log.unshift('Reception · 101 released for cleaning')
    return s
  }
  const unit = s.units[+key]
  if (!unit || unit.use || s.mode === 2 || (!s.mode && unit.blocked)) return state
  if (act === 'clean' && ['Dirty', 'Unverified'].includes(unit.state)) unit.state = 'Clean'
  else if (act === 'inspect' && s.mode === 1 && unit.state === 'Clean') unit.state = 'Inspected'
  else if (act === 'dirty' && unit.state !== 'Dirty') unit.state = 'Dirty'
  else return state
  s.log.unshift(staff[s.mode] + ' · ' + unit.id + ' · ' + unit.state)
  return s
}
function care(s) {
  const state = s.units[0].state
  const filters = ['All assigned', 'Vacant only', 'Dirty', 'Clean', 'Inspected', 'Unverified']
  const visible = s.units
    .map((u, i) => {
      if (
        (s.mode === 0 && u.blocked) ||
        (s.filter === 1 && u.use) ||
        (s.filter > 1 && filters[s.filter] !== u.state)
      )
        return ''
      let control = ''
      if (s.mode !== 2 && !u.use) {
        if (u.state === 'Dirty' || u.state === 'Unverified') control = button('clean', 'Mark clean', i)
        if (u.state === 'Clean' && s.mode === 1) control = button('inspect', 'Inspect', i)
        if (u.state !== 'Dirty') control += button('dirty', 'Needs cleaning', i, 'quiet')
      }
      const status = u.blocked
        ? 'Maintenance block'
        : u.use
          ? 'Occupied'
          : u.state === 'Clean'
            ? 'Awaiting inspection'
            : 'Vacant'
      return `<div class="careRow"><span><b>${u.id}</b><small>${status}</small></span>${pill(u.state, u.state === 'Inspected')}<div>${control}</div></div>`
    })
    .join('')
  let next
  if (s.moved) next = 'Transfer complete. Room 101 is vacant and needs cleaning.'
  else if (state === 'Dirty')
    next =
      s.mode === 0
        ? 'Start with Room 103. Mark it clean after service.'
        : button('mode', 'Switch to housekeeper', 0) + ' to clean 103.'
  else if (state === 'Clean')
    next =
      s.mode === 1
        ? 'Inspect Room 103. Return it for cleaning if needed.'
        : button('mode', 'Switch to supervisor', 1) + ' to inspect Room 103.'
  else
    next =
      s.mode === 2
        ? button('move', 'Confirm sample move') + ' after the guest moves.'
        : button('mode', 'Switch to reception', 2) + ' to confirm the move.'
  return (
    segment(s.mode, staff) +
    `<div class="careTarget"><b>Scheduled move &nbsp; 101 → 103</b><div>${next}</div></div>
 <div class="careHead"><input type="search" aria-label="Find room or bed" placeholder="Room or bed" data-room-search>${choose(
   'Show',
   'filter',
   s.filter,
   filters.map((n, i) => [i, n]),
 )}${button('reset', 'Reset')}</div>
 ${visible}<div class="noRooms guideNote" role="status" ${visible ? 'hidden' : ''}>No matches. Try another room or filter.</div>
 <div class="eventLog"><b>Latest activity</b> &nbsp; ${s.log[0]}</div>
 <details><summary>Activity history (${s.log.length})</summary>${s.log.map((v) => '<div>' + v + '</div>').join('')}</details>`
  )
}
function split({ stage: s }) {
  const statuses = [
    'No room covers all eight nights.',
    'Ask the guests if a move on 9 February works for them.',
    'The guests agree. Room 103 needs inspection before the move.',
    'Room 103 has passed inspection. Confirm only after the guests move.',
    'Room 101 needs cleaning. The stay continues in 103 with one payment history.',
  ]
  return (
    progress(s, ['Search', 'Review', 'Inspect', 'Transfer', 'Complete']) +
    '<div class="nightGrid"><strong>Feb</strong>' +
    [4, 5, 6, 7, 8, 9, 10, 11].map((n) => '<span>' + n + '</span>').join('') +
    '<b>101</b><div class="leg ' +
    (s ? 'on' : '') +
    '">5 nights</div><i style="grid-column:7/10">Taken</i>' +
    '<b>103</b><i style="grid-column:2/7">Taken</i><div class="leg last ' +
    (s ? 'on' : '') +
    '">3 nights</div></div>' +
    '<div class="nightEnds"><span>4 Feb · Arrival</span><span>12 Feb · Departure</span></div>' +
    (s
      ? row('101 · 5 × 10,000', 'LKR 50,000') +
        row('103 · 3 × 11,000', 'LKR 33,000') +
        '<div class="sum">' +
        row('One stay', 'LKR 83,000') +
        '</div>'
      : '') +
    note(statuses[s]) +
    foot(s, ['Find a split stay', 'Guest agrees', 'Approve inspection', 'Confirm move']) +
    '<p class="hint">Optional setup · One adult party · One move</p>'
  )
}
function voucher({ stage: s, duplicate, meal, verified, category }) {
  const labels = ['Read sample PDF', 'Check voucher and rooms', 'Prepare booking', 'Confirm example']
  const pdf = `<div class="samplePaper ${s === 1 ? 'reading' : ''}"><b>Island Travel</b><small>Sample text PDF · 1 page</small>
 ${row('Reference', duplicate ? 'IT-041' : 'IT-042')}${row('Lead guest', 'Sam Lee · 2 adults')}${row('4–6 February', 'Standard AC · BB')}${row('2 nights × USD 30', 'USD 60')}</div>`
  let content = ''
  if (s === 0)
    content = note(
      'Start a fresh Quick Booking. This walkthrough uses a built-in sample. KEEPER reads supported text PDFs locally.',
    )
  if (s === 1)
    content =
      segment(duplicate, ['New reference', 'Try duplicate'], 'duplicate') +
      '<div class="filters">' +
      choose('Room mapping', 'category', category, [
        [0, 'Choose a type'],
        [1, 'Standard AC'],
      ]) +
      choose('Meal mapping', 'meal', meal, [
        [0, 'Choose a plan'],
        [1, 'Breakfast · BB'],
      ]) +
      '</div>' +
      note(
        duplicate
          ? 'IT-041 is already in use. Review the existing booking before continuing.'
          : !category || !meal
            ? 'Complete both mappings to continue.'
            : 'Check the saved label suggestions against the original voucher.',
      )
  if (s === 2)
    content =
      row('Reference check', pill('No duplicate', true)) +
      row('Available · Standard AC', 'Room 104') +
      row('Room payer', 'Partner') +
      note('The partner agreed USD 60 for the whole stay. A review does not hold the room.') +
      '<label class="verify"><input type="checkbox" data-set="verified" ' +
      (verified ? 'checked' : '') +
      '> I checked the dates, guest, room, meal plan and price.</label>'
  if (s === 3)
    content =
      row('Quick Booking', 'Room 104 · BB') +
      row('External total', 'USD 60') +
      note('Staff review the booking and check availability again before saving.')
  if (s === 4)
    content = note(
      'Sample complete. The partner covers the room. Guest extras remain on the guest bill. No reservation was created.',
    )
  const blocked = (s === 1 && (duplicate || !category || !meal)) || (s === 2 && !verified)
  return (
    progress(s, ['Import', 'Match', 'Check', 'Review', 'Finish']) +
    pdf +
    content +
    foot(s, blocked ? [] : labels)
  )
}
function villa({ mode, bed }) {
  const isVilla = mode === 1,
    single = mode === 2,
    shared = mode === 3
  const text = [
    'Select a sale for the same two nights.',
    'All bedrooms and beds are blocked for overlapping dates.',
    'The remaining bedrooms stay open. The entire villa cannot be sold.',
    'The other beds stay open. Bedroom 4 and the villa are blocked as private offers.',
  ][mode]
  return (
    segment(mode, ['All open', 'Sell villa', 'Sell room 1', 'Sell a bed']) +
    `<div class="propertyMap"><div class="propertyRoof"></div><div class="whole ${mode ? 'closed' : ''}">Whole villa · ${isVilla ? 'Sold' : mode ? 'Blocked' : 'Open'}</div><div class="roomsPlan">${[
      1, 2, 3, 4,
    ]
      .map((i) => {
        const sold = single && i === 1,
          blocked = isVilla || (shared && i === 4)
        return `<div class="${sold || blocked ? 'closed' : ''}"><b>Bedroom ${i}</b><span>${sold ? 'Sold' : blocked ? 'Blocked' : 'Open'}</span></div>`
      })
      .join(
        '',
      )}</div></div><div class="bedCaption">Bedroom 4 · Individual beds</div><div class="bedPlan">${[1, 2, 3].map((n) => `<button data-act="bed" data-key="${n}" ${isVilla ? 'disabled' : ''} aria-pressed="${shared && bed === n}"><i></i>Bed ${n}<small>${isVilla ? 'Blocked' : shared && bed === n ? 'Sold' : 'Open'}</small></button>`).join('')}</div>` +
    note(text)
  )
}
export const examples = {
  rooms: { initial: initialFamily, draw: family, change: changeFamily },
  care: { initial: initialCare, draw: care, change: careChange },
  split: { initial: () => ({ stage: 0 }), draw: split },
  voucher: {
    initial: () => ({ stage: 0, duplicate: 0, category: 1, meal: 1, verified: false }),
    draw: voucher,
    change(s, act, value) {
      if (
        act === 'stage' &&
        +value > s.stage &&
        ((s.stage === 1 && (s.duplicate || !s.meal || !s.category)) || (s.stage === 2 && !s.verified))
      )
        return s
      return {
        ...s,
        [act]: +value,
        verified: act === 'verified' ? !!value : act === 'stage' && +value >= 2 ? s.verified : false,
      }
    },
  },
  villa: {
    initial: () => ({ mode: 0, bed: 1 }),
    draw: villa,
    change: (s, act, key) => (act === 'bed' ? { bed: +key, mode: 3 } : { ...s, mode: +key }),
  },
}
