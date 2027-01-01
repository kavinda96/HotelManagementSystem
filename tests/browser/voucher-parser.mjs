import {test} from 'node:test';
import assert from 'node:assert/strict';
import {parseVoucher, sameVoucherHotel} from '../../RazorPagesMovie/wwwroot/js/voucher-parser.mjs';

const report = `NEW RESERVATION Hotel: Sample Inn Firm: Address: Ceylon Experiences
1 room(s) Room: Res.No: 999 Reservation date: 12/12/2026
Check-in date: Check-out date: Market: 01.01.2027 03.01.2027 Meal: BB Nights: 2
Standard A/C 2Adl Accom.type: Net price: 2*30.00 = 60 USD
Res.No Age Clients names 999 TEST ONE 30 01.01.1997 MR 999 TEST TWO 30 01.01.1997 MR Pax: 2`;
const order = `Aitken Spence Travels RESERVATION VOUCHER 888 Tour No: 888
Pax Name(s): MR SAMPLE ONE (DOB 01.01.1997) No of Adult(s)/Child(ren)/Infant(s): 1/0/0
Check In 01/02/2027 Check Out 03/02/2027 Hotel: Example Room Type: Twin Meal: Bed and Breakfast Price: 45.00 USD
01.02.2027 - 02.02.2027 (nights count 1) Room: Twin 25.00 USD * 1 nights = 25.00 USD
02.02.2027 - 03.02.2027 (nights count 1) Room: Twin 20.00 USD * 1 nights = 20.00 USD
Total price: 45.00 USD`;
test('single room reports preserve both guests',()=>{
    for(const company of ['Exotic Holidays International','Ceylon Experiences']){
        const d=parseVoucher(report.replace('Ceylon Experiences',company));
        assert.equal(d.partner,company);
        assert.deepEqual(d.guests,['TEST ONE','TEST TWO']);
        assert.equal(d.total,'60.00');
    }
});
test('split prices retain order and day-first dates',()=>{
    assert.deepEqual(parseVoucher(order).rates,['25.00','20.00']);
    assert.equal(parseVoucher(order).arrival,'2027-02-01');
});
test('reject gaps, inconsistent money, unknown layouts, mixed bookings and unsupported parties',()=>{
    for(const s of ['',order.replace('02.02.2027 -','01.02.2027 -'),order.replace('45.00','40.00'),
        order.replace('1/0/0','1/1/0'),report+report,report.replace('1 room','2 room'),
        report.replace('60 USD','50 USD'),report.replace('Pax: 2','Pax: 1')]){
        assert.throws(()=>parseVoucher(s));
    }
});

test('column-ordered Ceylon room-only special reconciles references, guests and charges',()=>{
    const text = 'Net price: Res.No 123 30 01.01.1997 123 31 01.01.1996 Firm: Ceylon Experiences Address: Example NEW RESERVATION Sample Hotel TEL: FAX: 1 room(s) Standard A/C 2Adl 123 01/01/2027 1:00:00 PM 01.02.2027 RO 09.02.2027 8 Example 8*25.00 [Special] = 200 USD Clients names Age Manager: Example MRS TEST ONE MR TEST TWO Pax: 2';
    const d=parseVoucher(text);
    assert.equal(d.meal,'RO');
    assert.deepEqual(d.guests,['TEST ONE','TEST TWO']);
    assert.deepEqual(d.rates,Array(8).fill('25.00'));
    assert.equal(d.total,'200.00');
    assert.equal(parseVoucher(order).meal,'BB');
    for (const bad of ['123 30','200 USD','09.02.2027','2Adl',' RO '])
        assert.throws(()=>parseVoucher(text.replace(bad,'invalid')));
});

test('a single net total can stand alone without inventing nightly prices',()=>{
    const text=report.replace('2*30.00 = 60 USD','60.01 USD');
    assert.equal(parseVoucher(text).total,'60.01');
    assert.deepEqual(parseVoucher(text).rates,[]);
    assert.throws(()=>parseVoucher(text.replace('Nights: 2','Nights: 3')));
    assert.throws(()=>parseVoucher(text+' Net price: 50 USD'));
});

import {reviewVoucher} from '../../RazorPagesMovie/wwwroot/js/voucher-parser.mjs';
const flexible = 'Agency: Example Travel\nHotel: Test Inn\nTour No: EX-789\nGuest: Test Guest\nFrom: 05/02/2027\nUntil: 07/02/2027\nAdults: 2\nRoom type: Sea view\nBoard: EP\nAgreed amount: LKR 12,500.00';
test('label aliases produce editable suggestions with explicit currency',()=>{
    const d=reviewVoucher(flexible);
    assert.equal(d.reference,'EX-789');
    assert.equal(d.arrival,'2027-02-05');
    assert.equal(d.meal,'RO');
    assert.equal(d.total,'12500.00');
    assert.equal(d.currency,'LKR');
    assert.equal(d.exact,false);
    assert.equal(reviewVoucher(flexible.replace('LKR ','')).total,'');
    assert.equal(reviewVoucher(flexible+'\nPayment by: Guest').guestPays,true);
});
test('fallback never rescues failed reconciliation, duplicate vouchers or cancellations',()=>{
    for(const v of [report.replace('60 USD','55 USD'),flexible+'\nRooms: 2',flexible+'\nCancelled', flexible+'\n'+flexible,flexible+'\nNet price: USD 30'])
        assert.throws(()=>reviewVoucher(v));
});

test('voucher hotel formatting is advisory and distinct properties still trigger review', () => {
    for (const name of ['Blue Sky Hotel', 'BLUE-SKY', 'Hotel BlueSky', 'blue sky']) {
        assert.ok(sameVoucherHotel(name, 'Hotel Blue Sky'));
    }
    assert.ok(sameVoucherHotel("Rita’s Hotel", 'Hotel Ritas'));
    for (const name of ['', 'Hotel', 'Blue Sky North', 'Ritas Hotel']) {
        assert.equal(sameVoucherHotel(name, 'Hotel Blue Sky'), false);
    }
});
