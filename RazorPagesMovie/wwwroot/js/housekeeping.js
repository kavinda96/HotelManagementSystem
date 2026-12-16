(() => {
    const tools = document.querySelector('.care-tools');
    if (!tools) return;
    const search = tools.querySelector('[type=search]');
    const condition = tools.querySelector('select');
    const vacant = tools.querySelector('[type=checkbox]');
    const count = tools.querySelector('output');
    const units = document.querySelectorAll('.care-unit');
    function filter() {
        const query = search.value.trim().toLowerCase();
        let matches = 0;
        for (const unit of units) {
            const { number, state, occupancy } = unit.dataset;
            unit.hidden = !(number || '').toLowerCase().includes(query)
                || (condition.value !== '' && state !== condition.value)
                || (vacant.checked && occupancy !== 'vacant');
            if (!unit.hidden) matches++;
        }
        count.textContent = matches ? matches + ' of ' + units.length + ' shown' : 'No matching rooms or beds';
    }
    tools.addEventListener('input', filter);
    window.addEventListener('pageshow', filter);
    filter();
    tools.hidden = false;
})();
