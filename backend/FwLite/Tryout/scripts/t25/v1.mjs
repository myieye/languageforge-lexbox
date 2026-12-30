// a linguist restores an older version of a word with links and custom fields, in the screens
import {start,sleep,log,shot,btns,open,fld,put,openMenu,words,brief,exchange,cli} from './lib.mjs';
const B=await start('D'); const p=B.page; const W=async w=>(await words('D')).find(e=>e.lexemeForm.seh===w); const step=async(n,f)=>{try{await f()}catch(e){log('!! '+n+': '+e.message.split('\n').slice(0,2).join(' ').slice(0,250));await shot(p,'v1-err-'+n)}};
const e=await W('mwana'); log('start',brief(e)); await open(p,e.id);
await put(p,fld(p,'gloss').first(),'infant'); await put(p,fld(p,'note').first(),'edited note'); const elder=p.locator('[data-field-id*="Elder"],[data-field-id]').filter({hasText:'Elder'}).locator('[contenteditable],input').first(); await put(p,elder,'edited elder').catch(x=>log('elder',x.message.slice(0,80)));
log('edited',brief(await W('mwana')));
await step('hist',async()=>{await openMenu(p,/History/);await sleep(1800);const d=p.getByRole('dialog').last();log((await d.innerText()).replace(/\n+/g,'|').slice(0,900));await btns(d);await d.getByText(/Created (word|entry)/).first().click();await sleep(1000);await btns(d);await shot(p,'v1-1');await d.getByRole('button',{name:/Restore/i}).first().click();await sleep(1200);await shot(p,'v1-2');log((await p.getByRole('dialog').last().innerText()).replace(/\n+/g,'|').slice(0,700));await p.getByRole('dialog').last().getByRole('button',{name:/Restore/i}).last().click();await sleep(1500);});
log('restored',brief(await W('mwana'))); cli('sync');await exchange('D','C');cli('sync');await exchange('D','C'); cli('check');
await B.ctx.close();
