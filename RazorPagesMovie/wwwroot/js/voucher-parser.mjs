// Only accept layouts where the printed dates, party, any nightly breakdown and totals reconcile.
function check(ok) {
    if (!ok) throw new Error('Unsupported or inconsistent voucher');
}
function date(raw) {
    const [day, month, year] = raw.split(/[./]/);
    const iso = [year, month, day].join('-');
    check(new Date(iso).toISOString().slice(0, 10) === iso);
    return iso;
}
const cents = value => Math.round(Number(value) * 100);

export function parseVoucher(text) {
    const s = text.replace(/\s+/g, ' ').trim();
    check(s.length < 100000 && !/\b(cancelled|cancellation request|amended|amendment)\b/i.test(s));
    const read = pattern => {
        const match = s.match(pattern);
        check(match);
        return match[1].trim();
    };
    const aitken = /Aitken Spence Travels/i.test(s);
    check((s.match(/RESERVATION VOUCHER|NEW RESERVATION/gi) || []).length === 1);
    let meal = 'BB', partner, reference, hotel, room, arrival, departure, adults, guests, total, note = '';
    const rates = [];
    let totalOnlyNights;
    if (aitken) {
        partner = 'Aitken Spence Travels';
        reference = read(/RESERVATION VOUCHER (\d+)/i);
        check(reference === read(/Tour No: (\d+)/i) && /Meal: Bed and Breakfast/i.test(s));
        hotel = read(/Hotel: (.*?) Room Type:/i);
        room = read(/Room Type: (.*?) Meal:/i);
        arrival = date(read(/Check In (\d\d\/\d\d\/\d{4})/i));
        departure = date(read(/Check Out (\d\d\/\d\d\/\d{4})/i));
        adults = +read(/Infant\(s\): (\d+)\/0\/0\b/i);
        guests = [...read(/Pax Name\(s\): (.*?) No of Adult/i)
            .matchAll(/\b(?:MR|MRS|MS|MISS) ([^()]{1,100}) \(DOB/gi)].map(m => m[1]);
        total = cents(read(/Total price: (\d+\.\d\d) USD/i));
        check(total === cents(read(/ Price: (\d+\.\d\d) USD/i)));
        let cursor = arrival;
        const segments = s.split(/(?=\d\d\.\d\d\.\d{4} - \d\d\.\d\d\.\d{4} \(nights count )/i).slice(1);
        for (const segment of segments) {
            const [, start, end, count] = segment.match(/^(\S+) - (\S+) \(nights count (\d+)\)/i);
            const prices = [...segment.matchAll(/Room: (.*?) (\d+\.\d\d) USD \* (\d+) nights? = (\d+\.\d\d) USD/g)];
            check(prices.length === 1);
            const [, type, rate, nights, subtotal] = prices[0];
            check(type === room && date(start) === cursor && nights === count && +count <= 366);
            cursor = date(end);
            check(Date.parse(cursor) - Date.parse(date(start)) === +count * 86400000);
            check(cents(rate) * +count === cents(subtotal));
            rates.push(...Array(+count).fill(cents(rate)));
        }
        check(cursor === departure);
    } else if (/Firm: Ceylon Experiences .*NEW RESERVATION/i.test(s)) {
        // This export prints the labels and guest reference rows before the booking values.
        partner = 'Ceylon Experiences';
        const rows = read(/Net price: Res\.No (.*?) Firm: Ceylon Experiences/i);
        const booking = s.match(/NEW RESERVATION (.+?) TEL: .*?FAX: .*?1 room\(s\) (.+?) (\d+)Adl (\d+) \d{2}\/\d{2}\/\d{4} (?:\d{1,2}:\d\d:\d\d [AP]M )?(\d\d\.\d\d\.\d{4}) (RO|BB) (\d\d\.\d\d\.\d{4}) (\d+) [\p{L} .'-]{1,100} (?:\d\d:\d\d )?(?:(\d+)\*(\d+\.\d\d) (?:\[Special\] )?= )?(\d+(?:\.\d\d)?) USD Clients names Age Manager: (.*?) Pax: (\d+)$/u);
        check(booking && (s.match(/\d+ room\(s\)/g)||[]).length === 1);
        const [, property, type, party, id, start, board, end, nights, count, rate, sum, names, pax] = booking;
        hotel = property;
        room = type;
        reference = id;
        meal = board;
        arrival = date(start);
        departure = date(end);
        adults = +party;
        check(adults === +pax && (count === undefined || count === nights) && +nights <= 366);
        if (!count) totalOnlyNights = +nights;
        const people = [...rows.matchAll(/(\d+) (\d+) (\d\d\.\d\d\.\d{4})/g)];
        check(people.map(m=>m[0]).join(' ') === rows && people.length === adults &&
            people.every(m=>m[1] === reference && +m[2] >= 18));
        guests = names.split(/\b(?:MRS|MR|MS|MISS)\s+/).slice(1).map(name=>name.trim());
        check(guests.every(name=>name.length > 0 && name.length <= 100));
        if (count) rates.push(...Array(+count).fill(cents(rate)));
        total = cents(sum);
    } else {
        partner = read(/Address: (Ceylon Experiences|Exotic Holidays International)\b/i);
        check(/\b1 room\(s\) Room:/i.test(s) && /Meal: BB /i.test(s));
        reference = read(/Res\.No: (\d+)/i);
        hotel = read(/Hotel: (.*?) Firm:/i);
        const dates = s.match(/Check-out date: [^\d]{0,100}(\d\d\.\d\d\.\d{4}) (\d\d\.\d\d\.\d{4})/i);
        arrival = date(dates[1]);
        departure = date(dates[2]);
        room = read(/Nights: \d+ (?:Arrival time: \d\d:\d\d )?(.+?) \d+Adl Accom\.type:/i);
        adults = +read(/(\d+)Adl Accom/i);
        check(adults === +read(/Pax: (\d+)/i));
        guests = [...read(/Clients names (.*?) Pax:/i).matchAll(/(\d+) ([^\d]{1,100}) \d+ \d\d\.\d\d\.\d{4}/g)]
            .map(m => { check(m[1] === reference); return m[2]; });
        const [, count, rate, sum] = s.match(/Net price: (?:(\d+)\*(\d+\.\d\d) (?:\[Cont: [^\]]+\] )?= )?(\d+(?:\.\d\d)?) USD/i);
        const nights = +read(/Nights: (\d+)/i);
        check((s.match(/Net price:/gi)||[]).length === 1 && nights <= 366);
        if (!count) totalOnlyNights = nights;
        else check(+count === nights);
        if (count) rates.push(...Array(+count).fill(cents(rate)));
        total = cents(sum);
        note = s.match(/Note: (.*?) Res\.No/i)?.[1] || '';
    }
    const duration = totalOnlyNights ?? rates.length;
    check(adults > 0 && adults === guests.length && duration > 0 && duration <= 366);
    check(Date.parse(departure) - Date.parse(arrival) === duration * 86400000);
    check(Number.isSafeInteger(total) && total > 0 && (totalOnlyNights || rates.reduce((a,b) => a+b, 0) === total));
    return {meal, partner, reference, hotel, room, arrival, departure, adults, guests, note,
        rates:rates.map(n => (n / 100).toFixed(2)), total:(total / 100).toFixed(2)};
}

// Unfamiliar layouts produce suggestions only. Never recover a failed reconciliation
// by taking just the last amount from a known template.
export function reviewVoucher(text) {
    const clean = text.replace(/[ \t]+/g,' ').trim();
    check(clean.length < 100000 && !/\b(cancelled|canceled|cancellation request|amended|amendment|void)\b/i.test(clean));
    try {
        const d = parseVoucher(clean);
        return {...d, board:d.meal, currency:'USD', exact:true,
            guestPays:/\b(?:guest pays|pay at (?:hotel|property))\b/i.test(clean)};
    } catch {
        check(!/NEW\s+RESERVATION[\s\S]*?Res\.No:|RESERVATION\s+VOUCHER\s+\d+[\s\S]*Tour No:|Net price:\s*Res\.No\s+\d+/i.test(clean));
    }
    check((clean.match(/NEW RESERVATION|RESERVATION VOUCHER/gi)||[]).length<=1);
    const labels = {
        partner:'partner|agency|tour operator|travel agent|booked by',
        hotel:'hotel(?: name)?|property(?: name)?|accommodation',
        reference:'(?:booking|reservation|confirmation|voucher|tour|res\\.?) ?(?:no\\.?|number|id|ref(?:erence)?|#)|reference',
        arrival:'check[ -]?in(?: date)?|arrival(?: date)?|from',
        departure:'check[ -]?out(?: date)?|departure(?: date)?|until',
        adults:'adults?|pax|occupancy', guest:'(?:lead |primary )?guest(?: name)?|name of guest|client name',
        room:'room(?: type| category)?|accommodation type', board:'meal(?: plan)?|board(?: basis)?|rate plan',
        total:'(?:whole stay |grand |booking |net |stay )?total(?: amount| price)?|net (?:price|amount)|agreed amount',
        rooms:'(?:number of )?rooms', children:'children|infants', nights:'nights|number of nights',
        payer:'payment responsibility|payer|payment by'
    };
    const keys = Object.entries(labels);
    const marker = new RegExp('(?:^|\\s)('+keys.map(([,v])=>v).join('|')+')[ \\t]*[:=][ \\t]*','gi');
    const hits = [...clean.matchAll(marker)];
    const data = {};
    for (const [i,hit] of hits.entries()) {
        const key = keys.find(([,v])=>new RegExp('^(?:'+v+')$','i').test(hit[1]))[0];
        const value = clean.slice(hit.index+hit[0].length,hits[i+1]?.index).trim().split(/\r?\n/)[0].trim();
        check(!(key in data) || (key!=='reference' && data[key]===value));
        data[key]=value;
    }
    check(Object.keys(data).length>=3 && (data.reference || data.hotel || data.guest));
    check((!data.rooms || /^1$/.test(data.rooms)) && (!data.children || /^0$/.test(data.children)));
    const day = raw => {
        if (/^\d{4}-\d\d-\d\d$/.test(raw)) return date(raw.split('-').reverse().join('.'));
        if (/^\d\d[./-]\d\d[./-]\d{4}$/.test(raw)) return date(raw.replaceAll('-','.'));
        return '';
    };
    function suggestedDate(value) {
        try { return day(value); } catch { return ''; }
    }
    const arrival=suggestedDate(data.arrival), departure=suggestedDate(data.departure);
    if (arrival && departure && data.nights)
        check(Date.parse(departure)-Date.parse(arrival)===Number(data.nights)*86400000);
    const amount = data.total?.match(/^(?:(USD|LKR) )?(\d{1,3}(?:,\d{3})+|\d+)(?:\.(\d{2}))?(?: (USD|LKR))?$/i);
    const money = amount && Boolean(amount[1])!==Boolean(amount[4]) && !/\d\s*[*×]|nightly rate|per night/i.test(clean);
    const board=data.board||'';
    return {exact:false,partner:data.partner||'',hotel:data.hotel||'',reference:data.reference||'',
        room:data.room||'',board,arrival,departure,adults:/^\d{1,2}$/.test(data.adults)?+data.adults:'',
        guests:[data.guest||''],rates:[],note:'',guestPays:/guest pays|pay at (?:hotel|property)|^guest$/i.test(data.payer||'') ||
            /\b(?:guest pays|pay at (?:hotel|property))\b/i.test(clean),
        meal:/^(RO|EP|room only)$/i.test(board)?'RO':/^(BB|B&B|bed (?:and|&) breakfast)$/i.test(board)?'BB':'',
        currency:money?(amount[1]||amount[4]).toUpperCase():'',
        total:money?amount[2].replaceAll(',','')+'.'+(amount[3]||'00'):''};
}

// Advisory only. Property identity always comes from the active workspace.
export function sameVoucherHotel(printed, active) {
    function key(name) {
        return (name || '').normalize('NFKC').toLowerCase()
            .replace(/^\s*hotel\b|\bhotel[\s.,]*$/gu, '')
            .replace(/[\p{P}\s]/gu, '');
    }
    const expected = key(active);
    return !!expected && key(printed) === expected;
}
