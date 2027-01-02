import { pricing, publishedOffers } from './pricing.js'
import { mkdirSync, cpSync, writeFileSync, readFileSync } from 'node:fs'
import * as icons from 'lucide'
import { features, solutions, demos, roles, groups } from './content.js'
import { guides } from './guides.js'
import { grid, simulation } from '../public/demos.js'
cpSync('public', 'dist', { recursive: true })
for (const [key, pkg, font] of [
  ['sans', '-variable/dm-sans', 'dm-sans-latin-wght-normal'],
  ['serif', '/instrument-serif', 'instrument-serif-latin-400-italic'],
  ['si', '-variable/noto-sans-sinhala', 'noto-sans-sinhala-sinhala-wght-normal'],
]) {
  const root = 'node_modules/@fontsource' + pkg
  cpSync(root + '/files/' + font + '.woff2', 'dist/' + key + '.woff2')
  cpSync(root + '/LICENSE', 'dist/' + key + '-license.txt')
}
cpSync('node_modules/lucide/LICENSE', 'dist/icons-license.txt')
const base = 'https://keeper.lk',
  routes = []
const icon = (name, size = 20) =>
  `<svg aria-hidden="true" width="${size}" height="${size}" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round">${icons[
    name
  ]
    .map(
      ([tag, attrs]) =>
        '<' +
        tag +
        ' ' +
        Object.entries(attrs)
          .map(([k, v]) => k + '="' + v + '"')
          .join(' ') +
        '/>',
    )
    .join('')}</svg>`
const arrow = icon('ArrowRight', 18)
const link = (url, text, cls = '') => `<a class="${cls}" href="${url}">${text}</a>`
const button = (text, url = '/pricing/', cls = '') => link(url, text + arrow, 'btn ' + cls)
const logo = link('/', '<img src="/mark.svg" width="38" height="38" alt="">KEEPER', 'brand')
const item = ([slug, name, i], parent = 'features') => link('/' + parent + '/' + slug + '/', icon(i) + name)
const menu = (label, body) =>
  `<div class="menu"><button aria-expanded="false">${label}${icon('ChevronDown', 15)}</button><div class="panel" hidden>${body}</div></div>`
const feature = (slug) => features.find((f) => f[0] === slug)
const productGroups = groups
  .map(
    ([name, slugs]) =>
      '<div><b>' + name + '</b>' + slugs.map((slug) => item(feature(slug))).join('') + '</div>',
  )
  .join('')
const solutionMenu =
  '<div class="mega teams"><div><b>By property</b>' +
  solutions.map((r) => item(r, 'solutions')).join('') +
  '</div><div><b>By role</b>' +
  roles.map((r) => item(r, 'solutions')).join('') +
  '</div></div>'
