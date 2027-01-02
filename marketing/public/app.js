import { grid, simulation } from './demos.js'
const one = (s, el = document) => el.querySelector(s),
  all = (s, el = document) => [...el.querySelectorAll(s)]
const header = one('header'),
  toggle = one('#toggle')
const sticky = () => header.classList.toggle('solid', scrollY > 20 || header.classList.contains('open'))
addEventListener('scroll', sticky, { passive: true })
sticky()
function close() {
  all('.menu>button').forEach((b) => {
    b.setAttribute('aria-expanded', false)
    b.nextElementSibling.hidden = true
  })
}
function mobile(open) {
  header.classList.toggle('open', open)
  toggle.setAttribute('aria-expanded', open)
  close()
  sticky()
}
toggle.onclick = () => mobile(!header.classList.contains('open'))
all('.menu>button').forEach(
  (b) =>
    (b.onclick = () => {
      const show = b.nextElementSibling.hidden
      close()
      b.nextElementSibling.hidden = !show
      b.setAttribute('aria-expanded', show)
    }),
)
document.addEventListener('keydown', (e) => {
  if (e.key === 'Escape') {
    const b = one('.menu>button[aria-expanded=true]')
    if (b) {
      b.focus()
      close()
    } else if (header.classList.contains('open')) {
      mobile(false)
      toggle.focus()
    }
  }
})
for (const type of ['click', 'focusin'])
  document.addEventListener(type, (e) => {
    if (!e.target.closest('.menu')) close()
    if (!header.contains(e.target)) mobile(false)
  })
