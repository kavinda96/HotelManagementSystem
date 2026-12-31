import {parseVoucher} from './voucher-parser.mjs';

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
const button = get('button');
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
            text += ' ' + content.items.map(item => item.str).join(' ');
            if (text.length > 150000) throw new Error();
        }
        if (!text.trim()) throw new Error('no-text');
        return parseVoucher(text);
    } finally {
        await task.destroy();
    }
}

function ready() {
    button.disabled = !(draft && confirm.checked && partner.value && payer.value && lead.value);
}
panel.addEventListener('change', ready);
file.addEventListener('change', async () => {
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
        const d = await readPdf(file.files[0]);
        get('[data-summary]').textContent = [d.hotel,d.partner,'#'+d.reference,d.arrival+' → '+d.departure,'1 × '+d.room,d.meal].join(' · ');
        get('[data-guests]').textContent = d.guests.join(' · ');
        get('[data-prices]').textContent = t('Whole stay total')+' · USD '+d.total+
            (d.rates.length ? ' = '+d.rates.join(' + ') : '');
        get('[data-note]').textContent = d.note;
        lead.replaceChildren(...d.guests.map(name => new Option(name,name)));
        partner.replaceChildren(...Array.from(field('Reservations_ThirdPartyHandlerId').options,
            o => new Option(o.text, o.value)));
        const matches = Array.from(partner.options).filter(o => o.value &&
            o.text.trim().toLowerCase() === d.partner.toLowerCase());
        partner.value = matches.length === 1 ? matches[0].value : '';
        draft = d;
        status.textContent = t('Verify the printed hotel, guests and nightly prices before continuing.');
        get('[data-review]').hidden = false;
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
    if (!draft || button.disabled) return;
    if (edited || field('Reservations_CustomerName').value || field('Reservations_BookingReference').value ||
        field('priceValues').value || form.querySelector('#availableRooms input:checked')) {
        status.textContent = t('Open a fresh Quick booking to avoid replacing existing details.');
        return;
    }
    const splitStay = form.querySelector('[name="splitMove"]');
    if (splitStay && (field('checkInDate').value !== draft.arrival ||
        field('checkOutDate').value !== draft.departure || +field('Reservations_GuestCount').value !== draft.adults)) {
        status.textContent = t('Voucher dates and guest count must match both segments.');
        return;
    }
    const roomOnly = draft.meal === 'RO';
    const plans = Array.from(field('planId')?.options || []).filter(o => !o.disabled && (roomOnly ? /· (ST|RO) v/i : /· BB v/i).test(o.text));
    if (plans.length !== 1) {
        status.textContent = roomOnly ? t('A single active ST or RO room-only plan is required. Enter the booking manually.') : t('A single active BB rate plan is required. Enter the booking manually.');
        return;
    }
    const d = draft;
    fill('checkInDate',d.arrival);
    fill('checkOutDate',d.departure);
    fill('Reservations_GuestCount',d.adults);
    fill('Reservations_SelectedCurrency','USD');
    fill('planId',plans[0].value);
    fill('thirdPartyBooking',true);
    fill('Reservations_ThirdPartyHandlerId',partner.value);
    // A partner agreement and a published plan cannot be combined.
    fill('contractId','');
    fill('Reservations_BookingReference',d.reference);
    fill('Reservations_CustomerName',lead.value);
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
