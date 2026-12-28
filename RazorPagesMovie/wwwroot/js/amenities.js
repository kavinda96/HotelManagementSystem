(() => {
    const options = Array.from(document.querySelectorAll('#amenity-list option'), o => o.value.trim());
    for (const input of document.querySelectorAll('input[list="amenity-list"]')) {
        const label = input.closest('label');
        const picker = document.createElement('details');
        picker.className = 'facility-picker';
        picker.innerHTML = '<summary></summary><input type="search" placeholder="Find amenities" aria-label="Find amenities"><div></div><small role="status"></small>';
        label.after(picker);
        const column = document.createElement("div");
        column.className = label.className;
        label.className = "w-100";
        label.before(column);
        column.append(label, picker);
        input.removeAttribute('list');
        input.placeholder = 'Separate custom amenities with commas';
        const summary = picker.querySelector('summary');
        const search = picker.querySelector('input');
        const list = picker.querySelector('div');
        const status = picker.querySelector('small');
        const key = value => value.toLowerCase();
        const selected = () => new Map(input.value.split(',').map(s => s.trim()).filter(Boolean).map(s => [key(s), s]));
        function sync() {
            const values = selected();
            summary.textContent = 'Choose amenities · ' + values.size + ' selected';
            for (const box of list.querySelectorAll('input')) box.checked = values.has(key(box.value));
            status.textContent = '';
        }
        for (const item of new Set([...options, ...selected().values()])) {
            if (!item || item.includes(',')) continue;
            const row = document.createElement('label');
            const box = document.createElement('input');
            box.type = 'checkbox';
            box.value = item;
            box.onchange = () => {
                const values = selected();
                if (box.checked) values.set(key(item), item);
                else values.delete(key(item));
                const result = [...values.values()].join(', ');
                if (result.length > input.maxLength) {
                    sync();
                    status.textContent = 'Remove an amenity to stay within 400 characters.';
                    return;
                }
                input.value = result;
                input.dispatchEvent(new Event('input', { bubbles: true }));
                input.dispatchEvent(new Event('change', { bubbles: true }));
            };
            row.append(box, item);
            list.append(row);
        }
        search.oninput = () => {
            for (const row of list.children) row.hidden = !key(row.textContent).includes(key(search.value.trim()));
        };
        search.onkeydown = e => { if (e.key === 'Enter') e.preventDefault(); };
        input.addEventListener('input', sync);
        input.form?.addEventListener('reset', () => setTimeout(sync));
        sync();
    }
})();
