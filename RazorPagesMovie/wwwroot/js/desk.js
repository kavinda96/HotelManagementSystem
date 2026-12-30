(()=>{
'use strict';
const $=id=>document.getElementById(id), config=JSON.parse($('deskData').textContent);
const input=i=>$('d'+i), value=i=>input(i).value;
const hotelTime=new Intl.DateTimeFormat('en-GB',{
 timeZone:$('desk').dataset.zone,day:'2-digit',month:'short',year:'numeric',
 hour:'2-digit',minute:'2-digit',second:'2-digit',hourCycle:'h23',timeZoneName:'longOffset'
});
// SQL-backed UTC fields can arrive without an ISO offset.
const instant=value=>new Date(/(?:Z|[+-]\d\d:\d\d)$/i.test(value)?value:value+'Z');
const display=value=>hotelTime.format(instant(value));
let ticket, busy=false, version=0;
const msg=t=>$('message').textContent=t;
function stage(index) {
 Array.from($('bookingPath').children).forEach((item,i)=>{
  item.classList.toggle('passed',i<index);
  if(i===index)item.setAttribute('aria-current','step');
  else item.removeAttribute('aria-current');
 });
}
function visit(id){
 const target=$(id);
 target.focus({preventScroll:true});
 target.scrollIntoView({block:'start'});
}
let holdClock, heldTotal;
function showHold(expires,q){
 heldTotal=q.request.currency+" "+q.total.toFixed(2);
 window.bookingAdvance?.prepare(q,true);
 $('heldStatus').classList.remove('elapsed');
 $('heldStatus').querySelector('button')?.remove();
 stage(3);
 $('checkout').hidden=false;
 $('heldLabel').textContent='Held until '+display(expires);
 $('guestHint').textContent='Enter the lead guest’s details and select Confirm booking to finish. Release hold returns the rooms to inventory.';
 const heldId=ticket;
 const tick=()=>{
  if(heldId!==ticket || $('checkout').hidden)return;
  const seconds=Math.max(0,Math.ceil((instant(expires)-Date.now())/1000));
  $('holdTime').textContent=seconds?Math.floor(seconds/60)+':'+String(seconds%60).padStart(2,'0')+' remaining':'Hold time elapsed';
  if(!seconds){
   $('heldStatus').classList.add('elapsed');
   clearInterval(holdClock);
   $('guestHint').textContent='Hold time elapsed. Check reservations before retrying an interrupted confirmation.';
   button($('heldStatus'),'Return to room selection',()=>{
    if(busy || ticket!==heldId)return;
    $('checkout').hidden=true;
    $('editor').hidden=false;
    $('editor').disabled=false;
    reset();
    msg('Recheck availability. If confirmation was interrupted, check reservations before booking again.');
    visit('message');
   });
  }
 };
 clearInterval(holdClock);
 holdClock=setInterval(tick,1000);
 tick();
 visit('heldStatus');
}
function node(parent,tag,text='',style=''){
 const el=document.createElement(tag); el.className=style; el.textContent=text; parent.append(el); return el;
}
function button(parent,title,click){
 const b=node(parent,'button',title,'btn btn-outline-primary me-2 my-1'); b.onclick=click; return b;
}
function options(el,items,first){
 el.replaceChildren();
 if(first) el.add(new Option(first,''));
 items.forEach(i=>el.add(new Option(i.name||i,i.id||i)));
}
options($('preferred'),config.units,'Any');
options($('source'),config.sources,'Direct');
$('source').onchange=()=>{$('reference').disabled=!$('source').value;$('reference').value='';
 const matches=config.agreements.filter(a=>a.source===+$('source').value&&a.start.slice(0,10)<=value(0)&&a.end.slice(0,10)>=value(1));
 options($('agreement'),matches,'None');
 if(matches.length===1)$('agreement').value=matches[0].id;
 syncAgreement();};
for(const date of [input(0),input(1)])date.addEventListener('change',()=>{
 if($('source').value){const ref=$('reference').value;$('source').onchange();$('reference').value=ref;}
});
function agreement(){return config.agreements.find(a=>a.id===$('agreement').value);}
function availablePlans(){
 const a=agreement();
 return config.plans.filter(p=>a?p.id===a.plan:!p.restricted);
}
function syncAgreement(){
 const a=agreement();
 options(input(8),availablePlans(),a?null:'Standard');
 for(const el of [$('allPlans'),$('meal'),input(8)])el.disabled=!!a;
 if(a){input(8).value=a.plan;$('allPlans').checked=false;$('meal').value='';}
 for(const box of $('lines').querySelectorAll('fieldset'))box.updatePlan?.();
}
$('agreement').onchange=syncAgreement;
options(input(5),['USD','LKR']);
const prefill = new URLSearchParams(location.search);
if(prefill.get('fromAvailability')==='1' && ['USD','LKR'].includes(prefill.get('currency'))){
 input(0).value=prefill.get('arrival');
 input(1).value=prefill.get('departure');
 input(5).value=prefill.get('currency');
}
options(input(7),config.types,'Any type');
options(input(8),availablePlans(),'Standard');
options(input(9),[{id:'Price',name:'Lowest total'},{id:'Property',name:'Property priority'},{id:'Nearby',name:'Nearby · same floor if known'},{id:'Fewest',name:'Fewest rooms'},{id:'Same',name:'Least type variation'},{id:'Mixed',name:'Mix types'},{id:'Family',name:'Keep children together'},{id:'Fit',name:'Least unused capacity'},{id:'Preference',name:'Bed layout match'}]);
async function post(op,data,done){
 if(busy)return;
 const start=version;
 const finishProgress=window.pageProgress?.begin();
 busy=true; $('message').setAttribute('aria-busy','true'); msg('Checking…');
 try{
  const body=new URLSearchParams({operation:op,payload:JSON.stringify(data),__RequestVerificationToken:$('desk').querySelector('[name=__RequestVerificationToken]').value});
  const response=await fetch(location.pathname,{method:'POST',body});
  if(response.redirected)throw Error('Sign in again before continuing.');
  if(!response.headers.get('content-type')?.includes('json'))throw Error('Check your session and retry the same action.');
  const result=await response.json();
  if(!response.ok && op==='confirm' && result.field && $('lead'+result.field)){
   msg(result.error);
   return {input:$('lead'+result.field),message:result.error};
  }
  if(!response.ok)throw Error(result.error||'Review your entries.');
  if(start!==version && ['quote','recommend','distribute','linked'].includes(op))return;
  msg(''); if(['hold','release','confirm'].includes(op))window.dispatchEvent(new CustomEvent('holds-changed',{detail:{expires:result.expiresUtc,remove:op!=='hold'}})); done(result);
 }catch(e){msg(e.message);visit('message');}finally{finishProgress?.();busy=false;$('message').removeAttribute('aria-busy');}
}
function ages(){return value(3).trim()?value(3).split(',').map(a=>/^\d+$/.test(a.trim())?Number(a):-1):[];}
function party(){
 const count=i=>Math.max(0,Math.min(100,Math.trunc(+value(i)||0)));
 return [...Array(count(2)).fill('Adult'),...ages().map(a=>'Child '+a),...Array(count(4)).fill('Infant')].map((v,i)=>(i+1)+' · '+v);
}
function remaining(){
 if(!ticket)stage($('lines').childElementCount || $('choices').childElementCount ? 1 : 0);
 Array.from($('lines').children).forEach((box,i)=>box.querySelector('legend').textContent='Room '+(i+1));
 const slots=Array.from($('lines').children,b=>b.read().slots).flat();
 const unique=new Set(slots);
 $('remaining').textContent=(party().length-unique.size)+' unallocated · '+(slots.length-unique.size)+' repeated';
}
function reset(){
 clearInterval(holdClock);
 $('pendingStay').hidden=true;
 queueMicrotask(remaining);
 version++;ticket=null;$('linkedResults').replaceChildren();$('review').replaceChildren();$('choices').replaceChildren();msg('');
 $('party').textContent=party().join('  /  ');
}
function add(line={}){
 queueMicrotask(remaining);
 const box=node($('lines'),'fieldset','','border rounded p-3 mb-2');
 node(box,'legend','','desk-legend');
 const grid=node(box,'div','','row g-2');
 function field(label,tag='select'){
  const e=node(node(grid,'label',label,'col-md-3'),tag,'',tag==='select'?'form-select':'form-control');
  if(tag==='input'){e.type='number';e.min=0;e.value=0;}
  return e;
 }
 const type=field('Accommodation'),room=field('Assignment'),plan=field('Plan'),beds=field('Extra beds','input'),cots=field('Cots','input');
 options(type,config.types);
 if(line.type||value(7))type.value=line.type||value(7);
 function refresh(){
  options(room,config.units.filter(u=>u.type===type.value),'By type');
  box.updatePlan=()=>{
   options(plan,availablePlans().filter(p=>p.types.includes(type.value)),agreement()?null:'Standard');
   plan.disabled=!!agreement();
  };
  box.updatePlan();
 }
 const capacity=node(box,'p','','mt-2 mb-0');
 function describe(){
  const t=config.types.find(x=>x.id===type.value);
  capacity.textContent=t?'Type limits · '+t.adults+' adults · '+t.children+' children · total and equipment checked on review':'No eligible type';
 }
 type.onchange=()=>{refresh();describe();};refresh();describe();
 if(line.room)room.value=line.room;
 plan.value=('plan' in line?line.plan:value(8))||'';
 beds.value=line.beds||0;cots.value=line.cots||0;
 const guests=node(box,'div','','my-2');
 box.draw=()=>{
  guests.replaceChildren(); party().forEach((label,i)=>{
   const e=node(node(guests,'label',label+' ','me-3'),'input');e.type='checkbox';e.value=i+1;
  });
 };
 box.draw();
 const slots=()=>[...guests.querySelectorAll(':checked')].map(e=>+e.value);
 guests.querySelectorAll('input').forEach(e=>e.checked=line.slots?.includes(+e.value)||false);
 box.read=()=>({type:type.value,room:+room.value||null,plan:plan.value||null,beds:+beds.value,cots:+cots.value,slots:slots()});
 button(box,'Duplicate type',()=>{const l=box.read();reset();add({...l,room:null,slots:[]});});
 button(box,'Remove room',()=>{box.remove();reset();});
}
$('editor').oninput=e=>{
 reset();
 if(['d2','d3','d4'].includes(e.target.id))Array.from($('lines').children).forEach(b=>b.draw());
};
$('manual').onclick=()=>{
 if(!$('lines').childElementCount)$('add').click();
 visit('roomSelection');
};
$('add').onclick=()=>{reset();add();};
function request(manual){
 return {sale:window.saleInput?.()??null,agreementId:$('agreement').value||null,source:+$('source').value||null,reference:$('reference').value.trim(),preferredRoom:+$('preferred').value||null,arrival:value(0),departure:value(1),adults:+value(2),ages:ages(),infants:+value(4),currency:value(5),
 quantity:manual?0:+value(6),preferred:value(7)||null,plan:value(8)||null,rank:value(9),access:value(10).trim(),preference:value(11).trim(),
 comparePlans:!manual&&$("allPlans").checked,meal:manual?"":$("meal").value.trim(),commercialOnly:$('commercial').checked,lines:manual?Array.from($('lines').children,b=>b.read()):[]};
}
function render(parent,q){
 const el=node(parent,'article','','border rounded p-3 my-2 text-break');
 const money=n=>q.request.currency+' '+n.toFixed(2);
 node(el,'h3',q.lines.length+' room(s) · '+money(q.total),'h5');
 if(q.pricing)node(el,'p',q.pricing.label+' · '+q.pricing.input.method+' · Calculated '+money(q.pricing.original.reduce((a,b)=>a+b,0))+' · Agreed '+money(q.total));
 if(q.terms)node(el,'p','Trade agreement · '+q.terms.code);
 if(q.request.preferredRoom&&!q.lines.some(l=>l.physical===q.request.preferredRoom))node(el,'p','Preferred room unavailable in this combination.');
 if(q.request.rank==='Nearby')node(el,'p',q.lines.some(l=>!l.zone)?'Some locations unknown.':new Set(q.lines.map(l=>l.zone)).size===1?'Same floor suggested.':'More than one floor or wing. Proximity is not guaranteed.');
 q.lines.forEach(l=>{
  const n=l.nights[0],p=n.plan;
  node(el,'strong',l.name+' · '+(l.input.room?'Exact '+l.number:'Provisional')+' · '+money(l.total));
  node(el,'p',l.input.slots.map(i=>party()[i-1]).join(', ')+' · '+l.input.beds+' extra beds · '+l.input.cots+' cots · '+(p?p.name+' v'+p.version+' · '+p.meals+' · '+p.deposit+' · '+p.cancellation:'Standard'));
  const d=node(el,'details','','mb-2');node(d,'summary','Nightly breakdown · policy v'+l.version);
  l.nights.forEach(x=>node(d,'div',x.date.slice(0,10)+' · '+money(x.gross)+' including tax '+money(x.includedTax)+' · adjustment '+money(x.supplement)+' · tariff v'+x.tariffVersion));
  l.warnings.forEach(w=>node(el,'p',w,'text-warning'));
 });
 return el;
}
$('findLinked').onclick=()=>{
 const query=request(false),results=$('linkedResults');
 results.replaceChildren();
 post('linked',{request:query},offers=>{
  if(!offers.length)node(results,'p','No matching linked offers for this stay.');
  for(const offer of offers){
   const line=node(results,'p','','mt-3');
   node(line,'strong',offer.name+' · '+offer.description+' · '+query.currency+' '+offer.total.toFixed(2));
   const link=node(line,'a','Review in quick booking','btn btn-outline-primary ms-2');
   link.href='/Reserve/Create?'+new URLSearchParams({linked:offer.id,arrival:query.arrival,departure:query.departure,
     adults:query.adults,currency:query.currency});
  }
 });
};
$('distribute').onclick=()=>{
 reset();post('distribute',{request:request(true)},r=>{
  if(!r.choices.length){msg(r.incomplete?'Partial search. Allocate manually.':'No standard distribution fits these rooms. Try changing plans, cots or rooms.');return;}
  $('lines').replaceChildren();r.choices[0].lines.forEach(l=>add(l.input));
  msg('Suggested distribution applied. Review guests before quoting.');
 });
};
function compare(cursor=null,previous=null){
 if(!cursor)reset();
 post('recommend',{request:request(false),cursor},r=>{
 previous?.remove();
 stage(1);
 node($('choices'),'p',(r.incomplete?'Partial search. ':'')+(r.choices.length?'Choose a combination to customise.':'No standard fit found. Try another type, plan or manual allocation.'),'mt-2');
 r.choices.forEach(q=>button(render($('choices'),q),'Use combination',()=>{
  reset();$('lines').replaceChildren();q.lines.forEach(l=>add(l.input));visit('roomSelection');
 }));
 if(!cursor)visit('choices');
 if(r.next){
  const more=button($('choices'),'Show more options',()=>compare(r.next,more));
 }
 });
}
$('recommend').onclick=()=>compare();
function decide(parent,id,line,rule,actions){
 const reason=node(parent,'input','','form-control');reason.placeholder='Reason required';reason.maxLength=400;reason.setAttribute('aria-label','Reason');
 actions.forEach(decision=>button(parent,decision,()=>post('decide',{id,line,rule,decision,reason:reason.value},()=>{msg('Decision recorded. Refresh requests to review.');reason.disabled=true;})));
}
$('audit').onclick=()=>post('history',{},rows=>{
 const el=$('history');el.replaceChildren();node(el,'p','Recent decisions · '+rows.length);
 for(const d of rows){
  const same=x=>x.quoteId===d.quoteId&&x.lineId===d.lineId&&x.ruleCode===d.ruleCode;
  node(el,'strong',d.typeName+' · '+d.arrival.slice(0,10)+' to '+d.departure.slice(0,10)+' · '+d.currency+' '+d.lineTotal+' · '+d.stage);
  node(el,'div','Policy v'+d.policyVersion+' · physical limit '+d.ceiling+' · '+d.beds+' extra beds · '+d.cots+' cots · '+(d.separateApprover?'Independent manager required':'Manager required')+' · expires '+d.expiresUtc+' UTC');
  node(el,'p',display(d.recordedUtc)+' · '+d.actor+' · '+d.decisionName+' · '+d.ruleCode+' · '+d.originalRule+' → '+d.requestedValue+' · '+d.reason+' · quote '+d.quoteId+' · line '+d.lineId);
  if(config.manager&&d.stage==='Quoted'&&d.decisionName==='Requested'&&!rows.some(x=>same(x)&&x.decisionName!=='Requested'))
    decide(el,d.quoteId,d.lineId,d.ruleCode,['Approved','Rejected']);
 }
});
$('quote').onclick=()=>{
 if(busy)return;
 if(!$('lines').childElementCount){msg('Choose a combination or add a room before reviewing.');visit('message');return;}
 reset();post('quote',{request:request(true)},r=>{
 ticket=r.id;
 stage(2);
 node($('review'),'h2',r.quote.request.commercialOnly?'Price estimate':'Review your stay');
 node($('review'),'p',value(0)+' – '+value(1)+' · '+party().length+' guests');
 const el=render($('review'),r.quote);
 const quoteInfo=node(el,'div','','desk-decision');
 node(quoteInfo,'p','Quote expires '+display(r.expiresUtc));
 const reference=node(el,'details');
 node(reference,'summary','Quote reference');
 node(reference,'small',ticket);
 const editButton=button(quoteInfo,'Edit rooms',()=>visit('roomSelection'));
 visit('review');
 if(r.quote.request.commercialOnly){node(quoteInfo,'p','Price only. Clear Price only and review again to check availability.');button(quoteInfo,'Go to price settings',()=>$('commercial').focus());return;}
 node(quoteInfo,'p','Rooms are not reserved yet. Hold all rooms to enter guest details, or use Save as tentative below if the guest needs more time.');
 for(const l of r.quote.lines)for(const x of l.exceptions){
  node(el,'p',l.name+' · '+(l.separateApprover?'Different manager required':'Manager required')+' · physical limit '+l.ceiling+' · '+x.rule+' · '+x.original+' → '+x.requested,'text-danger');
  decide(el,ticket,l.lineId,x.rule,['Requested']);
 }
 $('pendingStay').hidden=false;
 const deadline=$('pendingDeadline'), windowData=r.window;
 deadline.value=windowData?.suggested||'';
 deadline.min=windowData?.earliest||'';
 deadline.max=windowData?.latest||'';
 deadline.disabled=$('savePending').disabled=$('useSuggestion').disabled=$('useLimit').disabled=!windowData;
 $('expiryHint').textContent=windowData
  ? 'Suggested hold based on arrival · '+windowData.hours+' h, capped at '+windowData.latest.replace('T',' ')+' hotel time. You can edit the expiry.'
  : 'No valid expiry remains today. Use immediate confirmation instead.';
 $('useSuggestion').onclick=()=>deadline.value=windowData.suggested;
 $('useLimit').onclick=()=>deadline.value=windowData.latest;
 el.append(quoteInfo);
 const holdButton=button(quoteInfo,'Hold all rooms',()=>{
  if(busy)return;
  $('editor').disabled=true;
  post('hold',{id:ticket},h=>{
   el.querySelectorAll('button').forEach(b=>b.disabled=true);
   $('pendingStay').hidden=true;
   quoteInfo.remove();
   showHold(h.expiresUtc,r.quote);

  }).finally(()=>{if($('checkout').hidden)$('editor').disabled=false;});
 });
 quoteInfo.append(editButton);
 holdButton.classList.replace('btn-outline-primary','btn-primary');
 });
};
$('release').onclick=()=>post('release',{id:ticket},()=>{$('checkout').hidden=true;$('editor').disabled=false;reset();$('editor').hidden=false;msg('Hold released.');visit('message');});
$('confirm').onclick=async ()=>{
 if(busy || !ticket)return;
 const contact={};
 for(const k of ['Name','Document','Country','Address','Mobile','Email'])contact[k]=$('lead'+k).value.trim()||null;
 const advance=window.bookingAdvance?.read()??null;
 if(advance===false)return;
 const held=ticket;
 if(!await window.reviewBooking(contact.Name,value(0),value(1),heldTotal))return;
 if(busy || ticket!==held || $('heldStatus').classList.contains('elapsed')){
  msg('Check the room hold before confirming.');visit('message');return;
 }
 let invalid;
 window.bookingProgress(true);
 try {
 invalid=await post('confirm',{id:ticket,contact,advance},r=>{
  clearInterval(holdClock);
  stage(4);
  ticket=null;
  $('checkout').hidden=true;msg('Confirmed reservation #'+r.reservationId);
  if(advance)node($('message'),'a',' View payment').href='/Billing?id='+r.reservationId+'#folio';
  node($('message'),'a',' View reservations').href='/Reserve';
  visit('message');
 });
 } finally {
  window.bookingProgress(false);
  if(invalid){
   const {input,message}=invalid;
   input.setAttribute('aria-invalid','true');
   const hint=$(input.id+'Error') || node(input.parentElement,'span','','text-danger');
   hint.textContent=message;
   hint.id=input.id+'Error';
   input.setAttribute('aria-describedby',hint.id);
   input.addEventListener('input',()=>{
    hint.remove();
    input.removeAttribute('aria-invalid');
    input.removeAttribute('aria-describedby');
   },{once:true});
   visit(input.id);
  }else visit('message');
 }
};
$('savePending').onclick=()=>{
 if(!$('pendingDeadline').reportValidity())return;
 const read=id=>$('pending'+id).value.trim();
 const tentative={guest:read('Guest'),contactInfo:read('Contact'),reason:read('Reason'),deadline:read('Deadline')};
 if(!ticket || Object.values(tentative).some(x=>!x)){msg('Complete the guest, contact, reason and hotel deadline.');return;}
 $('editor').disabled=true;
 post('tentative',{id:ticket,tentative},()=>location.assign('/Reserve/Tentative'))
   .finally(()=>{$('editor').disabled=false;});
};
reset();
if($('resumeDesk')){
 const saved=JSON.parse($('resumeDesk').textContent);
 if(!saved.id){msg('Hold ended or unavailable. Check current availability.');return;}
 ticket=saved.id;
 const q=saved.quote,r=q.request;
 [r.arrival.slice(0,10),r.departure.slice(0,10),r.adults,r.ages.join(','),r.infants,r.currency].forEach((v,i)=>input(i).value=v);
 $('editor').hidden=true;
 const summary=render($('review'),q);
 node(summary,'p',r.arrival.slice(0,10)+' – '+r.departure.slice(0,10));
 showHold(saved.expiresUtc,q);

}else if(prefill.get('tentative')==='1' || prefill.get('allocate')==='1'){
 const tentative=prefill.get('tentative')==='1';
 $('pendingStay').open=tentative;
 input(2).value=prefill.get('adults')||1;
 input(3).value=new URLSearchParams(location.hash.slice(1)).get('ages')||'';
 reset();
 const units=prefill.getAll('unit').map(id=>config.units.find(u=>String(u.id)===id));
 const plan=prefill.get('plan')||null;
 if(units.length && units.every(Boolean) && (!plan || availablePlans().some(p=>p.id===plan))){
  units.forEach(u=>add({type:u.type,room:u.id,plan,slots:units.length===1?party().map((_,i)=>i+1):[]}));
  msg(tentative?'Check guest assignments and review the quote to save a tentative stay.':
   'Check booking source and price, distribute guests across the selected rooms, then review the quote.');
 }else msg('Check room and plan eligibility, then choose a combination and review the quote.');
}
})();