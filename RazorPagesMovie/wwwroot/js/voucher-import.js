import {reviewVoucher} from './voucher-parser.mjs?v=8';

const panel = document.querySelector('#voucherImport');
const get = selector => panel.querySelector(selector);
const field = id => document.getElementById(id);
const words = JSON.parse(field('keeper-si')?.textContent || '{}');
const t = key => words[key] || key;
const status = get('[role=status]');
const partner = get('[data-partner]');
const payer = get('[data-payer]');
const confirm = get('[data-confirm]');
const lead = get('[data-lead]');
const button = get('[data-fill]');
const file = get('input[type=file]');
let draft;
const form = document.querySelector('[data-create-reservation]');
let edited = false;
for (const event of ['input','change']) {
    form.addEventListener(event, e => { if (e.isTrusted) edited = true; });
}

async function readPdf(file) {
    if (!file.size || file.size > 5 * 1024 * 1024) throw new Error();
    const pdf = await import('/orchid/pdf.min.js');
    pdf.GlobalWorkerOptions.workerSrc = '/orchid/pdf.worker.min.js';
    const task = pdf.getDocument({data:new Uint8Array(await file.arrayBuffer()),
        isEvalSupported:false, useSystemFonts:true, maxImageSize:4000000, stopAtErrors:true});
    try {
        const doc = await task.promise;
        if (doc.numPages > 4) throw new Error();
        let text = '';
        for (let page = 1; page <= doc.numPages; page++) {
            const content = await (await doc.getPage(page)).getTextContent();
            text += ' ' + content.items.map(item => item.str+(item.hasEOL?'\n':'')).join(' ');
            if (text.length > 150000) throw new Error();
        }
        if (!text.trim()) throw new Error('no-text');
        return reviewVoucher(text);
    } finally {
        await task.destroy();
    }
}

