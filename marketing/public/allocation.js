// Bounded example inventory, not the live availability service. Prices in whole LKR.
export const ranking = [
  ['Lowest total', 'Compare the total for the entire party.'],
  ['Fewest rooms', 'Use fewer rooms, with price as the tie-breaker.'],
  ['Nearby', 'Prefer fewer building, wing and floor combinations. Check distance with the hotel.'],
  ['Keep children together', 'Prefer fewer rooms containing children, with an adult in each.'],
  ['Least type variation', 'Prefer fewer room categories.'],
  ['Mix types', 'Compare a wider mix of categories.'],
  ['Least unused capacity', 'Leave fewer guest places empty.'],
  ['Bed layout match', 'Prefer rooms with a twin layout.'],
  ['Property priority', 'Lower priority totals rank first at this sample hotel.'],
]
// Number, category, limit, adult limit, child limit, rate, step-free access, twin layout, priority.
const inventory = [
  [101, 'Double', 2, 2, 1, 10000, false, false, 3],
  [102, 'Double', 2, 2, 1, 10000, false, false, 3],
  [404, 'Double', 2, 2, 1, 10000, true, false, 3],
  [202, 'Suite', 4, 2, 2, 21000, true, false, 2],
  [301, 'Twin', 2, 2, 1, 10500, true, true, 2],
  [104, 'Triple', 3, 2, 1, 16500, true, true, 1],
  [105, 'Triple', 3, 2, 1, 16500, true, true, 1],
  [203, 'Family', 4, 2, 2, 22500, false, false, 4],
  [205, 'Family', 4, 2, 2, 22500, false, false, 4],
].map(([id, name, capacity, adults, kids, price, access, twin, priority]) => ({
  id,
  name,
  capacity,
  adults,
  kids,
  price,
  access,
  twin,
  priority,
  floor: Math.floor(id / 100),
}))
const distinct = (items, key) => new Set(items.map((x) => x[key])).size
export const initialFamily = () => ({
  adults: 4,
  kids: 2,
  nights: 1,
  count: 0,
  access: 0,
  rank: 0,
  selection: '',
  manual: [],
  edit: false,
})

// Assign each child once, always with supervision. Fill adults before moving onto the next room.
function distribute(units, adults, kids, lines = []) {
  if (!units.length) return adults === 0 && kids === 0 ? lines : null
  const [room, ...rest] = units
  for (let c = Math.min(kids, room.kids); c >= 0; c--) {
    for (let a = Math.min(adults - rest.length, room.adults, room.capacity - c); a > 0; a--) {
      const plan = distribute(rest, adults - a, kids - c, [...lines, { ...room, a, c }])
      if (plan) return plan
    }
  }
  return null
}
function pricePlan(units, s) {
  // Give larger child allocations first choice when keeping siblings together.
  const order = s.rank === 3 ? [...units].sort((a, b) => b.kids - a.kids) : units
  const lines = distribute(order, s.adults, s.kids)
  if (!lines) return null
  const sum = (key) => units.reduce((v, u) => v + u[key], 0)
  const total = s.nights * sum('price'),
    types = distinct(units, 'name')
  const scores = [
    total,
    units.length,
    distinct(units, 'floor'),
    lines.filter((l) => l.c).length,
    types,
    -types,
    sum('capacity') - s.kids - s.adults,
    units.filter((u) => !u.twin).length,
    sum('priority'),
  ]
  return { id: units.map((u) => u.id).join('-'), total, scores, lines }
}
export function combinations(s) {
  const choices = []
  const free = inventory.filter((r) => !s.access || r.access)
  function visit(i, group) {
    if (group.length && (!s.count || s.count === group.length)) {
      const plan = pricePlan(group, s)
      if (plan) choices.push(plan)
    }
    if (group.length >= Math.min(s.count || 3, s.adults)) return
    for (let j = i; j < free.length; j++) visit(j + 1, [...group, free[j]])
  }
  visit(0, [])
  return choices.sort(
    (a, b) => a.scores[s.rank] - b.scores[s.rank] || a.total - b.total || a.id.localeCompare(b.id),
  )
}
export function changeFamily(s, action, key) {
  if (action === 'pick') return { ...s, selection: key }
  if (action === 'edit') {
    const list = combinations(s)
    return {
      ...s,
      edit: !s.edit,
      manual: (list.find((x) => x.id === s.selection) || list[0])?.lines.map((l) => l.id) || [],
    }
  }
  if (action === 'unit')
    return {
      ...s,
      manual: s.manual.includes(+key) ? s.manual.filter((v) => v !== +key) : [...s.manual, +key],
    }
  return { ...s, [action]: +key, selection: '', edit: false }
}
const cost = (n) => 'LKR ' + n.toLocaleString('en-US')
const label = (n, word) => n + ' ' + word + (n === 1 ? '' : 's')
export const choose = (title, key, current, options) =>
  `<label>${title}<select data-set="${key}">${options.map(([value, name]) => `<option value="${value}" ${current === value ? 'selected' : ''}>${name}</option>`).join('')}</select></label>`
