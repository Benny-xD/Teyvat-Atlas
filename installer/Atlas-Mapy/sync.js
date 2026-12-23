'use strict';
// This function runs only after a click in the extension on an active map.
// Read the provider's own progress, never cookies or credentials. Pass only
// marker IDs, a one-way snapshot fingerprint, and the proposed difference.
async function webProgress(provider,map,ids,remove,expected){
 try{
  const host=location.hostname;
  if(location.protocol!=='https:'||location.port||!Array.isArray(ids)||ids.length>120000||
     ![2,7,9,34,36,37,40].includes(map)||ids.some(n=>!Number.isSafeInteger(n)||n<=0))throw Error();
  const fail=error=>({error});
  const unpack=a=>{
   if(!(Array.isArray(a)||a instanceof Set))throw Error();
   const set=new Set();
   for(const v of a){
    const id=typeof v==='object'?v?.point_id??v?.id:v;
    if(!['number','string'].includes(typeof id)||!Number.isSafeInteger(+id)||+id<=0||String(+id)!==String(id))throw Error();
    set.add(+id)
   }
   return set
  };
  let load,save,identity=host,valid=()=>true;
  if(provider==='hoyolab'&&host==='act.hoyolab.com'&&location.pathname.includes('/interactive-map/')){
   const visible=location.hash.match(/^#\/map\/(\d+)/);
   if(visible&&+visible[1]!==map)return fail('Na HoYoLABu vyber stejný svět.');
   const api=async(route,body)=>{
    const opts={credentials:'include',cache:'no-store',redirect:'error',headers:{'x-rpc-map_version':'4.5'},signal:AbortSignal.timeout(18000)};
    if(body){opts.method='POST';opts.headers['Content-Type']='application/json';opts.body=JSON.stringify(body)}
    const response=await fetch('https://sg-public-api.hoyolab.com/common/map_user/ys_obc/v1/map/point/'+route+'app_sn=ys_obc&lang=en-us',opts);
    const v=await response.json();if(!response.ok||v.retcode!==0)throw Error();
    return v.data
   };
   load=async()=>{const v=await api('mark_map_point_list?map_id='+map+'&');return unpack(v.list??v.point_list)};
   save=async(part,del)=>api('batch_mark_map_point?',{map_id:map,app_sn:'ys_obc',lang:'en-us',list:part.map(point_id=>({point_id,is_delete:del}))})
  }else if(provider==='appsample'&&host==='genshin-impact-map.appsample.com'){
   let ctx;
   for(let el=document.querySelector('.leaflet-container');el&&!ctx;el=el.parentElement){
    let n=el[Object.keys(el).find(k=>/^__react(Fiber|InternalInstance)\$/.test(k))];
    for(let i=0;n&&i<50;n=n.return,i++){
     const v=n.memoizedProps?.value;if(v?.progress?.deps?.ensureCloud&&v.catalog){ctx=v;break}
    }
   }
   const cloud=await ctx?.progress?.deps?.ensureCloud(),user=cloud?.currentUser?.();
   if(!user?.uid||!cloud.loadFound||!cloud.replaceFound)return fail('Přihlas se v AppSample a počkej na dokončení synchronizace.');
   identity+=':'+user.uid;
   const catalog=ctx.catalog,all=catalog.allMarkers||catalog.officialMarkers||catalog.all;
   if(!Array.isArray(all))throw Error();
   const byId=new Map(all.map(p=>[+p.id,p]));
   valid=id=>{
    const p=byId.get(id);
    return p&&+(p.mapId??p.mid??p.map_id??p.map??2)===map&&/^o\d{1,8}$/.test(p.type)&&(!ctx.progress.canMarkFound||ctx.progress.canMarkFound(p))
   };
   load=async()=>{
    if(cloud.currentUser()?.uid!==user.uid)throw Error();
    return unpack(await cloud.loadFound(user.uid))
   };
   save=async(_part,_del,merged)=>{
    if(cloud.currentUser()?.uid!==user.uid)throw Error();
    await cloud.replaceFound(user.uid,[...merged].map(String))
   }
  }else if(provider==='kongying'&&['v3.yuanshen.site','yuanshen.site'].includes(host)){
   const routes=document.querySelector('#q-app')?.__vue_app__?.config?.globalProperties?.$router?.currentRoute?.value?.matched;
   const vm=routes?.map(r=>r.instances?.default).find(d=>d?.map_tiles||d?.BXGroup||d?.mainStore);
   if(!vm||map!==2||['A:DQ:YUANXIAGONG','A:DQ:SANJIE','A:LY:CENGYAN_UG','A:FD:ANCIENT_SEA','A:NT:NATA4','A:MD:SHENDIAN','A:NDKL:SY'].includes(vm.mainStore?.selected_child_area?.code))return fail('V Kongyingu otevři Teyvat.');
   const current=()=>localStorage.getItem('marked_layers');
   if(current()===null&&localStorage.getItem('Data_KYJG')!==null)return fail('Starší úložiště Kongyingu lze pouze číst.');
   load=()=>unpack(JSON.parse(current()??'[]'));
   save=(_part,_del,merged)=>localStorage.setItem('marked_layers',JSON.stringify([...merged].sort((a,b)=>a-b)))
  }else return fail('Nepodporovaná mapa.');
  const digest=async set=>{
   const bytes=new TextEncoder().encode(JSON.stringify([identity,map,[...set].sort((a,b)=>a-b)]));
   return [...new Uint8Array(await crypto.subtle.digest('SHA-256',bytes))].map(n=>n.toString(16).padStart(2,'0')).join('')
  };
  const existing=await load(),before=await digest(existing);
  if(expected&&expected!==before)return fail('Postup se od náhledu změnil. Zkontroluj ho znovu.');
  const all=[...new Set(ids)],allowed=all.filter(valid);
  const delta=allowed.filter(id=>existing.has(id)===remove);
  const merged=new Set(existing);
  for(const id of delta)if(remove)merged.delete(id);else merged.add(id);
  const after=await digest(merged);
  if(!expected)return {before,after,delta,skipped:all.length-allowed.length,total:existing.size};
  if(delta.length!==ids.length||!delta.length)return fail('Seznam značek se změnil. Připrav nový náhled.');
  const same=(a,b)=>a.size===b.size&&[...a].every(n=>b.has(n));
  const size=provider==='hoyolab'?50:delta.length;
  for(let i=0;i<delta.length;i+=size){
   const part=delta.slice(i,i+size);
   if(!same(await load(),existing))return fail('Mapa se změnila. Přenos se zastavil. Ověř poslední přenos.');
   for(const id of part)if(remove)existing.delete(id);else existing.add(id);
   await save(part,remove,existing);
   if(i+size<delta.length)await new Promise(ok=>setTimeout(ok,350))
  }
  if(!same(await load(),merged))return fail('Cílová mapa zatím nepotvrdila všechny změny. Zkontroluj postup před dalším přenosem.');
  return {count:delta.length,after}
 }catch{return {error:'Mapa neodpověděla nebo nelze bezpečně načíst její stav. Zkontroluj přihlášení a případné částečné změny.'}}
}
function targetIds(doc,provider,map,catalog){
 if(doc?.format!=='Atlas Map Progress'||doc.provider!==provider||doc.map_id!==map||!Array.isArray(doc.points)||!doc.points.length||doc.points.length>120000)throw Error('Vyber náhled se stejnou cílovou mapou a světem.');
 const visible=catalog&&new Map(catalog.map(p=>[Number(p.id),p])),ids=new Set();
 for(const p of doc.points){
  const n=Number(p.id);
  if(!Number.isSafeInteger(n)||n<=0||p.map_id!==map||p.done!==true||![p.lng,p.lat].every(Number.isFinite))throw Error('Chybí ověřená ID. Načti v Atlasu katalog cílové mapy.');
  if(visible){
   const v=visible.get(n);
   if(!v||Math.hypot(v.lat-p.lat,v.lng-p.lng)>(provider==='appsample' ? .000001 : .2))continue
  }
  ids.add(n)
 }
 if(!ids.size)throw Error('V otevřené mapě nejsou shodné body. Zapni příslušné značky.');
 return [...ids]
}
let staged=null;
async function syncAction(mode){
 const button=document.getElementById('confirm'),pending=staged;
 button.hidden=true;staged=null;
 if(!['preview','review','confirm','undo'].includes(mode))return execute(mode);
 const [active]=await chrome.tabs.query({active:true,currentWindow:true}),url=new URL(active.url),provider=source[url.hostname],map=Number(select.value);
 if(!provider||url.protocol!=='https:'||url.port)throw Error('Otevři podporovanou webovou mapu.');
 const key='atlas-undo-'+url.hostname+'-'+map;
 async function check(ids,remove,before=null){
  const [reply]=await chrome.scripting.executeScript({target:{tabId:active.id},world:'MAIN',func:webProgress,args:[provider,map,ids,remove,before]});
  const v=reply?.result;if(!v||v.error)throw Error(v?.error||'Nedostupná mapa.');
  return v
 }
 if(mode==='confirm'){
  if(!pending||pending.key!==key||pending.tab!==active.id||Date.now()-pending.at>120000)throw Error('Náhled vypršel. Zkontroluj cíl ještě jednou.');
  // Keep the last working undo until the target is rechecked. If the
  // popup closes in the middle of a batch, its recovery entry survives.
  const recovery=key+'-pending';
  if(!pending.undo)localStorage.setItem(recovery,JSON.stringify(pending));
  const outcome=await check(pending.delta,pending.undo,pending.before);
  if(outcome.count!==pending.delta.length||outcome.after!==pending.after)throw Error('Neověřený výsledek. Zkontroluj postup v mapě.');
  if(pending.undo)localStorage.removeItem(key);
  else localStorage.setItem(key,JSON.stringify(pending));
  localStorage.removeItem(recovery);
  return 'Ověřeno na cílové mapě. '+(pending.undo?'Vráceno':'Přidáno')+' · '+outcome.count+'. Obnov stránku mapy.'
 }
 const undo=mode==='undo';
 let ids,old,omitted=0;
 if(undo){
  old=JSON.parse(localStorage.getItem(key+'-pending')||localStorage.getItem(key)||'null');
  if(!old||old.key!==key||!old.delta?.length)throw Error('Chybí záznam posledního přenosu.');
  ids=old.delta
 }else{
  let raw;
  if(mode==='review'){
   const f=document.getElementById('input').files[0];
   if(!f||f.size>24000000)throw Error('Zvol soubor Atlas Map Progress do 24 MB.');
   raw=await f.text()
  }else{
   const tabs=await localTabs();
   if(tabs.length!==1)throw Error('Otevři jednu kartu Atlasu nebo použij export JSON.');
   const [r]=await chrome.scripting.executeScript({target:{tabId:tabs[0].id},func:()=>{
    if(!['http://127.0.0.1:31763','http://127.0.0.1:31771'].includes(location.origin)||location.pathname!=='/')return '';
    return document.querySelector('#lvPanel[open] #trPreview #trWeb')?.value?.slice(0,24000000)
   }});
   raw=r?.result
  }
  if(!raw)throw Error('V Atlasu zvol LIVE → Propojení, cílovou mapu a Export sebraných z Atlasu. Pro AppSample a Kongying nejdřív přenes katalog.');
  let doc;try{doc=JSON.parse(raw)}catch{throw Error('Neplatný export Atlasu.')}
  let catalog;
  if(provider!=='hoyolab'){
   const [v]=await chrome.scripting.executeScript({target:{tabId:active.id},world:'MAIN',func:mapData,args:[provider,map,false]});
   catalog=v.result?.markers;if(!catalog?.length)throw Error('Zapni cílové značky a nech načíst webovou mapu.')
  }
  ids=targetIds(doc,provider,map,catalog);omitted=doc.points.length-ids.length
 }
 const plan=await check(ids,undo);
 if(undo&&localStorage.getItem(key+'-pending')&&plan.before===old.before){
  localStorage.removeItem(key+'-pending');
  return 'Poslední pokus do mapy nic nepřidal. Předchozí přenos můžeš zkontrolovat znovu.'
 }
 if(undo&&plan.after!==old.before)throw Error('Stav neodpovídá poslednímu přenosu. Zkontroluj účet a mapu. Nic jsem nesmazal.');
 if(!plan.delta.length)return 'Žádné změny · přeskočeno '+(omitted+plan.skipped)+'.';
 staged={key,tab:active.id,at:Date.now(),undo,before:plan.before,after:plan.after,delta:plan.delta};
 button.textContent=(undo?'Potvrdit odebrání ':'Potvrdit přidání ')+plan.delta.length+' značek';
 button.hidden=false;
 setTimeout(()=>button.scrollIntoView({block:'end'}),0);
 return url.hostname+' · '+select.selectedOptions[0].textContent+'\n'+(undo?'Odebrat z posledního přenosu':'Přidat')+' · '+plan.delta.length+'   Beze změny · '+(ids.length-plan.delta.length-plan.skipped)+'   Vynecháno · '+(omitted+plan.skipped)+'\n'+plan.delta.slice(0,6).map(n=>'#'+n).join(', ')+'\nPřed potvrzením ověř účet. Během zápisu nech okno otevřené.'
}
