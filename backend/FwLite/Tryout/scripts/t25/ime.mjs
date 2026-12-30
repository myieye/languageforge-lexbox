// composing while a save, a sync or another device's edit comes back
import {start,sleep,log,shot,words,open,fld,put,exchange,find} from './lib.mjs';
const B=await start('D'); const p=B.page; const w=Object.fromEntries((await words('D')).map(e=>[Object.values(e.lexemeForm)[0],e.id]));
const cdp=await B.ctx.newCDPSession(p); const comp=(t)=>cdp.send('Input.imeSetComposition',{text:t,selectionStart:t.length,selectionEnd:t.length}); const commit=t=>cdp.send('Input.insertText',{text:t});
const val=l=>l.evaluate(e=>e.value??e.innerText);
await open(p,w.nyumba);
for(const [f,n] of [['gloss',0],['note',0],['definition',0],['citationForm',0]]){
  const l=fld(p,f,n); await l.click(); await p.keyboard.press('ControlOrMeta+a'); await p.keyboard.type('start '); await comp('に'); await sleep(200); await comp('にほ'); 
  // another field of this word changes on the other device meanwhile
  const e=(await words('C')).find(e=>e.id===w.nyumba); await fetch(`http://localhost:5955/api/test/lab/set-entry-note?entryId=${w.nyumba}&ws=fr&note=other-${f}`,{method:'POST'}); await exchange('C','D');
  await sleep(1500); await comp('にほん'); await sleep(700); await commit('日本'); await p.keyboard.type(' x'); await comp('ご'); await sleep(900); await commit('語'); log(f,'field:',await val(l)); await l.blur(); await sleep(900);
  const s=(await words('D')).find(e=>e.id===w.nyumba); log('  saved',JSON.stringify(f==='gloss'?s.senses[0].gloss.en:f==='definition'?s.senses[0].definition.en?.spans:f==='note'?s.note.en?.spans:s.citationForm), 'fr note',JSON.stringify(s.note.fr?.spans?.[0]?.text));
}
// blur during composition, next word during composition
const l=fld(p,'note'); await l.click(); await p.keyboard.press('End'); await comp('かな'); await sleep(300); await p.getByRole('button',{name:/next word/i}).first().click(); await sleep(1500);
log('after next',JSON.stringify((await words('D')).find(e=>e.id===w.nyumba).note.en), p.url().slice(-60));
await B.ctx.close();
