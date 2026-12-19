(() => {
    const root=document.querySelector('.tent');
    const tools=root.querySelector('.tent-tools');
    const search=tools.querySelector('input'), filter=tools.querySelector('select');
    const rows=Array.from(root.querySelectorAll('article'),row=>({
        row, deadline:Number(row.dataset.expiry),
        text:Array.from(row.querySelectorAll('[data-find]'),el=>el.innerText).join(' ').toLowerCase()
    }));
    if(!rows.length) return;
    tools.hidden=false;
    const origin=Number(root.dataset.start)-performance.now();
    function update(){
        const now=origin+performance.now();
        const term=search.value.trim().toLowerCase();
        let count=0;
        for(const {row,deadline,text} of rows){
            const left=deadline-now;
            if(row.dataset.state==='Held' && left<=0){
                row.dataset.state='Expired';
                row.querySelector('.kg-badge').textContent='Expired';
                row.querySelectorAll('form button').forEach(button=>button.disabled=true);
            }
            const active=row.dataset.state==='Held';
            const urgent=active && left<=3600000;
            row.dataset.urgent=String(urgent);
            const minutes=Math.ceil(left/60000);
            row.querySelector('[data-clock]').textContent=active ?
                (minutes>=60?Math.floor(minutes/60)+'h ':'')+(minutes%60)+'m left' : '';
            const match=filter.value==='all'||filter.value===row.dataset.state||(filter.value==='soon'&&urgent);
            row.hidden=!match||!text.includes(term);
            if(!row.hidden) count++;
        }
        tools.querySelector('output').textContent=count+' of '+rows.length;
        root.querySelector('[data-empty]').hidden=count!==0;
    }
    search.oninput=filter.onchange=update;
    tools.querySelector('button').onclick=()=>{search.value='';filter.value='all';update();search.focus();};
    update();
    setInterval(update,15000);
})();