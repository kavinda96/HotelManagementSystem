// Only accept layouts where the printed dates, party, nightly breakdown and totals reconcile.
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
    let partner, reference, hotel, room, arrival, departure, adults, guests, total, note = '';
    const rates = [];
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
        const [, count, rate, sum] = s.match(/Net price: (\d+)\*(\d+\.\d\d) (?:\[Cont: [^\]]+\] )?= (\d+(?:\.\d\d)?) USD/i);
        check(+count === +read(/Nights: (\d+)/i) && +count <= 366);
        rates.push(...Array(+count).fill(cents(rate)));
        total = cents(sum);
        note = s.match(/Note: (.*?) Res\.No/i)?.[1] || '';
    }
    check(adults > 0 && adults === guests.length && rates.length > 0 && rates.length <= 366);
    check(Date.parse(departure) - Date.parse(arrival) === rates.length * 86400000);
    check(Number.isSafeInteger(total) && total > 0 && rates.reduce((a,b) => a+b, 0) === total);
    return {partner, reference, hotel, room, arrival, departure, adults, guests, note,
        rates:rates.map(n => (n / 100).toFixed(2)), total:(total / 100).toFixed(2)};
}
