document.querySelectorAll('.op-directory').forEach(directory => {
    const labels = JSON.parse(document.getElementById('keeper-si')?.textContent || '{}');
    const ui = key => labels[key] || key;
    const bar = directory.querySelector('[data-search]');
    const search = bar.querySelector('input');
    const headings = Array.from(directory.querySelectorAll('thead th'), th => th.textContent.trim());
    const rows = Array.from(directory.querySelectorAll('tbody tr'), row => {
        const cells = Array.from(row.cells);
        cells.forEach((cell,i) => cell.dataset.label = headings[i]);
        const text = cells.slice(0,-1).map(cell => cell.textContent.trim()).join(' ').toLowerCase();
        return { row, text };
    });
    const refresh = () => {
        const phrase = search.value.trim().toLowerCase();
        let count = 0;
        for (const {row,text} of rows) {
            row.hidden = !text.includes(phrase);
            if (!row.hidden) count++;
        }
        bar.querySelector('[role=status]').textContent = !rows.length ? ui('No entries yet') :
            !count ? ui('No matches. Try a different search.') : phrase ? count + ' / ' + rows.length : '';
    };
    search.addEventListener('input',refresh);
    bar.hidden = false;
    directory.classList.add('has-labels');
    refresh();
});