all('.heroSlide button').forEach(
  (b) =>
    (b.onclick = () => {
      const second = one('.heroSlide').classList.toggle('second')
      const photo = one('.heroPhoto img')
      photo.srcset = second ? '/img/room.webp' : '/img/coast-960.webp 960w, /img/coast-1920.webp 1920w'
      one('.heroSlide span').textContent = second ? '02' : '01'
    }),
)
all('.cal').forEach((cal) => {
  let week = 0
  const table = one('.table', cal)
  cal.onclick = (e) => {
    const b = e.target.closest('button')
    if (!b) return
    if (b.hasAttribute('data-new')) {
      const panel = one('.newDemo', cal)
      panel.hidden = !panel.hidden
      one('.tableWrap', cal).hidden = !panel.hidden
      b.textContent = panel.hidden ? '+ New booking' : 'Close example'
      all('.date,.today', cal).forEach((el) => (el.hidden = !panel.hidden))
    }
    if (b.hasAttribute('data-week')) {
      week = +b.dataset.week === 0 ? 0 : week + Number(b.dataset.week)
      const date = new Date(Date.UTC(2027, 1, 1 + week * 7))
      one('.date b', cal).textContent = date.toLocaleDateString('en-GB', {
        month: 'long',
        year: 'numeric',
        timeZone: 'UTC',
      })
      table.innerHTML = grid(week)
      one('.tableWrap', cal).scrollLeft = 0
    }
    if (b.hasAttribute('data-stay')) {
      const i = +b.dataset.stay
      table.innerHTML = grid(week, i)
      if (i >= 0) {
        one('.tableWrap', cal).scrollLeft = 0
        table.dataset.active = i
        one('.key button', table).focus()
      } else all('[data-stay]', table)[+table.dataset.active].focus()
    }
  }
})
all('[data-demo]').forEach((el) => {
  const sim = one('.sim', el)
  sim.onclick = (e) => {
    const b = e.target.closest('[data-value]')
    if (!b) return
    sim.innerHTML = simulation(el.dataset.demo, +b.dataset.value)
    const next = one('.advance', sim) || one('[data-value="' + b.dataset.value + '"]', sim)
    next?.focus({ preventScroll: true })
  }
})
all('.lab').forEach((lab) =>
  all('[data-pick]', lab).forEach(
    (b) =>
      (b.onclick = () => {
        all('[data-pick]', lab).forEach((x) => x.setAttribute('aria-pressed', x === b))
        all('[data-example]', lab).forEach((x) => (x.hidden = x.dataset.example !== b.dataset.pick))
        if (innerWidth < 961) one('[data-example]:not([hidden])', lab).scrollIntoView({ block: 'start' })
      }),
  ),
)
const dialog = one('dialog')
one('button', dialog).onclick = () => dialog.close()
dialog.onclick = (e) => {
  if (e.target === dialog) dialog.close()
}
all('.shot').forEach(
  (b) =>
    (b.onclick = () => {
      const img = one('img', dialog)
      img.src = one('img', b).currentSrc
      img.alt = one('img', b).alt
      dialog.showModal()
    }),
)
if (!matchMedia('(prefers-reduced-motion: reduce)').matches) {
  const observer = new IntersectionObserver((entries) =>
    entries.forEach(({ target, isIntersecting }) => {
      if (isIntersecting) {
        target.animate(
          [
            { transform: 'translateY(14px)', opacity: 0.55 },
            { transform: 'translateY(0)', opacity: 1 },
          ],
          { duration: 420, easing: 'ease-out' },
        )
        observer.unobserve(target)
      }
    }),
  )
  all('main section:not(:first-child) h2,.scene').forEach((el) => observer.observe(el))
}
const guides = one('.guides')
if (guides) {
  const search = one('#search')
  search.oninput = () => {
    let count = 0
    all('details', guides).forEach((d) => {
      d.hidden = !d.textContent.toLowerCase().includes(search.value.toLowerCase().trim())
      if (!d.hidden) count++
    })
    one('#count').textContent = count
      ? count + ' ' + (count === 1 ? 'guide' : 'guides')
      : 'No guides found. Try another term.'
  }
  all('[data-lang]').forEach(
    (b) =>
      (b.onclick = () => {
        all('details [lang]', guides).forEach((x) => (x.hidden = x.lang !== b.dataset.lang))
        all('[data-lang]').forEach((x) => x.setAttribute('aria-pressed', x === b))
        one('#translation').hidden = b.dataset.lang === 'en'
      }),
  )
}
const plan = one('#plan')
if (plan) {
  one('button[type=submit]', plan).disabled = false
  const field = (name) => plan.elements.namedItem(name)
  const params = new URLSearchParams(location.search)
  const draft = one('#draft')
  const pre = one('pre', draft)
  const warning = one('#warning')
  for (const [key, name] of [
    ['option', 'Website option'],
    ['type', 'Property type'],
  ]) {
    const value = params.get(key)
    if (value && [...field(name).options].some((x) => x.value === value)) field(name).value = value
  }
  if (field('Website option').value === 'api') field('Existing website').value = 'yes'
  function validate() {
    field('Beds').required = ['hostels', 'surf-camps'].includes(field('Property type').value)
    for (const name of ['Property name', 'Contact person'])
      field(name).setCustomValidity(field(name).value.trim() ? '' : 'Please enter a name.')
    const tel = field('Contact number')
    tel.setCustomValidity(
      /^[+]?[(\d][\d ().-]*$/.test(tel.value.trim()) && /^\d{7,15}$/.test(tel.value.replace(/\D/g, ''))
        ? ''
        : 'Enter a phone number with 7 to 15 digits.',
    )
    const web = field('Website option')
    web.setCustomValidity(
      web.value === 'api' && field('Existing website').value === 'no'
        ? 'Choose a complete website or update your existing website selection.'
        : '',
    )
    field('Features')[0].setCustomValidity(
      one('[name=Features]:checked') ? '' : 'Select at least one feature.',
    )
  }
  plan.oninput = () => {
    draft.hidden = true
    warning.textContent = ''
    validate()
  }
  plan.onchange = validate
  validate()
  let last = 0
  plan.onsubmit = (e) => {
    e.preventDefault()
    validate()
    if (!plan.reportValidity() || field('Company URL').value) return
    if (Date.now() - last < 1200) {
      warning.textContent = 'Please wait a moment before preparing another draft.'
      return
    }
    last = Date.now()
    const data = new FormData(plan)
    const lines = [
      location.pathname.includes('request-demo') ? 'KEEPER demo request' : 'KEEPER quotation enquiry',
    ]
    for (const name of new Set(data.keys())) {
      if (name === 'Company URL') continue
      const value = field(name).selectedOptions?.[0]?.textContent || data.getAll(name).join(', ').trim()
      if (value) lines.push(name + ' — ' + value)
    }
    pre.textContent = lines.join('\n')
    warning.textContent = ''
    draft.hidden = false
    draft.focus()
    draft.scrollIntoView({ block: 'start' })
  }
  one('#copy').onclick = async () => {
    try {
      await navigator.clipboard.writeText(pre.textContent)
      one('[role=status]', draft).textContent = 'Copied.'
    } catch {
      const selection = getSelection()
      selection.selectAllChildren(pre)
      one('[role=status]', draft).textContent = 'Text selected. Use your device’s Copy command.'
    }
  }
  one('#download').onclick = () => {
    const url = URL.createObjectURL(new Blob([pre.textContent], { type: 'text/plain' }))
    const a = document.createElement('a')
    a.href = url
    a.download = 'KEEPER-enquiry.txt'
    a.click()
    setTimeout(() => URL.revokeObjectURL(url), 1000)
  }
}
