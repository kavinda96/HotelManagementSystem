// Existing server pagers own their record windows. Local paging never removes
// inputs from the form or changes a filter's hidden state.
(() => {
    const root = document.getElementById('keeper-main');
    if (!root) return;
    const labels = JSON.parse(document.getElementById('keeper-si')?.textContent || '{}');
    const ui = key => labels[key] || key;
    const lists = ['[data-page-row]', '.tent-list > article', '.care-grid > .care-unit',
        '.av-grid > article', '.guest-visit', 'article[id^="hold-"]', '[data-page-secondary]',
        '.cost-grid:not(.metrics) > article', 'details[data-person]'];
    const groups = new Map();
    const hidden = 'kp-offpage';
    function button(label, glyph, move) {
        const b = document.createElement('button');
        b.type = 'button';
        b.textContent = glyph;
        b.title = ui(label);
        b.setAttribute('aria-label', ui(label));
        b.onclick = move;
        return b;
    }
    function create(host, selector) {
        const table = !selector;
        const scope = root.dataset.preferences;
        const key = ['keeper.page',scope,location.pathname,selector || 'table',
            Array.from(root.querySelectorAll(table ? 'table' : selector)).indexOf(table ? host : host.querySelector(selector))].join(':');
        const remember = () => {
            if (!scope) return;
            try { localStorage.setItem(key, JSON.stringify([size.value,host.classList.contains('kp-compact')])); }
            catch { /* private browsing */ }
        };
        const nav = document.createElement('nav');
        nav.className = 'kp-pages';
        nav.setAttribute('aria-label', ui('Pagination') + ' · ' +
            (host.getAttribute('aria-label') || host.closest('section')?.querySelector('h2,h3')?.textContent || ui('Rows')));
        const size = document.createElement('select');
        size.setAttribute('aria-label', ui('Rows per page'));
        for (const n of [5,10,25,50,100]) size.add(new Option(n,n));
        size.value = '10';
        try {
            const [saved,compact] = JSON.parse(scope && localStorage.getItem(key) || '[]');
            if (['5','10','25','50','100'].includes(saved)) size.value = saved;
            if (table && compact === true) host.classList.add('kp-compact');
        } catch { /* invalid or unavailable preferences */ }
        const label = document.createElement('label');
        label.append(ui('Rows'),size);
        const status = document.createElement('span');
        status.setAttribute('aria-live','polite');
        const page = document.createElement('b');
        let index = 0, rows = [], count = 1;
        function go(to) {
            const before = index;
            index = Math.min(count-1,Math.max(0,to));
            const start = index * Number(size.value), end = Math.min(rows.length,start + Number(size.value));
            rows.forEach((r,i) => {
                const skip = i < start || i >= end;
                r.classList.toggle(hidden,skip);
                if (r.nextElementSibling?.hasAttribute('data-line-detail')) r.nextElementSibling.classList.toggle(hidden,skip);
            });
            if (table) for (const body of host.tBodies) {
                if (body.hasAttribute('data-type')) body.classList.toggle(hidden,
                    !body.querySelector('tr[data-unit]:not([hidden]):not(.kp-offpage)'));
            }
            first.disabled = prev.disabled = !index;
            next.disabled = last.disabled = index === count-1;
            page.textContent = (index+1)+' / '+count;
            status.textContent = rows.length ? (start+1)+'–'+end+' / '+rows.length : '0';
            if (before !== index && anchor.matches('.table-responsive,.cal-scroll,.kg-scroll,.grid-scroll')) anchor.scrollTop = 0;
        }
        const first = button('First','«',()=>go(0)), prev = button('Previous','‹',()=>go(index-1));
        const next = button('Next','›',()=>go(index+1)), last = button('Last','»',()=>go(count-1));
        size.onchange = () => { remember(); update(true); };
        nav.append(label,status);
        if (table && !host.closest('.cal-scroll')) {
            const density = button('Compact rows','≡',() => {
                const compact = host.classList.toggle('kp-compact');
                density.setAttribute('aria-pressed',String(compact));
                remember();
                density.title = compact ? ui('Comfortable rows') : ui('Compact rows');
            });
            density.setAttribute('aria-pressed',String(host.classList.contains('kp-compact')));
            label.after(density);
        }
        nav.append(first,prev,page,next,last);
        const anchor = table && host.parentElement.matches('.table-responsive,.cal-scroll,.kg-scroll,.grid-scroll') ? host.parentElement : host;
        function update(reset = false) {
            const all = table ? Array.from(host.tBodies).flatMap(body => Array.from(body.rows))
                .filter(r => r.querySelector('td') && !r.matches('[data-line-detail],[data-total],.total,.subtotal'))
                : Array.from(host.children).filter(r => r.matches(selector));
            for (const r of all) if (r.hidden || r.style.display==='none') {
                r.classList.remove(hidden);
                if (r.nextElementSibling?.hasAttribute('data-line-detail')) r.nextElementSibling.classList.add(hidden);
            }
            rows = all.filter(r => !r.hidden && r.style.display!=='none');
            count = Math.max(1,Math.ceil(rows.length/Number(size.value)));
            if (table || host.matches('.care-grid,.av-grid,.cost-grid,ul,ol')) {
                if (anchor.nextElementSibling !== nav) anchor.after(nav);
            } else if (all.length && all.at(-1).nextElementSibling !== nav) all.at(-1).after(nav);
            nav.hidden = rows.length <= 5;
            const focus = rows.findIndex(r => r.matches(':focus-within,:target') || r.querySelector(':target,.input-validation-error'));
            go(reset ? 0 : focus >= 0 ? Math.floor(focus/Number(size.value)) : index);
        }
        return {nav,update,reveal(node) {
            const i = rows.findIndex(r => r.contains(node));
            if (i>=0 && rows[i].classList.contains(hidden)) go(Math.floor(i/Number(size.value)));
        }};
    }
    function refresh() {
        // Keep data-field intact for column selection and reservation actions.
        if (document.documentElement.lang === 'si') {
            const fields = {Deadline:'අවසන් කාලය', Quote:'මිල යෝජනාව', Subject:'විෂය', 'Time (UTC)':'වේලාව (UTC)'};
            for (const cell of root.querySelectorAll('.kg td[data-field]:not([data-field-label])')) {
                const key = cell.dataset.field;
                cell.dataset.fieldLabel = labels[key] || fields[key] || key;
            }
        }
        for (const [host,pagers] of groups) if (!root.contains(host)) {
            for (const pager of pagers.values()) pager.nav.remove();
            groups.delete(host);
        }
        function register(host,selector) {
            if (!groups.has(host)) groups.set(host,new Map());
            const pagers = groups.get(host);
            if (!pagers.has(selector)) pagers.set(selector,create(host,selector));
        }
        for (const table of root.querySelectorAll('table:not([data-server-pages],[role=presentation])'))
            register(table,null);
        for (const selector of lists) for (const row of root.querySelectorAll(selector))
            register(row.parentElement,selector);
        for (const [host,pagers] of groups)
            for (const pager of pagers.values()) pager.update(filtered.has(host));
        filtered.clear();
    }
    const filtered = new Set();
    let scheduled = false;
    new MutationObserver(changes => {
        let dirty = false;
        for (const change of changes) {
            if (change.target.closest('.kp-pages')) continue;
            if (change.type === 'attributes') {
                if (change.target.matches('tr,'+lists.join(','))) {
                    filtered.add(change.target.matches('tr') ? change.target.closest('table') : change.target.parentElement);
                    dirty = true;
                }
            } else if ([...change.addedNodes,...change.removedNodes].some(n =>
                n.nodeType === 1 && !n.matches('.kp-pages') && (n.matches('tr,tbody,table,td[data-field],'+lists.join(',')) ||
                n.querySelector('tr,table,'+lists.join(','))))) dirty = true;
        }
        if (dirty && !scheduled) {
            scheduled = true;
            requestAnimationFrame(() => { scheduled = false; refresh(); });
        }
    }).observe(root,{childList:true,subtree:true,attributes:true,attributeFilter:['hidden','style']});
    function reveal(node) { for (const pagers of groups.values()) for (const pager of pagers.values()) pager.reveal(node); }
    root.addEventListener('invalid',e => {
        if (e.target === e.target.form?.querySelector(':invalid')) reveal(e.target);
    },true);
    window.addEventListener('hashchange',()=>reveal(document.querySelector(':target')));
    refresh();
})();
