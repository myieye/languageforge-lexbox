import {goP,kb,step,wait,shot,S,all,diff,pid,restart,killBrowser} from './lib.mjs';
const P=5912;const which=process.argv[2];let b=await all(P,'Harmony','kula');
const p=await goP(P,'/project/kula/add-words','d'+which);await wait(7000);
const idb=()=>p.evaluate(()=>new Promise((r,j)=>{const q=indexedDB.open('fw-lite-add-words',1);q.onsuccess=()=>{try{const g=q.result.transaction('words').objectStore('words').getAll();g.onsuccess=()=>{q.result.close();r(g.result.map(w=>[w.word,w.gloss,!!w.photo,!!w.recording,w.session.slice(0,4)]))}}catch(e){r('E '+e.message)}};q.onerror=()=>r('err')}));
console.log(which,'idb0',await idb());
await p.getByTitle('Type a word').tap({timeout:2000}).catch(()=>{});
const i=p.locator('#add-word');await i.tap();const w=which+'neno';await p.keyboard.type(w,{delay:40});await p.keyboard.press('Enter');
if(which!='q')await wait(1500);
await p.keyboard.type('head'+which,{delay:40});await p.keyboard.press('Enter');
process.kill(pid(P),'SIGKILL');await wait(200);console.log('idb at once',JSON.stringify(await idb()));await wait(3000);console.log('idb later',JSON.stringify(await idb()));await shot(p,'c3_'+which);
console.log((await p.locator('body').innerText()).replace(/\s+/g,' ').slice(0,300));
restart('B',P);await wait(12000);if(which=='k'){killBrowser(p);await wait(1000)}else{await wait(8000);console.log('idb live',JSON.stringify(await idb()));}
console.log('DB',diff(b,await all(P,'Harmony','kula')));if(which!='k')await p.b.close();
const q=await goP(P,'/project/kula/add-words','d'+which);await wait(9000);console.log('DB after reopen',diff(b,await all(P,'Harmony','kula')).map(x=>x.slice(0,300)));await q.b.close();