const keys = Array.from(panel.querySelectorAll('[data-key]'), el=>el.dataset.key);
const input = key=>get('[data-key="'+key+'"]');
const values = ()=>Object.fromEntries(keys.map(key=>[key,input(key).value.trim()]));
const mapHint = get('[data-map-hint]');
const warning = get('[data-warning]');
const routes = get('[data-routes]');
const save = get('[data-save]');
let request=0, checked=false, revision, mapping;
function valid() {
    const v=values();
    const days=(Date.parse(v.departure)-Date.parse(v.arrival))/86400000;
    return partner.value && payer.value && v.guest && v.hotel && v.reference && v.reference.length<=80 &&
        v.room && v.meal && v.currency && days>=1 && days<=366 && /^[1-9]\d?$/.test(v.adults) &&
        +v.adults<=20 && /^\d{1,10}(\.\d{1,2})?$/.test(v.total) && +v.total>0 &&
        (!draft.rates.length || ['arrival','departure','currency','total'].every(k=>v[k]===draft[k]));
}
function ready() {
    button.disabled = !(draft && checked && confirm.checked && valid());
    confirm.disabled = !checked;
    if (!draft) return;
    for (const key of keys) {
        const current=input(key).value;
        const badge=get('[data-confidence="'+key+'"]');
        if (!badge) continue;
        badge.className=(!current && !['category','board','layout','amenity'].includes(key))?'text-danger':'op-hint';
        badge.textContent=t(!current ? (['category','board','layout','amenity'].includes(key)?'Optional':'Required') :
            (key==='category' && mapping?.category===current || key==='meal' && mapping?.meal===current)?'Mapped':
            current!==String(key==='guest'?draft.guests[0]:draft[key]??'')?'Edited':draft.exact?'Matched':'Review');
    }
    warning.textContent=input('hotel').value.trim().toLowerCase()!==panel.dataset.hotel.trim().toLowerCase()
        ? t('Check the hotel before continuing.')+' '+panel.dataset.hotel : '';
}
status.id='voucher-status';
function showMissing(focus=false) {
    const missing = !partner.value ? partner : !input('reference').value.trim() ? input('reference') : null;
    for (const el of [partner,input('reference')]) {
        el.classList.toggle('is-invalid',el===missing);
        el.setAttribute('aria-invalid',String(el===missing));
        el.setAttribute('aria-describedby',status.id);
    }
    status.classList.toggle('text-danger',Boolean(missing));
    if (!missing) return false;
    status.textContent = missing===partner
        ? t('Select the booking source to unlock confirmation.')+' '+(draft.partner||'')
        : t('Enter the booking reference to unlock confirmation.');
    if (focus) {
        missing.focus({preventScroll:true});
        missing.scrollIntoView({block:'center'});
    }
    return true;
}
function invalidate() {
    request++;
    checked=false;
    mapping=null;
    confirm.checked=false;
    mapHint.hidden=save.hidden=true;
    routes.replaceChildren();
    ready();
}
panel.addEventListener('change',e=>{
    if (e.target===lead) input('guest').value=lead.value;
    if (e.target===partner || ['room','board'].includes(e.target.dataset.key)) {
        input('category').replaceChildren(new Option('—',''));
        input('meal').value=draft.meal;
    }
    if (e.target===partner || e.target===lead || e.target===payer || e.target.dataset.key) {
        invalidate();
        if (!showMissing()) status.textContent=t('Check voucher and rooms');
    }
    ready();
});
panel.addEventListener('input',e=>{if(e.target.dataset.key) invalidate();});
function showRoutes(items,v) {
    routes.replaceChildren();
    if (!items) return;
    if (items.some(x=>x.units)) {
        const hint=document.createElement('p');
        hint.textContent=t('Keep this tab open until the split stay receives the voucher.');
        routes.append(hint);
    }
    if (!items.length) routes.textContent=t('No matching combination');
    for (const item of items) {
        const row=document.createElement('div');
        row.className='border-top py-2';
        row.textContent=item.first+' · '+item.category;
        if (item.units) {
            row.append(' → '+item.second+' · '+item.next+' · '+item.move+' ');
            const link=document.createElement('a');
            link.textContent=t('Review split stay')+' ↗';
            link.href=location.pathname+'?'+new URLSearchParams({from:v.arrival,until:v.departure,
                adults:v.adults,splitMove:item.move,units:item.units});
            link.target='_blank';
            link.rel='noopener';
            link.addEventListener('click',()=>beginTransfer(link));
            link.addEventListener('auxclick',e=>{ if (e.button===1) beginTransfer(link); });
            row.append(link);
        }
        routes.append(row);
    }
}
async function review(remember=false) {
    const v=values();
    const version=revision;
    invalidate();
    const id=request;
    if (showMissing(true)) return;
    status.textContent=t('Checking voucher…');
    try {
        // No PDF, guest names, contact details or prices leave the browser during review.
        const body=new URLSearchParams({property:panel.dataset.property,partner:partner.value,
            __RequestVerificationToken:form.querySelector('[name=__RequestVerificationToken]').value});
        for (const k of ['reference','arrival','departure','adults','category','meal','room','board','layout','amenity']) body.set(k,v[k]);
        if (remember) {
            body.set('revision',version);
            body.set('remember','true');
        }
        const response=await fetch('?handler=Voucher',{method:'POST',body});
        if (!response.ok) throw new Error();
        const result=await response.json();
        if (request!==id) return;
        if (remember && result.saved) {
            await review();
            if (checked) status.textContent=t('Partner mapping saved.');
            return;
        }
        if (result.duplicate) {
            status.textContent=t('This source already has a reservation with that reference.');
            return;
        }
        mapping=result.mapping;
        revision=result.revision;
        input('category').replaceChildren(new Option('—',''),...result.types.map(x=>new Option(x.code,x.id)));
        input('category').value=v.category || result.suggested || result.mapping?.category || '';
        if (result.mapping && !v.meal && !draft.meal) input('meal').value=result.mapping.meal;
        showRoutes(result.routes,v);
        mapHint.hidden=save.hidden=!(result.manager && input('category').value && input('meal').value && v.room && v.board);
        checked=true;
        ready();
        status.textContent=t(valid()?'Check the payer, dates, meal and total before confirming.':'Complete the required fields and check dates and total.');
    } catch {
        if (id===request) status.textContent=t('Voucher check failed. Review the fields and retry.');
    }
}
get('[data-check]').addEventListener('click',()=>review());
save.addEventListener('click',()=>review(true));
file.addEventListener('change', async () => {
    invalidate();
    file.after(status);
    status.classList.remove('text-danger');
    draft = null;
    confirm.checked = false;
    payer.value = 'false';
    get('[data-review]').hidden = true;
    ready();
    status.textContent = '';
    if (!file.files.length) return;
    if (file.files[0].size > 5 * 1024 * 1024) {
        status.textContent = t('Select a PDF up to 5 MB.');
        return;
    }
    file.disabled = true;
    status.textContent = t('Reading voucher…');
    try {
        await displayVoucher(await readPdf(file.files[0]));
    } catch (error) {
        if (error.message === 'no-text') status.textContent = t('No readable text found. Select a text PDF or enter the booking manually.');
        else status.textContent = t('Could not verify this voucher. Use a supported text PDF up to 5 MB or enter the booking manually.');
    } finally {
        file.disabled = false;
        file.value = '';
    }
});

