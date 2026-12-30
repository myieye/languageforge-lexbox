import {goP,go,step,wait,shot,toasts,S,all,word,diff,act,dlg,pid,restart,killBrowser} from './lib.mjs';
// tasks on a phone: fill in definitions and parts of speech while others change and delete the same word, with stalls and kills
const P=5812,C='farm';let b=await all(P,'Harmony',C);
const D=async l=>{const n=await all(P,'Harmony',C);console.log('  DB',l);for(const d of diff(b,n))console.log('     ',d.slice(0,260));b=n;return n};
const T=async l=>(await l.innerText().catch(()=>'-')).replace(/\s+/g,' ').slice(0,400);
let p=await goP(P,`/project/${C}/tasks`,'p10');await wait(5000);const o=await go(P,'/');
await step(p,'10 start',async()=>{await p.getByText('A full explanation of the meaning').tap();await wait(1200);await shot(p,'p10_a');await p.getByText(/^Eng/).last().tap();await wait(2500);await p.getByText(/^mgr\d/).first().tap();await wait(1500);await shot(p,'p10_b');return T(p.getByRole('dialog').last())});
const box=()=>p.getByRole('dialog').last().locator('[contenteditable=true],input:not([type=checkbox])').filter({visible:true}).first();
const cur=async()=>{const t=await T(p.getByRole('dialog').last());const m=/done (.+?) (Eng|Fre) (.+?) (English|French) Eng Type/.exec(t);if(!m)return;return Object.entries(b).find(([,e])=>m[1].startsWith(word(e))&&e.s.some(s=>s.g.en===m[3]))};
const next=()=>p.getByRole('dialog').last().getByRole('button',{name:'Next',exact:true}).tap();
const want=[];
for(const [i,how] of ['other edits','other deletes meaning','plain','kill browser before next'].entries())await step(p,'10 '+how,async()=>{
  const c=await cur();const w=c&&word(c[1]);const tx=`TT${i} def`;await box().tap();await p.keyboard.type(tx,{delay:15});
  if(how==='other edits'||how==='other deletes meaning'){if(!c)return 'no word '+await T(p.getByRole('dialog').last());await o.goto(`http://localhost:${P}/project/${C}/browse?entryId=${c[0]}&entryOpen=true`);await o.locator('[data-field-id="lexemeForm"]').first().waitFor();await wait(700);
    if(how==='other edits'){const g=o.locator('[data-field-id="gloss"] input').first();await g.click();await o.keyboard.press('End');await o.keyboard.type(' other');await o.keyboard.press('Tab')}else{await o.getByRole('button',{name:/^Delete Meaning 1/}).click();await wait(500);await o.getByRole('alertdialog').getByRole('button',{name:/Delete/}).click()}await wait(1200)}
  let f;if(how==='freeze'){f=pid(P);process.kill(f,'SIGSTOP')}
  if(how==='kill server')process.kill(pid(P),'SIGKILL');
  if(how==='kill browser before next'){await wait(900);killBrowser(p);await wait(1200);p=await goP(P,`/project/${C}/tasks`,'p10');await wait(5000);await p.getByText(/^w\dx/).first().tap().catch(()=>{});await wait(1200);await shot(p,'p10_kb');return [w,await T(p.getByRole('dialog').last())]}
  await shot(p,'p10_'+i);if(how!=='kill server')await next().catch(e=>console.log('next: '+e.message.split('\n')[0]));await wait(1200);const say=await toasts(p);const now=await T(p.getByRole('dialog').last());
  if(f){await wait(1500);process.kill(f,'SIGCONT');await wait(2500)}
  if(how==='kill server'){restart('B',P);await wait(14000);await shot(p,'p10_ks');return [w,say,await toasts(p),await T(p.getByRole('dialog').last()),p.url()]}
  want.push([w,tx,how]);return [w,say,await toasts(p),now.slice(0,120)]});
const n=JSON.stringify(await D('tasks'));for(const x of want)console.log(n.includes(x[1])?'stored':'NOT STORED',x);
await p.b.close();await o.b.close();