const nav = `<a class="skip" href="#main">Skip to content</a><header><div class="wrap head">${logo}<nav id="nav" aria-label="Main">${menu('Product', '<div class="mega">' + productGroups + '</div><div class="panelFoot">' + link('/features/', 'All features ' + arrow) + link('/demo/', 'Interactive demos ' + arrow) + '</div>')}${menu('Solutions', solutionMenu)}${link('/hotel-websites/', 'Hotel websites')}${link('/pricing/', 'Pricing')}${menu(
  'Resources',
  [
    ['resources', 'Resources', 'Library'],
    ['help', 'Help centre', 'BookOpen'],
    ['booking-api', 'Booking API', 'CodeXml'],
    ['about', 'About KEEPER', 'Info'],
    ['contact', 'Contact', 'Mail'],
  ]
    .map(([slug, n, i]) => link('/' + slug + '/', icon(i) + n))
    .join(''),
)}</nav>${link('/request-demo/', 'Request a demo ' + icon('ArrowUpRight', 18), 'btn topBtn')}<button id="toggle" aria-expanded="false" aria-label="Menu" aria-controls="nav">${icon('Menu', 25)}${icon('X', 25)}</button></div></header>`
const footer = `<footer><div class="wrap"><div class="footgrid"><div>${logo}<p>Hotel management software<br>for Sri Lankan hospitality.</p></div><div><b>Platform</b>${link('/features/', 'All features')}${link('/demo/', 'Interactive demo')}${link('/hotel-websites/', 'Hotel websites')}${link('/booking-api/', 'Booking API')}</div><div><b>Solutions</b>${solutions.map(([s, n]) => link('/solutions/' + s + '/', n)).join('')}</div><div><b>KEEPER</b>${link('/about/', 'About KEEPER')}${link('/resources/', 'Resources')}${link('/help/', 'Help centre')}${link('/pricing/', 'Pricing')}${link('/contact/', 'Contact')}</div></div><div class="fine">© KEEPER · Sri Lanka ${link('/privacy/', 'Privacy')}</div></div></footer>`
const cta = `<aside class="end"><div class="wrap"><h2>See KEEPER at your property.</h2>${button('Request a demo', '/request-demo/', 'gold')}</div></aside>`
function page(path, title, description, content, ending = true) {
  const url = base + path,
    home = path === '/',
    err = path === '/404.html'
  const schema = {
    '@context': 'https://schema.org',
    '@type': home ? 'SoftwareApplication' : 'WebPage',
    name: home ? 'KEEPER' : title,
    description,
    url,
    ...(home ? { applicationCategory: 'BusinessApplication', operatingSystem: 'Web' } : {}),
  }
  const html = `<!doctype html><html lang="en"><head><meta charset="utf-8"><meta http-equiv="Content-Security-Policy" content="default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self'; object-src 'none'; base-uri 'none'; connect-src 'self'; form-action 'none'"><meta name="viewport" content="width=device-width,initial-scale=1"><title>${title} | KEEPER</title><meta name="description" content="${description}"><link rel="canonical" href="${url}"><link rel="icon" href="/mark.svg"><meta property="og:title" content="${title} | KEEPER"><meta property="og:description" content="${description}"><meta property="og:url" content="${url}"><meta property="og:type" content="website"><meta property="og:image" content="${base}/img/social.jpg"><meta name="twitter:card" content="summary_large_image"><link rel="preload" as="font" type="font/woff2" href="/sans.woff2" crossorigin><link rel="stylesheet" href="/site.css"><link rel="stylesheet" href="/tour.css"><script type="application/ld+json">${JSON.stringify(schema)}</script><script type="module" src="/app.js"></script></head><body class="${home ? 'home' : ''}">${nav}<main id="main">${content}${ending ? cta : ''}</main>${footer}<dialog aria-label="Enlarged screenshot"><button aria-label="Close">${icon('X')}</button><img alt=""></dialog></body></html>`
  if (!err) {
    routes.push(url)
    mkdirSync('dist' + path, { recursive: true })
  }
  writeFileSync('dist' + path + (err ? '' : 'index.html'), html)
}
const label = (t) => '<div class="eyebrow">' + t + '</div>'
const section = (inside, cls = '') =>
  '<section class="' + cls + '"><div class="wrap pad">' + inside + '</div></section>'
const lead = (tag, title, text, extra = '') =>
  section(label(tag) + '<h1>' + title + '</h1><p>' + text + '</p>' + extra, 'lead')
