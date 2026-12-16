// Shared page progress. Each asynchronous operation owns its own completion callback.
window.pageProgress = (() => {
    const bar = document.getElementById('loadingOverlay');
    const pending = new Set();
    let reveal;

    function reset() {
        clearTimeout(reveal);
        for (const timer of pending) clearTimeout(timer);
        pending.clear();
        if (bar) bar.hidden = true;
    }

    function begin() {
        function finish() {
            if (!pending.delete(timer)) return;
            clearTimeout(timer);
            if (!pending.size) reset();
        }
        // Downloads, stopped navigations and HTTP 204 may never replace the document.
        // Expire the visual hint only. Never retry or cancel the underlying command.
        const timer = setTimeout(finish, 30000);
        pending.add(timer);
        if (bar && pending.size === 1) {
            reveal = setTimeout(() => { bar.hidden = false; }, 180);
        }
        return finish;
    }

    document.addEventListener('submit', event => {
        const form = event.target;
        if (!(form instanceof HTMLFormElement)) return;
        // Wait for inline confirmations, validation and delegated AJAX handlers.
        setTimeout(() => {
            if (event.defaultPrevented || !form.isConnected) return;
            const target = event.submitter?.getAttribute('formtarget') ?? form.target;
            const method = event.submitter?.getAttribute('formmethod') ?? form.method;
            if ((target && target.toLowerCase() !== '_self') || method.toLowerCase() === 'dialog') return;
            begin();
        }, 0);
    }, true);

    window.addEventListener('pagehide', reset);
    window.addEventListener('pageshow', event => { if (event.persisted) reset(); });
    return { begin };
})();
