import {start,sleep,log,shot,btns,words,T,get} from './lib.mjs';
const A=await start('C'); const p=A.page; const before=new Set((await words('C')).map(e=>e.id));
await p.goto('/project/lab/add-words'); await p.getByRole('button',{name:'Record a word'}).waitFor({timeout:60000}); await sleep(1500);
await p.getByRole('button',{name:'Select a topic'}).click(); await sleep(800); await shot(p,'p2-topic'); log((await p.getByRole('dialog').last().innerText()).replace(/\n+/g,'|').slice(0,500)); 
const dlg=p.getByRole('dialog').last(); await dlg.getByRole('button').nth(2).click(); await sleep(800); await shot(p,'p2-topic2');
if(await p.getByRole('dialog').count()){log('still open',(await p.getByRole('dialog').last().innerText()).replace(/\n+/g,'|').slice(0,300)); await p.keyboard.press('Escape'); await sleep(500)}
const rec=()=>p.getByRole('button',{name:/Record a word|Stop recording/});
for(let i=0;i<15;i++){
  const photo=async()=>{await p.getByTestId('photo-file').setInputFiles(`${T}/media/w${i}.jpg`);await sleep(700)};
  const voice=async()=>{const b=await rec().boundingBox();const x=b.x+b.width/2,y=b.y+b.height/2;if(i%3===0){await p.mouse.move(x,y);await p.mouse.down();await sleep(1500);await p.mouse.up()}else{await p.touchscreen.tap(x,y).catch(()=>rec().click());await sleep(1200);await rec().click()}await sleep(900)};
  if(i%5===4){await voice();await photo()}else{await photo();if(i!==7)await voice()} // word 7 gets no voice
  if(i===1||i===4||i===8)await shot(p,'p2-card'+i);
  if(i===10){await p.reload();await rec().waitFor();await sleep(1500);await shot(p,'p2-reload')}
}
await sleep(1500); await shot(p,'p2-end'); 
const mine=(await words('C')).filter(e=>!before.has(e.id)); log('new',mine.length,mine.map(e=>`${Object.keys(e.lexemeForm)}/${e.senses.map(s=>s.pictures.length+'p'+s.semanticDomains.map(d=>d.code))}`));
await p.goto('/project/lab/browse'); await sleep(3500); await shot(p,'p2-browse');
const rows=p.locator('[role=row],[role=listitem]'); log('rows',await rows.count());
await A.ctx.close();
