(() => {
    const root = document.querySelector('#planner');
    const today = root.querySelector('th.now');
    if (today) {
        const clock = new Intl.DateTimeFormat('en-GB', {
            timeZone:root.dataset.zone, hourCycle:'h23', hour:'2-digit', minute:'2-digit',
            year:'numeric', month:'2-digit', day:'2-digit'
        });
        function tick() {
            const {year,month,day,hour,minute} = Object.fromEntries(
                clock.formatToParts(new Date()).map(part=>[part.type,part.value]));
            if ([year,month,day].join('-') !== root.dataset.today) {
                delete root.dataset.clock;
                today.querySelector('small').textContent = 'Refresh dates';
                return;
            }
            today.dataset.clock = root.dataset.clock = hour+':'+minute;
            root.style.setProperty('--hotel-time', ((Number(hour)*60+Number(minute))/1440*100)+'%');
        }
        tick();
        setInterval(tick,30000);
    }
    const form = root.querySelector('#dates');
    const start = form.elements.startDate, end = form.elements.endDate;
    const iso = d => d.toISOString().slice(0,10);
    const add = (d,n) => new Date(+d+n*86400000);
    const first = start.valueAsDate, last = end.valueAsDate;
    const days = Math.round((last-first)/86400000)+1;
    const month = first.getUTCDate()===1 && add(last,1).getUTCDate()===1 && days<=31;
    function go(date,span) {
        const a = new Date(+date);
        if (span==='month') a.setUTCDate(1);
        const b = new Date(+a);
        if (span==='month') b.setUTCMonth(a.getUTCMonth()+1,0);
        else b.setUTCDate(b.getUTCDate()+Number(span)-1);
        const url = new URL(location.href);
        url.search = new URLSearchParams({startDate:iso(a),endDate:iso(b)});
        location.assign(url);
    }
    root.querySelectorAll('[data-span]').forEach(button=>{
        const span = button.dataset.span;
        button.setAttribute('aria-pressed',String(span===(month?'month':String(days))));
        button.onclick=()=>go(first,span);
    });
    root.querySelectorAll('[data-step]').forEach(button=>button.onclick=()=>{
        const step=Number(button.dataset.step);
        const date=step ? add(first,step*days) : new Date(root.dataset.today);
        if (step && month) date.setUTCFullYear(first.getUTCFullYear(),first.getUTCMonth()+step,1);
        go(date,month?'month':days);
    });
    form.oninput=()=>{
        end.min=start.value;
        if(start.valueAsDate) end.max=iso(add(start.valueAsDate,92));
    };
    form.oninput();
    const query=root.querySelector('#findRoom'), type=root.querySelector('#category');
    function filter(){
        const term=query.value.trim().toLowerCase();
        let count=0;
        for(const group of root.querySelectorAll('tbody')){
            let visible=false;
            for(const row of group.querySelectorAll('[data-unit]')){
                row.hidden=!!(type.value && type.value!==group.dataset.type) ||
                    !(row.dataset.unit.toLowerCase().includes(term) ||
                    [...row.querySelectorAll('[data-guest]')].some(a=>a.dataset.guest.toLowerCase().includes(term)));
                if (!row.hidden) {visible=true;count++;}
            }
            group.hidden=!visible;
        }
        root.querySelector('#noRooms').hidden=count>0;
    }
    query.oninput=type.onchange=filter;
    filter();
    const expand=root.querySelector('#expand');
    expand.hidden=!document.fullscreenEnabled;
    expand.onclick=()=>document.fullscreenElement ? document.exitFullscreen() : root.requestFullscreen();
    document.addEventListener('fullscreenchange',()=>expand.textContent=document.fullscreenElement?'Exit full screen':'Full screen');
    const dialog=root.querySelector('dialog');
    dialog.querySelector('button').onclick=()=>dialog.close();
    root.addEventListener('click',e=>{
        const link=e.target.closest('a[data-ref]');
        if(!link || e.ctrlKey || e.metaKey || e.shiftKey) return;
        e.preventDefault();
        const data=link.dataset;
        dialog.querySelector('.kg-lead').dataset.status=data.state;
        dialog.querySelectorAll('[data-key]').forEach(el=>el.textContent=data[el.dataset.key]);
        const rooms=dialog.querySelector('.kg-rooms');
        rooms.replaceChildren();
        for(const item of root.querySelectorAll('a[data-ref="'+data.ref+'"]')){
            const tag=document.createElement('span');
            tag.textContent=item.dataset.room+(item.dataset.product?' · '+item.dataset.product:'');
            rooms.append(tag);
        }
        const billing=dialog.querySelector('#openStay');
        if(billing) billing.href=link.href;
        dialog.showModal();
        dialog.scrollTop=0;
    });
})();