const actions = (...a) => '<div class="actions">' + a.join('') + '</div>'
const galleryNames = {
  overview: 'Dashboard',
  calendar: 'Reservation calendar',
  evening: 'Dashboard in dark mode',
  builder: 'Reservation builder',
  suggestions: 'Room combinations',
  care: 'Housekeeping',
  search: 'Availability search',
  blocks: 'Group bookings',
  import: 'Import a voucher',
  voucher: 'Voucher review',
  ocean: 'Ocean theme',
  garden: 'Garden theme',
}
function picture(id, loading = 'lazy') {
  return `<picture><source media="(max-width:560px)" srcset="/previews/${id}-mobile.webp"><img width="1280" height="800" src="/previews/${id}.webp" loading="${loading}" alt="${galleryNames[id]} preview"></picture>`
}
function shot(id) {
  return `<button class="shot" data-shot="${id}">${picture(id)}<span><span class="shotLabel">${galleryNames[id]}<small>${['ocean', 'garden'].includes(id) ? 'Rendered hotel theme' : 'Orchid preview · Sample data'}</small></span>${icon('Expand', 17)}</span></button>`
}
const gallery = section(
  label('Inside KEEPER') +
    '<h2>Take a closer look.</h2><p>Explore KEEPER’s Orchid workspace and two guest website themes. These previews use sample data and selected application components.</p><div class="gallery">' +
    Object.keys(galleryNames).map(shot).join('') +
    '</div>',
  'fog',
)
function calendar() {
  return `<div class="cal" data-cal role="group" aria-label="Interactive room calendar illustration, sample data"><div class="rail"><img src="/mark.svg" alt="" width="31" height="31">${[
    ['LayoutDashboard', 'Overview', '/features/'],
    ['CalendarDays', 'Calendar', '/features/reservations/'],
    ['BedDouble', 'Rooms', '/features/room-inventory/'],
    ['ReceiptText', 'Billing', '/features/billing/'],
    ['ChartNoAxesCombined', 'Reports', '/features/reports/'],
    ['Settings', 'Staff settings', '/features/staff-management/'],
  ]
    .map(([i, t, url]) => link(url, icon(i, 21) + '<span class="sr">' + t + '</span>'))
    .join(
      '',
    )}</div><div class="board"><div class="calTop"><strong>Room calendar</strong><small class="sample">Demo</small><div class="date"><button data-week="-1" aria-label="Previous week">${icon('ChevronLeft', 17)}</button><b>February 2027</b><button data-week="1" aria-label="Next week">${icon('ChevronRight', 17)}</button></div><button class="today" data-week="0">Today</button><button class="book" data-new>${icon('Plus', 17)} New booking</button></div><div class="tableWrap" tabindex="0" role="region" aria-label="Illustrative booking calendar"><div class="table" aria-live="polite">${grid()}</div></div><div class="newDemo" hidden>${headingDemo('rooms')}</div></div></div>`
}
function headingDemo(id) {
  return `<div class="demo" data-demo="${id}"><div class="demoTitle">${icon(features.find((f) => f[3] === id)?.[2] || 'Globe')} ${demos[id][0]}</div><div class="sim" aria-live="polite">${simulation(id)}</div><small>Interactive illustration · Sample data</small></div>`
}
const featureFor = (id) => features.find((f) => f[3] === id)
const primaryUrl = (id) =>
  id === 'direct'
    ? '/booking-api/'
    : id === 'web'
      ? '/hotel-websites/'
      : '/features/' + featureFor(id)[0] + '/'
function walkthrough(ids, allDemos = false) {
  const compact = ids.length > 8
  const selector = compact
    ? `<label class="tourSelect">Choose a workflow<select data-tour>${ids.map((id) => `<option value="${id}">${demos[id][0]}</option>`).join('')}</select></label>`
    : ''
  const controls = ids
    .map(
      (id, i) =>
        `<button data-pick="${id}" aria-pressed="${!i}">${icon(featureFor(id)?.[2] || 'Globe')}${demos[id][0]}${arrow}</button>`,
    )
    .join('')
  return `<div class="lab ${compact ? 'many' : ''}"><div>${selector}<div class="choose">${controls}</div>${allDemos ? button('Try all demos', '/demo/', 'light') : ''}</div><div>${ids.map((id, i) => `<div data-example="${id}" ${i ? 'hidden' : ''}>${headingDemo(id)}<p>${demos[id][1]}</p>${link(primaryUrl(id), 'Explore feature ' + arrow, 'more')}</div>`).join('')}</div></div>`
}
const teamImage =
  '<img class="scene" loading="lazy" src="/img/team-1200.webp" srcset="/img/team-640.webp 640w, /img/team-1200.webp 1200w" sizes="(max-width:700px) 350px, 600px" width="1200" height="800" alt="Two hotel team members reviewing a stay at reception">'
const careImage = teamImage
  .replaceAll('team-', 'care-')
  .replace(
    'Two hotel team members reviewing a stay at reception',
    'A housekeeper preparing fresh towels for the next arrival',
  )
