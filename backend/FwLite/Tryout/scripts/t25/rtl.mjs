import {start,sleep,log,shot,btns,words,api,rich,uid,open} from './lib.mjs';
const B=await start('D'),A=await start('C'); const p=B.page,q=A.page; await p.goto('/project/lab/browse'); await sleep(8000);
const ar={nyumba:['بَيْتٌ','مسكن (دار) 12'],mbuzi:['مَاعِزٌ','حيوان، له قرون'],mwana:['وَلَدٌ','abc طفل'],maji:['مَاءٌ','ماء 3.5']};
for(const w in ar){const e=(await words('D')).find(e=>e.lexemeForm.ar===w);const f=structuredClone(e);f.lexemeForm.ar=ar[w][0];f.senses[0].gloss.en=ar[w][1];f.senses[0].exampleSentences[0].sentence=rich('قال: "'+ar[w][0]+'" (2)','ar');await api(p,'updateEntryOverNewer',e,f);}
const l=await words('D');const id=l.find(e=>e.lexemeForm.ar===ar.mwana[0]).id;
await open(p,id);await sleep(800);await shot(p,'rtl-1');await p.locator('[data-field-id="sentence"]').first().scrollIntoViewIfNeeded();await sleep(300);await shot(p,'rtl-2');
await p.goto('/project/lab/duplicates');await sleep(3000);
const i2=l.find(e=>e.lexemeForm.ar===ar.nyumba[0]).id;await open(p,i2);await p.locator('button').filter({has:p.locator('.i-mdi-dots-vertical')}).first().click();await sleep(500);await p.getByText(/Merge with/).first().click();await sleep(700);await p.getByRole('dialog').getByRole('textbox').fill(ar.mbuzi[0]);await sleep(1500);await p.getByTestId('merge-candidate').first().click();await sleep(1500);await shot(p,'rtl-3');
await p.goto('/project/lab/activity');await sleep(4000);await shot(p,'rtl-4');
await q.goto('/project/lab/browse?entryId='+id+'&entryOpen=true');await sleep(6000);await shot(q,'rtl-5');
await A.ctx.close();await B.ctx.close();
