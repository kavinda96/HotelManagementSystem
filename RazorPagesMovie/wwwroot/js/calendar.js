(() => {
    const resource = document.getElementById('keeper-si');
    const labels = JSON.parse(resource?.textContent || '{}');
    const ui = key => labels[key] || key;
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
                today.querySelector('small').textContent = ui('Refresh dates');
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
    const preference = 'keeper.calendar.span.' + root.dataset.planView;
    if (!location.search && !location.hash) {
        try {
            const saved = localStorage.getItem(preference);
            if (['7','14','month'].includes(saved) && saved !== (month?'month':String(days)))
                go(first, saved, true);
        } catch { /* Browser storage is optional. */ }
    }
    function go(date,span,replace=false) {
        const a = new Date(+date);
        if (span==='month') a.setUTCDate(1);
        const b = new Date(+a);
        if (span==='month') b.setUTCMonth(a.getUTCMonth()+1,0);
        else b.setUTCDate(b.getUTCDate()+Number(span)-1);
        const url = new URL(location.href);
        url.search = new URLSearchParams({startDate:iso(a),endDate:iso(b)});
        if (replace) location.replace(url); else location.assign(url);
    }
    root.querySelectorAll('[data-span]').forEach(button=>{
        const span = button.dataset.span;
        button.setAttribute('aria-pressed',String(span===(month?'month':String(days))));
        button.onclick=()=>{
            try { localStorage.setItem(preference,span); } catch {}
            go(first,span);
        };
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
    const summary=root.querySelector('.night-summary');
    const preview=document.createElement('div');
    preview.className='plan-preview';
    preview.hidden=true;
    root.append(preview);
    function hidePreview(){ preview.hidden=true; }
    function showPreview(e) {
        const link=e.target.closest('a[data-ref]');
        if(!link || e.pointerType==='touch') return;
        const d=link.dataset;
        preview.textContent=[d.guest,ui('Room')+' '+d.room,d.status,d.arrive+' → '+d.leave,d.duration,d.source].filter(Boolean).join(' · ');
        preview.hidden=false;
        const rect=link.getBoundingClientRect();
        preview.style.left=Math.max(8,Math.min(rect.left,innerWidth-preview.offsetWidth-8))+'px';
        preview.style.top=(rect.bottom+preview.offsetHeight+10<innerHeight ? rect.bottom+6 : Math.max(8,rect.top-preview.offsetHeight-6))+'px';
    }
    root.addEventListener('pointerover',showPreview);
    root.addEventListener('focusin',showPreview);
    for(const event of ['pointerout','focusout','click','keydown','scroll'])
        root.addEventListener(event,hidePreview,true);
    window.addEventListener('scroll',hidePreview);
    window.addEventListener('resize',hidePreview);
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
        const dates = root.querySelectorAll('[data-free-count]');
        const free = Array(dates.length).fill(0);
        for (const row of root.querySelectorAll('tr[data-unit]:not([hidden])')) {
            row.querySelectorAll('[data-open-night]').forEach((cell,i) => {
                cell.classList.toggle("desk-weekend",dates[i]?.parentElement.dataset.weekend === "yes");
                if (cell.dataset.openNight === 'yes') free[i]++;
            });
        }
        dates.forEach((el,i) => {
            if (el.dataset.past === "yes") return;
            el.textContent = ui('Free') + ' ' + free[i];
            el.title = ui('Check availability before booking');
        });
        root.querySelector('#noRooms').hidden=count>0;
        if(summary) {
            const open=root.querySelectorAll('tr[data-unit]:not([hidden]) [data-open-night=yes]').length;
            summary.textContent=resource ? 'කාමර '+count+' · අද සිට ලබාගත හැකි කාමර රාත්‍රී '+open+' · වෙන්කිරීමට පෙර තහවුරු කරන්න' : count+(count===1?' room':' rooms')+' shown · '+open+
                ' open room nights from today in view · Confirm availability before booking';
        }
    }
    query.oninput=type.onchange=filter;
    filter();
    const expand=root.querySelector('#expand');
    expand.hidden=!document.fullscreenEnabled;
    expand.onclick=()=>document.fullscreenElement ? document.exitFullscreen() : root.requestFullscreen();
    document.addEventListener('fullscreenchange',()=>expand.textContent=document.fullscreenElement?ui('Exit full screen'):ui('Full screen'));
    const dialog=root.querySelector('dialog');
    let dragging, highlighted;
    function clearDrop() {
        highlighted?.classList.remove('cal-target');
        highlighted=null;
    }
    root.addEventListener('dragstart',event=>{
        const link=event.target.closest('a[data-move]');
        if(!link) return;
        hidePreview();
        dragging=link;
        event.dataTransfer.clearData();
        event.dataTransfer.setData('text/plain',link.closest('tr').dataset.unit);
        event.dataTransfer.effectAllowed='move';
    });
    root.addEventListener('dragover',event=>{
        if(!dragging) return;
        const row=event.target.closest('tr[data-room-id]');
        if(row!==highlighted) clearDrop();
        if(!row || row.contains(dragging)) return;
        event.preventDefault();
        event.dataTransfer.dropEffect='move';
        highlighted=row;
        row.classList.add('cal-target');
    });
    root.addEventListener('dragend',()=>{ clearDrop(); dragging=null; });
    root.addEventListener('drop',event=>{
        if(!dragging) return;
        event.preventDefault();
        const row=event.target.closest('tr[data-room-id]');
        const link=dragging;
        dragging=null;
        clearDrop();
        if(!row || row.contains(link)) return;
        const url=new URL(link.dataset.move,location.href);
        url.searchParams.set('destination',row.dataset.roomId);
        location.assign(url);
    });

    const refresh=root.querySelector('#planRefresh');
    if(refresh && root.dataset.watch==='yes'){
        const signature=plan=>JSON.stringify([plan.dataset.today,
            ...Array.from(plan.querySelectorAll('tr[data-unit],.stay,[data-open-night]'),
                el=>[el.dataset.unit,el.dataset.ref,el.dataset.version,el.dataset.state,el.dataset.openNight,
                     el.matches('.stay') ? el.textContent : '',el.dataset.guest,el.dataset.room,el.dataset.arrive,el.dataset.leave,el.getAttribute('style')])]);
        const baseline=signature(root);
        let lastInput=Date.now(), checking=false;
        for(const name of ['pointerdown','keydown','wheel','input'])
            document.addEventListener(name,()=>lastInput=Date.now(),{passive:true});
        refresh.onclick=()=>location.reload();
        setInterval(async()=>{
            if(document.hidden || checking || !refresh.hidden || dragging || dialog.open) return;
            checking=true;
            try{
                const response=await fetch(location.href,{cache:'no-store',redirect:'error',signal:AbortSignal.timeout(15000)});
                if(!response.ok) throw new Error();
                const plan=new DOMParser().parseFromString(await response.text(),'text/html').querySelector('#planner');
                if(!plan) throw new Error();
                if(signature(plan)===baseline) return;
                if(!document.hidden && !dragging && !query.value && !type.value && !document.fullscreenElement &&
                    document.activeElement===document.body && !document.querySelector('dialog[open],details[open],.modal.show') &&
                    Date.now()-lastInput>20000 && start.value===iso(first) && end.value===iso(last) &&
                    root.dataset.planView==='calendar' && !root.querySelector('tr[data-unit]')?.classList.contains('kp-offpage'))
                    location.reload();
                else refresh.hidden=false;
            }catch{
                refresh.textContent=ui('Updates paused · Refresh');
                refresh.hidden=false;
            }finally{ checking=false; }
        },30000);
    }
    root.addEventListener('contextmenu',event => {
        const stay = event.target.closest('a[data-ref]');
        if (!stay || event.shiftKey) return;
        event.preventDefault();
        hidePreview();
        stay.click();
    });
    dialog.querySelector('button').onclick=()=>dialog.close();
    root.addEventListener('click',e=>{
        const link=e.target.closest('a[data-ref]');
        if(!link || e.ctrlKey || e.metaKey || e.shiftKey) return;
        e.preventDefault();
        const data=link.dataset;
        if (window.openKeeperStay && !document.fullscreenElement) {
            window.openKeeperStay(data.ref, link);
            return;
        }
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
        const inspect=dialog.querySelector('#inspectStay');
        if(inspect){
            const url=new URL(inspect.href);
            url.searchParams.set('id',data.ref);
            inspect.href=url;
        }
        const move=dialog.querySelector('#moveStay'), amend=dialog.querySelector('#amendStay');
        const partner=data.partner==='yes';
        const warning=dialog.querySelector('#partnerWarning');
        if(warning) warning.hidden=!partner;
        if(move){
            move.hidden=false;
            move.setAttribute('aria-disabled',String(!data.move));
            if(data.move) move.href=data.move;
            else move.removeAttribute('href');
            const message=dialog.querySelector('#moveReason');
            if(message) message.hidden=!!data.move;
        }
        const controls=dialog.querySelectorAll('[data-direction]');
        const reason=dialog.querySelector('#amendReason');
        const eligible=!!amend && data.amend==='yes';
        const earliest=data.arrival?[root.dataset.today,iso(add(new Date(data.transfer || data.arrival),1))].sort().pop():'';
        if(reason) reason.textContent=!eligible?data.reason:earliest>=data.departure?ui('No earlier checkout is available.'):'';
        if(amend){
            amend.reset();
            amend.hidden=true;
            amend.elements.Id.value=data.ref;
            amend.elements.Revision.value=data.version || '';
        }
        for(const button of controls){
            const extend=button.dataset.direction==='Extend';
            button.disabled=!eligible || (!extend && earliest>=data.departure);
            button.setAttribute('aria-pressed','false');
            button.onclick=()=>{
                const fields=amend.elements;
                for(const item of controls) item.setAttribute('aria-pressed',String(item===button));
                fields.Direction.value=button.dataset.direction;
                const date=fields.Departure, payer=fields.Payer, note=fields.Reason;
                date.min=extend?iso(add(new Date(data.departure),1)):earliest;
                date.max=iso(add(new Date(extend?data.arrival:data.departure),extend?366:-1));
                date.value=extend?date.min:date.max;
                payer.closest('label').hidden=!extend;
                payer.querySelector('[value="Partner"]').disabled=!partner;
                payer.value=extend && partner?'':'Guest';
                payer.onchange=()=>{
                    note.required=partner || payer.value==='Free';
                    note.closest('label').hidden=!note.required;
                    if(!note.required) note.value='';
                };
                payer.onchange();
                amend.hidden=false;
                date.focus();
                amend.scrollIntoView({block:'nearest'});
            };
        }
        const history=dialog.querySelector('#stayHistory');
        if(history) history.href=link.href+'#history';
        dialog.showModal();
        dialog.scrollTop=0;
    });
})();