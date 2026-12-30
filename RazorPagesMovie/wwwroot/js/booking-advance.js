(()=>{
'use strict';
const $=id=>document.getElementById(id);
function prepare(q,reset=false){
 const box=$('advanceBox');
 if(!box)return;
 const toggle=$('takeAdvance'), fields=$('advanceFields'), amount=$('advanceAmount');
 const currency=q.request.currency, cents=Math.round(q.total*100);
 const money=n=>currency+' '+(n/100).toFixed(2);
 $('advanceTotal').textContent=q.pending || (cents>0?'Booking total · '+money(cents):'Select rooms to see the total');
 if(reset || box.dataset.currency!==currency){
 box.dataset.currency=currency;
 toggle.checked=false; amount.value='';
 $('advanceMethod').value='Cash'; $('advanceReference').value='';
 if($('startShift'))$('startShift').checked=false;
 if($('advanceRate'))$('advanceRate').value='';
 }
 amount.max=(cents/100).toFixed(2);
 const fx=currency===box.dataset.fx, shift=box.dataset[currency.toLowerCase()]==='closed';
 if($('advanceFx'))$('advanceFx').hidden=!fx;
 if($('advanceShift'))$('advanceShift').hidden=!shift;
 if($('advanceRate'))$('advanceRate').disabled=!fx;
 if($('startShift'))$('startShift').disabled=!shift;
 const update=()=>{
  fields.hidden=fields.disabled=!toggle.checked;
  const left=cents-Math.round(Number(amount.value)*100);
  $('advanceBalance').textContent=q.pending || (q.request.source && !q.request.sale?.guestPays
   ? 'Guest credit for extras only. Room charges stay with the partner.'
   : left<0?'Advance exceeds the booking total.':'Remaining balance · '+money(left));
 };
 toggle.onchange=amount.oninput=update; update();
}
function readAdvance(){
 if(!$('takeAdvance')?.checked)return null;
 for(const el of $('advanceFields').querySelectorAll('input'))if(!el.reportValidity())return false;
 if(( $('advanceFx') && !$('advanceFx').hidden && !$('advanceRate')) ||
    ( $('advanceShift') && !$('advanceShift').hidden && !$('startShift'))){
  $('advanceBalance').textContent='Complete the payment setup or leave the advance unchecked to book without payment.';
  $('advanceBalance').scrollIntoView({block:'center'});return false;
 }
 return {amount:Number($('advanceAmount').value),method:$('advanceMethod').value,
  reference:$('advanceReference').value.trim(),day:$('advanceBox').dataset.day||null,
  rate:Number($('advanceRate')?.value||0),startShift:!!$('startShift')?.checked};
}
window.bookingAdvance={prepare,read:readAdvance};
const form=$('advanceBox').closest('form');
if(form){
 prepare({request:{currency:$('Reservations_SelectedCurrency').value},total:0});
 form.addEventListener('submit',event=>{
  if(readAdvance()===false){event.preventDefault();event.stopImmediatePropagation();}
 },true);
}
})();
