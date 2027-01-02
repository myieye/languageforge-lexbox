import {start,sleep,log,shot,words,open,fld,put,exchange,cli,get,find} from './lib.mjs';
const B=await start('D'); const p=B.page; const w=Object.fromEntries((await words('D')).map(e=>[Object.values(e.lexemeForm)[0],e.id]));
const T1={maji:'مَاءٌ عَذْبٌ',moto:'ɔ̃́̀ŋ̩̄kʷʼa̰̋',mwezi:'𞤀𞤣𞤤𞤢𞤥 𞤆𞤵𞤤𞤢𞤪',njira:'שָׁלוֹם (abc) 12',nyama:'ที่นี่ น้ำ',nkhuku:'가나 👩🏽‍🌾 ﬁ é é'}; const long='Lang '.repeat(900)+'Ende';
for(const [k,t] of Object.entries(T1)){await open(p,w[k]);await put(p,fld(p,'citationForm').first(),t);await put(p,fld(p,'note').first(),t+' note');await put(p,fld(p,'gloss').first(),t+' g');}
await open(p,w.dzuwa);await p.evaluate(t=>navigator.clipboard?.writeText?.(t).catch(()=>{}),long);const n=fld(p,'note').first();await n.click();await p.keyboard.press('ControlOrMeta+a');await p.keyboard.insertText(long);await n.blur();await sleep(800);
await open(p,w.njira); await shot(p,'l1-njira'); await open(p,w.maji); await shot(p,'l1-maji'); await open(p,w.mwezi); await shot(p,'l1-mwezi');
const show=async(d)=>{const l=await words(d);for(const [k,t] of Object.entries(T1)){const e=l.find(x=>x.id===w[k]);const c=Object.values(e.citationForm).map(String).find(x=>!x.includes('://')),no=e.note.en?.spans.map(s=>s.text).join(''),g=e.senses[0].gloss.en;for(const [a,b] of [[c,t],[no,t+' note'],[g,t+' g']])if(a!==b)log(`  ${d} ${k}`,a===undefined?'MISSING':a.normalize()===b.normalize()?'other normalization':'DIFFERS',a?.slice(0,80),'|',b)}const e=l.find(x=>x.id===w.dzuwa);log(d,'long',e.note.en?.spans.map(s=>s.text).join('').length,long.length)};
await show('D'); await exchange('D','C'); cli('sync'); await exchange('D','C'); await show('D'); await show('C'); cli('sync');
await B.ctx.close();
