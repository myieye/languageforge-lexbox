// A new, B old (updates in the middle), FieldWorks; random edits, everything typed must be found
import {start,api,scope,uid,rich,http,sleep,log,words,up,down,T} from './lib.mjs'; import {cmp} from './cmp.mjs'; import {execFileSync} from 'child_process'; import fs from 'fs';
let seed=+(process.argv[2]??1),rounds=+(process.argv[3]??6); const R=()=>{seed=(seed*1103515245+12345)&0x7fffffff;return seed/0x7fffffff}; const pick=l=>l[Math.floor(R()*l.length)];
const nt=(...a)=>execFileSync('bash',['-c','. ./env.sh; nt "$@"','x',...a],{encoding:'utf8',maxBuffer:1e9}).trim();
const led=new Map(); let n=0,gone=new Set(); const tok=d=>`${d}${++n}z`;
const set=(id,f,t,who)=>{const k=id+'/'+f;const o=led.get(k)??[];o.push({t,who,round});led.set(k,o)}; let round=0;
const merge=process.env.MERGE==='1';
const ops={
 note:async(p,d,e)=>{const f=structuredClone(e),t=tok(d);f.note=rich(t);await api(p,'updateEntryOverNewer',e,f);set(e.id,'note',t,d)},
 gloss:async(p,d,e)=>{if(!e.senses.length)return;const f=structuredClone(e),t=tok(d),s=pick(f.senses);s.gloss.en=t;await api(p,'updateEntryOverNewer',e,f);set(s.id,'gloss',t,d)},
 def:async(p,d,e)=>{if(!e.senses.length)return;const f=structuredClone(e),t=tok(d),s=pick(f.senses);s.definition=rich(t);await api(p,'updateEntryOverNewer',e,f);set(s.id,'def',t,d)},
 sense:async(p,d,e)=>{const t=tok(d),id=uid();const f=structuredClone(e);f.senses.splice(Math.floor(R()*(f.senses.length+1)),0,{id,entryId:e.id,gloss:{en:t},definition:{},semanticDomains:[],exampleSentences:[],pictures:[]});await api(p,'updateEntryOverNewer',e,f);set(id,'gloss',t,d)},
 example:async(p,d,e)=>{if(!e.senses.length)return;const s=pick(e.senses),t=tok(d),id=uid();await api(p,'createExampleSentence',e.id,s.id,{id,senseId:s.id,sentence:rich(t,'seh'),translations:[{id:uid(),text:rich(t+'tr')}]});set(id,'ex',t,d);set(id,'tr',t+'tr',d)},
 order:async(p,d,e)=>{if(e.senses.length<2)return;const f=structuredClone(e);const i=Math.floor(R()*f.senses.length),[s]=f.senses.splice(i,1);f.senses.splice(Math.floor(R()*(f.senses.length+1)),0,s);await api(p,'updateEntryOverNewer',e,f)},
 delsense:async(p,d,e)=>{if(e.senses.length<2)return;const s=pick(e.senses);await api(p,'deleteSense',e.id,s.id);gone.add(s.id);s.exampleSentences.forEach(x=>gone.add(x.id))},
 word:async(p,d)=>{const id=uid(),sid=uid(),t=tok(d),g=tok(d);await api(p,'createEntry',{id,lexemeForm:{seh:R()<.4?'homo':t},citationForm:{},literalMeaning:{},morphType:'Stem',homographNumber:0,senses:[{id:sid,entryId:id,gloss:{en:g},definition:{},semanticDomains:[],exampleSentences:[],pictures:[]}],note:{},components:[],complexForms:[],complexFormTypes:[],publishIn:[]},{includeComplexFormsAndComponents:true,autoAddMainPublication:true});set(sid,'gloss',g,d)},
 comp:async(p,d,e,all)=>{const c=pick(all);if(c.id!==e.id)await api(p,'createComplexFormComponent',{id:uid(),complexFormEntryId:e.id,componentEntryId:c.id,componentSenseId:R()<.5?c.senses[0]?.id:undefined}).catch(()=>{})},
 comment:async(p,d,e)=>{const s=R()<.5&&e.senses.length?pick(e.senses):null,id=uid(),t=tok(d),now=new Date().toISOString();await api(p,'createCommentThread',{id,subjectId:s?.id??e.id,subjectType:s?'Sense':'Entry',status:'Open',createdAt:now,updatedAt:now},{id:uid(),commentThreadId:id,text:t,createdAt:now,updatedAt:now})},
 custom:async(p,d,e)=>{const defs=await api(p,'getCustomFieldDefinitions').catch(()=>null);if(!defs)return;const x=defs.find(x=>x.name==='Elder');const f=structuredClone(e),t=tok(d);f.customFields??={texts:{}};f.customFields.texts[x.id]=rich(t);await api(p,'updateEntryOverNewer',e,f);set(e.id,'elder',t,d)},
 review:async(p,d,e)=>{const r=await api(p,'getEntryReviews',[e.id]).catch(()=>null);if(r)await api(p,'markReviewed',r.map(x=>({entryId:x.entryId,seen:x.seen})))},
 delword:async(p,d,e)=>{if(R()<.6||e.note?.en)return;await api(p,'deleteEntry',e.id);gone.add(e.id);e.senses.forEach(s=>{gone.add(s.id);s.exampleSentences.forEach(x=>gone.add(x.id))});if(d==='A'&&R()<.5){await scope(p,'historyService','restoreEntry',e.id);gone.delete(e.id);e.senses.forEach(s=>{gone.delete(s.id);s.exampleSentences.forEach(x=>gone.delete(x.id))})}},
};
const names=Object.keys(ops); const pages={}; const open=async d=>{pages[d]=await start(d);await pages[d].page.goto('/project/lab/browse');await sleep(5000);await api(pages[d].page,'getWritingSystems')};
await open('A'); await open('B'); let old=true;
for(round=1;round<=rounds;round++){
 for(let i=0;i<(+process.env.OPS||16);i++){const d=R()<.5?'A':'B',p=pages[d].page;const all=await words(d);const o=pick(names);try{await ops[o](p,d,pick(all.filter(e=>!gone.has(e.id))),all)}catch(e){log(`  ${round} ${d} ${o}: ${e.message.slice(0,220)}`)} if(R()<.12)await http(d)}
 // FieldWorks at the same time
 if(R()<.8){const l=(await words('A')).filter(e=>e.senses.some(s=>!s.parentSenseId)&&e.lexemeForm.seh!=='homo');const lines=[];const e=pick(l);
  // only words that the .fwdata has
  const fw=fs.readFileSync(T+'/worlds/up/fw/lab/lab.fwdata','utf8');for(const w of l.filter(e=>fw.includes(e.id)).sort(()=>R()-.5).slice(0,3)){const g=w.senses.find(s=>s.gloss.en&&fw.includes(s.id)&&fw.includes('>'+s.gloss.en+'<'));if(!g)continue;const t=tok('F');const k=pick(['sub','sense','noteF','elder']);
   lines.push(k==='sub'?`sub|${w.lexemeForm.seh}|${g.gloss.en}|${t}`:k==='sense'?`sense|${w.lexemeForm.seh}|${t}`:k==='elder'?`elder|${w.lexemeForm.seh}|${t}`:`note|${w.lexemeForm.seh}|${t}`)}
  for(const x of lines)try{nt('world','up','fw',...x.split('|'))}catch(e){log('  fw '+x+' '+e.message.slice(-300))} log(' fw',lines.join(' ; '))}
 if(round===Math.ceil(rounds*.6)&&old){await pages.B.ctx.close();down('B');await sleep(1500);up('B','new');await open('B');old=false;log('  B updated')}
 await http('A','B'); log(nt('http',T+'/worlds/up/srv','lab','http://127.0.0.1:5891'));const s=nt('world','up','sync');log('  '+s.replace(/\n/g,', '));log(nt('http',T+'/worlds/up/srv','lab','http://127.0.0.1:5891'));await http('A','B');
 const chk=execFileSync('bash',['-c','. ./env.sh; TRYOUT_DEVICES= nt world up check'],{encoding:'utf8'});if(chk.trim())log(chk);
 const js=JSON.stringify(await words('A'));for(const [k,l] of led){const id=k.split('/')[0];if(gone.has(id))continue;const last=l.at(-1),any=l.filter(x=>x.round===last.round);if(!any.some(x=>js.includes(x.t+'"'))){const reach=js.includes(id);log(`  LOST? ${k} ${JSON.stringify(any)} entity ${reach?'there':'gone'}`);led.delete(k)}}
}
await cmp('A',await words('A'),'B',await words('B')); for(const d of ['A','B'])log(nt('world','up','replay',d));
await pages.A.ctx.close(); await pages.B.ctx.close();
