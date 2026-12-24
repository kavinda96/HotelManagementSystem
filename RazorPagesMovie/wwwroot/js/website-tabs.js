(() => {
  const menu=document.querySelector('[data-website-links]');
  if(!menu)return;
  const editor=document.querySelector('[data-site-editor]');
  const tabs=menu.querySelectorAll('[data-web-target]');
  function openPanel(key){
    for(const tab of tabs){
      const active=tab.dataset.webTarget===key;
      tab.classList.toggle('active',active);
      if(active)tab.setAttribute('aria-current','page');
      else tab.removeAttribute('aria-current');
    }
    editor.hidden=!['content','rooms'].includes(key);
    for(const el of document.querySelectorAll('[data-web-panel]'))
      el.hidden=el.dataset.webPanel!==key;
  }
  for(const tab of tabs)tab.addEventListener('click',event=>{
    if(event.ctrlKey||event.metaKey||event.shiftKey||event.altKey)return;
    event.preventDefault();
    openPanel(tab.dataset.webTarget);
    history.replaceState(history.state,'',tab.href);
  });
  editor.addEventListener('invalid',event=>{
    if(editor.querySelector(':invalid')!==event.target)return;
    openPanel(event.target.closest('[data-web-panel]').dataset.webPanel);
    for(let parent=event.target.parentElement;parent!==editor;parent=parent.parentElement)
      if(parent.tagName==='DETAILS')parent.open=true;
  },true);
})();