const team = section(
  `<div class="pair"><div>${label('By role')}<h2>Who’s on shift?</h2><p>Follow one team’s work, from a morning room check to the end-of-day review.</p><div class="roleList">${roles.map((r) => link('/solutions/' + r[0] + '/', icon(r[2]) + r[1] + arrow)).join('')}</div></div>${teamImage}</div>`,
  'team',
)
const solutionList = section(
  `<div class="pair"><img class="scene" loading="lazy" src="/img/room.webp" srcset="/img/room-small.webp 640w, /img/room.webp 1200w" sizes="(max-width:700px) 350px, 600px" width="1200" height="800" alt="A coastal villa bedroom overlooking the ocean"><div>${label('Solutions')}<h2>Built around the way<br>you sell your rooms.</h2><div class="list">${solutions.map((s) => item(s, 'solutions')).join('')}</div></div></div>`,
)
const faq = section(
  '<div class="pair faq"><div>' +
    label('FAQs') +
    '<h2>Common questions</h2>' +
    link('/help/', 'Visit the help centre ' + arrow, 'more') +
    '</div><div>' +
    [
      [
        'Can I keep my existing website?',
        'Yes. Your developer can assess the Booking API against your current site and arrange a property-specific integration.',
      ],
      [
        'Does a direct request guarantee a booking?',
        'Staff approval is the default. A quote alone does not reserve a room. Guest communications depend on the property setup.',
      ],
      [
        'Can I sell beds as well as rooms?',
        'Yes, with linked inventory configured. A bed booking prevents sale of the entire room for overlapping dates.',
      ],
      [
        'Can staff work in Sinhala?',
        'Supported staff screens and hotel content include Sinhala. Some parts, including the guest booking flow, remain in English.',
      ],
      [
        'Does KEEPER update online travel agencies?',
        'Staff can track manual updates. They still need to change availability on external channels.',
      ],
      [
        'How much does KEEPER cost?',
        'Pricing depends on your property and selected services. Use the quotation planner to prepare your requirements.',
      ],
    ]
      .map(([q, a]) => '<details><summary>' + q + icon('Plus') + '</summary><p>' + a + '</p></details>')
      .join('') +
    '</div></div>',
)
const productPreview = `<div class="productPreview">
  <div class="previewSurface">
    <button class="previewZoom" data-view="overview" aria-label="Enlarge Orchid dashboard preview">${picture('overview', 'eager')}</button>
    <button class="previewZoom" data-view="evening" aria-label="Enlarge dark Orchid dashboard preview" hidden>${picture('evening')}</button>
    <div data-view="try" hidden>${calendar()}</div>
  </div>
  <div class="previewBar">
    <span aria-live="polite">Orchid preview · Sample data</span>
    <div role="group" aria-label="Product preview">
      <button data-show="overview" aria-pressed="true">${icon('Sun', 16)}Light</button>
      <button data-show="evening" aria-pressed="false">${icon('Moon', 16)}Dark</button>
      <button data-show="try" aria-pressed="false">${icon('CalendarDays', 16)}Try calendar</button>
    </div>
  </div>
</div>`
const hero = `<div class="stage"><div class="heroPhoto"><picture><source media="(max-width:700px)" srcset="/img/coast-portrait.webp"><img width="1920" height="819" src="/img/coast-1920.webp" srcset="/img/coast-960.webp 960w, /img/coast-1920.webp 1920w" sizes="(max-width:1100px) 1200px, 100vw" alt="" fetchpriority="high"></picture></div><div class="wrap"><div class="intro">${label('Built for Sri Lankan hospitality')}<h1>Hotel management,<br><em>made simple.</em></h1><p>Run reservations, housekeeping, billing and finances from one connected platform.</p>${actions(button('Request a demo', '/request-demo/', 'gold'), link('#experience', icon('CirclePlay', 21) + 'Explore product', 'btn outline'))}</div><div class="heroSlide"><span>01</span><i></i>02<button aria-label="Previous photo">${icon('ChevronLeft')}</button><button aria-label="Next photo">${icon('ChevronRight')}</button></div>${productPreview}</div></div>`
const introDemo = section(
  '<div id="experience">' +
    label('Interactive walkthrough') +
    '<h2>What’s happening at your hotel?</h2>' +
    walkthrough(['rooms', 'care', 'split', 'voucher', 'villa', 'payer', 'finance'], true) +
    '</div>',
)
const webIntro = section(
  `<div id="websites" class="pair"><div>${label('Direct bookings')}<h2>Your hotel, your website.</h2><p>Start with a KEEPER hotel website or connect your existing one. Give guests a way to check dates and send a request straight to your team.</p>${actions(button('Compare options', '/hotel-websites/'), link('/booking-api/', 'Booking API ' + arrow, 'more'))}</div>${shot('ocean')}</div>`,
  'mint',
)
const featureList = (list = features) =>
  '<div class="featureList">' +
  list
    .map(([slug, name, i, , description]) =>
      link(
        '/features/' + slug + '/',
        icon(i, 26) + '<div><h3>' + name + '</h3><p>' + description + '</p></div>' + arrow,
      ),
    )
    .join('') +
  '</div>'
