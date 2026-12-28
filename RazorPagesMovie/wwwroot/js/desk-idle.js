(() => {
    const warning = document.getElementById('desk-idle');
    const timeout = Number(warning.dataset.timeout);
    let expiry, reminder;
    function reset() {
        clearTimeout(expiry);
        clearTimeout(reminder);
        warning.hidden = true;
        reminder = setTimeout(() => warning.hidden = false, timeout - Math.min(120000, timeout / 4));
        expiry = setTimeout(() => {
            const login = new URL(warning.dataset.login, location.origin);
            if (location.pathname.toLowerCase().endsWith('/billing'))
                login.searchParams.set('returnUrl', location.pathname + location.search);
            window.dispatchEvent(new Event('keeper:idle'));
            location.replace(login);
        }, timeout);
    }
    for (const event of ['pointerdown', 'keydown', 'scroll', 'input'])
        document.addEventListener(event, reset, { passive: true });
    reset();
})();
