import {goP,kb,step,wait,shot,S,all,diff,pid,restart,killBrowser} from './lib.mjs';
const P=5912;const [,,which,parts,ms]=process.argv;let b=await all(P,'Harmony','kula');
const p=await goP(P,'/project/kula/add-words','e'+which);await wait(7000);
const idb=p=>p.evaluate(()=>new Promise((r,j)=>{const q=indexedDB.open('fw-lite-add-words',1);q.onsuccess=()=>{try{const g=q.result.transaction('words').objectStore('words').getAll();g.onsuccess=()=>{q.result.close();r(g.result.map(w=>[w.word,w.gloss,!!w.photo,!!w.recording,w.session.slice(0,4)]))}}catch(e){r('E '+e.message)}};q.onerror=()=>r('err')}));
if(parts.includes('t')){await p.getByTitle(/Select a topic|Change the topic/).tap();await wait(800);await p.locator('[data-topic]').nth(1).tap();await wait(600);await p.locator('[data-topic]').nth(0).tap();await wait(600)}
await p.getByTitle('Type a word').tap({timeout:2000}).catch(()=>{});
const srv=pid(P);process.kill(srv,'SIGSTOP');
try{
if(parts.includes('w'))for(const n of [1,2]){await p.locator('#add-word').tap();await p.keyboard.type(which+'w'+n,{delay:30});await p.keyboard.press('Enter');await p.keyboard.type('g'+n);await p.keyboard.press('Enter')}
if(parts.includes('p')){await p.getByTestId('photo-file').setInputFiles(S+'/T/media/photo.jpg');await wait(600)}
if(parts.includes('r')){await p.getByRole('button',{name:'Record a word'}).tap();await wait(1500);await p.getByRole('button',{name:'Stop recording'}).tap();await wait(800)}
if(parts.includes('d')){await p.getByTitle('This word is done').tap({timeout:3000});await p.getByRole('button',{name:'Record a word'}).tap();await wait(1500);await p.getByRole('button',{name:'Stop recording'}).tap();await wait(800)}
if(parts.includes('h')){await p.getByTitle('This word is done').tap({timeout:3000});await p.locator('#add-word').tap();await p.keyboard.type('half typed')}
await wait(+ms);console.log('idb before kill',JSON.stringify(await idb(p)));
}catch(e){console.log('ERR',e.message.slice(0,300))}
process.kill(srv,'SIGKILL');await wait(300);console.log('idb after server',JSON.stringify(await idb(p)));killBrowser(p);await wait(1500);
restart('B',P);await wait(12000);
const q=await goP(P,'/','e'+which);await wait(2000);console.log('idb on return',JSON.stringify(await idb(q)));await q.goto('http://localhost:5912/project/kula/add-words');await wait(9000);console.log('DB after reopen',diff(b,await all(P,'Harmony','kula')).map(x=>x.slice(0,200)),'idb',JSON.stringify(await idb(q)));await q.b.close();
