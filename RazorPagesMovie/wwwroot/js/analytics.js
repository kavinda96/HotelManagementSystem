(()=>{
 const host=document.querySelector('[data-reports]');
 if(!host)return;
 for(const date of host.querySelectorAll('input[type=date]'))date.addEventListener('change',()=>host.querySelector('[name=range]').value='custom');
 host.querySelector('[data-print]')?.addEventListener('click',()=>window.print());
 const save=host.querySelector('[data-save]'),link=host.querySelector('[data-favourite]');
 if(!save||!link)return;
 const key='keeper.report.'+host.dataset.reports;
 function restore(){
   const saved=localStorage.getItem(key);
   if(!saved)return;
   const url=new URL(location.pathname,location.origin);
   url.search=saved;
   link.href=url.href;link.hidden=false;
 }
 try{restore();}catch{save.hidden=true;}
 save.addEventListener('click',()=>{
   const values=new URLSearchParams(location.search);
   for(const field of ['search','download','staff','number'])values.delete(field);
   try{localStorage.setItem(key,values.toString());restore();save.textContent='Favourite saved';}
   catch{save.textContent='Browser storage unavailable';}
 });
})();