const priceIntro = section(
  '<div id="pricing" class="pair"><div>' +
    label('Pricing') +
    '<h2>A quote for your property.</h2></div><div><p>Choose your room count, the tools your team needs and how you want to take direct bookings.</p>' +
    button('Plan my quotation') +
    '</div></div>',
  'mint',
)
page(
  '/',
  'Hotel Management Software Sri Lanka',
  'Manage hotel reservations, rooms, housekeeping, billing and expenses with KEEPER. Try interactive demos and compare direct booking options for Sri Lanka.',
  hero +
    introDemo +
    team +
    webIntro +
    solutionList +
    section(
      label('One connected platform') +
        '<h2>From reception to reporting.</h2>' +
        featureList(['reservations', 'housekeeping', 'billing', 'hotel-analytics'].map(feature)) +
        button('Explore all features', '/features/'),
    ) +
    gallery +
    priceIntro +
    faq,
)
page(
  '/features/',
  'Hotel PMS features in Sri Lanka',
  'Explore KEEPER hotel operations, from reservation management and room inventory to hotel billing software, stock, staff access and analytics.',
  lead(
    'Product',
    'Explore KEEPER',
    'Follow a reservation from the first enquiry to the final invoice, then see what it means for your business.',
    button('Try the demos', '/demo/'),
  ) +
    groups
      .map(([name, slugs]) => section('<h2>' + name + '</h2>' + featureList(slugs.map(feature))))
      .join('') +
    team +
    webIntro +
    gallery,
)
for (const [slug, title, i, d, desc, steps, screen] of features) {
  page(
    '/features/' + slug + '/',
    title + ' for hotels',
    desc,
    section(
      `<div class="pair product"><div>${link('/features/', 'All features ' + icon('ChevronRight', 16), 'more')}<h1>${title}</h1><p>${desc}</p>${button('Request a demo', '/request-demo/?feature=' + slug)}</div>${d === 'calendar' ? shot(screen) : headingDemo(d)}</div>`,
      'fog',
    ) +
      (d === 'calendar' ? section(calendar()) : '') +
      section(
        '<div class="pair process"><div>' +
          label('How it works') +
          '<h2>' +
          demos[d][0] +
          '</h2>' +
          (screen && d !== 'calendar' ? shot(screen) : '<p>' + demos[d][1] + '</p>') +
          '</div><ol>' +
          steps.map((s) => '<li>' + s + '</li>').join('') +
          '</ol></div>',
      ) +
      section(
        '<h2>Related features</h2>' +
          featureList(
            [1, 2].map((n) => {
              const group = groups.find(([, ids]) => ids.includes(slug))[1]
              return feature(group[(group.indexOf(slug) + n) % group.length])
            }),
          ),
        'mint',
      ),
  )
}
for (const [slug, name, i, desc, ids] of solutions) {
  const list = ids.map((id) => features.find((f) => f[0] === id))
  page(
    '/solutions/' + slug + '/',
    name + ' · Property management software',
    desc,
    lead(
      'Solutions for ' + name.toLowerCase(),
      'KEEPER for ' + name.toLowerCase(),
      desc,
      button('Plan my quotation', '/pricing/?type=' + slug),
    ) +
      section(featureList(list)) +
      section(walkthrough(list.map((f) => f[3]).filter((d) => d !== 'calendar')), 'fog') +
      webIntro,
  )
}
for (const [slug, name, i, title, desc, ids] of roles) {
  const list = ids.map(feature)
  const query = ids.map((id) => 'feature=' + id).join('&')
  page(
    '/solutions/' + slug + '/',
    'KEEPER for ' + name.toLowerCase(),
    desc,
    section(
      `<div class="pair product"><div>${label('For ' + name.toLowerCase())}<h1>${title}</h1><p>${desc}</p>${actions(link('#shift', icon('CirclePlay') + 'Try a shift', 'btn'), link('/request-demo/?' + query, 'Request a demo ' + arrow, 'more'))}</div>${slug === 'housekeeping' ? careImage : teamImage}</div>`,
      'fog',
    ) +
      section(
        '<div id="shift">' +
          label('Team walkthrough') +
          '<h2>Explore a day at the hotel.</h2>' +
          walkthrough(list.map((f) => f[3])) +
          '<p class="hint">This tour includes handoffs to other team members. Staff access depends on the permissions set by the property.</p></div>',
      ) +
      section('<h2>Tools for ' + name.toLowerCase() + '</h2>' + featureList(list), 'mint'),
  )
}
page(
  '/demo/',
  'Interactive product demos',
  'Try KEEPER hotel management workflows with synthetic data, including split stays, vouchers, pricing, room suggestions and financial performance.',
  lead(
    'Product tour',
    'Try a shift at the hotel.',
    'Explore sample decisions without an account. These illustrations run in your browser and never create real bookings or payments.',
  ) +
    section(walkthrough(Object.keys(demos).slice(1))) +
    section(calendar(), 'mint') +
    gallery,
)
const comparison =
  section(`<div id="compare">${label('Two ways to take direct requests')}<h2>Start with the site you have.</h2>
<table><caption>Compare the website options</caption><thead><tr><th scope="col">Service</th><th scope="col">Website + API</th><th scope="col">API only</th></tr></thead><tbody>${[
    ['Website', 'KEEPER sets up a responsive hotel site', 'Keep your site and design'],
    ['Content', 'Your brand, photos, room types and contact details', 'Your existing content tools'],
    ['Domain', 'Custom domain setup and checks', 'Retain your domain and plan the integration'],
    ['Development', 'Configured website and booking flow', 'Your developer connects the API'],
    [
      'Availability',
      'Date search and live quotations when enabled',
      'Your site requests availability and quotes',
    ],
    ['Review', 'Hotel team reviews requests', 'Same KEEPER inbox'],
    ['Guest updates', 'Email where configured', 'Status lookup and configured messages'],
  ]
    .map(([k, v, w]) => '<tr><th scope="row">' + k + '</th><td>' + v + '</td><td>' + w + '</td></tr>')
    .join('')}</tbody></table>
${actions(button('I need a hotel website', '/pricing/?option=website'), button('Connect my existing website', '/pricing/?option=api', 'light'))}</div>`)
const lifecycle = section(
  '<div class="pair"><div>' +
    label('Request to confirmation') +
    '<h2>Keep staff in the decision.</h2><p>Staff approval is the default. A guest can review a revised offer and accept new terms. Only a supported, configured policy can change how approval works.</p><p>Guest verification and email updates require setup. This flow does not collect online card payments.</p></div>' +
    headingDemo('direct') +
    '</div>',
  'mint',
)
page(
  '/hotel-websites/',
  'Hotel website development in Sri Lanka',
  'Choose a KEEPER hotel website with direct booking requests or integrate the booking API with your existing site.',
  lead(
    'Hotel websites',
    'Turn website visits into direct enquiries.',
    'Give guests a place to see your rooms, check dates and request a stay. Set up a new site with us or keep your current design.',
    actions(
      button('I need a hotel website', '/pricing/?option=website'),
      link('/booking-api/', 'Explore the API ' + arrow, 'more'),
    ),
  ) +
    section(
      '<h2>Two themes, your own hotel.</h2><p>Rendered KEEPER themes with fictional properties. Use your own cover photograph, room descriptions and amenities.</p><div class="pair">' +
        shot('ocean') +
        shot('garden') +
        '</div>',
    ) +
    section(
      '<div class="pair"><div>' +
        label('Publishing controls') +
        '<h2>Review before going live.</h2><p>Set contact information, location, directions and arrival notes. Preview a draft, publish approved content, withdraw it or restore a previous version for review.</p><p>Hotel content supports English and Sinhala with English fallback. Booking and policy text remains in English. Domain verification and booking setup are separate launch steps.</p></div>' +
        headingDemo('web') +
        '</div>',
      'fog',
    ) +
    comparison +
    lifecycle,
)
page(
  '/booking-api/',
  'Hotel booking API for existing websites',
  'Connect your own hotel website to KEEPER availability, server quotations, holds and property-specific booking requests.',
  lead(
    'Booking API',
    'Keep your hotel website.',
    'Your developer connects your existing website and domain to KEEPER. We review the property setup and integration requirements with your team.',
    button('Discuss API integration', '/pricing/?option=api'),
  ) +
    section(
      '<div class="flow">' +
        ['Your website', 'KEEPER Booking API', 'Reservations', 'Staff review', 'Guest confirmation']
          .map((x) => '<b>' + x + '</b>')
          .join(arrow) +
        '</div><div class="pair process"><div><h2>What the API supports</h2><p>Integration requires developer work, a verified property connection and testing before launch. Compatibility depends on your website platform.</p></div><ol><li>Search availability and request a server-calculated quote for the dates and party.</li><li>Create a temporary hold, verify the guest where required and submit a booking request.</li><li>Look up request status, present revised offers for acceptance and retrieve a confirmed reservation through a protected guest session.</li></ol></div>',
    ) +
    lifecycle +
    comparison,
)
const choices = (name, options) =>
  '<label>' +
  name +
  '<select name="' +
  name +
  '" required><option value="">Select one</option>' +
  options.map(([key, text]) => '<option value="' + key + '">' + text + '</option>').join('') +
  '</select></label>'
