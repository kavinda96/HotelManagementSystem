(() => {
    const root = document.getElementById('capacity');
    if (!root) return;
    const links = [...root.querySelectorAll('.cap-switch a')];
    const panels = links.map(link => document.getElementById(link.hash.slice(1)));
    if (!links.length || panels.some(panel => !panel)) return;

    function show(panel) {
        panels.forEach((item, index) => {
            item.hidden = item !== panel;
            if (item === panel) links[index].setAttribute('aria-current', 'true');
            else links[index].removeAttribute('aria-current');
        });
    }
    function restore() {
        const target = document.getElementById(location.hash.slice(1));
        const panel = target?.closest('.cap-panel');
        if (panels.includes(panel)) {
            show(panel);
            if (target.matches('details')) target.open = true;
        } else if (!location.hash) show(panels[0]);
    }
    links.forEach((link,index) => {
        link.setAttribute('aria-controls',panels[index].id);
        link.addEventListener('click', event => {
            if (event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
            event.preventDefault();
            show(panels[index]);
            history.replaceState(history.state,'',link.hash);
        });
    });
    root.querySelectorAll('.cap-back').forEach(link => link.addEventListener('click', event => {
        event.preventDefault();
        links.find(item => item.hasAttribute('aria-current'))?.focus();
    }));
    show(panels[0]);
    restore();
    window.addEventListener('hashchange', restore);
})();
