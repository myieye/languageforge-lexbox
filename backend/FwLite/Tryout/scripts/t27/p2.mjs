import {go,step,wait,shot,toasts,S,all,word,diff,act,field,dlg,pid,restart} from './lib.mjs';
// a reviewer and a second window on the same words. p2.mjs <first> <count>
const P=5811,C='sena-3',first=+process.argv[2],N=+process.argv[3];let b=await all(P,'Harmony',C);
const D=async l=>{const n=await all(P,'Harmony',C);console.log('  DB',l);for(const d of diff(b,n))console.log('     ',d.slice(0,400));b=n;return n};
const T=async l=>(await l.innerText()).replace(/\s+/g,' ').slice(0,700);
const p=await go(P,'/project/'+C+'/browse');await p.locator('[role=table] [role=row]').first().waitFor({timeout:60000});await wait(1500);const k=p.keyboard;
const e2=await p.c.newPage();e2.setDefaultTimeout(12000);
const menu=async(p,re)=>{await p.locator('header button:has(.i-mdi-dots-vertical)').first().click();await wait(400);await p.getByRole('menuitem',{name:re}).click();await wait(900)};
const named=async p=>{const d=p.getByRole('dialog').filter({has:p.getByRole('textbox')});if(await d.count()){console.log('  asks:',(await T(d.first())).slice(0,120));await d.getByRole('textbox').first().fill('Rita Reviewer');await k.press('Enter');await wait(1000)}};
const id=p=>new URL(p.url()).searchParams.get('entryId');
const bar=p=>p.getByRole('button',{name:/Mark reviewed/}).first();
if(first===0)await step(p,'p2 first mark',async()=>{await p.locator('[role=table] [role=row]').nth(3).click();await wait(1200);await menu(p,/Mark reviewed/);await named(p);await wait(1500);await shot(p,'p2_first');return [await toasts(p),await T(p.locator('main').last())]});
await step(p,'p2 to review',async()=>{const x=p.getByRole('button',{name:/to review/});const t=await T(x.first());await x.first().click();await wait(1500);await p.locator('[role=table] [role=row]').nth(first).click();await wait(1200);return [t,id(p)]});
const want=[];
for(let i=0;i<N;i++)await step(p,'p2 word '+i,async()=>{
  const w=id(p);const before=b[w];const kind=['edit during','edit after mark','edit before','frozen','delete by other'][i%5];const rep=[kind,word(before)];
  await e2.goto(`http://localhost:${P}/project/${C}/browse?entryId=${w}&entryOpen=true`);await e2.locator('[data-field-id="lexemeForm"]').first().waitFor();await wait(700);
  const g=pg=>pg.locator('[data-field-id="gloss"]').first().locator('input').nth(1), n=pg=>pg.locator('[data-field-id="note"]').first().locator('[contenteditable=true]').first();
  const typeG=async(pg,s)=>{await g(pg).click();await pg.keyboard.press('End');await pg.keyboard.type(s,{delay:20})};
  const typeN=async(pg,s)=>{await n(pg).click();await pg.keyboard.press('End');await pg.keyboard.type(s,{delay:20})};
  if(!await g(p).count()){rep.push('no gloss field');await p.getByRole('button',{name:'Next word'}).click();await wait(900);return rep}
  let fz;
  if(kind==='edit during'){await typeG(p,' r'+i);await typeN(e2,' e'+i);await e2.keyboard.press('Tab');await wait(1200);await p.keyboard.type('+',{delay:30});want.push([w,'g',' r'+i+'+'],[w,'n',' e'+i])}
  if(kind==='edit before'){await typeN(e2,' e'+i);await e2.keyboard.press('Tab');await wait(1500);rep.push(await T(p.locator('header').last()));await typeG(p,' r'+i);want.push([w,'g',' r'+i],[w,'n',' e'+i])}
  if(kind==='edit after mark'){await typeG(p,' r'+i);want.push([w,'g',' r'+i])}
  if(kind==='frozen'){fz=pid(P);await typeG(p,' r'+i);process.kill(fz,'SIGSTOP');await typeG(p,'z');want.push([w,'g',' r'+i+'z'])}
  if(kind==='delete by other'){await typeG(p,' r'+i);await menu(e2,/Delete word/);await e2.getByRole('alertdialog').getByRole('button',{name:/Delete/}).click();await wait(1500);rep.push(await toasts(p),(await T(p.locator('main').last())).slice(0,250));await shot(p,'p2_deleted'+i);
    const rs=p.getByRole('button',{name:/Restore/});if(await rs.count()){await rs.first().click();await wait(1200);rep.push('restored')}want.push([w,'g',' r'+i])}
  await wait(300);await bar(p).click();rep.push('marked');
  if(kind==='edit after mark'){await wait(100);await typeN(e2,' e'+i);await e2.keyboard.press('Tab');want.push([w,'n',' e'+i])}
  if(fz){await wait(3500);rep.push(await toasts(p));await shot(p,'p2_frozen'+i);process.kill(fz,'SIGCONT');await wait(2500)}
  await wait(1500);const now=id(p);rep.push(now===w?'STAYED':'moved on');if(now===w){await shot(p,'p2_stay'+i);rep.push(await T(p.locator('header').last()));await p.getByRole('button',{name:'Next word'}).click();await wait(900)}
  rep.push(await toasts(p),await toasts(e2));return rep});
const n=await D('after');for(const [w,f,s] of want){const v=f==='g'?Object.values(n[w]?.s[0]?.g??{}).join('|'):Object.values(n[w]?.note??{}).join('|');if(!v.includes(s))console.log('MISSING',word(n[w]??b[w]),f,s,'have',v)}
await shot(p,'p2_end');await p.b.close();
