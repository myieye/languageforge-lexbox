// both on the old build: preferences, and unsent changes on A and B
import {start,api,E,edit,rich,uid,http,sleep,log,shot,get,brief,words,T} from './lib.mjs'; import fs from 'fs';
const A=await start('A'); const a=A.page; await a.goto('/project/lab/browse'); await sleep(6000);
const B=await start('B'); const b=B.page; await b.goto('/project/lab/browse'); await sleep(6000);
await shot(a,'u0-a'); await shot(b,'u0-b');
const comment=async(p,w,t,sense)=>{const e=await E(p,w);const id=uid(),now=new Date().toISOString();const base={createdAt:now,updatedAt:now};await api(p,'createCommentThread',{id,subjectId:sense?e.senses[0].id:e.id,subjectType:sense?'Sense':'Entry',status:'Open',...base},{id:uid(),commentThreadId:id,text:t,...base})};
const sense=(entryId,g,x={})=>({id:uid(),entryId,gloss:{en:g},definition:rich('def '+g),semanticDomains:[],exampleSentences:[],pictures:[],...x});
const entry=(w,...gs)=>{const id=uid();return {id,lexemeForm:{seh:w},citationForm:{},literalMeaning:{},morphType:'Stem',homographNumber:0,senses:gs.map(g=>sense(id,g)),note:rich('note '+w),components:[],complexForms:[],complexFormTypes:[],publishIn:[]}};
const add=(p,w,...gs)=>api(p,'createEntry',entry(w,...gs),{includeComplexFormsAndComponents:true,autoAddMainPublication:true});
// a view the team shares, made by the old build
const v={id:uid(),name:'Team view',base:'FwLite',entryFields:[{fieldId:'lexemeForm'},{fieldId:'note'}],senseFields:[{fieldId:'gloss'},{fieldId:'definition'},{fieldId:'partOfSpeechId'}],exampleFields:[{fieldId:'sentence'}]};
await api(b,'createCustomView',v);
const w1=await add(b,'kazi','work','task','job'); await add(b,'kazi','homonym'); await add(b,'nyumba kubwa','big house');
await edit(b,'nyumba kubwa',e=>{e.components=[{id:uid(),complexFormEntryId:e.id,componentEntryId:'x'}]}).catch(e=>log('expected',e.message.slice(0,80)));
{const c=await E(b,'nyumba kubwa'),n=await E(b,'nyumba'); await api(b,'createComplexFormComponent',{id:uid(),complexFormEntryId:c.id,componentEntryId:n.id,componentSenseId:n.senses[0].id});}
await comment(b,'nyumba','Is this right? (B)'); await comment(b,'nyumba','On the meaning (B)',true);
await http('B','A','B');
// unsent, both offline
await edit(a,'maji',e=>{e.note=rich('A old note');e.senses[0].gloss.en='water A';});
{const e=await add(a,'kitabu','book','volume');log(e.id);} await add(a,'kazi','third homonym A');
await comment(a,'maji','A asks offline'); await edit(a,'kazi',e=>{}).catch(()=>{});
{const e=await E(a,'njira'); await api(a,'deleteEntry',e.id)}
{const e=(await api(a,'searchEntries','kazi',undefined)).find(e=>e.senses.length===3); const f=structuredClone(e); f.senses.reverse(); await api(a,'updateEntryOverNewer',e,f); log('reversed',f.senses.map(s=>s.gloss.en))}
{const e=await E(a,'dzuwa'),s=e.senses[0]; await api(a,'createExampleSentence',e.id,s.id,{id:uid(),senseId:s.id,sentence:rich('jua A','seh'),translations:[{id:uid(),text:rich('sun A')}]})}
await edit(b,'moto',e=>{e.senses[0].definition=rich('B old def')}); await add(b,'kalamu','pen');
// preferences, through the screen
log(await a.evaluate(()=>Object.fromEntries(Object.entries(localStorage))));
for (const d of ['A','B']) fs.writeFileSync(`${T}/u0-${d}.json`,JSON.stringify(await words(d)));
await A.ctx.close(); await B.ctx.close();
