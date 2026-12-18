(() => {
    const root = document.documentElement;
    const key = 'keeper.shell.dark';
    let dark = matchMedia('(prefers-color-scheme: dark)').matches;
    try {
        const saved = localStorage.getItem(key);
        if (saved !== null) dark = saved === 'true';
    } catch { /* Storage is optional. */ }
    root.dataset.accountTheme = dark ? 'dark' : 'light';
    document.addEventListener('DOMContentLoaded', () => {
        const button = document.querySelector('[data-account-theme-toggle]');
        if (!button) return;
        button.hidden = false;
        button.setAttribute('aria-pressed', String(dark));
        button.addEventListener('click', () => {
            dark = !dark;
            root.dataset.accountTheme = dark ? 'dark' : 'light';
            button.setAttribute('aria-pressed', String(dark));
            try { localStorage.setItem(key, String(dark)); } catch { /* Session only. */ }
        });
    }, { once: true });
})();
