(() => {
    const labels = JSON.parse(document.getElementById('keeper-si')?.textContent || '{}');
    const ui = key => Object.prototype.hasOwnProperty.call(labels, key) ? labels[key] : key;
    const dialog = document.createElement('dialog');
    dialog.className = 'keeper-dialog';
    dialog.setAttribute('aria-labelledby', 'keeper-title');
    dialog.setAttribute('aria-describedby', 'keeper-message');
    dialog.innerHTML = '<small>KEEPER</small><h2 id="keeper-title"></h2><p id="keeper-message"></p>' +
        '<footer><button type="button" autofocus>Cancel</button><button type="button">Continue</button></footer>';
    document.body.append(dialog);
    const [cancel, proceed] = dialog.querySelectorAll('button');
    cancel.textContent = ui('Cancel');
    cancel.onclick = () => dialog.close('cancel');
    proceed.onclick = () => dialog.close('accept');

    function show(message, title, action) {
        if (dialog.open) return Promise.resolve(false);
        dialog.querySelector('h2').textContent = ui(title);
        dialog.querySelector('p').textContent = message;
        cancel.hidden = !action;
        proceed.textContent = ui(action || 'OK');
        dialog.returnValue = '';
        dialog.showModal();
        return new Promise(resolve => dialog.addEventListener('close',
            () => resolve(dialog.returnValue === 'accept'), { once: true }));
    }
    window.keeperNotice = message => show(message, 'Please check');
    window.keeperConfirm = (message, action = 'Continue') => show(message, 'Confirm action', action);

    // Only dismiss static server notices. Keep errors and live result counts intact.
    if (document.querySelector('link[href*="desk-ui.css"]')) document.querySelectorAll('#keeper-main :is(.alert-success,.alert-info,.desk-notice)').forEach(note => {
        if (!note.textContent.trim() || note.id || note.hidden || note.matches('[role=alert]') ||
            note.querySelector('button,input,form,a,select,textarea')) return;
        if (!note.hasAttribute('role')) note.setAttribute('role','status');
        const dismiss = document.createElement('button');
        dismiss.type = 'button';
        dismiss.className = 'desk-dismiss';
        dismiss.setAttribute('aria-label','Dismiss notification');
        dismiss.textContent = '×';
        dismiss.addEventListener('click', () => {
            note.hidden = true;
            document.getElementById('keeper-main')?.focus({preventScroll:true});
        });
        note.classList.add('desk-notice');
        note.append(dismiss);
        // Keep the original message inline after its brief toast presentation.
        if (note.matches('.alert-success') && note.textContent.length < 180 &&
            !document.querySelector('.desk-toast') && note.getClientRects().length) {
            note.classList.add('desk-toast');
            setTimeout(() => note.classList.remove('desk-toast'), 5000);
        }
    });

    const saving = document.createElement('dialog');
    saving.className = 'keeper-dialog saving-stay';
    saving.setAttribute('aria-label', 'Saving reservation');
    saving.innerHTML = '<h2 role="status">Saving reservation…</h2><p>Please wait for confirmation.</p>';
    saving.querySelector('h2').textContent = ui('Saving reservation…');
    saving.querySelector('p').textContent = ui('Please wait for confirmation.');
    saving.setAttribute('aria-label', ui('Saving reservation…'));
    document.body.append(saving);
    saving.oncancel = e => e.preventDefault();
    window.bookingProgress = active => {
        if (active) saving.showModal();
        else saving.close();
    };
    window.addEventListener('pageshow', () => window.bookingProgress(false));
    window.reviewBooking = (name, arrival, departure, total) => show(
        [name?.trim(), [arrival, departure].filter(Boolean).join(' → '), total].filter(Boolean).join(' · ') ||
        'Save this reservation now?', 'Confirm reservation?', 'Create reservation');

    // Repeat validation and preserve the clicked button's handler, name and value.
    const approved = new WeakSet();
    const checking = new WeakSet();
    document.addEventListener('submit', async event => {
        const { target: form, submitter } = event;
        if (form.hasAttribute('data-create-reservation') && !event.defaultPrevented) {
            if (saving.open) {
                event.preventDefault();
                event.stopImmediatePropagation();
                return;
            }
            if (approved.has(form)) {
                if (form.dataset.inlineBooking) return;
                // A native submission builds its entry list only after validation succeeds.
                const start = () => window.bookingProgress(true);
                form.addEventListener('formdata', start, { once: true });
                setTimeout(() => form.removeEventListener('formdata', start), 0);
                return;
            }
            event.preventDefault();
            event.stopImmediatePropagation();
            const read = selector => form.querySelector(selector)?.value;
            if (checking.has(form)) return;
            let stamp = read('#saleStamp');
            if (stamp === '' && (read('#priceMethod') !== 'Standard' || form.querySelector('[name=splitMove]'))) {
                checking.add(form);
                try {
                    stamp = await form.previewAccommodationPrice?.();
                    if (!form.isConnected) return;
                    if (!stamp || stamp !== read('#saleStamp')) {
                        const result = form.querySelector('#saleResult');
                        await window.keeperNotice(result?.textContent.trim() || ui('Check stay pricing before confirming'));
                        form.querySelector('#previewSale')?.focus();
                        return;
                    }
                } finally { checking.delete(form); }
            }
            const total = stamp && form.querySelector('#saleResult')?.dataset.total;
            if (!await window.reviewBooking(read('[name="Reservations.CustomerName"]'),
                read('#checkInDate'), read('#checkOutDate'), total) || !form.isConnected || stamp !== read('#saleStamp')) return;
            approved.add(form);
            try { form.requestSubmit(submitter || undefined); }
            finally { approved.delete(form); }
            return;
        }
        const message = submitter?.dataset.keeperConfirm || form.dataset.keeperConfirm;
        if (!message || approved.has(form) || event.defaultPrevented) return;
        event.preventDefault();
        event.stopImmediatePropagation();
        const ok = form.hasAttribute('data-logout')
            ? await show(message, 'Log out of KEEPER?', 'Log out')
            : await window.keeperConfirm(message, submitter?.dataset.keeperAction || 'Continue');
        if (!ok || !form.isConnected || (submitter && submitter.form !== form)) return;
        approved.add(form);
        try { form.requestSubmit(submitter || undefined); }
        finally { approved.delete(form); }
    }, true);
})();
