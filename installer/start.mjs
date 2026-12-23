// Pevný spouštěč rozlišuje mapové podklady, osobní data a podepsaná vydání aplikace.
import fs from 'node:fs';
import path from 'node:path';
import {fileURLToPath} from 'node:url';
import {Worker} from 'node:worker_threads';
import {gunzipSync} from 'node:zlib';
import {verify,createHash,randomUUID} from 'node:crypto';
const installed=path.dirname(fileURLToPath(import.meta.url));
const dir=path.resolve(process.env.TEYVAT_DATA_DIR||path.join(installed,'test-data')),depot=path.join(dir,'..','Vydani-Atlasu'),db=path.join(dir,'verze');
const pointer=path.join(db,'instalace.json'),base=fs.readFileSync(path.join(installed,'version.txt'),'utf8').trim();
const pub="-----BEGIN PUBLIC KEY-----\nMCowBQYDK2VwAyEAby8pCZTcVE/fwPocxQL/72U1Ip3MOW+LkhTXU+a4dmo=\n-----END PUBLIC KEY-----\n";
const valid=v=>typeof v==='string'&&/^(0|[1-9]\d{0,3})\.(0|[1-9]\d{0,3})\.(0|[1-9]\d{0,3})$/.test(v);
function compare(a,b){const x=a.split('.'),y=b.split('.');return x[0]-y[0]||x[1]-y[1]||x[2]-y[2]}
const hash=b=>createHash('sha256').update(b).digest('hex');
const name=v=>'Teyvat-Atlas-'+v+'.atlas';
const save=(file,data)=>{const t=file+'.'+randomUUID()+'.tmp';try{fs.writeFileSync(t,data,{flag:'wx',flush:true});fs.renameSync(t,file)}finally{fs.rmSync(t,{force:true})}};
function read(f){try{return JSON.parse(fs.readFileSync(f,'utf8'))}catch{return null}}
const fileNames=/^(?:[a-z][a-z0-9-]{0,40}\.(?:mjs|css|js)|Atlas\.html|ilustrace\/[a-z0-9-]{1,34}\.png)$/;
function unpack(location,v) {
 if(!valid(v))throw Error('Chybné číslo verze.');
 const f=path.join(location,name(v)),meta=fs.lstatSync(f);
 if(!meta.isFile()||meta.size>64000000||meta.size<=64)throw Error('Neplatný balíček.');
 const raw=fs.readFileSync(f),payload=raw.subarray(64);
 if(!verify(null,payload,pub,raw.subarray(0,64)))throw Error('Podpis vydání nesouhlasí.');
 const x=JSON.parse(gunzipSync(payload,{maxOutputLength:96000000}).toString('utf8'));
 if(x.app!=='Teyvat Atlas'||x.channel!==1||x.version!==v||!Array.isArray(x.notes)||x.notes.some(n=>typeof n!=='string'||n.length>500)||x.notes.length>12)throw Error('Nepodporovaný formát vydání.');
 if(!x.files?.['server.mjs']||!x.files['Atlas.html']||!x.files['novinky.js'])throw Error('Nekompletní vydání.');
 for(const [k,d] of Object.entries(x.files))if(!fileNames.test(k)||typeof d!=='string'||/^(com\d|lpt\d|con|aux|nul|prn)\./i.test(path.basename(k)))throw Error('Neplatný obsah balíčku.');
 if(!Buffer.from(x.files['Atlas.html'],'base64').toString('utf8').includes('<title>Teyvat Atlas '+v+'</title>'))throw Error('Chybná verze aplikace.');
 return {raw,files:x.files,version:v,id:hash(raw),size:raw.length,notes:x.notes};
}
function stage(b){
 const dest=path.join(db,b.version+'-'+b.id.slice(0,16));
 if(!fs.existsSync(dest)){
  const temp=path.join(db,'priprava-'+randomUUID());fs.mkdirSync(temp);
  try{
   fs.mkdirSync(path.join(temp,'ilustrace'));
   for(const [k,d] of Object.entries(b.files))fs.writeFileSync(path.join(temp,k),d,{flag:'wx',encoding:'base64'});
   fs.renameSync(temp,dest)
  }catch(error){fs.rmSync(temp,{recursive:true,force:true});throw error}
 }
 for(const [k,d] of Object.entries(b.files)){
  const f=path.join(dest,k);
  if(!fs.lstatSync(f).isFile()||!fs.readFileSync(f).equals(Buffer.from(d,'base64')))throw Error('Poškozené soubory aplikace.');
 }
 const target=path.join(db,name(b.version));
 if(!fs.existsSync(target)||(!b.raw.equals(fs.readFileSync(target))))save(target,b.raw);
 return path.join(dest,'server.mjs')
}
function scan(current){
 const names=fs.readdirSync(depot,{withFileTypes:true}).filter(x=>x.isFile()).map(x=>/^Teyvat-Atlas-(.+)\.atlas$/.exec(x.name)?.[1]).filter(x=>valid(x)&&compare(x,current)>0).sort((a,b)=>compare(b,a));
 if(!names.length)return null;
 return unpack(depot,names[0])
}
const test=process.argv.includes('--selfcheck'),offline=process.argv.includes('--offline'),port=test?41869:31763;
const origin='http://127.0.0.1:'+port,session=randomUUID();
if(!valid(base))throw Error('Neplatná instalace.');
fs.mkdirSync(depot,{recursive:true});fs.mkdirSync(db,{recursive:true});
const marker=path.join(db,'zaklad.json');
const previousBase=read(marker)?.version;
const initialPackage=unpack(installed,base);
const baseFile=path.join(db,name(base));
if(!fs.existsSync(baseFile)||hash(fs.readFileSync(baseFile))!==initialPackage.id)save(baseFile,initialPackage.raw);
let state=read(pointer)||{current:base},active=null,pending=false,warning='';
const shouldInstall=previousBase!==base&&(!valid(state.current)||compare(state.current,base)<0);
if(shouldInstall)state={current:base,previous:valid(state.current)&&fs.existsSync(path.join(db,name(state.current)))?state.current:null,installed:Date.now()};
function status(){
 let next=null,error='';
 try{const u=scan(state.current);if(u)next={version:u.version,size:u.size,notes:u.notes,id:u.id}}catch{error='Zdroj aktualizací není dostupný nebo se nepodařilo ověřit vydání. Stávající verzi můžeš dál používat.'}
 const map=read(path.join(dir,'verze.json'))?.spec?.tag;
 return {current:state.current,previous:state.previous||null,installed:state.installed||null,next,session,warning,error,skipped:state.skipped||'',notes:active?.notes||[],map:valid(map)?map:null}
}
function accept(child,msg){
 const reply=data=>child.postMessage({id:msg.id,data});
 if(child!==active?.worker||pending)return reply({error:'Probíhá změna verze.'});
 if(msg.op==='check')return reply(status());
 try{
  let pack;
  if(msg.op==='update'){
   pack=scan(state.current);
   if(!pack||pack.version!==msg.version||pack.id!==msg.hash)return reply({error:'Nabídka se změnila. Zkontroluj ji znovu.'})
  }else if(msg.op==='undo'&&state.previous===msg.version&&compare(state.current,msg.version)>0){
   pack=unpack(db,state.previous)
  }else return reply({error:'Tato verze není dostupná.'});
  const file=stage(pack);pending=true;
  const next={current:pack.version,previous:msg.op==='undo'?null:state.current,skipped:msg.op==='undo'?state.current:'',installed:Date.now()};
  reply({accepted:true,version:pack.version});
  setTimeout(()=>switchTo(pack,file,next).catch(fatal),440)
 }catch{reply({error:'Instalace se nezdařila. Zkontroluj oprávnění složky, balíček a místo na disku. Původní verze zůstala zachovaná.'})}
}
async function boot(pack,file,resume){
 const worker=new Worker(file,{workerData:{root:dir,assets:path.join(installed,'assets'),port,offline,session,version:pack.version,resume,manual:!resume&&process.argv.includes('--update')}});
 let loading=true;
 try{
  await new Promise((resolve,reject)=>{
   const timer=setTimeout(()=>reject(Error('Start aplikace trvá příliš dlouho.')),resume?35000:300000);
   const finish=err=>{clearTimeout(timer);err?reject(err):resolve()};
   worker.on('error',finish);
   worker.on('exit',code=>{if(loading)finish(Error('Start se nezdařil. '+code));else if(active?.worker===worker&&!pending)fatal(Error('Server byl ukončen.'))});
   worker.on('message',msg=>{
    if(msg.type==='started'){if(!msg.ok)return finish(Error('Kontrola spuštění neprošla.'));return finish()}
    if(msg.type==='release')accept(worker,msg)
   })
  });
  const stat=await (await fetch(origin+'/stav',{redirect:'error',signal:AbortSignal.timeout(6000)})).json();
  if(!stat.ready||stat.session!==session||stat.version!==pack.version)throw Error('Neodpovídá správná verze.');
  loading=false;
  return {worker,notes:pack.notes}
 }catch(e){await worker.terminate();throw e}
}
async function switchTo(pack,file,next){
 const old=state;
 await active.worker.terminate();active=null;
 try{
  active=await boot(pack,file,true);
  save(pointer,JSON.stringify(next));state=next;warning='';
 }catch{
  if(active)await active.worker.terminate();
  const back=unpack(db,old.current);active=await boot(back,stage(back),true);
  warning='Nová verze se nespustila. Atlas obnovil původní verzi '+old.current+'.';
 }
 pending=false;
}
function fatal(e){console.error(e.message);process.exit(1)}
try{
 let p;
 try{p=unpack(db,state.current);active=await boot(p,stage(p),false)}
 catch(e){
  if(state.current===base)throw e;
  const old=state.previous||base;p=unpack(db,old);active=await boot(p,stage(p),true);
  state={current:old,skipped:state.current};save(pointer,JSON.stringify(state));
  warning='Po chybě spuštění byla obnovena verze '+old+'.'
 }
 if(shouldInstall||!fs.existsSync(pointer))save(pointer,JSON.stringify(state));
 if(previousBase!==base)save(marker,JSON.stringify({version:base}));
 if(!process.argv.includes('--test')&&process.platform==='win32'){
  const {execFile}=await import('node:child_process');execFile('rundll32.exe',['url.dll,FileProtocolHandler',origin+'/#aplikace'],{windowsHide:true},()=>{})
 }
}catch(e){fatal(e)}
