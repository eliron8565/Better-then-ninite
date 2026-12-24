// Grouped catalog. One card per category, long categories start collapsed.
(function(){
  const VISIBLE=matchMedia('(max-width:560px)').matches?5:8;
  const BROWSERS='Web Browsers';
  const browserCategories=['Popular Browsers','Privacy Browsers','Gaming Browsers','Alternative Browsers','AI Browsers'];
  const categoryOrder=[BROWSERS,'Messaging','Media','Gaming','Documents & Office','Utilities','Development','Design & Imaging','Security','Privacy & Security','Compression','File Sharing','File Managers','Linux Gaming & Compatibility','Audio & Sound','Minecraft','AI & Local Models','AI Agents','Drivers','Runtimes'];
  const expanded=new Set();

  const categoryOf=app=>browserCategories.includes(app.category)?BROWSERS:app.category;
  const isManual=app=>{const p=app.pkg[platform];return p?.type==='url'||String(p).startsWith('url:');};
  const inOrder=names=>[...categoryOrder.filter(c=>names.includes(c)),...names.filter(c=>!categoryOrder.includes(c)).sort()];
  const query=()=>(document.querySelector('#searchInput')?.value||'').trim().toLowerCase();

  const appCard=app=>`<label class="app-row ${selected.has(app.key)?'selected':''}" title="${app.desc.replace(/"/g,'&quot;')}"><input type="checkbox" data-key="${app.key}" ${selected.has(app.key)?'checked':''}><span class="app-icon">${logoMarkup(app)}</span><span class="app-info"><strong>${app.name}</strong></span>${isManual(app)?'<span class="manual-tag" title="Opens the official download page. You install it yourself.">Manual</span>':''}</label>`;

  window.renderNav=function(){
    const nav=document.querySelector('#categoryNav');if(!nav)return;
    const counts={};for(const app of availableApps()){const c=categoryOf(app);counts[c]=(counts[c]||0)+1;}
    nav.innerHTML=inOrder(Object.keys(counts)).map(cat=>`<button class="category-link" data-category="${cat}" type="button"><span>${cat}</span><span class="category-count">${counts[cat]}</span></button>`).join('');
    markActive();
  };
  function markActive(){
    document.querySelectorAll('.category-link').forEach(b=>{const on=b.dataset.category===activeCategory;b.classList.toggle('active',on);b.setAttribute('aria-pressed',String(on));});
    setText('#catalogTitle',activeCategory==='all'?'All apps':activeCategory);
  }

  window.renderApps=function(){
    const catalog=document.querySelector('#catalog');if(!catalog)return;
    const q=query();
    // A search always covers the whole catalog, whichever category was open.
    if(q&&activeCategory!=='all'){activeCategory='all';markActive();}
    const mode=platform==='windows'?(document.querySelector('#installModeFilter')?.value||'all'):'all';
    const byName=document.querySelector('#sortSelect')?.value==='name';
    const groups={};
    for(const app of availableApps()){
      const cat=categoryOf(app);
      if(activeCategory!=='all'&&cat!==activeCategory)continue;
      if(q&&!`${app.name} ${app.category} ${app.desc}`.toLowerCase().includes(q))continue;
      if(mode!=='all'&&(mode==='manual')!==isManual(app))continue;
      (groups[cat]??=[]).push(app);
    }
    const names=inOrder(Object.keys(groups));
    catalog.innerHTML=names.map(cat=>{
      const list=groups[cat].sort((a,b)=>(byName?0:b.popular-a.popular)||a.name.localeCompare(b.name));
      const full=q||activeCategory!=='all'||expanded.has(cat)||list.length<=VISIBLE+1;
      // Selected apps stay visible even in a collapsed category.
      const shown=full?list:list.filter((a,i)=>i<VISIBLE||selected.has(a.key));
      const more=list.length-shown.length;
      const toggle=q||activeCategory!=='all'||list.length<=VISIBLE+1?'':expanded.has(cat)?`<button type="button" class="group-toggle" data-group="${cat}" aria-expanded="true">Show fewer</button>`:more?`<button type="button" class="group-toggle" data-group="${cat}" aria-expanded="false">Show ${more} more</button>`:'';
      return `<section class="app-group"><h2>${cat}</h2><div class="app-group-list">${shown.map(appCard).join('')}</div>${toggle}</section>`;
    }).join('');
    catalog.classList.toggle('single',names.length===1);
    document.querySelector('#emptyState')?.classList.toggle('hidden',names.length>0);
    setText('#emptyText',q?`No apps match “${document.querySelector('#searchInput').value.trim()}”.`:'No apps match this filter.');
  };

  // Delegated once, so ticking an app does not rebuild the list or lose your place.
  document.querySelector('#catalog')?.addEventListener('change',e=>{
    const input=e.target.closest('input[data-key]');if(!input)return;
    if(input.checked)selected.add(input.dataset.key);else selected.delete(input.dataset.key);
    input.closest('.app-row').classList.toggle('selected',input.checked);
    saveSelection();updateSelectionBar();
  });
  document.querySelector('#catalog')?.addEventListener('click',e=>{
    const b=e.target.closest('.group-toggle');if(!b)return;
    const cat=b.dataset.group;expanded.has(cat)?expanded.delete(cat):expanded.add(cat);
    renderApps();
    [...document.querySelectorAll('.group-toggle')].find(x=>x.dataset.group===cat)?.focus({preventScroll:true});
  });
  document.querySelector('.category-strip')?.addEventListener('click',e=>{
    const b=e.target.closest('.category-link');if(!b)return;
    activeCategory=b.dataset.category;
    const search=document.querySelector('#searchInput');if(search)search.value='';
    markActive();renderApps();
    const top=document.querySelector('.browse');if(top&&top.getBoundingClientRect().top<0)top.scrollIntoView({block:'start'});
  });

  renderNav();
  renderApps();
})();
