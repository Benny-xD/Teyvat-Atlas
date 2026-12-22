'use strict';
// Accept only a visible, direct user click on the local Atlas page.
if(location.origin==='http://127.0.0.1:31763'&&location.pathname==='/'&&window.top===window){
 const get=id=>document.getElementById(id);
 const btn=get('syncHoyo');
 if(btn&&get('whoUid')&&get('accountBox')){
  let running=false;
  async function send(event){
   const b=event.currentTarget,uid=get('whoUid').dataset.uid;
   if(!event.isTrusted||!navigator.userActivation.isActive||running||b.disabled||!get('accountBox').open||document.visibilityState!=='visible'||!(b.id==='firstHoyo'&&uid==='')&&!/^[1-9]\d{8,9}$/.test(uid))return;
   const kind=b.id==='readAmount'?'material':'chronicle';
   let value;running=true;
   try{value=await chrome.runtime.sendMessage({kind,uid,material:kind==='material'?get('matName').dataset.name:''})}
   catch{value={error:'Doplněk se odpojil. Obnov stránku Atlasu.'}}
   finally{running=false}
   document.dispatchEvent(new CustomEvent('atlas-result',{detail:JSON.stringify({uid,kind,value})}))
  }
  btn.addEventListener('click',send,true);get('firstHoyo')?.addEventListener('click',send,true);get('readAmount').addEventListener('click',send,true);
  btn.dataset.extension='yes';btn.dataset.bridge='0.7.3';document.dispatchEvent(new Event('atlas-ready'))
 }
}
