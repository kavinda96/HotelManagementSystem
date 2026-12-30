// Keep every panel mounted so the existing quote, hold and validation handlers
// see the same form. Steps guide the user without hiding invalid controls.
(() => {
    const form = document.querySelector('form[data-create-reservation]');
    const nav = form?.querySelector('.booking-steps');
    const panels = form?.querySelectorAll(':scope > section.op-panel');
    if (!nav || panels.length !== 4) return;
    const end = form.querySelector('.op-buttons');
    const quote = form.querySelector('#stayQuote');
    const agreed = form.querySelector('#saleResult');
    const review = document.createElement('section');
    review.className = 'booking-summary';
    review.innerHTML = '<strong>Review stay</strong><span></span><b></b>';
    const resource = document.getElementById('keeper-si');
    const text = JSON.parse(resource?.textContent || '{}');
    const ui = key => text[key] || key;
    review.querySelector('strong').textContent = ui('Review stay');
    end.before(review);
    function refresh() {
        const dates = ['checkInDate', 'checkOutDate'].map(id => document.getElementById(id)?.value);
        const count = form.querySelectorAll('[name=SelectedRoomIds]:is(:checked,[type=hidden])').length;
        const linked = form.querySelector('[name=linkedOffer]:is(:checked,[type=hidden])');
        review.querySelector('span').textContent = (dates.every(Boolean) ? dates.join(' → ') + ' · ' : '') +
            (linked ? ui('Linked inventory') : resource ? ui('Rooms') + ' ' + count : count + (count === 1 ? ' room' : ' rooms'));
        const stamp = form.querySelector('#saleStamp');
        const price = stamp ? (stamp.value && agreed?.dataset.total ? ui('Total') + ' · ' + agreed.dataset.total : '')
            : agreed?.firstChild?.nodeType === Node.TEXT_NODE ? agreed.firstChild.textContent.trim() : '';
        const pending = stamp && !stamp.value && form.querySelector('#priceMethod').value !== 'Standard';
        review.querySelector('b').textContent = price || (pending && agreed?.textContent.trim()) || quote?.textContent.trim() || ui('Check stay pricing before confirming');
    }
    const labels = ['Stay', 'Rooms', 'Source', 'Guest', 'Review'].map(ui);
    const stops = [...panels, form.querySelector('#advanceBox') || review];
    function mark(index) {
        Array.from(nav.children).forEach((button, i) => {
            if (i === index) button.setAttribute('aria-current', 'step');
            else button.removeAttribute('aria-current');
        });
    }
    function go(index) {
        const panel = stops[index];
        panel.tabIndex = -1;
        panel.focus({preventScroll:true});
        panel.scrollIntoView({block:'start'});
        mark(index);
    }
    stops.forEach((panel, i) => {
        panel.classList.add('booking-stop');
        const button = document.createElement('button');
        button.type = 'button';
        button.textContent = (i+1) + ' · ' + labels[i];
        button.onclick = () => go(i);
        nav.append(button);
        panel.addEventListener('focusin', () => mark(i));
        if (i === stops.length-1) return;
        const next = document.createElement('button');
        next.type = 'button';
        next.className = 'btn btn-outline-primary booking-next';
        next.textContent = ui('Next') + ' · ' + labels[i+1] + ' →';
        next.onclick = () => {
            const invalid = panel.querySelector(':invalid:not(fieldset)');
            if (invalid?.reportValidity) return invalid.reportValidity();
            go(i+1);
        };
        panel.append(next);
    });
    nav.hidden = false;
    const errors = form.querySelector('.validation-summary-errors');
    if (errors) {
        errors.focus();
        const messages = [...errors.querySelectorAll('li')].map(item => item.textContent.trim());
        if (messages.length) window.keeperNotice?.(messages.join(' · '));
    }
    mark(0);
    form.addEventListener('sale-price-updated', refresh);
    form.addEventListener('change', refresh);
    for (const output of [quote, agreed]) if (output) new MutationObserver(refresh).observe(output, {childList:true,subtree:true,characterData:true});
    refresh();
})();
