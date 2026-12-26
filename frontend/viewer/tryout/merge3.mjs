// Phone, 390 px: the open word is merged, a comment is being written, Restore, Back
import {start, shot, field, type, api, rows, steps, J} from './libm.mjs';
const u='/project/lab/browse'; const ids = Object.fromEntries((await api('Harmony','lab','entries')).map(e=>[e.lexemeForm.seh,e.id]));
const post = p => api('Harmony','lab',p,{method:'POST'});
const {browser, open} = await start({phone:true, ctx:{viewport:{width:390,height:844}}}); const p = await open(u); await p.waitForTimeout(6000); p.setDefaultTimeout(8000); const step = steps(p);
const [,, source='moto', target='maji'] = process.argv;
const sh = async w => { const e = await api('Harmony','lab','entry/'+ids[w]); return e.senses ? e.senses.map(s=>[s.gloss.en, s.exampleSentences.length+' ex', s.pictures.length+' pics']) : String(e).slice(0,80); };
await step('1 the open word is merged while a comment is written', async()=>{ await rows(p).filter({hasText:source}).first().tap(); await field(p,'lexemeForm').waitFor(); await p.waitForTimeout(700); await shot(p,'p1a');
  await p.getByRole('button',{name:/comment/i}).first().tap(); await p.waitForTimeout(900); await shot(p,'p1b'); await p.getByRole('button',{name:/conversation/i}).last().tap(); await p.waitForTimeout(600); await shot(p,'p1b2');
  await p.keyboard.type(' comment not sent'); await shot(p,'p1c');
  const r=await post(`lab/merge?source=${ids[source]}&target=${ids[target]}&combine=true`); J(' merged', !!r.senses); await p.waitForTimeout(1500); await shot(p,'p1d'); J(' text', (await p.locator('body').innerText()).slice(-350)); });
await step('2 send the comment anyway', async()=>{ const s=p.getByRole('button',{name:'Comment',exact:true}); J(' send', await s.count()); await s.last().tap({timeout:4000}); await p.waitForTimeout(1500); await shot(p,'p2'); J(' threads kept text', await p.locator('textarea').evaluateAll(t=>t.map(x=>x.value))); J(' text', (await p.locator('body').innerText()).slice(-350)); });
await step('3 back, restore', async()=>{ await p.goto(`http://localhost:5490${u}?entryId=${ids[source]}&entryOpen=true`); await p.waitForTimeout(3500); await shot(p,'p3a'); await p.getByRole('button',{name:/restore/i}).first().tap(); await p.waitForTimeout(2500); await shot(p,'p3b'); J(' '+source, await sh(source)); J(' '+target, await sh(target)); });
J('errs', p.errs.map(e=>e.slice(0,250))); await browser.close();
