// Shared page progress. Each asynchronous operation owns its own completion callback.
window.pageProgress = (() => {
    const bar = document.getElementById('loadingOverlay');
    const pending = new Set();
    const wait = bar?.querySelector('.desk-wait');
    let reveal, slow;

    function reset() {
        clearTimeout(reveal);
        clearTimeout(slow);
        if (wait) wait.hidden = true;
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
            if (wait) slow = setTimeout(() => { wait.hidden = false; }, 900);
        }
        return finish;
    }

    // A non-blocking hint for ordinary navigation. Respect cancelled links and downloads.
    document.addEventListener('click', event => {
        const link = event.target.closest?.('a[href]');
        if (!wait || !link || event.button !== 0 ||
            event.ctrlKey || event.shiftKey || event.altKey || event.metaKey ||
            link.hasAttribute('download') || (link.target && link.target !== '_self') ||
            link.origin !== location.origin || (link.pathname === location.pathname &&
            link.search === location.search && link.href.includes('#'))) return;
        setTimeout(() => { if (!event.defaultPrevented) begin(); }, 0);
    });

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
