// Simple flow: curated sets, undo, and a plain "download, then do this" dialog.
(function(){
  const one=s=>document.querySelector(s);
  // Short, hand-picked sets. Keys missing on the current system are skipped.
  const SETS={
    essentials:['google-chrome','vlc-media-player','7-zip','libreoffice','bitwarden','pdf24-creator','everything','spotify'],
    gaming:['steam','discord','epic-games-launcher','heroic-games-launcher','obs-studio','visual-c-redistributable-2015-2022-x64','lutris','protonup-qt','gamemode'],
    student:['google-chrome','libreoffice','zoom','obsidian','thunderbird','pdf24-creator','7-zip'],
    developer:['visual-studio-code','git','python-3','node-js-lts','github-desktop','docker-desktop','postman'],
    creator:['obs-studio','gimp','krita','blender','inkscape','audacity','handbrake']
  };
  const chosenApps=()=>availableApps().filter(a=>selected.has(a.key));
  const isManual=app=>{const p=app.pkg[platform];return p?.type==='url'||String(p).startsWith('url:');};
  const plural=n=>`${n} app${n===1?'':'s'}`;
  const onPhone=/Android|iPhone|iPad/i.test(navigator.userAgent);

  // ---- toast with undo
  let timer;
  function toast(message,undo){
    const box=one('#toast');clearTimeout(timer);box.replaceChildren(document.createTextNode(message));
    if(undo){const b=document.createElement('button');b.type='button';b.textContent='Undo';b.onclick=()=>{undo();box.classList.remove('show');};box.append(b);}
    box.classList.add('show');timer=setTimeout(()=>box.classList.remove('show'),undo?7000:3500);
  }
  window.appforgeToast=message=>toast(message);
  function refresh(){saveSelection();renderApps();updateSelectionBar();}
  function change(edit,message){
    const before=[...selected];edit();refresh();
    toast(message,()=>{selected.clear();before.forEach(k=>selected.add(k));refresh();});
  }

  window.applyPreset=function(name){
    const available=new Set(availableApps().map(a=>a.key));
    const add=(SETS[name]||[]).filter(k=>available.has(k)&&!selected.has(k));
    if(!add.length)return toast('Everything in this set is already selected.');
    change(()=>add.forEach(k=>selected.add(k)),`Added ${plural(add.length)}.`);
  };
  one('#clearSelection')?.addEventListener('click',()=>change(()=>selected.clear(),'Selection cleared.'));
  one('#resetFilters')?.addEventListener('click',()=>{one('#searchInput').value='';one('#installModeFilter').value='all';activeCategory='all';renderNav();renderApps();});
  document.addEventListener('keydown',e=>{
    if(e.key==='/'&&!e.ctrlKey&&!e.metaKey&&!e.altKey&&!e.target.closest('input,select,textarea,dialog')&&!document.body.classList.contains('af-intro-active')){e.preventDefault();one('#searchInput').focus();}
  });

  // ---- download dialog
  const STEPS={
    windows:['Open the file you downloaded. Do not rename it, because its name holds your app list.',
      'Windows may say the publisher is unknown, because the installer is not signed yet. <a href="https://github.com/eliron8565/Better-then-ninite/blob/main/SECURITY.md" target="_blank" rel="noopener">How to check the file</a>',
      'Stay online while your apps install. You can keep using your PC.'],
    linux:['Allow the downloaded AppImage to run: open its Properties and turn on “Executable”.','Open it and choose “Install selected apps”.','Stay online until it finishes.'],
    mac:['Open the ZIP, then open AppForge. macOS may ask you to confirm, because the app comes from the internet.','Choose “Install selected apps”. Homebrew must already be installed.','Stay online until it finishes.']
  };
  function fillDialog(){
    const chosen=chosenApps(),manual=chosen.filter(isManual);
    if(!chosen.length){one('#reviewDialog').close();return;}
    setText('#dialogTitle',`Your ${plural(chosen.length)} for ${platformNames[platform]}`);
    one('#selectedList').innerHTML=chosen.map(a=>`<span class="selected-pill"><span class="mini-logo">${logoMarkup(a)}</span>${a.name}<button type="button" data-remove="${a.key}" aria-label="Remove ${a.name}">×</button></span>`).join('');
    const note=one('#platformNote');note.hidden=!manual.length;
    note.textContent=manual.length?`${manual.map(a=>a.name).join(', ')}: AppForge can only open the official download page. You finish ${manual.length===1?'this one':'these'} yourself.`:'';
    one('#phoneNote').hidden=!onPhone;
    one('#downloadScript').hidden=onPhone;one('.next').hidden=onPhone;
    setText('#downloadScript','Download installer');setText('#nextTitle','What to do next');
    one('.next').classList.remove('done');
    one('#nextSteps').innerHTML=STEPS[platform].map(s=>`<li>${s}</li>`).join('');
  }
  window.reviewBundle=function(){
    if(!chosenApps().length)return;
    fillDialog();const d=one('#reviewDialog');if(!d.open)d.showModal();d.querySelector('.dialog-card').scrollTop=0;
  };
  one('#selectedList')?.addEventListener('click',e=>{
    const b=e.target.closest('[data-remove]');if(!b)return;
    selected.delete(b.dataset.remove);refresh();fillDialog();
    one('#linuxPackageManager')?.dispatchEvent(new Event('change')); // refreshes the command text
    one('#selectedList [data-remove]')?.focus();
  });
  one('#reviewDialog')?.addEventListener('click',e=>{if(e.target===e.currentTarget)e.currentTarget.close();});
  one('#reviewDialog')?.addEventListener('click',e=>{if(e.target.id==='loadSetup')fillDialog();});
  one('#copyPhoneLink')?.addEventListener('click',e=>appforgeCopy(appforgeShareUrl(),e.currentTarget));
  document.addEventListener('appforge:downloaded',()=>{setText('#nextTitle','Your download has started. Now:');one('.next').classList.add('done');});

  one('#scannerDownload')?.addEventListener('click',()=>{location.href='https://github.com/eliron8565/Better-then-ninite/releases/download/appforge-scanner-latest/AppForge-Scanner.exe';});

  // ---- show each tool only where it applies
  function platformTools(){
    one('#linuxTool').hidden=platform!=='linux';one('#scannerTool').hidden=platform!=='windows';
    document.querySelectorAll('.platform-btn').forEach(b=>b.setAttribute('aria-pressed',String(b.dataset.platform===platform)));
  }
  const base=window.updatePlatformUI;
  window.updatePlatformUI=function(){base();platformTools();};
  updatePlatformUI();
})();
