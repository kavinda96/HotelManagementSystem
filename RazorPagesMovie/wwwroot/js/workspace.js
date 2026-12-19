(()=>{
 const groups=[...document.querySelectorAll('.keeper-menu details[data-section]')];
 for(const group of groups){
   const key='keeper.nav.'+group.dataset.section;
   try{
     const saved=localStorage.getItem(key);
     if(saved!==null && !group.classList.contains('current-section')) group.open=saved==='open';
   }catch{}
   group.addEventListener('toggle',()=>{
     try{localStorage.setItem(key,group.open?'open':'closed');}catch{}
     for(const other of groups)if(other.dataset.section===group.dataset.section && other.open!==group.open)other.open=group.open;
   });
 }
 const trail=document.querySelector('.keeper-trail');
 const active=document.querySelector('.keeper-menu [aria-current=page]');
 if(trail && active){
   const title=document.querySelector('main h1, main h2')?.textContent.trim();
   const group=active.closest('details').dataset.section;
   trail.textContent=group+' / ';
   const link=active.cloneNode(true);
   link.removeAttribute('aria-current');
   trail.append(link);
   if(title && title.toLowerCase()!==active.textContent.trim().toLowerCase())trail.append(' / '+title);
   trail.hidden=false;
 }
 const bar=document.getElementById('mainnavbar');
 if(bar && window.ResizeObserver)new ResizeObserver(()=>document.documentElement.style.setProperty('--bar',bar.offsetHeight+'px')).observe(bar);
})();