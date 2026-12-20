// A fresh form per completed hotel day keeps stale tabs from advancing the next one.
(async () => {
    const panel=document.querySelector('[data-accounting-day]');
    const form=panel?.querySelector('form');
    if(!form || form.dataset.started) return;
    if(document.prerendering) await new Promise(resolve=>document.addEventListener('prerenderingchange',resolve,{once:true}));
    form.dataset.started='true';
    const status=panel.querySelector('[role=status]');
    let editing=false;
    document.addEventListener('input',()=>{editing=true;},{once:true});
    try {
        const response=await fetch(form.action,{method:'POST',body:new FormData(form),redirect:'error'});
        if(!response.ok) throw new Error('Night audit unavailable');
        const result=await response.json();
        if(result.closed){
            if(!editing) return location.reload();
            status.textContent='Day closed. Refresh before posting.';
        }else{
            status.textContent=result.message || 'Check Finance before posting.';
        }
    }catch{
        status.textContent='Could not verify the night audit. Refresh before posting.';
    }
})();
