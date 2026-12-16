(()=>{
 const link=document.getElementById('myHolds');
 if(!link)return;
 async function refresh(){
  if(document.hidden)return;
  try{
   const response=await fetch(link.href+'?countOnly=true',{cache:'no-store'});
   if(response.ok&&!response.redirected)link.querySelector('span').textContent='('+(await response.json()).count+')';
  }catch{link.querySelector('span').textContent='';}
 }
 window.addEventListener('pageshow',refresh);
 window.addEventListener('holds-changed',refresh);
 document.addEventListener('visibilitychange',refresh);
 const start=performance.now();
 const cards=[...document.querySelectorAll('article[data-left]')];
 function tick(){
  for(const card of cards){
   const secs=Math.ceil((Number(card.dataset.left)-performance.now()+start)/1000);
   const timer=card.querySelector('[data-timer]');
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