function fill(id, value) {
    const input = field(id);
    if (input.type === 'checkbox') input.checked = value;
    else input.value = value;
    for (const event of ['input','change']) input.dispatchEvent(new Event(event,{bubbles:true}));
}

button.addEventListener('click', () => {
    if (!draft || button.disabled || !checked || !valid()) return;
    const d = {...draft,...values()};
    if (edited || field('Reservations_CustomerName').value || field('Reservations_BookingReference').value ||
        field('priceValues').value || form.querySelector('#availableRooms input:checked')) {
        status.textContent = t('Open a fresh Quick booking to avoid replacing existing details.');
        return;
    }
    const splitStay = form.querySelector('[name="splitMove"]');
    if (splitStay && (field('checkInDate').value !== d.arrival ||
        field('checkOutDate').value !== d.departure || +field('Reservations_GuestCount').value !== +d.adults)) {
        status.textContent = t('Voucher dates and guest count must match both segments.');
        return;
    }
    const roomOnly = d.meal === 'RO';
    const plans = Array.from(field('planId')?.options || []).filter(o => !o.disabled && (roomOnly ? /· (ST|RO) v/i : /· BB v/i).test(o.text));
    if (plans.length !== 1) {
        status.textContent = roomOnly ? t('A single active ST or RO room-only plan is required. Enter the booking manually.') : t('A single active BB rate plan is required. Enter the booking manually.');
        return;
    }

    fill('checkInDate',d.arrival);
    fill('checkOutDate',d.departure);
    fill('Reservations_GuestCount',d.adults);
    fill('Reservations_SelectedCurrency',d.currency);
    fill('planId',plans[0].value);
    fill('thirdPartyBooking',true);
    fill('Reservations_ThirdPartyHandlerId',partner.value);
    // A partner agreement and a published plan cannot be combined.
    fill('contractId','');
    fill('Reservations_BookingReference',d.reference);
    fill('Reservations_CustomerName',d.guest);
    fill('guestPays',payer.value);
    fill('priceMethod','External');
    fill('priceMode',d.rates.length ? 'Nights' : 'Total');
    fill('priceValues',d.rates.length ? d.rates.join(',') : d.total);
    fill('priceReason',t('Partner voucher'));
    fill('verified',false);
    for (const control of panel.querySelectorAll('input,select,button')) control.disabled = true;
    status.textContent = t('Draft filled. Select one matching room, verify the price and complete guest details before confirming.');
    if (splitStay) status.textContent = t('Check both rooms against the voucher and verify the price.');
    else window.checkAvailability();
});

