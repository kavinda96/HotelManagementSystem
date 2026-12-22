(() => {
    const dialog = document.createElement('dialog');
    dialog.className = 'keeper-dialog';
    dialog.setAttribute('aria-labelledby', 'keeper-title');
    dialog.setAttribute('aria-describedby', 'keeper-message');
    dialog.innerHTML = '<small>KEEPER</small><h2 id="keeper-title"></h2><p id="keeper-message"></p>' +
        '<footer><button type="button" autofocus>Cancel</button><button type="button">Continue</button></footer>';
    document.body.append(dialog);
    const [cancel, proceed] = dialog.querySelectorAll('button');
    cancel.onclick = () => dialog.close('cancel');
    proceed.onclick = () => dialog.close('accept');

    function show(message, title, action) {
        if (dialog.open) return Promise.resolve(false);
        dialog.querySelector('h2').textContent = title;
        dialog.querySelector('p').textContent = message;
        cancel.hidden = !action;
        proceed.textContent = action || 'OK';
        dialog.returnValue = '';
        dialog.showModal();
        return new Promise(resolve => dialog.addEventListener('close',
            () => resolve(dialog.returnValue === 'accept'), { once: true }));
    }
    window.keeperNotice = message => show(message, 'Please check');
    window.keeperConfirm = (message, action = 'Continue') => show(message, 'Confirm action', action);

    // Repeat validation and preserve the clicked button's handler, name and value.
    const approved = new WeakSet();
    document.addEventListener('submit', async event => {
        const { target: form, submitter } = event;
        const message = submitter?.dataset.keeperConfirm || form.dataset.keeperConfirm;
        if (!message || approved.has(form) || event.defaultPrevented) return;
        event.preventDefault();
        event.stopImmediatePropagation();
        const ok = form.hasAttribute('data-logout')
            ? await show(message, 'Log out of KEEPER?', 'Log out')
            : await window.keeperConfirm(message);
        if (!ok || !form.isConnected || (submitter && submitter.form !== form)) return;
        approved.add(form);
        try { form.requestSubmit(submitter || undefined); }
        finally { approved.delete(form); }
    }, true);
})();
