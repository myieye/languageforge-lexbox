import {go,step,wait,shot,toasts,find,field,S,dlg,api} from './lib.mjs';
const q=await go(5902,'/project/kula/browse',{phone:true});await wait(5000);
const E=async w=>(await api(5902,'Harmony','kula','entries')).filter(e=>Object.values(e.lexemeForm).includes(w)).map(e=>({lex:e.lexemeForm,cit:e.citationForm,note:e.note,s:e.senses.map(s=>[s.gloss,JSON.stringify(s.definition),s.partOfSpeech?.name?.en,s.exampleSentences?.length])}));
const letter=l=>q.locator('[role=toolbar] button').filter({hasText:l}).last().tap();
await step(q,'p1 new',async()=>{await q.getByRole('button',{name:/^New/}).tap();await wait(1200)});
await step(q,'p1 typed',async()=>{const i=dlg(q).locator('input').first();await i.tap();await q.keyboard.type('mba');await wait(500);await letter('ŋ');await q.keyboard.type('a');await wait(500);return await i.inputValue()});
await step(q,'p1 gloss',async()=>{const g=dlg(q).locator('[data-field-id=gloss] input').first();await g.tap();await q.keyboard.type('river');await wait(500);return await g.inputValue()});
await step(q,'p1 back',async()=>{await q.goBack();await wait(1000);return [q.url(),await q.getByRole('dialog').count()]});
await step(q,'p1 again',async()=>{if(!await q.getByRole('dialog').count())await q.getByRole('button',{name:/^New/}).tap();await wait(1200);return await dlg(q).locator('input').evaluateAll(x=>x.map(i=>i.value))});
await step(q,'p1 create',async()=>{const i=dlg(q).locator('input').first();if(!await i.inputValue()){await i.tap();await q.keyboard.type('mba');await letter('ŋ');await q.keyboard.type('a');const g=dlg(q).locator('[data-field-id=gloss] input').first();await g.tap();await q.keyboard.type('river')}
 await dlg(q).getByRole('button',{name:/^(Create|Add Word)/}).tap();await wait(2000);return [q.url(),await E('mbaŋa'),await toasts(q)]});
await step(q,'p1 entry scroll',async()=>{await field(q,'definition').scrollIntoViewIfNeeded();});
await q.b.close();