async function displayVoucher(d, transfer) {
    get('[data-summary]').textContent = [d.hotel,d.partner,'#'+d.reference,d.arrival+' → '+d.departure,'1 × '+d.room,d.meal].join(' · ');
    get('[data-guests]').textContent = d.guests.join(' · ');
    get('[data-prices]').textContent = d.total ? t('Whole stay total')+' · '+d.currency+' '+d.total : '';
    if (d.rates.length) {
        const breakdown=document.createElement('details');
        const summary=document.createElement('summary');
        summary.textContent=t('Room nights');
        breakdown.append(summary, d.rates.join(' + '));
        get('[data-prices]').append(breakdown);
    }
    get('[data-note]').textContent = d.note;
    lead.replaceChildren(...d.guests.map(name => new Option(name,name)));
    partner.replaceChildren(...Array.from(field('Reservations_ThirdPartyHandlerId').options,
        o => new Option(o.text, o.value)));
    const matches = Array.from(partner.options).filter(o => o.value &&
        o.text.trim().toLowerCase() === d.partner.toLowerCase());
    partner.value = matches.length === 1 ? matches[0].value : '';
    draft = d;
    payer.value = String(Boolean(d.guestPays));
    input('category').replaceChildren(new Option('—',''));
    for (const key of keys) {
        input(key).value = key==='guest' ? lead.value : d[key] ?? '';
        input(key).readOnly = d.rates.length>0 && ['arrival','departure','total'].includes(key);
        input(key).disabled = key==='currency' && d.rates.length>0;
    }
    if (transfer) {
        partner.value=transfer.partner;
        payer.value=transfer.payer;
        lead.value=transfer.lead;
        for (const key of keys) {
            if (key==='category' && transfer.fields[key])
                input(key).add(new Option('—',transfer.fields[key]));
            input(key).value=transfer.fields[key];
        }
    }
    lead.hidden = d.guests.length<2;
    lead.parentElement.hidden = lead.hidden;
    ready();
    status.textContent = t('Verify the printed hotel, guests and nightly prices before continuing.');
    get('[data-review]').hidden = false;
    get('[data-check]').after(status);
    if (!showMissing()) await review();
}

// A random one-use rendezvous transfers the reviewed fields, never the PDF.
// Keep the split tab independent (noopener) and leave no guest data in storage.
function beginTransfer(link) {
    if (!checked || !window.BroadcastChannel || !crypto.randomUUID) return;
    const token = crypto.randomUUID();
    const channel = new BroadcastChannel('voucher-'+token);
    link.hash='voucher='+token;
    const path=link.pathname+link.search;
    const version=request;
    const payload={draft, fields:values(), partner:partner.value, payer:payer.value,
        lead:lead.value, confirmed:confirm.checked && valid()};
    const timer=setTimeout(()=>channel.close(),30000);
    channel.onmessage=({data})=>{
        if (version===request && data?.path===path && data.property===panel.dataset.property &&
            data.actor===panel.dataset.actor && data.actor && data.property) channel.postMessage(payload);
        clearTimeout(timer);
        channel.close();
    };
}

function receiveTransfer() {
    const token=location.hash.match(/^#voucher=([a-f0-9-]{36})$/)?.[1];
    const move=form.querySelector('[name="splitMove"]');
    if (!token || !move || !window.BroadcastChannel) return;
    history.replaceState(history.state,'',location.pathname+location.search);
    panel.open=true;
    status.textContent=t('Checking voucher…');
    const channel=new BroadcastChannel('voucher-'+token);
    const version=request;
    function failed() {
        if (version===request && !draft) status.textContent=t('Voucher unavailable. Import the PDF in this tab.');
    }
    const timer=setTimeout(()=>{channel.close();failed();},10000);
    channel.onmessage=async ({data})=>{
        clearTimeout(timer);
        channel.close();
        if (version!==request || draft || edited) return;
        const v=data.fields;
        const query=new URLSearchParams(location.search);
        const rooms=Array.from(form.querySelectorAll('[name="SelectedRoomIds"]'),el=>el.value).join(',');
        if (v.arrival!==field('checkInDate').value || v.departure!==field('checkOutDate').value ||
            +v.adults!==+field('Reservations_GuestCount').value || move.value!==query.get('splitMove') ||
            rooms!==query.get('units')) return failed();
        await displayVoucher(data.draft,data);
        if (checked && data.confirmed && partner.value===data.partner && payer.value===data.payer &&
            keys.every(key=>input(key).value.trim()===v[key])) {
            confirm.checked=true;
            ready();
            button.click();
        }
    };
    channel.postMessage({path:location.pathname+location.search,property:panel.dataset.property,actor:panel.dataset.actor});
}

receiveTransfer();