const input = (name, attr = '') => '<label>' + name + '<input name="' + name + '" ' + attr + '></label>'
const planner =
  section(`<div class="planner"><div><h2>Tell us about your property.</h2><p>Prepare a personalised enquiry for your team. You can copy or download it for review.</p><div class="notice">${icon('LockKeyhole')}<span>This planner creates a draft on your device. Sending is currently disabled.</span></div></div>
<noscript>Enable JavaScript to prepare a local draft.</noscript><form id="plan" autocomplete="off"><fieldset><legend>01 &nbsp; Property details</legend><div class="fields">${input('Property name', 'required maxlength="100"')}${choices('Property type', [...solutions.map(([s, n]) => [s, n]), ['other', 'Other']])}${input('Rooms', 'type="number" min="1" max="100000" required')}${input('Beds', 'type="number" min="1" max="1000000"')} </div><small>Include beds for hostels and surf camps. Optional for other properties.</small></fieldset>
<fieldset><legend>02 &nbsp; Required features</legend><div class="fields checks">${features.map(([slug, title]) => '<label><input type="checkbox" data-slug="' + slug + '" name="Features" value="' + title + '">' + title + '</label>').join('')}</div></fieldset>
<fieldset><legend>03 &nbsp; Website & demonstration</legend>${choices('Existing website', [
    ['yes', 'Yes'],
    ['no', 'No'],
    ['building', 'In development'],
  ])}${choices('Website option', pricing.options)}${choices('Preferred demo', [
    ['online', 'Online walkthrough'],
    ['call', 'Phone discussion'],
    ['visit', 'Discuss an on-site visit'],
  ])}</fieldset>
<fieldset><legend>04 &nbsp; Contact details</legend><div class="fields">${input('Contact person', 'required maxlength="100" autocomplete="name"')}${input('Contact email', 'type="email" maxlength="254" required autocomplete="email"')}${input('Contact number', 'type="tel" minlength="7" maxlength="25" required autocomplete="tel"')}</div><label>Additional requirements (optional)<textarea name="Notes" rows="4" maxlength="1400" placeholder="Tell us what you’d like to see. Please leave out guest details."></textarea></label></fieldset>
<div hidden><label>Leave blank<input tabindex="-1" name="Company URL" autocomplete="off"></label></div><button class="btn" type="submit" disabled>Prepare enquiry ${arrow}</button><p role="alert" id="warning"></p>
<div hidden id="draft" tabindex="-1"><h3>Enquiry prepared</h3><p>Saved in this tab only. Nothing has been sent.</p><pre></pre>${actions('<button type="button" class="btn" id="copy">Copy enquiry</button>', '<button type="button" class="btn light" id="download">Download text</button>', '<button type="button" class="btn light" id="emailDraft">Save email draft</button>')}<small>The email file has no recipient. Open it in a compatible mail app for review.</small><p role="status"></p></div></form></div>`)
for (const [slug, tag, title, desc] of [
  [
    'pricing',
    'Quotation planner',
    'Pricing for your property.',
    'Plan a quotation around your room count, team and website needs. KEEPER pricing is discussed individually.',
  ],
  [
    'request-demo',
    'Request a demo',
    'What would you like to see?',
    'Select the workflows that matter most to your hotel and prepare your demo request.',
  ],
  [
    'contact',
    'Contact KEEPER',
    'Let’s talk about your hotel.',
    'Prepare your questions about KEEPER, an existing website or a new property setup.',
  ],
])
  page(
    '/' + slug + '/',
    tag + ' · Hotel management software',
    desc,
    lead('KEEPER / ' + tag, title, desc) +
      (slug === 'pricing' && pricing.offers.length ? section(publishedOffers()) : '') +
      planner,
    false,
  )