const numbers = (title, key, current, values) =>
  choose(
    title,
    key,
    current,
    values.map((n) => [n, n]),
  )
function summary(p, nights) {
  if (!p)
    return '<p class="hint">No fit for this party. Try more rooms or a different combination. Each occupied room needs an adult.</p>'
  return `<div class="allocation">${p.lines.map((r) => `<span><b>${r.id} · ${r.name}</b>${label(r.a, 'adult')}${r.c ? ' + ' + r.c + (r.c === 1 ? ' child' : ' children') : ''}<span>Up to ${r.capacity} · Floor ${r.floor}</span><strong>${cost(r.price * nights)}</strong></span>`).join('')}</div>`
}
export function family(s) {
  const plans = combinations(s)
  // The first result for each category mix retains the requested ranking.
  const seen = new Set()
  const shortlist = plans
    .filter((p) => {
      const signature = p.lines
        .map((l) => l.name)
        .sort()
        .join('-')
      if (seen.has(signature)) return false
      seen.add(signature)
      return true
    })
    .slice(0, 3)
  const reason = (p) =>
    [
      p.lines.map((r) => r.name).join(' + '),
      label(p.lines.length, 'room'),
      p.scores[2] === 1 ? 'Same floor' : label(p.scores[2], 'floor'),
      label(p.scores[3], 'room') + ' with children',
      label(p.scores[4], 'room type'),
      label(p.scores[4], 'room type'),
      label(p.scores[6], 'unused place'),
      label(p.lines.length - p.scores[7], 'twin layout'),
      'Priority total ' + p.scores[8],
    ][s.rank]
  const picked = inventory.filter((r) => s.manual.includes(r.id))
  const manual = picked.length && (!s.count || s.count === picked.length) ? pricePlan(picked, s) : null
  const plan = s.edit ? manual : shortlist.find((p) => p.id === s.selection) || shortlist[0]
  const party = [
    numbers('Adults', 'adults', s.adults, [2, 3, 4, 5, 6]),
    choose('Children', 'kids', s.kids, [
      [0, 'None'],
      [1, '1 · age 6'],
      [2, '2 · ages 6 & 9'],
    ]),
    numbers('Nights', 'nights', s.nights, [1, 2, 3, 4, 5, 6, 7]),
    choose('Rooms', 'count', s.count, [
      [0, 'Any'],
      [1, '1'],
      [2, '2'],
      [3, '3'],
    ]),
  ]
  return `<div class="filters party">${party.join('')}</div>
 <div class="filters">${choose(
   'Rank by',
   'rank',
   s.rank,
   ranking.map(([n], i) => [i, n]),
 )}${choose('Access', 'access', s.access, [
   [0, 'No preference'],
   [1, 'Step-free rooms'],
 ])}</div>
 <div class="guideNote">${s.edit ? 'Pick up to three rooms. Prices are per night. An adult must stay in each room.' : ranking[s.rank][1]}</div>
 ${
   s.edit
     ? `<div class="manualRooms">${inventory
         .filter((r) => !s.access || r.access)
         .map(
           (r) =>
             `<button data-act="unit" data-key="${r.id}" aria-pressed="${s.manual.includes(r.id)}" ${s.manual.length >= (s.count || 3) && !s.manual.includes(r.id) ? 'disabled' : ''}><b>${r.id} · ${r.name}</b><small>Up to ${r.capacity} · ${cost(r.price)}</small></button>`,
         )
         .join('')}</div>`
     : shortlist
         .map(
           (p, i) =>
             `<button class="option match" data-act="pick" data-key="${p.id}" aria-pressed="${p === plan}"><span><b>${p.lines.map((u) => u.id).join(' + ')}</b><small>${reason(p)}</small></span><b>${cost(p.total)}</b></button>`,
         )
         .join('')
 }
 ${plan ? `<div class="selectedPlan"><div class="line">Selected · ${label(s.nights, 'night')}<b>${cost(plan.total)}</b></div>${summary(plan, s.nights)}</div>` : summary(null)}
 <div class="simFoot"><button data-act="edit">${s.edit ? 'Compare suggestions' : 'Choose rooms manually'}</button><button data-act="reset">Reset</button></div>`
}
