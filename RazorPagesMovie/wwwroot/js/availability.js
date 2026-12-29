(() => {
    const resource = document.getElementById('keeper-si');
    const dictionary = JSON.parse(resource?.textContent || '{}');
    const ui = key => dictionary[key] || key;
    const by = id => document.getElementById(id);
    const root = by('inventorySearch'), form = by('avSearch'), results = by('availableRooms');
    const start = by('checkInDate'), end = by('checkOutDate'), currency = by('avCurrency');
    const tools = by('avTools'), types = by('avTypes'), find = by('avFind'), sort = by('avSort');
    const builder = by('avBuilder'), status = by('avStatus');
    const plus = (date,n) => new Date(Date.parse(date) + n*86400000).toISOString().slice(0,10);
    const nights = () => (end.valueAsNumber-start.valueAsNumber)/86400000;
    const stay = () => ({arrival:start.value, departure:end.value, currency:currency.value});
    let request, cards = [];
    function dates() {
        if (start.value && start.value < '9999-12-31') end.min = plus(start.value,1);
        end.setCustomValidity(nights()>366 ? 'Choose up to 366 nights.' : '');
        by('avNights').value = nights()>0 ? nights() + (nights()===1?' night':' nights') : 'Choose dates';
        if (builder) builder.search = new URLSearchParams({...stay(),fromAvailability:1});
    }
    function clear(message) {
        request?.abort();
        request = null;
        cards = [];
        tools.hidden = true;
        results.replaceChildren();
        results.setAttribute('aria-busy','false');
        status.textContent = message;
        dates();
    }
    function render() {
        dates();
        const grid = results.querySelector('.av-grid');
        if (!grid) return;
        const plan = by('planId')?.value;
        const term = find.value.trim().toLowerCase();
        let shown = 0;
        for (const card of cards) {
            const d = card.dataset;
            card.hidden = !!((types.value && types.value !== d.filter) ||
                !card.firstElementChild.textContent.toLowerCase().includes(term));
            if (!card.hidden) shown++;
            const price = card.querySelector('[data-money="'+currency.value+'"]');
            price.parentNode.prepend(price);
            d.total = price.textContent.slice(4);
            const link = card.querySelector('a');
            if (link) {
                link.search = new URLSearchParams({...stay(), fromAvailability:1,
                    ...(d.room ? {room:d.room} : {linked:d.linked}),
                    adults:plan ? by('party').value : 1});
                if (plan) link.hash = new URLSearchParams({planId:plan, ages:by('ages').value});
            }
        }
        cards.sort((a,b) => +sort.value*(a.dataset.total-b.dataset.total) ||
            a.dataset.label.localeCompare(b.dataset.label) ||
            a.querySelector('h3').textContent.localeCompare(b.querySelector('h3').textContent,undefined,{numeric:true}));
        grid.replaceChildren(...cards);
        by('avMatches').textContent = !shown ? ui('No matches. Clear filters to see all options.') :
            shown===cards.length ? '' : resource ? ui('Options') + ' ' + shown + ' / ' + cards.length : 'Showing '+shown+' of '+cards.length+' options';
    }
    function reset() {
        find.value = types.value = '';
        sort.value = '0';
        render();
    }
    async function search() {
        clear(ui('Checking availability…'));
        const controller = request = new AbortController();
        results.setAttribute('aria-busy','true');
        const args = new URLSearchParams({checkInDate:start.value,checkOutDate:end.value});
        if (by('planId')?.value) for (const id of ['planId','party','ages']) args.set(id,by(id).value);
        const url = new URL(root.dataset.url,location.href);
        args.forEach((v,k)=>url.searchParams.set(k,v));
        try {
            const response = await fetch(url,{signal:controller.signal,cache:'no-store',redirect:'error'});
            if (!response.ok) throw new Error();
            const body = await response.text();
            if (request !== controller) return;
            if (response.headers.get('content-type')?.includes('text/plain')) {
                status.textContent = body;
                return;
            }
            const doc = new DOMParser().parseFromString(body,'text/html');
            const content = doc.querySelector('[data-av-results]');
            if (!content) {
                const alert = doc.querySelector('body > .alert:only-child');
                if (!alert) throw new Error();
                status.textContent = alert.textContent;
                return;
            }
            results.replaceChildren(content);
            cards = Array.from(results.querySelectorAll('.av-grid > article'));
            const rooms = cards.filter(c=>c.dataset.room).length, linked = cards.length-rooms;
            status.textContent = cards.length ? '' : ui('No priced options for this stay.');
            if (!cards.length) return;
            by('avCount').textContent = resource
                ? ui('Rooms') + ' ' + rooms + (linked ? ' · ' + ui('Linked offers') + ' ' + linked : '')
                : rooms+(rooms===1?' room':' rooms') +
                (linked ? ' · '+linked+(linked===1?' linked offer':' linked offers') : '');
            const filters = new Map();
            for (const {dataset:d} of cards) {
                d.filter = d.room ? 'type:'+d.type : 'linked';
                filters.set(d.filter,d.room ? d.label : ui('Linked offers'));
            }
            types.replaceChildren(new Option(ui('All accommodation'),''));
            filters.forEach((label,key)=>types.add(new Option(label,key)));
            tools.hidden = false;
            reset();
        } catch {
            if (request === controller) clear('Unable to check availability. Try again or sign in again.');
        } finally {
            if (request === controller) results.setAttribute('aria-busy','false');
        }
    }
    form.addEventListener('submit',e=>{
        e.preventDefault();
        e.stopImmediatePropagation();
        search();
    },true);
    form.addEventListener('input',e=>{
        if (e.target===currency) return render();
        if (e.target===start && start.value && end.value<=start.value && start.value<'9999-12-31')
            end.value=plus(start.value,1);
        if (by('party')) by('party').disabled=!by('planId').value;
        clear('Stay changed. Check availability again.');
    });
    root.querySelectorAll('.av-short button').forEach(button=>button.onclick=()=>{
        const length = button.dataset.length || (nights()>0 && nights()<=366 ? nights() : 1);
        if (button.dataset.start) start.value=plus(root.dataset.today,+button.dataset.start);
        if (!start.value || start.value>'9998-12-31') start.value=root.dataset.today;
        end.value=plus(start.value,+length);
        clear('Stay changed. Check availability again.');
        form.requestSubmit();
    });
    find.oninput = types.onchange = sort.onchange = render;
    by('avReset').onclick = reset;
    by('avCompact').onclick = e=>e.currentTarget.setAttribute('aria-pressed',root.classList.toggle('compact'));
    if (by('party')) by('party').disabled=!by('planId').value;
    dates();
    if (form.checkValidity()) search();
})();
