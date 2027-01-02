// words merged, deleted, restored, undone in the new build while the old one deletes and edits the same
import {start,api,scope,E,edit,rich,uid,http,hs,sleep,log,words,brief,up,down} from './lib.mjs'; import {cmp,OLD} from './cmp.mjs';
await http('A','B','A');hs('new');await http('A','B');
const A=await start('A'),B=await start('B'),a=A.page,b=B.page; await a.goto('/project/lab/browse'); await b.goto('/project/lab/browse'); await sleep(7000);
const step=async(n,f)=>{try{await f()}catch(e){log('!! '+n+': '+e.message.slice(0,250))}};
const merge=async(s,t)=>{const x=await E(a,s),y=await E(a,t),r=structuredClone(y);r.senses[0].gloss.en+='; '+x.senses[0].gloss.en;await api(a,'mergeEntries',x,y,r,{[x.senses[0].id]:y.senses[0].id});return x.id};
const del=async(p,w)=>api(p,'deleteEntry',(await E(p,w)).id);
const m1=await merge('mbuzi','nyumba'),m2=await merge('moto','maji'),m3=await merge('mwezi','dzuwa');
await step('b del merged away',()=>del(b,'mbuzi')); await step('b del survivor',()=>del(b,'maji'));
await step('b del combined meaning, adds one',async()=>{const e=await E(b,'mwezi');await api(b,'createSense',e.id,{id:uid(),entryId:e.id,gloss:{en:'B second moon'},definition:{},semanticDomains:[],exampleSentences:[],pictures:[]});await api(b,'deleteSense',e.id,e.senses[0].id)});
await step('a del, b edits',async()=>{await del(a,'njira');await edit(b,'njira',e=>{e.note=rich('B on path')})});
const show=async(t)=>{log('--',t);for(const d of ['A','B'])for(const w of ['nyumba','maji','dzuwa','mbuzi','moto','mwezi','njira']){const e=(await words(d)).find(e=>e.lexemeForm.seh===w);log(' ',d,w,e?e.senses.map(s=>`${s.gloss.en} ex${s.exampleSentences.length} pic${s.pictures.length}`).join(' | '):'-')}};
await http('B','A','B'); await show('after exchange'); hs('new'); await http('A','B'); await show('after sync');
await step('undo 1',()=>api(a,'undoMergeEntries',m1)); await step('restore maji',async()=>{const l=await words('A');});
await step('undo 3',()=>api(a,'undoMergeEntries',m3)); await step('undo 2',()=>api(a,'undoMergeEntries',m2));
await http('A','B'); hs('new'); await http('A','B'); await show('after undo');
await cmp('A',await words('A'),'B',await words('B'),OLD);
await B.ctx.close(); down('B'); await sleep(1500); up('B','new'); await http('A','B'); hs('new'); await http('A','B'); await cmp('A',await words('A'),'B',await words('B')); await show('B updated');
await A.ctx.close();
