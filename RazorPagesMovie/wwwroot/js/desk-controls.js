(() => {
    const resource = document.getElementById('keeper-si');
    const dictionary = JSON.parse(resource?.textContent || '{}');
    const ui = key => dictionary[key] || key;
    const main = document.getElementById('keeper-main');
    if (!main) return;

    // Only track edits in ordinary record forms. Never cache field values in storage.
    const edited = new Set();
    const original = new WeakMap();
    for (const field of main.querySelectorAll('select:not([multiple]),input[type=checkbox],input[type=radio]'))
        original.set(field, field.matches('select') ? field.value : field.checked);
    function changed(field) {
        if (field.matches('select')) return original.has(field) && field.value !== original.get(field);
        if (field.matches('[type=checkbox],[type=radio]')) return field.checked !== original.get(field);
        return field.value !== field.defaultValue;
    }
    function track({ target: field }) {
        const form = field.form;
        if (!form || form.method !== 'post' || !main.contains(form) ||
            form.matches('[data-confirm], [data-logout], [data-no-guard]') ||
            field.closest('.fo-paper, dialog, [data-folio]') ||
            !field.matches('textarea, select:not([multiple]), input:is([type=checkbox],[type=radio],[type=color],[type=text],[type=email],[type=tel],[type=date],[type=number],:not([type]))') ||
            field.autocomplete === 'one-time-code' || form.closest('[data-account-theme]')) return;
        if (changed(field)) edited.add(field);
        else edited.delete(field);
    }
    main.addEventListener('input', track);
    main.addEventListener('change', track);
    function saved(form) {
        for (const field of edited) if (field.form === form) edited.delete(field);
    }
    main.addEventListener('keeper:booking-saved', event => saved(event.target));
    main.addEventListener('reset', event => {
        queueMicrotask(() => { if (!event.defaultPrevented) saved(event.target); });
    });
    window.addEventListener('keeper:idle', () => edited.clear());
    window.addEventListener('beforeunload', event => {
        if (![...edited].some(field => field.isConnected && changed(field))) return;
        // If navigation is cancelled the current document remains usable.
        pending = new WeakSet();
        event.preventDefault();
        event.returnValue = true;
    });

    // Wait for validation and confirmation. Keep submitter values in the request.
    let pending = new WeakSet();
    window.addEventListener('pageshow', () => { pending = new WeakSet(); });
    window.addEventListener('submit', event => {
        const form = event.target;
        const button = event.submitter;
        if (event.defaultPrevented || !(form instanceof HTMLFormElement) ||
            (button?.getAttribute('formmethod') || form.method).toLowerCase() !== 'post' ||
            !['', '_self'].includes(button?.getAttribute('formtarget') ?? form.getAttribute('target') ?? '') ||
            form.matches('[data-no-guard]') || form.closest('dialog')) return;
        if (pending.has(form)) {
            event.preventDefault();
            return;
        }
        pending.add(form);
        const commit = () => {
            saved(form);
            if (form.hasAttribute('data-logout')) edited.clear();
        };
        form.addEventListener('formdata', commit, { once: true });
        setTimeout(() => {
            form.removeEventListener('formdata', commit);
            if (event.defaultPrevented) pending.delete(form);
        }, 0);
        // Downloads and interrupted navigations can leave this document open.
        const current = pending;
        setTimeout(() => current.delete(form), 30000);
    });

    // Preserve the actual select for server binding, keyboard use and validation.
    if (!window.HTMLDialogElement?.prototype.showModal) return;
    const dialog = document.createElement('dialog');
    dialog.className = 'desk-options';
    dialog.setAttribute('aria-labelledby', 'desk-options-title');
    dialog.innerHTML = '<header><strong id="desk-options-title"></strong><button type="button">Close</button></header>' +
        '<input type="search" aria-label="Filter options" placeholder="Filter options…" autofocus>' +
        '<small role="status"></small><div></div>';
    const search = dialog.querySelector('input');
    dialog.querySelector('button').textContent = ui('Close');
    search.setAttribute('aria-label', ui('Filter options'));
    search.placeholder = ui('Filter options') + '…';
    const list = dialog.querySelector('div');
    const title = dialog.querySelector('strong');
    const status = dialog.querySelector('small');
    dialog.querySelector('button').onclick = () => dialog.close();
    document.body.append(dialog);
    let active;
    function render() {
        const term = search.value.trim().toLowerCase();
        const matches = Array.from(active.options).filter(option =>
            !option.matches(':disabled') && !option.closest('[hidden]') &&
            option.label.toLowerCase().includes(term));
        status.textContent = matches.length > 100 ? ui('Showing first 100. Refine your search.') :
            matches.length ? matches.length + (resource ? ' ක් ඇත' : ' available') : ui('No matches');
        list.replaceChildren();
        for (const option of matches.slice(0, 100)) {
            const choice = document.createElement('button');
            choice.type = 'button';
            choice.textContent = (option.closest('optgroup')?.label ? option.parentElement.label + ' · ' : '') + option.label;
            choice.setAttribute('aria-pressed', String(option.selected));
            choice.onclick = () => {
                const select = active;
                if (!select.isConnected || select.matches(':disabled') || option.matches(':disabled') ||
                    option.closest('select') !== select || option.closest('[hidden]')) return dialog.close();
                dialog.close();
                if (option.selected) return;
                select.selectedIndex = option.index;
                for (const type of ['input', 'change']) select.dispatchEvent(new Event(type, { bubbles: true }));
            };
            list.append(choice);
        }
        list.scrollTop = 0;
    }
    search.oninput = render;
    dialog.onclose = () => { active = null; list.replaceChildren(); search.value = ''; };
    dialog.onkeydown = event => {
        if (event.isComposing) return;
        const item = event.target;
        if (item !== search && !list.contains(item)) return;
        if (event.key === 'Enter' && item === search) list.firstChild?.click();
        else if (event.key === 'ArrowDown') (item === search ? list.firstChild : item.nextSibling)?.focus();
        else if (event.key === 'ArrowUp' && item !== search) (item.previousSibling || search).focus();
        else return;
        event.preventDefault();
    };
    function enhance(select) {
        if (select.multiple || select.size > 1 || select.options.length < 8 ||
            select.closest('label, .input-group, .desk-choice, #planner, [data-native], .select2-hidden-accessible')) return;
        const wrap = document.createElement('div');
        wrap.className = 'desk-choice';
        const find = document.createElement('button');
        find.type = 'button';
        find.textContent = ui('Find');
        find.setAttribute('aria-haspopup', 'dialog');
        const label = select.labels?.[0]?.textContent.trim() || select.getAttribute('aria-label') || ui('Options');
        find.setAttribute('aria-label', ui('Find') + ' · ' + label);
        find.onclick = () => {
            active = select;
            title.textContent = label;
            render();
            dialog.showModal();
        };
        select.before(wrap);
        wrap.append(select, find);
    }
    main.querySelectorAll('select.form-select,select.form-control').forEach(enhance);
})();
