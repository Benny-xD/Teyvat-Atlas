'use strict';
// See LICENSE.txt for the MIT notice. Extraction is scoped to the current map and click.
async function mapData(provider,map_id,own=false){
 const clean=v=>[...new Set((Array.isArray(v)?v:v instanceof Set?[...v]:Object.keys(v||{}).filter(k=>!!v[k])).map(Number).filter(x=>Number.isSafeInteger(x)&&x>0))];
 const host=location.hostname;
 if(provider==='hoyolab'&&host==='act.hoyolab.com'&&location.pathname.includes('/interactive-map/')){
  if(own){
   const get=async (path,body)=>{
    const opts={credentials:'include',cache:'no-store',redirect:'error',headers:{'x-rpc-map_version':'4.5'}};
    if(body){opts.method='POST';opts.headers['Content-Type']='application/json';opts.body=JSON.stringify(body)}
    const res=await fetch('https://sg-public-api.hoyolab.com/common/map_user/ys_obc/v1/map/'+path+(body?'?':'?map_id='+map_id+'&')+'app_sn=ys_obc&lang=en-us',opts);
    const data=await res.json();if(!res.ok||data.retcode!==0)throw Error('Mapa není dostupná.');return data.data
   };
   const kinds=(await get('spot_kind/get_spot_kinds')).list;
   if(!Array.isArray(kinds)||kinds.length>500)return null;
   const pins=[];
   for(let i=0;i<kinds.length;i+=20){
    const part=kinds.slice(i,i+20),all=(await get('spot/get_map_spots_by_kinds',{map_id,kind_ids:part.map(k=>k.id)})).spots;
    for(const k of part){
     const rows=all?.[k.id]||(await get('spot/get_map_spots_by_kinds',{map_id,kind_ids:[k.id]})).spots?.[k.id];
     if(!rows)return null;
     for(const p of rows.list||[])pins.push({id:'hl_custom:'+p.id,name:p.name||k.name,note:p.content,lat:p.y_pos,lng:p.x_pos,floor_id:p.point_group_floor_id,floor_group_id:p.point_group_id})
    }
   }
   return {provider,map_id,pins}
  }
  const res=await fetch('https://sg-public-api.hoyolab.com/common/map_user/ys_obc/v1/map/point/mark_map_point_list?map_id='+map_id+'&app_sn=ys_obc&lang=en-us',{credentials:'include',cache:'no-store',headers:{'x-rpc-map_version':'4.5'},redirect:'error'});
  const data=await res.json();if(!res.ok||data.retcode!==0)return null;
  const ids=clean((data.data?.list||data.data?.point_list||[]).map(v=>v?.point_id??v?.id??v));
  return {provider,map_id,ids}
 }
 if(provider==='kongying'&&['v3.yuanshen.site','yuanshen.site'].includes(host)){
  const read=k=>{try{return JSON.parse(localStorage.getItem(k))}catch{return null}};
  const a=read('marked_layers')??read('Data_KYJG'),ids=clean(a?.Data_KYJG||a);
  const routes=typeof document==='undefined'?null:document.querySelector('#q-app')?.__vue_app__?.config?.globalProperties?.$router?.currentRoute?.value?.matched;
  const vm=routes?.map(r=>r.instances?.default).find(d=>d?.map_tiles||d?.BXGroup||d?.mainStore);
  const live=vm?.map_tiles?._map||vm?.BXGroup?._map||vm?.teleport_group?._map;
  const code=vm?.mainStore?.selected_child_area?.code?.trim();
  const actual=({'A:DQ:YUANXIAGONG':7,'A:DQ:SANJIE':7,'A:LY:CENGYAN_UG':9,'A:FD:ANCIENT_SEA':34,'A:NT:NATA4':36,'A:MD:SHENDIAN':37,'A:NDKL:SY':40})[code]||2;
  if(live&&actual!==map_id)return null;
  const markers=[],seen=new Set(),known=new Set();
  function visit(layer){
   if(!layer||seen.has(layer))return;
   seen.add(layer);
   const p=layer.options?.data;
   if(p?.id==null){
    if(layer.getLayers)for(const child of layer.getLayers())visit(child);
    else if(layer.eachLayer)layer.eachLayer(visit);
    return
   }
   if(layer.options?.icon?.options?.teleport||/^(传送锚点|七天神像|秘境|征讨领域|浪船锚点|奖励秘境)$/.test(p.markerTitle))return;
   const ll=layer.getLatLng?.(),parts=String(p.position||'').split(',');
   const lat=Number(ll?.lat??parts[0]),lng=Number(ll?.lng??parts[1]),id=Number(p.id);
   if(!Number.isSafeInteger(id)||id<=0||known.has(id)||![lat,lng].every(Number.isFinite))return;
   known.add(id);markers.push({id,lng,lat,map_id})
  }
  for(const layer of Object.values(live?._layers||{}))visit(layer);
  return markers.length||a?{provider,map_id,Data_KYJG:ids,markers}:null
 }
 if(provider==='appsample'&&host==='genshin-impact-map.appsample.com'){
  const root=document.querySelector('.leaflet-container');if(!root)return null;
  let context;
  for(let dom=root;dom&&!context;dom=dom.parentElement){
   let node=dom[Object.keys(dom).find(k=>/^__react(Fiber|InternalInstance)\$/.test(k))];
   for(let i=0;node&&i<35;i++,node=node.return){
    const value=node.memoizedProps?.value;
    if((own||value?.catalog)&&value?.store&&(value?.catalog||value?.userMarkers)){context=value;break}
   }
  }
  if(own){
   if(context?.userMarkers?.ensureMine)await context.userMarkers.ensureMine();
   const mine=context?.store?.getState()?.mine;if(!Array.isArray(mine))return null;
   return {map_id,provider,pins:mine.filter(p=>+p.mapId===map_id&&p.type!=='route').map(p=>({id:'appsample:'+p.id,name:p.title||p.type,note:p.body,lng:p.position?.x,lat:p.position?.y,floor_id:p.layer?.floorId,floor_group_id:p.layer?.groupId}))}
  }
  const catalog=context?.catalog,all=catalog?.allMarkers||catalog?.officialMarkers||catalog?.all;
  if(!Array.isArray(all))return null;
  let f=context.store.getState()?.found;
  if(!clean(f).length&&context.progress?.deps?.ensureCloud){
   try{const cloud=await context.progress.deps.ensureCloud(),user=cloud?.currentUser?.();
    if(user?.uid&&cloud.loadFound)f=await cloud.loadFound(user.uid)
   }catch{}
  }
  if(f==null){const v=JSON.parse(localStorage.getItem('gim-local-markers')||'{}');f=v.found||v.ids||v}
  const markers=[],ids=new Set(clean(f)),found_ids=[];
  for(const p of all){
   if(+(p.mapId??p.mid??p.map_id??p.map??2)!==map_id)continue;
   const id=Number(p.id),lng=Number(p.lng??p.position?.x),lat=Number(p.lat??p.position?.y);
   if(!Number.isSafeInteger(id)||id<=0||![lng,lat].every(Number.isFinite)||!/^o\d{1,8}$/.test(p.type))continue;
   markers.push({id,lng,lat,type:p.type,map_id});if(ids.has(id))found_ids.push(id)
  }
  return markers.length?{provider,map_id,markers,found_ids}:null
 }
 return null
}
const result=document.getElementById('result'),select=document.getElementById('world');
const source={'act.hoyolab.com':'hoyolab','v3.yuanshen.site':'kongying','yuanshen.site':'kongying','genshin-impact-map.appsample.com':'appsample'};
function customPins(doc,map_id,provider){
 const group=map_id+':atlas';
 const pins=[],tf=provider==='appsample'?GHCoordTransform.getTransform('appsample',map_id):null;
 if(!Array.isArray(doc.pins)||doc.pins.length>10000)throw Error('Neplatný seznam vlastních značek.');
 for(const v of doc.pins){
  if(v.lat==null||v.lng==null||!Number.isFinite(+v.lat)||!Number.isFinite(+v.lng))continue;
  const pt=provider==='appsample'?tf&&GHCoordTransform.leafletToCanonical(tf,+v.lat,+v.lng):v;
  if(!pt||!(Math.max(Math.abs(pt.lat),Math.abs(pt.lng))<1e5))continue;
  pins.push({map_id,group,id:String(v.id).slice(0,90),name:String(v.name||'').slice(0,96),note:String(v.note||'').slice(0,1800),lat:+pt.lat,lng:+pt.lng,
   floor_id:v.floor_id>0?String(v.floor_id):null,floor_group_id:v.floor_group_id>0?String(v.floor_group_id):null})
 }
 if(!pins.length)throw Error('Na této mapě nejsou vlastní značky se souřadnicemi.');
 return {format:'genshin-helper-custom-pins',version:1,coordinates:'hoyolab',exported_at:new Date().toISOString(),provider,maps:[{map_id,count:pins.length}],groups:[{key:group,name:'Moje značky',map_id,count:pins.length,in_game:false,icon_url:''}],pins}
}
async function execute(mode){
 const [active]=await chrome.tabs.query({active:true,currentWindow:true}),url=new URL(active.url),provider=source[url.hostname];
 if(!provider||url.protocol!=='https:'||url.port)throw Error('Otevři podporovanou webovou mapu.');
 const map=+select.value;
 if(mode==='own'&&provider==='kongying')throw Error('Vlastní značky lze stáhnout z HoYoLABu a AppSample.');
 if(mode==='pins'&&provider==='hoyolab')throw Error('Katalog HoYoLABu už máš v Atlasu.');
 const [response]=await chrome.scripting.executeScript({target:{tabId:active.id},world:'MAIN',func:mapData,args:[provider,map,mode==='own']});
 const doc=response?.result;if(!doc||doc.provider!==provider||doc.map_id!==map)throw Error('Načti celou mapu a ověř přihlášení.');
 if(mode==='pins'&&!doc.markers?.length)throw Error('Na mapě zapni požadované značky a počkej na načtení.');
 const count=(doc.ids||doc.Data_KYJG||doc.found_ids||[]).length;
 if(!count&&mode==='send')throw Error('Na vybrané mapě nemáš žádné potvrzené značky.');
 const payload=mode==='own'?customPins(doc,map,provider):doc,json=JSON.stringify(payload);
 if(json.length>24000000)throw Error('Katalog je příliš velký.');
 if(mode==='file'||mode==='own'){
  const a=document.createElement('a');a.href=URL.createObjectURL(new Blob([json],{type:'application/json'}));a.download='Atlas-'+provider+'-'+map+(mode==='own'?'.ghpins':'')+'.json';a.click();setTimeout(()=>URL.revokeObjectURL(a.href),1000);if(mode==='own')return 'Vlastní značky · '+payload.pins.length+'. V Centru tras použij Sloučit soubory.';return 'Export uložil '+count+' označených bodů.'
 }
 const targets=await localTabs();
 if(targets.length!==1)throw Error('Otevři jednu kartu Atlasu na portu 31763 nebo 31771. Při jiném profilu prohlížeče použij JSON.');
 const [r]=await chrome.scripting.executeScript({target:{tabId:targets[0].id},args:[provider,map,mode,json],func:(provider,map,mode,json)=>{
  if(!['http://127.0.0.1:31763','http://127.0.0.1:31771'].includes(location.origin)||location.pathname!=='/'||!document.querySelector('#lvPanel[open] #trFrom')||document.getElementById('trData').dataset.map!==String(map))return false;
  const field=document.getElementById(mode==='pins'?'trCatalog':'trData'),from=document.getElementById('trFrom');
  if(mode==='send'){from.value=provider;document.getElementById('trTo').value='hoyolab'}
  else if(mode==='pins')document.getElementById('trTo').value=provider;
  const transfer=new DataTransfer();transfer.items.add(new File([json],provider+'.json',{type:'application/json'}));field.files=transfer.files;field.dispatchEvent(new Event('change'));
  if(mode==='send')document.querySelector('[data-lv=trCheck]').click();return true
 }});
 if(!r.result)throw Error('V Atlasu vyber stejný svět a otevři LIVE → Propojení.');
 return mode==='pins'?'Katalog přenesen. Vyber zdroj nebo export z Atlasu.':'Přeneseno k ověření · '+count+'. Zkontroluj náhled v Atlasu.'
}
async function localTabs(){
 return (await chrome.tabs.query({url:'http://127.0.0.1/*'})).filter(t=>['http://127.0.0.1:31763/','http://127.0.0.1:31771/'].includes(t.url?.split('#')[0]))
}
for(const button of document.querySelectorAll('button'))button.onclick=async e=>{
 if(!e.isTrusted)return;
 const list=document.querySelectorAll('button');list.forEach(b=>b.disabled=true);
 result.textContent='Načítám mapu…';
 try{result.textContent=await syncAction(button.id)}catch(err){result.textContent=err.message}finally{list.forEach(b=>b.disabled=false)}
};
