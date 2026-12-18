(()=>{
 const link=document.getElementById('myHolds');
 const start=performance.now();
 const deadlines=(link?.dataset.durations || '').split(',').filter(Boolean).map(n=>Date.now()+Number(n));
 function refresh(){
  if(!link)return;
  const count=deadlines.filter(d=>d>Date.now()).length;
  link.hidden=count===0;
  link.querySelector('span').textContent='('+count+')';
 }
 if(link) window.addEventListener('holds-changed',event=>{
  const {expires,remove}=event.detail;
  const at=Date.parse(expires);
  if(!Number.isFinite(at))return;
  if(remove){
   const index=deadlines.findIndex(d=>Math.abs(d-at)<5000);
   if(index>=0)deadlines.splice(index,1);
  }else deadlines.push(at);
  refresh();
 });
 window.addEventListener('pageshow',refresh);
 document.addEventListener('visibilitychange',refresh);
 if(link)setInterval(refresh,5000);
 const cards=[...document.querySelectorAll('article[data-left]')];
 function tick(){
  for(const card of cards){
   const secs=Math.ceil((Number(card.dataset.left)-performance.now()+start)/1000);
   const timer=card.querySelector('[data-timer]');
   const urgency=secs<=0?'expired':secs<=120?'soon':'active';
   if(card.dataset.urgency!==urgency)card.dataset.urgency=urgency;
   if(secs<=0){
    if(timer.textContent!=='Expired'){
     timer.textContent='Expired';
     card.querySelectorAll('a,details').forEach(el=>el.hidden=true);
     refresh();
    }
   }else timer.textContent=Math.floor(secs/60)+':'+String(secs%60).padStart(2,'0')+' left';
  }
 }
 tick();
 if(cards.length)setInterval(tick,1000);
})();