page(
  '/help/',
  'Help centre · English and Sinhala',
  'Search English and Sinhala guides for KEEPER reception, billing, website integration, housekeeping and reports.',
  lead(
    'Help centre',
    'How can we help?',
    'Step-by-step guides for your team. Available tools depend on your property configuration and staff permissions.',
  ) +
    section(
      `<div class="guides"><div class="switch"><button data-lang="en" aria-pressed="true">English</button><button lang="si" data-lang="si" aria-pressed="false">සිංහල</button></div><p hidden id="translation">Sinhala drafts require human review. <span lang="si">සිංහල පරිවර්තන සමාලෝචනය කළ යුතුය.</span></p><label>Filter by topic<select id="topic"><option value="">All topics</option>${[...new Set(guides.map((g) => g[0]))].map((n) => '<option>' + n + '</option>').join('')}</select></label><label>Search guides / <span lang="si">මාර්ගෝපදේශ සොයන්න</span><input type="search" id="search" placeholder="Try billing, rooms or website"></label><p id="count" role="status">${guides.length} guides</p>${guides
        .map(
          ([group, en, body, si, translation, img]) =>
            '<details data-topic="' +
            group +
            '"><summary><div><small>' +
            group +
            '</small><span lang="en">' +
            en +
            '</span><span lang="si" hidden>' +
            si +
            '</span></div>' +
            icon('Plus') +
            '</summary>' +
            [
              ['en', body],
              ['si', translation],
            ]
              .map(
                ([lang, t]) =>
                  '<ol lang="' +
                  lang +
                  '" ' +
                  (lang === 'si' ? 'hidden' : '') +
                  '>' +
                  t
                    .split('. ')
                    .map((step) => '<li>' + step.replace(/\.$/, '') + '.</li>')
                    .join('') +
                  '</ol>',
              )
              .join('') +
            (img ? shot(img) : '') +
            '</details>',
        )
        .join('')}</div>`,
    ) +
    faq,
)
page(
  '/resources/',
  'Hotel management resources',
  'Start using KEEPER with guided product demonstrations, bilingual articles and booking integration resources.',
  lead(
    'Resources',
    'Learn at your own pace.',
    'Walk through sample stays or find a guide for your next shift.',
  ) +
    section(
      '<div class="list">' +
        [
          ['help', 'Help centre', 'BookOpen'],
          ['demo', 'Interactive walkthroughs', 'CirclePlay'],
          ['booking-api', 'Booking API', 'CodeXml'],
          ['features', 'Feature directory', 'LayoutGrid'],
        ]
          .map(([s, t, i]) => link('/' + s + '/', icon(i) + t))
          .join('') +
        '</div>',
    ) +
    gallery +
    faq,
)
page(
  '/about/',
  'About KEEPER',
  'Learn about KEEPER hotel management software for Sri Lankan accommodation businesses and how staff access is managed.',
  lead(
    'About KEEPER',
    'One platform for the hotel team.',
    'KEEPER brings reservations, room readiness, guest billing, supplier costs and management reporting together for Sri Lankan accommodation businesses.',
  ) +
    solutionList +
    section(
      '<div class="pair"><div>' +
        label('Staff access & security') +
        '<h2>Give each role the right view.</h2><p>Control access by property and staff permissions. Use multi-factor authentication where configured, separate spending from approval and review activity history.</p>' +
        link('/features/staff-management/', 'Explore permissions ' + arrow, 'more') +
        '</div>' +
        headingDemo('access') +
        '</div>',
      'mint',
    ),
)
page(
  '/privacy/',
  'Privacy',
  'How this KEEPER marketing site handles demo data and enquiry drafts.',
  lead(
    'Privacy',
    'Your enquiry stays with you.',
    'The planner and examples run locally in your browser. No enquiry details are sent to a hotel or sales system. Closing or refreshing clears the draft. Your clipboard and downloaded files remain under your control.',
  ) +
    section(
      '<h2>Browsing this site</h2><p>We serve fonts and images with the site and use no marketing trackers. The host may process technical request logs. Please do not enter guest data or payment details. This page covers only the marketing site.</p>',
    ),
  false,
)
page(
  '/404.html',
  'Page unavailable',
  'Return to KEEPER hotel management software.',
  lead(
    '404',
    'Page unavailable',
    'Try the product directory or return to the homepage.',
    button('Return home', '/'),
  ),
  false,
)
writeFileSync(
  'dist/sitemap.xml',
  '<?xml version="1.0" encoding="UTF-8"?><urlset xmlns="http://www.sitemaps.org/schemas/sitemap/0.9">' +
    routes.map((u) => '<url><loc>' + u + '</loc></url>').join('') +
    '</urlset>',
)
writeFileSync('dist/robots.txt', 'User-agent: *\nAllow: /\nSitemap: ' + base + '/sitemap.xml\n')
console.log(routes.length + ' routes generated')
