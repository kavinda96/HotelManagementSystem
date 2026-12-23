// Same component on the public host and in the protected local rehearsal.
const root=document.querySelector('#booking');
const preview=root.dataset.preview==='true';
root.innerHTML=`
<header><div class="mark" aria-hidden="true">✳</div><strong id="hotel">Reservations</strong>
<small>DIRECT BOOKING</small></header>
<div class="wrap">
<div class="intro"><small id="stage">01 / YOUR STAY</small><h1 tabindex="-1">Plan your stay</h1>
<p id="guide">Choose your dates and guests to see available rates.</p></div>
<div class="layout"><section>
<div role="alert" hidden></div>
<form id="stay" hidden>
<div class="row"><label>Check-in<input type="date" required id="arrival"></label>
<label>Check-out<input type="date" required id="departure"></label></div>
<div id="rooms"></div>
<button type="button" class="link" id="add">+ Add another room</button>
<button>Check availability →</button></form>
<form id="contact" hidden>
<label>Full name<input id="full" autocomplete="name" maxlength="100" required></label>
<div class="row"><label>Email address<input type="email" autocomplete="email" id="email" maxlength="254" required placeholder="name@gmail.com"></label>
<label>Phone number<input type="tel" autocomplete="tel" id="phone" maxlength="30" placeholder="+94 77 123 4567" required></label></div>
<label>Special requests (optional)<textarea id="notes" rows="3" maxlength="500" placeholder="Arrival time, accessibility needs or room preferences"></textarea></label>
<p>We’ll use your email and phone to contact you about this stay. Please leave out card and ID numbers.</p>
<div id="verification" hidden><button type="button" id="send">Email me a code</button>
<label>Verification code<input id="code" autocomplete="one-time-code"></label></div>
<p id="terms"></p>
<label class="agree"><input type="checkbox" required> I’ve reviewed the dates, price and booking terms.</label>
<button id="submit"></button><button class="link" type="button" id="edit">Change stay</button>
</form>
<section id="result" hidden><h2 id="status"></h2><p id="message"></p><strong id="ref"></strong>
<p id="response"></p><button id="accept" hidden>Accept revised offer</button>
<button id="refresh" class="link">Refresh status</button></section>
<div id="challenge"></div><p role="status">Loading hotel…</p>
</section>
<aside><small>STAY SUMMARY</small><h2 id="summary">Your visit</h2>
<div id="details">Select your stay to see a quote.</div>
<p id="price"></p><p id="conditions"></p><p id="help"></p></aside></div></div>`;
const $=selector=>root.querySelector(selector);
const set=(id,text)=>$(id).textContent=text;
const error=$('[role=alert]');
const notice=$('[role=status]');
let hotel,key,current,widget,token,busy=false;
const newKey=()=>Array.from(crypto.getRandomValues(new Uint8Array(32)),b=>b.toString(16).padStart(2,'0')).join('');
const plus=(iso,n)=>new Date(Date.parse(iso)+n*86400000).toISOString().slice(0,10);
const money=(currency,n)=>new Intl.NumberFormat('en',{style:'currency',currency}).format(n);
function warn(message){error.hidden=false;error.textContent=message;error.scrollIntoView({block:'nearest'});}
async function run(task){
  if(busy)return;
  busy=true;error.hidden=true;notice.textContent='Please wait…';
  root.querySelectorAll('form,button').forEach(x=>x.inert=true);
  try{await task();}
  catch(e){warn(e instanceof RangeError?e.message:'We couldn’t verify the result. Retry here or contact the hotel before starting another request.');}
  finally{
    root.querySelectorAll('form,button').forEach(x=>x.inert=false);
    if(notice.textContent==='Please wait…')notice.textContent='';
    busy=false;
  }
}
async function api(op,input={}){
  const headers={'Content-Type':'application/json','Idempotency-Key':key};
  if(preview)headers.RequestVerificationToken=document.querySelector('[name=__RequestVerificationToken]').value;
  const protect=root.dataset.site && ['quotes','booking-requests','verification'].includes(op);
  if(protect && !token)throw new RangeError('Complete the security check below to continue.');
  if(protect)input.challenge=token;
  try{
    const res=await fetch(preview?'/BookingRequests?handler=Customer&op='+encodeURIComponent(op):'/api/public/v1/'+op,
      {method:'POST',headers,body:JSON.stringify(input),cache:'no-store',redirect:'error'});
    if(res.status===429)throw new RangeError('Please wait a minute before trying again.');
    if(res.status===409)throw new RangeError(op==='quotes'?'No matching rate for this stay. Check room capacity or try different dates.':'Please review your details. The quote or availability may have changed.');
    if(res.status===404)throw new RangeError('Online booking or this request is unavailable. Please contact the hotel.');
    if(!res.ok)throw new Error();
    return await res.json();
  }finally{if(protect){token=null;window.turnstile.reset(widget);}}
}
function step(id,title,stage,guide){
  for(const part of ['stay','contact','result'])$('#'+part).hidden=part!==id;
  set('h1',title);set('#stage',stage);set('#guide',guide);$('h1').focus();
}
function addRoom(){
  const area=$('#rooms');
  const room=document.createElement('fieldset');
  room.innerHTML=`<legend></legend><label>Room type<select required></select></label>
  <div class="row"><label>Adults<input type="number" min="1" max="10" required value="1"></label>
  <label>Children<input type="number" min="0" max="10" required value="0"></label></div>
  <div class="ages"></div><button type="button" class="link">Remove room</button>`;
  for(const type of hotel.types)room.querySelector('select').add(new Option(type.name,type.code));
  const child=room.querySelectorAll('input')[1];
  child.oninput=()=>{
    const ages=room.querySelector('.ages');ages.replaceChildren();
    for(let i=1;i<=Math.min(10,+child.value);i++){
      const label=document.createElement('label');label.textContent='Child '+i+' age';
      const input=document.createElement('input');input.type='number';input.min=0;input.max=17;input.required=true;
      label.append(input);ages.append(label);
    }
  };
  function update(){
    [...area.children].forEach((el,i)=>{
      el.querySelector('legend').textContent='Room '+(i+1);
      el.querySelector('button').hidden=area.children.length===1;
    });
    $('#add').hidden=area.children.length>=hotel.rooms;
  }
  room.querySelector('button').onclick=()=>{room.remove();update();};
  area.append(room);update();
}
function summary(data){
  const q=data.quote;
  set('#summary',data.nights+' night'+(data.nights===1?'':'s')+' · '+data.guests+' guest'+(data.guests===1?'':'s'));
  set('#details',[q.stay.arrival+' → '+q.stay.departure,...q.rooms.map((room,i)=>{
    const party=q.stay.rooms[i];
    return room.name+' · '+party.adults+' adult(s) · '+party.children.length+' child(ren)\n'+money(q.stay.currency,room.total);
  })].join('\n\n'));
  set('#price','Total  '+money(q.stay.currency,q.total));
  set('#conditions',[q.cancellation,q.instructions].filter(Boolean).join('\n'));
}
function show(data){
  current=data;summary(data);
  step('result',data.status==='Confirmed'?'Stay confirmed':'Booking details','03 / YOUR REQUEST','Keep your reference and this tab open to check updates.');
  set('#status',data.status);set('#ref','Reference · '+data.reference);
  set('#message',[data.message,data.reason].filter(Boolean).join('\n'));
  set('#response',data.amountRequired?'Required by '+new Date(data.deadline).toLocaleString()+' · '+money(data.quote.stay.currency,data.amountRequired):
    data.status==='Awaiting Confirmation' && data.quote.responseHours?'Expected response within '+data.quote.responseHours+' hours.':'');
  $('#accept').hidden=data.status!=='Review new offer';
}
$('#stay').onsubmit=e=>{
  e.preventDefault();
  run(async()=>{
    const rooms=[...root.querySelectorAll('fieldset')].map(el=>({type:el.querySelector('select').value,
      adults:+el.querySelector('input').value,children:[...el.querySelectorAll('.ages input')].map(x=>+x.value)}));
    key=newKey();
    const stay={arrival:$('#arrival').value,departure:$('#departure').value,currency:hotel.currency,rooms};
    current=await api('quotes',{stay});
    summary(current);
    const q=current.quote;
    step('contact','Your details','02 / REVIEW & REQUEST',q.message);
    $('#verification').hidden=!q.verifyEmail;
    $('#code').required=q.verifyEmail;
    $('#code').value='';
    $('#send').hidden=false;
    $('#contact input[type=checkbox]').checked=false;
    set('#terms',(q.required?'Payment required before confirmation · '+money(stay.currency,q.required)+'\n':'')+'Quote valid until '+new Date(q.validUntil).toLocaleString());
    set('#submit',q.action);
  });
};
$('#edit').onclick=()=>{
  step('stay','Plan your stay','01 / YOUR STAY','Choose dates and guests to check current rates.');
  set('#summary','Your visit');set('#details','Check availability again to update your quote.');set('#price','');set('#conditions','');
};
function guest(){
  const name=$('#full').value.trim(),email=$('#email').value.trim(),phone=$('#phone').value.trim();
  if(!name||!email||!$('#email').validity.valid)throw new RangeError('Enter your full name and a valid email address.');
  if(!/^[+0-9 ()-]+$/.test(phone)||!/^\d{6,15}$/.test(phone.replace(/\D/g,'')))throw new RangeError('Enter a phone number with 6 to 15 digits.');
  return {name,email,phone,notes:$('#notes').value.trim()};
}
$('#send').onclick=()=>run(async()=>{
  if(preview)throw new RangeError('Turn off email verification in the local simulator policy.');
  await api('verification',{guest:guest()});$('#send').hidden=true;notice.textContent='Check your email for the code.';
});
$('#contact').onsubmit=e=>{e.preventDefault();run(async()=>show(await api('booking-requests',{guest:guest(),code:$('#code').value.trim()})));};
$('#refresh').onclick=()=>run(async()=>show(await api('booking-requests/retrieve')));
$('#accept').onclick=()=>run(async()=>show(await api('booking-requests/accept',{version:current.version})));
$('#add').onclick=addRoom;
run(async()=>{
  key=newKey();hotel=await api('availability/search');
  set('#hotel',hotel.hotel);document.title=hotel.hotel+' · Book your stay';
  set('#help','Reservations · '+hotel.contact);
  if(preview)set('header small',root.dataset.email==='yes'?'LOCAL · EMAIL DELIVERY ON':'LOCAL · EMAIL PREVIEW ONLY');
  if(!hotel.types.length)throw new RangeError('No accommodation is available online. Please contact the hotel.');
  const a=$('#arrival'),d=$('#departure');
  a.min=plus(hotel.today,hotel.noticeDays);a.max=plus(hotel.today,hotel.leadDays);
  a.value=a.min;a.onchange=()=>{if(!a.value)return;d.min=plus(a.value,hotel.minimum);d.max=plus(a.value,hotel.maximum);d.value=d.min;};a.onchange();
  addRoom();
  const requested=new URLSearchParams(location.search).get('room');
  if(requested){
    const select=$('#rooms select');
    select.value=requested;
    if(!select.value){
      select.insertBefore(new Option('Choose another room type',''),select.firstChild);
      select.value='';
      warn('This room is no longer listed. Choose another room type.');
    }
  }
  $('#stay').hidden=false;
  if(root.dataset.site){
    const script=document.createElement('script');
    script.src='https://challenges.cloudflare.com/turnstile/v0/api.js?render=explicit';
    script.onload=()=>{widget=window.turnstile.render('#challenge',{sitekey:root.dataset.site,callback:t=>token=t,'expired-callback':()=>token=null});};
    script.onerror=()=>warn('Security check unavailable. Please contact the hotel.');
    document.head.append(script);
  }
});