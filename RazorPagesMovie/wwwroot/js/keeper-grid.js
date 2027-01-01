document.querySelectorAll('[data-grid]').forEach(grid => {
    const form = grid.querySelector('.kg-tools');
    const results = grid.querySelector('[data-results]');
    const dialog = grid.querySelector('dialog');
    const detail = dialog.querySelector('[data-detail]');
    dialog.querySelector('[data-dismiss]').addEventListener('click', () => dialog.close());
    dialog.addEventListener('close', () => {
        if (!dialog.open) detail.replaceChildren();
    });
    const key = 'keeper.grid.' + grid.dataset.grid + '.' + (document.getElementById('keeper-main')?.dataset.preferences || grid.dataset.owner);
    const controls = [...form.querySelectorAll('[data-column],[data-density]')];
    function display() {
        const choices = {};
        for (const input of controls) {
            const field = input.dataset.column;
            choices[field || 'compact'] = input.checked;
            if (field) {
                for (const cell of results.querySelectorAll('[data-field="'+field+'"]')) cell.hidden = !input.checked;
            } else grid.classList.toggle('compact',input.checked);
        }
        try { if(grid.dataset.owner) localStorage.setItem(key,JSON.stringify(choices)); } catch {}
    }
    try {
        const saved = JSON.parse(localStorage.getItem(key) || '{}');
        for (const input of controls) input.checked = saved[input.dataset.column || 'compact'] ?? input.checked;
    } catch {}
    controls.forEach(input => input.addEventListener('change',display));
    display();

    let timer, pending;
    const search = form.elements.namedItem('q');
    const notice = document.createElement('span');
    notice.className = 'visually-hidden';
    notice.setAttribute('role','status');
    form.after(notice);
    search.addEventListener('input', () => {
        clearTimeout(timer);
        pending?.abort();
        results.inert = true;
        results.setAttribute('aria-busy','true');
        timer = setTimeout(async () => {
            const finish = window.pageProgress?.begin();
            const request = pending = new AbortController();
            const url = new URL(form.action);
            url.search = new URLSearchParams(new FormData(form));
            try {
                const response = await fetch(url,{ signal:request.signal });
                const doc = new DOMParser().parseFromString(await response.text(),'text/html');
                const next = doc.querySelector('[data-results]');
                if(request.signal.aborted) return;
                if(!response.ok || !next) throw Error();
                results.replaceChildren(...next.childNodes);
                display();
                history.replaceState(null,'',url);
                notice.textContent = results.querySelector('footer').firstElementChild.textContent;
            } catch {
                if(!request.signal.aborted) form.requestSubmit();
            } finally {
                finish?.();
                if(!request.signal.aborted) {
                    results.inert = false;
                    results.removeAttribute('aria-busy');
                }
            }
        },350);
    });
    form.elements.namedItem('pageSize').addEventListener('change',()=>form.requestSubmit());
    results.addEventListener('click', event => {
        const row = event.target.closest('tbody tr');
        if (row && window.openKeeperStay && event.target.closest('[data-field="Actions"] summary')) {
            event.preventDefault();
            window.openKeeperStay(row.dataset.stayId, event.target.closest('summary'), true);
            return;
        }
        if(!row || (event.target.closest('a,button,details') && !event.target.closest('[data-open]'))) return;
        if(window.getSelection()?.toString()) return;
        if (window.openKeeperStay && row.dataset.stayId) {
            window.openKeeperStay(row.dataset.stayId, event.target.closest('button') || row.querySelector('[data-open]'));
            return;
        }
        const template = row.querySelector('template');
        if(!template) return;
        detail.replaceChildren(template.content.cloneNode(true));
        if (!event.target.closest('button')) row.querySelector('[data-open]').focus({preventScroll:true});
        dialog.showModal();
        dialog.scrollTop = 0;
    });
});