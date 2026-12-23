'use strict';
// Teyvat Atlas 0.20.6: review a missing time without losing a wish.
const changes={
 "zdroj/poradce.cjs": [
  [
   "function parseScreen(frame,wanted){",
   "function reviewClock(day,time){\n if(!/^20\\d\\d-\\d\\d-\\d\\d$/.test(day)||!/^(?:[01]\\d|2[0-3]):[0-5]\\d:[0-5]\\d$/.test(time))return '';\n const iso=day+'T'+time,n=Date.parse(iso+'Z');\n return Number.isFinite(n)&&new Date(n).toISOString().slice(0,19)===iso?day+' '+time:''\n}\nfunction parseScreen(frame,wanted,review=false){"
  ],
  [
   "  if(!time){miss++;continue}\n  const [yr,mo,day,hr,min,sec]=time.slice(1).map(v=>v.padStart(2,'0')),date=yr+'-'+mo+'-'+day+' '+hr+':'+min+':'+sec;\n  const stampMs=Date.parse(date.replace(' ','T')+'Z');\n  if(!Number.isFinite(stampMs)||new Date(stampMs).toISOString().slice(0,19)!==date.replace(' ','T')){miss++;continue}",
   "  let date='',needsClock=false;\n  if(time){\n   const parts=time.slice(1).map(v=>v.padStart(2,'0'));\n   date=reviewClock(parts.slice(0,3).join('-'),parts.slice(3).join(':'))\n  }\n  if(!date&&review&&line.item){\n   // Date-only data stays explicitly incomplete. Never use a neighbouring time or midnight.\n   const day=[line.stamp,stampBand,line.text].map(v=>/\\b(20\\d\\d-\\d\\d-\\d\\d)\\b/.exec(tidy(v))?.[1]).find(Boolean);\n   if(day&&Number.isFinite(Date.parse(day+'T00:00:00Z'))&&new Date(day+'T00:00:00Z').toISOString().startsWith(day+'T')){\n    date=day;needsClock=true\n   }\n  }\n  if(!date){miss++;continue}\n  function accept(row){\n   if(needsClock)row={...row,uncertain:true,needsClock:true,preview:typeof line.preview==='string'&&/^\\/9j\\/[a-zA-Z0-9+/=]{1,16000}$/.test(line.preview)?line.preview:''};\n   rows.push(row)\n  }"
  ],
  [
   "  if(choice){rows.push(choice);continue}",
   "  if(choice){accept(choice);continue}"
  ],
  [
   "  if(choice)rows.push(choice);else miss++;",
   "  if(choice)accept(choice);else miss++;"
  ],
  [
   "return {chance14,stats14,forecast14,data,priorities,phase,maxTalents,gates,nextTalent,calculate,rotate,banners,wish,parseWishes,combine,pity,knownItem,parseScreen,mergeScreen,mergeExport}",
   "return {chance14,stats14,forecast14,data,priorities,phase,maxTalents,gates,nextTalent,calculate,rotate,banners,wish,parseWishes,combine,pity,knownItem,parseScreen,reviewClock,mergeScreen,mergeExport}"
  ]
 ],
 "zdroj/prani.inc": [
  [
   " function summary(){\n  const n=box.querySelectorAll('.wsItem').length;\n  $('wsN').textContent=pages.size+' str. · '+n+' přání'+(skipped?' · ke kontrole '+skipped:'');foot.hidden=!n;\n  approve.disabled=active;commit.disabled=active||!approve.checked;",
   " function readWhen(item){\n  const special=item.querySelector('.wsClock');\n  if(special){\n   const [day,clock]=special.querySelectorAll('input');\n   return H.reviewClock(day.value,clock.value.trim())\n  }\n  const v=item.querySelector('input[type=\"datetime-local\"]').value;\n  return (v.length===16?v+':00':v).replace('T',' ')\n }\n function summary(){\n  const n=box.querySelectorAll('.wsItem').length;\n  let missing=0;\n  for(const field of box.querySelectorAll('.wsClock')){\n   const ok=!!readWhen(field.closest('.wsItem'));field.classList.toggle('wsPending',!ok);\n   if(!ok)missing++\n  }\n  $('wsN').textContent=pages.size+' str. · '+n+' přání'+(skipped?' · ke kontrole '+skipped:'')+(missing?' · doplnit čas u '+missing:'');foot.hidden=!n;\n  approve.disabled=active||missing>0;commit.disabled=approve.disabled||!approve.checked;"
  ],
  [
   " function page(data,t=H.parseScreen(data,type)){",
   " function pageKey(data,t){\n  if(Number.isSafeInteger(data.page)&&data.page>0)return 'page-'+data.page+'-'+t.rows[0].date.slice(0,10);\n  return JSON.stringify(t.rows.map(r=>[r.date,r.name,r.rank]))\n }\n function page(data,t=H.parseScreen(data,type,true)){"
  ],
  [
   "  const key=JSON.stringify(t.rows.map(r=>[r.date,r.name,r.rank]));",
   "  const key=pageKey(data,t);"
  ],
  [
   "   item.innerHTML='<input aria-label=\"Název předmětu\" maxlength=\"100\" required value=\"'+E(row.name)+'\"><select aria-label=\"Vzácnost\">'+[0,3,4,5].map(k=>'<option value=\"'+k+'\" '+(row.rank===k?'selected':'')+'>'+(k?k+'★':'Ověřit')+'</option>').join('')+'</select><input aria-label=\"Čas ze hry\" type=\"datetime-local\" step=\"1\" required value=\"'+row.date.replace(' ','T')+'\"><button type=\"button\" class=\"agText\" aria-label=\"Odebrat řádek\">×</button>';",
   "   const when=row.needsClock?'<div class=\"wsClock\"><input aria-label=\"Datum ze hry\" type=\"date\" required value=\"'+E(row.date)+'\"><input aria-label=\"Doplň čas včetně sekund\" placeholder=\"HH:MM:SS\" autocomplete=\"off\" type=\"text\" maxlength=\"8\" required></div>':'<input aria-label=\"Čas ze hry\" type=\"datetime-local\" step=\"1\" required value=\"'+row.date.replace(' ','T')+'\">';\n   item.innerHTML='<input aria-label=\"Název předmětu\" maxlength=\"100\" required value=\"'+E(row.name)+'\"><select aria-label=\"Vzácnost\">'+[0,3,4,5].map(k=>'<option value=\"'+k+'\" '+(row.rank===k?'selected':'')+'>'+(k?k+'★':'Ověřit')+'</option>').join('')+'</select>'+when+'<button type=\"button\" class=\"agText\" aria-label=\"Odebrat řádek\">×</button>';\n   if(row.needsClock){\n    const detail=document.createElement('div');detail.className='wsClockHelp';\n    detail.textContent='Doplň čas včetně sekund podle hry.';\n    if(row.preview){\n     const img=document.createElement('img');img.alt='Čas přání ze hry';img.src='data:image/jpeg;base64,'+row.preview;\n     detail.append(img)\n    }\n    item.append(detail);\n    const input=item.querySelector('.wsClock input[type=text]');\n    input.oninput=()=>{if(/^\\d{6}$/.test(input.value))input.value=input.value.replace(/(..)(..)(..)/,'$1:$2:$3')}\n   }"
  ],
  [
   "  pages.set(key,part);skipped+=t.miss;box.append(part);dirty();tone();",
   "  pages.set(key,part);skipped+=t.miss;box.append(part);dirty();tone();\n  if(t.rows.some(r=>r.needsClock)){\n   box.scrollTop+=part.getBoundingClientRect().top-box.getBoundingClientRect().top;\n   return 'Stránka je v náhledu. Doplň chybějící časy ve žlutých řádcích.'\n  }"
  ],
  [
   "   const count=pages.size,t=H.parseScreen(data,type);\n   if(auto&&!data.waiting&&t.rows.length){\n    const same=pages.has(JSON.stringify(t.rows.map(r=>[r.date,r.name,r.rank])));\n    if(!same&&data.page&&data.page!==expected)return stop('Očekávám stranu '+expected+', hra ukazuje '+data.page+'. Vrať se na chybějící stranu. Dosavadní náhled zůstává.');\n    if(!same&&t.rows.some((r,i)=>i?r.date>t.rows[i-1].date:oldest&&r.date>oldest))return stop('Časy přání nenavazují. Zkontroluj pořadí a poslední stránku.');",
   "   const count=pages.size,t=H.parseScreen(data,type,true);\n   if(auto&&!data.waiting&&t.rows.length){\n    const same=pages.has(pageKey(data,t));\n    if(!same&&data.page&&data.page!==expected)return stop('Očekávám stranu '+expected+', hra ukazuje '+data.page+'. Vrať se na chybějící stranu. Dosavadní náhled zůstává.');\n    if(!same&&!t.rows.some(r=>r.needsClock)&&t.rows.some((r,i)=>i?r.date>t.rows[i-1].date:oldest&&r.date>oldest))return stop('Časy přání nenavazují. Zkontroluj pořadí a poslední stránku.');"
  ],
  [
   "   note.textContent=(manualHint?manualHint+' ':'')+page(data,t);",
   "   note.textContent=(manualHint?manualHint+' ':'')+page(data,t);\n   if(pages.size>count&&t.rows.some(r=>r.needsClock))return stop(note.textContent);"
  ],
  [
   "  auto=automatic;manualHint=\"\";seen=false;expected=pages.size+1;verified=0;oldest='';retry=0;",
   "  auto=automatic;manualHint=\"\";seen=false;expected=pages.size+1;verified=0;oldest='';retry=0;\n  if(auto&&box.querySelector('.wsPending'))return stop('Před dalším automatickým čtením doplň chybějící časy.');"
  ],
  [
   "    for(const input of part.querySelectorAll('input[type=\"datetime-local\"]')){\n     const date=input.value.replace('T',' ');\n     if(date&&(!oldest||date<oldest))oldest=date.length===16?date+':00':date",
   "    for(const item of part.querySelectorAll('.wsItem')){\n     const date=readWhen(item);\n     if(date&&(!oldest||date<oldest))oldest=date"
  ],
  [
   "    const [name,rank,date]=item.querySelectorAll('input,select');\n    if(!+rank.value||!name.value.trim()||!date.value)throw Error('Doplň název, vzácnost a čas v každém řádku.');\n    return {name:name.value.trim(),rank:+rank.value,date:(date.value.length===16?date.value+':00':date.value).replace('T',' ')}",
   "    const [name,rank]=item.querySelectorAll('input,select'),date=readWhen(item);\n    if(!+rank.value||!name.value.trim()||!date)throw Error('Doplň název, vzácnost a čas v každém řádku.');\n    return {name:name.value.trim(),rank:+rank.value,date}"
  ]
 ],
 "zdroj/styl.css": [
  [
   "#atlasDialog .wsItem :is(input,select){min-width:0;margin:0;font:inherit;width:100%;padding:.55em}",
   "#atlasDialog .wsItem :is(input,select){min-width:0;margin:0;font:inherit;width:100%;padding:.55em}\n.wsClock{display:grid;grid-template-columns:1.2fr 1fr;gap:6px;min-width:0}\n#atlasDialog .wsPending input[type=text]{border:2px solid #995a1e;background:#fffaf0;color:#34213b;font-variant-numeric:tabular-nums}\n.wsClockHelp{grid-column:1/-1;display:flex;flex-wrap:wrap;gap:6px;align-items:center;justify-content:space-between;font-size:.94em;padding:.2em .5em}\n.wsClockHelp img{display:block;width:min(100%,360px);height:auto;border-radius:6px}\n@media(max-width:680px){.wsItem .wsClock{grid-column:1/-1;grid-row:2}.wsItem .wsClock input:last-of-type{grid-column:2;grid-row:1}}"
  ]
 ],
 "instalace/AtlasLive.cs": [
  [
   "   return stream.Length>11500?\"\":Convert.ToBase64String(stream.ToArray());\n  }\n }",
   "   return stream.Length>11500?\"\":Convert.ToBase64String(stream.ToArray());\n  }\n }\n static string ClockDigits(string raw){\n  // This is used only on six isolated glyphs from the time column.\n  string digits=Regex.Replace(raw,@\"\\s+\",\"\").Replace('O','0').Replace('o','0').Replace('I','1').Replace('l','1');\n  if(!Regex.IsMatch(digits,@\"^(?:[01][0-9]|2[0-3])[0-5][0-9][0-5][0-9]$\"))return \"\";\n  return digits.Substring(0,2)+\":\"+digits.Substring(2,2)+\":\"+digits.Substring(4);\n }"
  ],
  [
   "   // YYYY-MM-DD HH:MM:SS. Skip the separators only if both are visibly smaller than digits.\n   if(spans.Count!=18)continue;\n   var chars=spans.GetRange(10,8);\n   int high=0;foreach(var c in chars)high=Math.Max(high,c.Height);\n   if(high<7||chars[2].Height>high*.88||chars[5].Height>high*.88)continue;\n   if(chars[2].Width>high*.50||chars[5].Width>high*.50)continue;\n   chars.RemoveAt(5);chars.RemoveAt(2);\n   if(chars.Exists(c=>c.Height<high*.76||c.Width>high))continue;\n   // Recognition improves when colons are replaced by small gaps and glyphs are a consistent size.\n   using(var strip=new Bitmap(280,76,PixelFormat.Format32bppArgb)){\n    using(var g=Graphics.FromImage(strip)){\n     g.Clear(Color.White);g.InterpolationMode=InterpolationMode.HighQualityBicubic;\n     for(int i=0;i<6;i++){\n      var c=chars[i];\n      int dw=Math.Min(37,Math.Max(12,c.Width*48/c.Height));\n      g.DrawImage(b,new Rectangle(36+i*41-dw/2,14,dw,48),x0+c.X,top+c.Y,c.Width,c.Height,GraphicsUnit.Pixel);\n     }\n    }\n    var digits=Regex.Replace(Recognize(strip),@\"\\s+\",\"\");\n    if(Regex.IsMatch(digits,@\"^(?:[01]\\d|2[0-3])[0-5]\\d[0-5]\\d$\"))\n     return digits.Substring(0,2)+\":\"+digits.Substring(2,2)+\":\"+digits.Substring(4);",
   "   // The date itself was already verified by OCR. A thin dash in that date may disappear,\n   // so derive the clock from the final glyphs, requiring two separate colon shapes.\n   if(spans.Count<13||spans.Count>23)continue;\n   var chars=spans.GetRange(spans.Count-8,8);\n   int high=0;foreach(var c in chars)high=Math.Max(high,c.Height);\n   if(high<7||chars[0].X<high*4)continue;\n   bool colons=true;\n   foreach(int index in new[]{2,5}){\n    var colon=chars[index];\n    if(colon.Height>high*.94||colon.Width>high*.48){colons=false;break;}\n    int groups=0;bool on=false;\n    for(int y=colon.Top;y<colon.Bottom;y++){\n     bool ink=false;\n     for(int x=colon.Left;x<colon.Right;x++)if(values[x,y]<cut){ink=true;break;}\n     if(ink&&!on)groups++;\n     on=ink;\n    }\n    if(groups!=2){colons=false;break;}\n   }\n   if(!colons)continue;\n   chars.RemoveAt(5);chars.RemoveAt(2);\n   if(chars.Exists(c=>c.Height<high*.68||c.Width>high*1.12))continue;\n   for(int attempt=0;attempt<3;attempt++){\n    int size=attempt==0?48:attempt==1?34:52;\n    int pitch=attempt==0?41:attempt==1?26:42;\n    using(var strip=new Bitmap(6*pitch+36,size+32,PixelFormat.Format32bppArgb)){\n     using(var g=Graphics.FromImage(strip)){\n      g.Clear(Color.White);g.InterpolationMode=InterpolationMode.HighQualityBicubic;\n      for(int i=0;i<6;i++){\n       var c=chars[i];\n       int dw=Math.Min(pitch-3,Math.Max(size/4,c.Width*size/c.Height));\n       int left=18+i*pitch+(pitch-dw)/2;\n       g.DrawImage(b,new Rectangle(left,16,dw,size),x0+c.X,top+c.Y,c.Width,c.Height,GraphicsUnit.Pixel);\n      }\n     }\n     if(attempt>0){\n      int lo=min+(max-min)*18/100,span=Math.Max(1,(max-min)*65/100);\n      for(int x=0;x<strip.Width;x++)for(int y=0;y<strip.Height;y++){\n       int shade=Math.Min(255,Math.Max(0,(Light(strip.GetPixel(x,y))-lo)*255/span));\n       strip.SetPixel(x,y,Color.FromArgb(shade,shade,shade));\n      }\n     }\n     var clock=ClockDigits(Recognize(strip));\n     if(clock!=\"\")return clock;\n    }"
  ],
  [
   "   var lines=new List<object>();\n   bool previewed=false;",
   "   var lines=new List<object>();\n   int previewRoom=65000;"
  ],
  [
   "       else if(!previewed){preview=TimePreview(b,r);previewed=true;}",
   "       else if(previewRoom>0){\n        string image=TimePreview(b,r);\n        if(image.Length<=previewRoom){preview=image;previewRoom-=image.Length;}\n       }"
  ]
 ]
};
function checkPreview(H,assert){
 const words=[{x:780,y:170,t:'Character Event Wish'}];
 const names=['Slingshot','Raven Bow','Magic Guide','The Bell','Harbinger of Dawn'];
 const frame={words,width:2000,height:1000,lines:names.map((name,i)=>({
  y:320+i*88,item:name,stamp:'2024-02-11'+(i?' 01:04:47':''),
  text:'Weapon '+name+' Character Event 2024- Wish-2 02-11'
 }))};
 const strict=H.parseScreen(frame,301);
 assert.equal(strict.rows.length,4);assert.equal(strict.miss,1);
 const pending=H.parseScreen(frame,301,true);
 assert.equal(pending.rows.length,5);assert.equal(pending.miss,0);
 assert.equal(pending.rows[0].needsClock,true);assert.equal(pending.rows[0].date,'2024-02-11');
 assert.equal(pending.rows[0].name,names[0]);assert.equal(pending.rows[0].rank,3);
 assert.equal(pending.rows[3].rank,4);
 assert.equal(H.parseScreen(frame,200,true).wrong,301);
 assert.throws(()=>H.mergeScreen([],pending.rows,301));
 for(const time of ['01:04','01:04:60','24:00:00','00:61:01','','01:04:4l'])assert.equal(H.reviewClock('2024-02-11',time),'');
 assert.equal(H.reviewClock('2024-02-31','00:00:00'),'');
 assert.equal(H.reviewClock('2024-02-11','00:00:00'),'2024-02-11 00:00:00');
 const first=pending.rows[0];
 first.date=H.reviewClock(first.date,'01:04:47');
 assert.equal(first.date,'2024-02-11 01:04:47');
 const rows=H.mergeScreen([],pending.rows,301);assert.equal(rows.length,5);
 assert.equal(H.mergeScreen(rows,pending.rows,301).length,5);
 frame.lines[0].stamp='2024-02-11 01:04:47';
 const done=H.parseScreen(frame,301,true);assert.equal(done.rows.length,5);
 assert.equal(done.rows.some(x=>x.needsClock),false);
 assert.equal(done.rows[0].date,'2024-02-11 01:04:47');
}
const fs=require('node:fs'),path=require('node:path'),assert=require('node:assert/strict');
function patch(source,edits){
 let text=source.replace(/\r\n/g,'\n');
 for(const [before,after] of edits){
  if(text.split(before).length!==2)throw Error('Incorrect source revision at '+before.slice(0,65));
  text=text.replace(before,()=>after);
 }
 return text
}
if(process.argv[2]==='--project'){
 const root=path.resolve(process.argv[3]||'.');
 const files=Object.entries(changes).map(([name,edits])=>{
  const file=path.join(root,name),src=fs.readFileSync(file,'utf8');
  return [file,patch(src,edits)]
 });
 const logic=files[0][1],ui=files[1][1];
 new Function(ui);
 checkPreview(new Function('GameCosts',logic+'\nreturn Helpers')(require(path.join(root,'zdroj','naklady.cjs'))),assert);
 for(const [file,text] of files)fs.writeFileSync(file,text);
 console.log('PASS applied and tested project changes');
}else{
 // This test runs after installer/verify.cjs verified the existing signed package.
 const source=path.resolve(__dirname,'..','..','updates','Teyvat-Atlas-0.20.6.atlas');
 const payload=fs.readFileSync(source);
 assert.equal(require('node:crypto').createHash('sha256').update(payload).digest('hex'),'f5c8baa58040b06505977b8563f045d5bb3bbcc39559a827fa75faf719b6dd0d');
 const app=JSON.parse(require('node:zlib').gunzipSync(payload.subarray(64)));
 let html=Buffer.from(app.files['Atlas.html'],'base64').toString('utf8');
 for(const [name,edits] of Object.entries(changes))if(name.startsWith('zdroj/'))html=patch(html,edits);
 const a=html.indexOf('function reviewClock('),b=html.indexOf('function screenKey(',a);
 const c=html.indexOf('function wishScreenDialog()'),d=html.indexOf('function wishStats14()',c);
 assert(a>0&&b>a&&c>0&&d>c);
 new Function(html.slice(c,d));
 const st=html.indexOf('const banners={301:'),end=html.indexOf('function parseWishes(',st);
 assert(st>0&&end>st);
 const combineStart=html.indexOf('function combine(old,rows)',end),combineEnd=html.indexOf('function pity(',combineStart);
 assert(combineStart>0&&combineEnd>combineStart);
 const functions=html.slice(st,end)+'\n'+html.slice(combineStart,combineEnd);
 const testData={arms:{1:['Slingshot',3],2:['Raven Bow',3],3:['Magic Guide',3],4:['The Bell',4],5:['Harbinger of Dawn',3]}};
 const H=new Function('data',functions+'\nreturn {parseScreen,reviewClock,mergeScreen}')(
  testData
 );
 checkPreview(H,assert);
 console.log('PASS missing clock preview, correction, time validation, deduplication, wrong banner, UI script');
}
