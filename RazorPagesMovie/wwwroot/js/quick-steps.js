// Keep every panel mounted so the existing quote, hold and validation handlers
// see the same form. Steps guide the user without hiding invalid controls.
(() => {
    const form = document.querySelector('form[data-create-reservation]');
    const nav = form?.querySelector('.booking-steps');
    const panels = form?.querySelectorAll(':scope > section.op-panel');
    if (!nav || panels.length !== 4) return;
    const end = form.querySelector('.op-buttons');
    const quote = form.querySelector('#stayQuote');
    const scheduledMove = form.querySelector('[name="splitMove"]');
    const agreed = form.querySelector('#saleResult');
    const review = document.createElement('section');
    review.className = 'booking-summary';
    review.innerHTML = '<strong>Review stay</strong><span></span><b></b>';
    const resource = document.getElementById('keeper-si');
    const text = JSON.parse(resource?.textContent || '{}');
    const ui = key => text[key] || key;
    review.querySelector('strong').textContent = ui('Review stay');
    end.before(review);
    const transfer = document.createElement('div');
    transfer.className = 'alert alert-info';
    transfer.hidden = true;
    const transferLink = document.createElement('a');
    transferLink.className = 'btn btn-outline-primary ms-2';
    transferLink.target = '_blank';
    transferLink.rel = 'noopener';
    transferLink.textContent = ui('Open Multi Booking');
    transfer.append(ui('For children, extra beds or separate rate plans, use Multi Booking.'),transferLink);
    form.querySelector('#availableRooms')?.after(transfer);
    const split = document.createElement('fieldset');
    split.className = 'border rounded p-3 my-2';
    split.id = 'roomAllocation';
    transfer.before(split);
    let lastSelection;
    function allocate(rooms,total) {
        const key = JSON.stringify([rooms.map(room=>room.value),total]);
        if (key !== lastSelection) {
            lastSelection = key;
            split.replaceChildren();
            split.hidden = rooms.length < 2;
            if (split.hidden) return;
            const title = document.createElement('legend');
            title.className = 'h5';
            title.textContent = ui('Adults per room');
            const row = document.createElement('div');
            row.className = 'd-flex flex-wrap gap-3';
            rooms.forEach((room,index)=>{
                const label = document.createElement('label');
                label.className = 'd-flex align-items-center gap-2';
                label.textContent = room.closest('label')?.querySelector('span')?.textContent.trim() || ui('Room')+' '+room.value;
                const field = document.createElement('input');
                field.type = 'number';
                field.className = 'form-control';
                field.style.width = '5rem';
                field.required = true;
                field.min = '1';
                field.max = String(Math.max(1,total-rooms.length+1));
                field.name = 'roomGuests-'+room.value;
                field.value = String(Math.floor(total/rooms.length)+(index<total%rooms.length?1:0));
                label.append(field);
                row.append(label);
            });
            const status = document.createElement('small');
            status.setAttribute('role','status');
            split.append(title,row,status);
        }
        if(split.hidden)return;
        const fields = [...split.querySelectorAll('input')];
        const sum = fields.reduce((n,field)=>n+Number(field.value),0);
        const ok = sum===total && fields.every(field=>Number.isInteger(+field.value) && +field.value>=1);
        const status = split.querySelector('small');
        status.classList.toggle('text-danger',!ok);
        status.textContent = sum+' / '+total+' · '+ui(ok?'Review the guest split before confirming.':'Assign every guest and at least one adult per room.');
        fields[0].setCustomValidity(ok?'':status.textContent);
    }
    split.addEventListener('input',refresh);
    function refresh() {
        const dates = ['checkInDate', 'checkOutDate'].map(id => document.getElementById(id)?.value);
        const count = form.querySelectorAll('[name=SelectedRoomIds]:is(:checked,[type=hidden])').length;
        const linked = form.querySelector('[name=linkedOffer]:is(:checked,[type=hidden])');
        const ages = form.querySelector('#ages')?.value.trim() || '';
        const adults = Number(form.querySelector('#Reservations_GuestCount')?.value) - (ages ? ages.split(',').length : 0);
        const rooms = [...form.querySelectorAll('[name=SelectedRoomIds]:is(:checked,[type=hidden])')];
        allocate(!scheduledMove && agreed && !linked && Number.isInteger(adults) && adults>0 && adults<=100 ? rooms : [], adults);
        transfer.hidden = !!scheduledMove || !agreed || count < 2 || !!linked || !(adults > 0) || !!document.getElementById('resumeQuick');
        if (!transfer.hidden) {
            const args = new URLSearchParams({fromAvailability:1,allocate:1,arrival:dates[0].slice(0,10),
                departure:dates[1].slice(0,10),currency:form.querySelector('#Reservations_SelectedCurrency').value,
                adults,plan:form.querySelector('#planId')?.value || ''});
            for (const room of form.querySelectorAll('[name=SelectedRoomIds]:checked')) args.append('unit',room.value);
            transferLink.href = '/Reserve/Builder?' + args + '#' + new URLSearchParams({ages});
        }
        const distribution = [...split.querySelectorAll('input')].map(field=>field.value).join(' + ');
        review.querySelector('span').textContent = (dates.every(Boolean) ? dates.join(' → ') + ' · ' : '') +
            (scheduledMove ? ui("One room change")+" · "+scheduledMove.value : linked ? ui('Linked inventory') : resource ? ui('Rooms') + ' ' + count : count + (count === 1 ? ' room' : ' rooms')) + (distribution ? ' · '+ui('Adults per room')+' '+distribution : '');
        const stamp = form.querySelector('#saleStamp');
        const price = stamp ? (stamp.value && agreed?.dataset.total ? ui('Total') + ' · ' + agreed.dataset.total : '')
            : agreed?.firstChild?.nodeType === Node.TEXT_NODE ? agreed.firstChild.textContent.trim() : '';
        const pending = stamp && !stamp.value && form.querySelector('#priceMethod').value !== 'Standard';
        review.querySelector('b').textContent = price || (pending && agreed?.textContent.trim()) || quote?.textContent.trim() || ui('Check stay pricing before confirming');
    }
    // Keep the live form (including dynamic inventory and payment fields) on
    // validation failure. Never replay a write after an ambiguous response.
    const summary = form.querySelector('#bookingErrors');
    if (summary) {
        let sending = false;
        const invalid = new Set();
        function showErrors(errors) {
            const list = document.createElement('ul');
            let first;
            for (const {field, message} of errors) {
                const item = document.createElement('li');
                item.textContent = message;
                list.append(item);
                const input = field && form.elements.namedItem(field);
                if (!input?.getClientRects?.().length || input.disabled) continue;
                invalid.add(input);
                input.setAttribute('aria-invalid', 'true');
                first ??= input;
                const label = [...form.querySelectorAll('[data-valmsg-for]')]
                    .find(el => el.dataset.valmsgFor === field);
                if (label) {
                    label.textContent = message;
                    label.classList.replace('field-validation-valid','field-validation-error');
                    label.dataset.bookingError = 'true';
                }
            }
            summary.replaceChildren(list);
            summary.classList.remove('validation-summary-valid');
            summary.classList.add('validation-summary-errors');
            const target = first || summary;
            target.focus({preventScroll:true});
            target.scrollIntoView({block:'center'});
        }
        form.addEventListener('submit', async event => {
            if (event.defaultPrevented) return;
            event.preventDefault();
            if (sending) return;
            sending = true;
            for (const input of invalid) input.removeAttribute('aria-invalid');
            invalid.clear();
            for (const label of form.querySelectorAll('[data-booking-error]')) {
                label.replaceChildren();
                label.classList.replace('field-validation-error','field-validation-valid');
                delete label.dataset.bookingError;
            }
            summary.replaceChildren();
            summary.classList.remove('validation-summary-errors');
            summary.classList.add('validation-summary-valid');
            let errors;
            try {
                const body = new FormData(form);
                window.bookingProgress(true);
                const response = await fetch(form.action, {
                    method:'POST', body, headers:{'X-Keeper-Booking':'inline'}, redirect:'error'
                });
                const result = await response.json();
                if (response.ok && result.redirect && new URL(result.redirect, location.href).origin === location.origin) {
                    form.dispatchEvent(new Event('keeper:booking-saved', {bubbles:true}));
                    location.assign(result.redirect);
                    return;
                }
                if (response.status === 422 && result.errors?.length) errors = result.errors;
            } catch {
                // A lost response can occur after a successful commit.
            }
            window.bookingProgress(false);
            sending = false;
            showErrors(errors || [{message:ui('Could not verify the save. Check All Reservations before trying again.')}]);
        });
        form.dataset.inlineBooking = 'true';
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
