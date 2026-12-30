import {go,step,wait,shot,toasts,S,all,word,diff} from './lib.mjs';
const P=5812,C='farm';let b=await all(P,'Harmony',C);
const D=async l=>{const n=await all(P,'Harmony',C);console.log('  DB',l);for(const d of diff(b,n))console.log('     ',d.slice(0,260));b=n;return n};
const T=async l=>(await l.innerText().catch(()=>'-')).replace(/\s+/g,' ').slice(0,260);
const p=await go(P,`/project/${C}/tasks`,{phone:true});await wait(8000);const o=await go(P,'/');
await p.getByText('A full explanation of the meaning').tap();await wait(1200);await p.getByText(/^Eng/).last().tap();await wait(6000);
const list=await p.locator('main').last().innerText();const lines=list.split('\n').map(x=>x.trim());const cnt={};for(const e of Object.values(b))cnt[word(e)]=(cnt[word(e)]??0)+1;const ws=Object.values(b).filter(e=>e.s.length===1&&e.s[0].g.en&&!Object.keys(e.s[0].d).length&&lines.includes(e.s[0].g.en)).map(e=>e.s[0].g.en).slice(0,3);console.log(ws,lines.slice(0,30));
for(const [i,how] of ['other edits','other deletes meaning','other deletes word'].entries())await step(p,'12 '+how,async()=>{const w=ws[i];const id=Object.keys(b).find(x=>b[x].s[0]?.g.en===w);
 if(!await p.getByRole('dialog').count()){await p.locator('main').last().getByText(w,{exact:true}).first().tap()}await wait(1200);const d=p.getByRole('dialog').last();const box=d.locator('[contenteditable=true]').filter({visible:true}).first();await box.tap();await p.keyboard.type('TASK'+i,{delay:15});
 await o.goto(`http://localhost:${P}/project/${C}/browse?entryId=${id}&entryOpen=true`);await o.locator('[data-field-id="lexemeForm"]').first().waitFor();await wait(700);
 if(i===0){const g=o.locator('[data-field-id="gloss"] input').first();await g.click();await o.keyboard.press('End');await o.keyboard.type(' other');await o.keyboard.press('Tab');const g2=o.locator('[data-field-id="definition"] [contenteditable=true]').first();await g2.click();await o.keyboard.type('OTHERDEF');await o.keyboard.press('Tab')}
 else if(i===1)await o.getByRole('button',{name:/^Delete Meaning 1/}).click();else{await o.locator('header button:has(.i-mdi-dots-vertical)').first().click();await wait(400);await o.getByRole('menuitem',{name:/Delete word/}).click()}
 if(i){await wait(500);await o.getByRole('alertdialog').getByRole('button',{name:/Delete/}).click()}await wait(1500);
 const mid=await T(d);await shot(p,'p12_'+i);const nx=d.getByRole('button',{name:'Next',exact:true});if(await nx.count()&&await nx.isEnabled())await nx.tap();await wait(1500);const r=[w,mid,await toasts(p),await T(p.getByRole('dialog').last())];await p.keyboard.press('Escape');await wait(900);return r});
await D('tasks');await p.b.close();await o.b.close();
