'use strict';
// Runs once in an isolated world in the user's own HoYoLAB tab.
// No credentials are read, stored, or sent to the Atlas. Only the browser handles sign-in.
async function readChronicle(uid,server,automatic=false){
 if(location.origin!=='https://act.hoyolab.com'||!location.pathname.startsWith('/app/community-game-records-sea/'))return {error:'Otevři Genshin Impact v Battle Chronicle.'};
 const pageText=document.body.innerText;
 const visibleUid=pageText.match(/\bUID\s*[:：]?\s*([1-9]\d{8,9})\b/i)?.[1];
 if(!uid)uid=visibleUid;
 if(!uid)return {error:'Na přehledu není vidět UID. Zadej UID ze hry nahoře nebo v Atlasu a zkus to znovu.'};
 if(!/^[1-9]\d{8,9}$/.test(uid))return {error:'Zkontroluj herní UID.'};
 server=({6:'os_usa',7:'os_euro',8:'os_asia',9:'os_cht'})[uid.length===10&&uid[0]==='1'?uid[1]:uid[0]];
 if(!server)return {error:'Pro přenos z HoYoLABu je potřeba globální herní účet.'};
 if(visibleUid&&visibleUid!==uid)return {error:'V Battle Chronicle je jiné UID. Přepni herní profil a zkus to znovu.'};
 const bases=['https://sg-public-api.hoyolab.com/event/game_record/genshin/api/','https://bbs-api-os.hoyolab.com/game_record/genshin/api/'];
 async function read(path,body){
  const init={credentials:'include',redirect:'error',cache:'no-store',signal:AbortSignal.timeout(10800),headers:{'x-rpc-language':'en-us','x-rpc-client_type':'5',Accept:'application/json'}};
  if(body){init.method='POST';init.headers['Content-Type']='application/json';init.body=JSON.stringify(body)}
  for(const base of bases){
   let r;
   try{r=await fetch(base+path,init)}catch{if(init.signal.aborted)break;continue}
   if(r.status===404||r.status>=500)continue;
   if(!r.ok)throw Error('HTTP '+r.status);
   const json=await r.json();if(json.retcode!==0||!json.data)throw Error('unavailable');
   return json.data
  }
  throw Error('unavailable')
 }
 const [info,heroes,note]=await Promise.allSettled([read('index?role_id='+uid+'&server='+server),read('character/list',{role_id:uid,server,sort_type:1}),read('dailyNote?role_id='+uid+'&server='+server)]);
 const profile=info.value||{},role=profile.role||{};
 for(const v of [profile.role_id,role.game_uid,role.uid,heroes.value?.role_id])if(v&&String(v)!==uid)return {error:'HoYoLAB vrátil jiné UID. Nic se neuložilo.'};
 // Only commit a background result for a verified role in an existing session.
 if(automatic){
  const ids=[visibleUid,profile.role_id,role.game_uid,role.uid,heroes.value?.role_id,note.value?.role_id].filter(Boolean);
  if(!ids.length||ids.some(id=>String(id)!==uid)||(!note.value&&!heroes.value?.list?.length))return {error:'Ověř přihlášení a UID v HoYoLABu.'}
 }
 const full=Array.isArray(heroes.value?.list)&&heroes.value.list.length>0;
 const source=full?heroes.value.list:profile.avatars;
 const detail=new Map();
 if(Array.isArray(source)&&source.length){
  const ids=[...new Set(source.map(h=>Number(h.id??h.avatar_id??h.base?.id)).filter(n=>Number.isInteger(n)&&n>=10000001&&n<11000000))].slice(0,200);
  try{
   if(ids.length){
    const res=await read('character/detail',{role_id:uid,server,character_ids:ids});
    if([res?.role_id,res?.role?.game_uid,res?.role?.uid].some(v=>v&&String(v)!==uid))return {error:'Výbava patří jinému UID.'};
    for(const d of Array.isArray(res?.list)?res.list:[]){
     const id=Number(d?.base?.id||d?.id);if(ids.includes(id))detail.set(id,d)
    }
   }
  }catch{}
 }
 function relics(h){
  const list=h?.relics||h?.reliquaries;if(!Array.isArray(list))return;
  const property=p=>p?{property_type:Number(p.property_type),value:String(p.value??'').slice(0,15)}:null;
  return list.slice(0,5).filter(r=>r?.pos>=1&&r.pos<=5).map(r=>({set:String(r.set?.name||'').slice(0,80),setId:Number(r.set?.id)||null,pos:Number(r.pos),level:r.level,rarity:r.rarity,main_property:property(r.main_property),sub_property_list:Array.isArray(r.sub_property_list)?r.sub_property_list.slice(0,4).map(property):[]}))
 }
 const chars=(Array.isArray(source)?source:[]).slice(0,500).map(h=>{h={...h,...h.base};const d=detail.get(Number(h.id??h.avatar_id)),w=d?.weapon||h.weapon;return {
   id:Number(h.id??h.avatar_id),name:String(h.name||'').slice(0,50),level:Number(h.level),max_level:h.max_level==null?null:Number(h.max_level),
   constellation:h.actived_constellation_num==null?null:Number(h.actived_constellation_num),
   weapon:String(w?.name||(Number(w?.id)?'Zbraň #'+Number(w.id):'')).slice(0,55),weaponLevel:w?.level==null?null:Number(w.level),refine:Number(w?.affix_level)||null,artifacts:relics(d)||relics(h)
 }}).filter(h=>h.level>0&&h.level<=100&&(h.id||h.name));
 const regions=(Array.isArray(profile.world_explorations)?profile.world_explorations:[]).slice(0,100).map(w=>({name:String(w.name||'').slice(0,55),pct:Number(w.exploration_percentage)/10})).filter(w=>w.name&&w.pct>=0&&w.pct<=100);
 // Query Daily Notes and the read-only enhancement calculator in the signed-in window.
 // A cost is not an owned count. For a satisfied requirement we only know a lower bound.
 const supply={version:1,items:[]};
 const number=v=>typeof v==='number'&&Number.isSafeInteger(v)&&v>=0?v:typeof v==='string'&&/^\d{1,10}$/.test(v)?Number(v):null;
 const different=o=>[o?.role_id,o?.uid,o?.game_uid,o?.role?.game_uid,o?.role?.uid].some(id=>id&&String(id)!==uid);
 if(note.value&&different(note.value))return {error:'Denní přehled patří jinému UID.'};
 const n=note.value,cur=number(n?.current_resin),max=number(n?.max_resin);
 if(cur!==null&&cur<=9999){supply.resin=cur;if(max&&max<=9999)supply.cap=max}
 if(n)for(const key of ['finished_task_num','total_task_num','current_expedition_num','max_expedition_num','remain_resin_discount_num','resin_discount_num_limit']){
  const count=number(n[key]);if(count!==null&&count<=100)supply[key]=count
 }
 if(supply.resin===undefined&&visibleUid===uid){
  const found=pageText.match(/\bOriginal Resin\s*[:：]?\s*(\d{1,4})\s*\/\s*(\d{2,4})\b/i);
  if(found&&Number(found[2])>0){supply.resin=+found[1];supply.cap=+found[2]}
 }
 const items=[];
 for(const a of chars){
  if(!a.id||a.id<10000001||a.id>=11000000||[10000005,10000007,10000117,10000118].includes(a.id))continue;
  const item={avatar_id:a.id,avatar_level_current:1,avatar_level_target:90,skill_list:[]};
  const weapon=detail.get(a.id)?.weapon;
  const wid=number(weapon?.id);
  if(wid>=11000&&wid<=15999)item.weapon={id:wid,level_current:1,level_target:wid%1000<300?70:90};
  items.push(item)
 }
 const readCosts=async list=>{
  const r=await fetch('https://sg-public-api.hoyolab.com/event/e20200928calculate/v3/batch_compute',{
   method:'POST',credentials:'include',redirect:'error',cache:'no-store',signal:AbortSignal.timeout(8500),
   headers:{'x-rpc-language':'en-us','x-rpc-client_type':'5','Content-Type':'application/json',Accept:'application/json'},
   body:JSON.stringify({uid,region:server,items:list})
  });
  if(!r.ok)return;
  const result=await r.json();if(result.retcode===0&&result.data)return result.data
 };
 if(items.length&&(visibleUid===uid||[profile.role_id,role.game_uid,role.uid,heroes.value?.role_id].some(v=>String(v)===uid))){
  try{
   let cost=await readCosts(items.slice(0,160));
   if(!cost?.overall_consume?.length&&items.length>1)cost=await readCosts(items.slice(0,8).map(({weapon,...c})=>c));
   if(different(cost))return {error:'Materiály patří jinému UID.'};
   const rows=Array.isArray(cost?.overall_consume)?cost.overall_consume:[];
   for(const row of rows.slice(0,1200)){
    const id=number(row?.id),total=number(row?.num),lack=number(row?.lack_num);
    if(!id)continue;
    const name=String(row.name||'').trim().slice(0,88);
    const exact=number(row.owned_num??row.owned_count??row.inventory_num);
    if(exact!==null)supply.items.push({id,name,count:exact});
    else if(total&&lack!==null&&lack<=total)supply.items.push({id,name,count:total-lack,minimum:lack===0,derived:true})
   }
   // An inaccessible bag can look like an entirely empty one.
   if(!supply.items.some(s=>s.count>0))supply.items=supply.items.filter(s=>!s.derived)
  }catch{}
 }
 if(!chars.length&&!regions.length&&supply.resin===undefined&&!supply.items.length)return {error:'HoYoLAB neposkytl data. Zkontroluj přihlášení, UID a vybranou hru. Zkus znovu načíst přehled.'};
 return {uid,nickname:String(role.nickname||'').slice(0,35),rank:Number(role.level)||null,abyss:/^(?:[1-9]|1[0-2])-[0-3]$/.test(profile.stats?.spiral_abyss)?String(profile.stats.spiral_abyss):'',characters:chars,regions,partial:!full,supply}
}
function readMaterial(uid,material){
 if(location.origin!=='https://act.hoyolab.com'||!location.pathname.startsWith('/ys/app/interactive-map/'))return {error:'Otevři Teyvat Interactive Map.'};
 // Read only the text the player explicitly highlighted. Do not infer stock from marker counts.
 const visibleUid=document.body.innerText.match(/\bUID\s*[:：]?\s*([1-9]\d{8,9})\b/i)?.[1];
 if(visibleUid&&visibleUid!==uid)return {error:'Mapa ukazuje jiné UID.'};
 const txt=String(window.getSelection()).trim().replace(/\s+/g,' ');
 const rest=txt.toLowerCase().startsWith(material.toLowerCase())?txt.slice(material.length).trim():null;
 const match=rest?.match(/^(?:(?:Owned|Inventory|In inventory|In bag|Quantity)\s*)?[:x×]?\s*(\d{1,6})$/i);
 if(!match)return {error:'Na anglické mapě HoYoLABu označ název a počet v inventáři, například „Amakumo Fruit 12“. Pokud text nelze označit, zadej počet ručně.'};
 return {uid,material,count:Number(match[1])}
}
async function transfer(msg,sender){
 if(sender.id!==chrome.runtime.id||sender.url?.split('#')[0]!=='http://127.0.0.1:31763/'||sender.frameId!==0||!['chronicle','material'].includes(msg?.kind)||!(msg.kind==='chronicle'&&msg.uid==='')&&!/^[1-9]\d{8,9}$/.test(msg.uid))return {error:'Neplatná žádost.'};
 const {uid,material}=msg,map=msg.kind==='material';
 const region=({6:'os_usa',7:'os_euro',8:'os_asia',9:'os_cht'})[uid.length===10&&uid[0]==='1'?uid[1]:uid[0]];
 if(!region&&uid)return {error:'Doplněk podporuje globální účty HoYoLABu. Použij import JSON.'};
 if(map&&!/^[A-Za-z ]{3,48}$/.test(material))return {error:'Vyber materiál.'};
 const path=map?'ys/app/interactive-map':'app/community-game-records-sea';
 const tabs=await chrome.tabs.query({url:'https://act.hoyolab.com/'+path+'/*'});
 if(!tabs.length)return {error:'Nejdřív se ve stejném profilu prohlížeče přihlas na kartě '+(map?'Teyvat Interactive Map.':'Battle Chronicle. Potom se vrať do Atlasu.')};
 if(tabs.length!==1)return {error:'Ve stejném profilu prohlížeče nech otevřenou právě jednu kartu '+(map?'Teyvat Interactive Map.':'Battle Chronicle.')};
 const [{result}]=await chrome.scripting.executeScript({target:{tabId:tabs[0].id},func:map?readMaterial:readChronicle,args:[uid,map?material:region],world:'ISOLATED'});
 return result||{error:'Stránka nevrátila žádná data.'}
}
chrome.runtime.onMessage.addListener((msg,sender,reply)=>{
 transfer(msg,sender).then(reply,()=>reply({error:'Přenos se nezdařil. Zkontroluj oprávnění doplňku a obnov obě karty.'}));return true
});
