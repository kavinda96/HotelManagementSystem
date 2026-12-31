(()=>{
'use strict';
const el=id=>document.getElementById(id);
const quick=!!el('previewSale'),partner=quick?el('Reservations_ThirdPartyHandlerId'):el('source');
const form=quick?el('previewSale').form:el('editor');
const splitStay=quick && form.querySelector('[name="splitMove"]');
const hasPartner=()=>quick?el('thirdPartyBooking').checked:!!partner.value;
let revision=0, scheduled;
function priceChanged(){
 form.dispatchEvent(new Event('sale-price-updated'));
}
function invalidate(){
 if(!quick)return;
 clearTimeout(scheduled);
 revision++;
 el('saleStamp').value='';
 delete el('saleResult').dataset.total;
 el('saleResult').textContent='';
 priceChanged();
}
function update(){
 const methods=el('priceMethod');
 const externalOption=methods.querySelector('option[value="External"]');
 const allowExternal=hasPartner()?!!partner.value:el('channel').value!=='DIRECT';
 if(externalOption)externalOption.hidden=externalOption.disabled=!allowExternal;
 if(!allowExternal && methods.value==='External'){
   methods.value='Standard';
   el('verified').checked=false;
   el('priceValues').value='';
   el('priceReason').value='';
   el('priceMode').value='Total';
   invalidate();
 }
 const method=el('priceMethod').value,mode=el('priceMode').value;
 el('priceException').hidden=method==='Standard';
 for(const id of ['priceValues','priceMode'])el(id).closest('label').hidden=method==='Complimentary';
 el('verified').closest('label').hidden=method!=='External';
 el('amountHint').textContent=({Rooms:'Comma-separated in room order',Nights:'Room 1 nights, then room 2 nights, separated by commas',Percent:'−10 for 10% off, 5 for 5% more',Change:'-10 to deduct 10, 5 to add 5'})[mode]||'Use a decimal point without thousands separators';
 el('payerBox').hidden=!hasPartner();
 if(!hasPartner())el('guestPays').value='false';
 el('channel').disabled=hasPartner();
 if(hasPartner())el('channel').value='DIRECT';
 el('externalBox').hidden=hasPartner()||el('channel').value==='DIRECT';
 if(el('externalBox').hidden)el('external').value='';
 if(!quick)return;
 el('contractBox').hidden=!!splitStay||!hasPartner();
 if(!hasPartner()){
   partner.value='';
   el('Reservations_BookingReference').value='';
 }
}
function contracts(){
 const select=el('contractId'), matches=[];
 for(const opt of [...select.options].slice(1)){
   const d=opt.dataset;
   opt.disabled=opt.hidden=!(hasPartner()&&d.partner===partner.value&&d.start<=el('checkInDate').value.slice(0,10)&&d.end>=el('checkOutDate').value.slice(0,10));
   if(!opt.disabled)matches.push(opt.value);
 }
 select.value=!splitStay && matches.length===1?matches[0]:'';
}
window.saleInput=()=>({
 channel:el('channel').value,external:el('external').value.trim(),method:el('priceMethod').value,
 mode:el('priceMode').value,values:el('priceValues').value.trim(),reason:el('priceReason').value.trim(),verified:el('verified').checked,guestPays:el('guestPays').value==='true'
});
form.addEventListener('change',e=>{
 if(e.target===el('channel')||e.target===partner||e.target===el('thirdPartyBooking')){
   el('external').value='';
   el('verified').checked=false;
 }
 if(e.target===el('external')||e.target===el('priceValues')||e.target===el('Reservations_BookingReference'))el('verified').checked=false;
 update();
 if(quick && [partner,el('thirdPartyBooking'),el('checkInDate'),el('checkOutDate')].includes(e.target))contracts();
});
update();
if(!quick)form.addEventListener("input",e=>{
 if(["reference","external","priceValues","priceMode","d5"].includes(e.target.id))el("verified").checked=false;
});
if(!quick)return;
contracts();

function queuePreview(){
 clearTimeout(scheduled);
 const sale=window.saleInput();
 if(sale.method==='External'){
   const reference=hasPartner()?el('Reservations_BookingReference').value.trim():sale.external;
   if(!sale.verified||!sale.values||!sale.reason||!reference)return;
 }else if(sale.method!=='Standard')return;
 if(!form.querySelector('[name=SelectedRoomIds]:checked,[name=linkedOffer]:checked,[name=SelectedRoomIds][type=hidden]'))return;
 if(hasPartner()&&!partner.value)return;
 if(sale.method==='Standard'&&!hasPartner()&&el('channel').value==='DIRECT'&&!Number(el('channel').selectedOptions[0]?.dataset.percent))return;
 scheduled=setTimeout(()=>el('previewSale').click(),250);
}
form.addEventListener('change',e=>{
 if(e.target.closest('#commercialPrice,#availableRooms,#thirdPartyFields,#roomAllocation')||['thirdPartyBooking','Reservations_SelectedCurrency'].includes(e.target.id))queuePreview();
});
form.addEventListener('input',e=>{
 if(e.target.closest('#commercialPrice,#availableRooms,#thirdPartyFields,#roomAllocation')||['thirdPartyBooking','checkInDate','checkOutDate','Reservations_SelectedCurrency','Reservations_GuestCount','planId','ages'].includes(e.target.id)){
   if(['priceValues','priceMode','external','Reservations_BookingReference','Reservations_SelectedCurrency'].includes(e.target.id))el('verified').checked=false;
   invalidate();
   if(e.target.id==='priceReason'&&el('priceMethod').value==='External')queuePreview();
 }
});
new MutationObserver(invalidate).observe(el('availableRooms'),{childList:true});
form.previewAccommodationPrice=async()=>{
 clearTimeout(scheduled);
 invalidate();
 const current=revision,out=el('saleResult'),currency=el('Reservations_SelectedCurrency').value;
 if(el('priceMethod').value==='External'){
   const reference=hasPartner()?el('Reservations_BookingReference'):el('external');
   const missing=[
     [reference,'Enter the booking reference from the booking confirmation.'],
     [el('priceValues'),'Enter the confirmed accommodation price.'],
     [el('priceReason'),'Give a short reason for the agreed price.'],
     [el('verified'),'Verify the amount against the external confirmation.']
   ].find(([field])=>field.type==='checkbox'?!field.checked:!field.value.trim());
   if(missing){out.textContent=missing[1];return;}
 }
 out.textContent='Checking price…';
 try{
   const data=new FormData(form);
   for(const field of ['NIN','CustomerName','Country','Mobile','Address','Email'])data.delete('Reservations.'+field);
   for(const field of ['TakeAdvance','Received','PaymentReference','Method','PaymentRate','StartShift'])data.delete(field);
   const result=await fetch('?handler=Price',{method:'POST',body:data});
   const r=await result.json();
   if(current!==revision)return;
   if(r.error){out.textContent=r.error;return;}
   const money=n=>currency+' '+n.toFixed(2);

   out.textContent='Calculated '+money(r.original)+' · Source rate '+money(r.basis)+' · Agreed '+money(r.total);
   const details=document.createElement('details'),title=document.createElement('summary');
   title.textContent='Room nights';details.append(title);
   for(const n of r.lines){
     const line=document.createElement('div');line.textContent=n.room+' · '+n.date+' · '+money(n.gross);details.append(line);
   }
   out.append(details);
   if(!r.stamp)throw new Error('Missing price stamp');
   out.dataset.total=money(r.total);
   el('saleStamp').value=r.stamp;
   priceChanged();
   window.bookingAdvance?.prepare({request:{currency,source:hasPartner()&&el('guestPays').value!=='true'},total:r.total});
   return r.stamp;
 }catch{if(current===revision)out.textContent='Price unavailable. Check availability and try again.';}
};
el('previewSale').onclick=form.previewAccommodationPrice;
})();
