(() => {
    const dialog = document.getElementById('stay-drawer');
    if (!dialog) return;
    const body = dialog.querySelector('[data-detail]');
    const close = dialog.querySelector('[data-dismiss]');
    const trigger = '[aria-controls="stay-options"]';
    let pending;
    let opener;

    function toggle(open) {
        const button = body.querySelector(trigger);
        if (!button) return;
        button.setAttribute('aria-expanded', String(open));
        const menu = body.querySelector('.stay-actions');
        menu.hidden = !open;
        if (open) {
            menu.scrollTop = 0;
            menu.querySelector('a,button:not(:disabled)')?.focus();
        } else button.focus();
    }

    function changeDate(button) {
        const form = body.querySelector('.stay-change');
        const { Direction, Departure, Payer, Reason } = form.elements;
        const extend = button.dataset.change === 'Extend';
        const partner = !!Payer.querySelector('[value="Partner"]');
        form.reset();
        Direction.value = button.dataset.change;
        Departure.min = button.dataset.min;
        Departure.max = button.dataset.max;
        Departure.value = extend ? Departure.min : Departure.max;
        Payer.closest('label').hidden = !extend;
        Payer.value = extend && partner ? '' : 'Guest';
        Payer.onchange = () => {
            Reason.required = partner || Payer.value === 'Free';
            Reason.closest('label').hidden = !Reason.required;
            if (!Reason.required) Reason.value = '';
        };
        Payer.onchange();
        form.hidden = false;
        toggle(false);
        Departure.focus();
        form.scrollIntoView({block:'nearest'});
    }

    async function open(id, source, actions = false) {
        pending?.abort();
        const request = pending = new AbortController();
        opener = source;
        body.textContent = dialog.dataset.loading;
        body.setAttribute('aria-busy','true');
        if (!dialog.open) dialog.showModal();
        const url = new URL(dialog.dataset.url, location.href);
        url.searchParams.set('id', id);
        const timer = setTimeout(() => request.abort(), 15000);
        try {
            const response = await fetch(url, {cache:'no-store', redirect:'error', signal:request.signal});
            if (!response.ok) throw new Error();
            const template = document.createElement('template');
            template.innerHTML = await response.text();
            if (!dialog.open || request !== pending) return;
            const card = template.content.firstElementChild;
            if (card?.dataset.stayCard !== String(id)) throw new Error();
            if (source.matches('#planner a[data-ref]')) {
                const move = card.querySelector('[data-stay-move]');
                if (move && source.dataset.move) move.href = source.dataset.move;
                else move?.remove();
                if (source.dataset.amend !== 'yes') {
                    card.querySelectorAll('[data-change],.stay-change').forEach(el => el.remove());
                }
                if (source.dataset.amend !== 'yes' && source.dataset.reason) {
                    const notice = document.createElement('small');
                    notice.textContent = source.dataset.reason;
                    card.querySelector('.stay-scroll').append(notice);
                }
                if (source.dataset.product) {
                    const product = document.createElement('span');
                    product.textContent = source.dataset.product;
                    card.querySelector('.kg-rooms').append(product);
                }
            }
            body.replaceChildren(card);
            if (actions) toggle(true);
        } catch {
            if (request !== pending || !dialog.open) return;
            body.textContent = dialog.dataset.failure;
            const retry = document.createElement('button');
            retry.textContent = dialog.dataset.retry;
            retry.onclick = () => open(id, source, actions);
            body.append(retry);
        } finally {
            clearTimeout(timer);
            if (pending === request) body.removeAttribute('aria-busy');
        }
    }

    close.onclick = () => dialog.close();
    dialog.addEventListener('close', () => {
        pending?.abort();
        pending = null;
        body.replaceChildren();
        opener?.focus({preventScroll:true});
    });
    dialog.addEventListener('cancel', event => {
        if (body.querySelector('.stay-actions:not([hidden])')) {
            event.preventDefault();
            toggle(false);
        }
    });
    body.addEventListener('click', event => {
        const button = event.target.closest('button');
        if (button?.matches(trigger)) toggle(button.getAttribute('aria-expanded') !== 'true');
        else if (button?.matches('[data-change]')) changeDate(button);
        else if (event.target.closest('a')) dialog.close();
        else if (event.target.closest('.stay-scroll') && body.querySelector('.stay-actions:not([hidden])')) toggle(false);
    });
    document.addEventListener('click', event => {
        const source = event.target.closest('[data-open-stay]');
        if (!source || event.defaultPrevented || event.ctrlKey || event.metaKey || event.shiftKey) return;
        event.preventDefault();
        open(source.dataset.openStay, source, source.hasAttribute('data-actions'));
    });
    document.querySelectorAll('[data-actions][data-open-stay]').forEach(button => button.hidden = false);
    window.openKeeperStay = open;

    const requested = new URLSearchParams(window.location.search).get('openStay');
    const grid = document.getElementById('reservationGrid');
    if (grid && /^[1-9]\d*$/.test(requested)) {
        open(requested, grid.querySelector(`[data-open-stay="${requested}"]`) || grid);
    }
})();
