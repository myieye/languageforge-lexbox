// FieldWorks builds subsenses; the old build edits, deletes and reorders among them; then it updates
import {start,api,scope,E,edit,rich,uid,http,hs,sleep,log,shot,words,sh,up,down,get} from './lib.mjs'; import {cmp,OLD} from './cmp.mjs'; import {execFileSync} from 'child_process';
const fw=(...a)=>execFileSync('bash',['-c','. ./env.sh; nt world up fw "$@"','x',...a],{encoding:'utf8'}).trim();
const step=async(n,f)=>{try{await f()}catch(e){log('!! '+n+': '+e.message.slice(0,300))}};
const sense=(entryId,g,x={})=>({id:uid(),entryId,gloss:{en:g},definition:rich('def '+g),semanticDomains:[],exampleSentences:[],pictures:[],...x});
for(const w of ['nkhuku','dzuwa','mwana']){for(const s of [['x1'],['x2']])fw('sense',w,w+s[0]);}
const g={nkhuku:'chicken',dzuwa:'sun',mwana:'child'};
for(const w in g){fw('sub',w,g[w],w+'s1');fw('sub',w,g[w],w+'s2');fw('sub',w,w+'s1',w+'ss');}
hs('new');await http('A','B');
const S=(e)=>e.senses.map(s=>s.gloss.en+(s.parentSenseId?'^'+e.senses.find(x=>x.id===s.parentSenseId)?.gloss.en:'')).join(' ');
const A=await start('A'),B=await start('B'); const a=A.page,b=B.page; await a.goto('/project/lab/browse'); await b.goto('/project/lab/browse'); await sleep(6000);
for(const w in g){log('A',S(await E(a,w)));log('B',S(await E(b,w)))}
// old deletes the parent; old reorders all; old moves nothing but adds at the end and swaps
await step('del parent',async()=>{const e=await E(b,'nkhuku');await api(b,'deleteSense',e.id,e.senses[0].id)});
await step('reverse',()=>edit(b,'dzuwa',e=>{e.senses.reverse()}));
await step('add+swap',()=>edit(b,'mwana',e=>{const s=e.senses;[s[1],s[2]]=[s[2],s[1]];s.push(sense(e.id,'B new'))}));
await step('A edits child',async()=>edit(a,'nkhuku',e=>{e.senses.find(s=>s.gloss.en==='nkhukuss').definition=rich('A on the grandchild')}));
await http('B','A','B');
for(const w in g){log('A',S(await E(a,w)));log('B',S(await E(b,w)))}
hs('new');await http('A','B');
for(const w in g){log('A',S(await E(a,w)));log('B',S(await E(b,w)));log(fw('tree',w))}
await cmp('A',await words('A'),'B',await words('B'),OLD);
// unsent old edits, then the update of B
await step('b unsent',()=>edit(b,'maji',e=>{e.senses[0].definition=rich('B unsent before update')}));
await step('b merged word again',()=>edit(b,'mbuzi',e=>{e.senses[0].definition=rich('B def on merged goat')}));
await B.ctx.close(); down('B'); await sleep(1500); up('B','new');
await http('B','A'); hs('new'); await http('A','B');
await cmp('A',await words('A'),'B',await words('B'));
const B2=await start('B'); await B2.page.goto('/project/lab/browse'); await sleep(7000); await shot(B2.page,'u4-b'); log((await B2.page.locator('body').innerText()).replace(/\n+/g,'|').slice(0,700));
await B2.ctx.close(); await A.ctx.close();
