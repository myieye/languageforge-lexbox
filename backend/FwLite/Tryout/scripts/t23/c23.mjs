import {start,shot,sleep,log,words,find,brief,open,openMenu,exchange,put,fld,btns,cli,T} from './lib.mjs'; import fs from 'fs';
const ops=(...l)=>{fs.writeFileSync(T+'/ops.txt',l.join('\n'));return cli('fw','all',T+'/ops.txt')};
const by=async(d,id)=>(await words(d)).find(e=>e.id===id); const tree=e=>e&&e.senses.map(s=>`${s.gloss.en}${s.parentSenseId?'<'+(e.senses.find(x=>x.id===s.parentSenseId)?.gloss.en??'?'):''}`).join(', ');

const gi=async(p,g)=>{const l=p.locator('[data-field-id="gloss"] input');for(let i=0;i<await l.count();i++)if(await l.nth(i).inputValue()===g)return l.nth(i);throw new Error('no gloss '+g)};
const st=async(l,...ids)=>{for(const d of ['A','B'])for(const id of ids){const e=await by(d,id);log(l,d,e?e.lexemeForm.seh:'gone',tree(e),brief(e)?.slice(0,900))}};

const TIP='[data-field-id^="custom-379e"]', EL='[data-field-id^="custom-8926"]';
await exchange('A','B');
const nk=(await find('B','nkhuku'))[0], mj=(await find('B','maji'))[0]; await st('start',nk.id);
const b=await start('B'), a=await start('A'); const B=b.page,A=a.page;
const hist=async(p,id,re)=>{await open(p,id);await openMenu(p,/^History/);await sleep(1200);return p.getByRole('dialog')};
// B: several edits, custom field among them; then restores the version before
await open(B,nk.id); await put(B,fld(B,'gloss'),'hen1'); await put(B,B.locator(EL+' [contenteditable]').first(),'elder B1'); await put(B,B.locator(TIP+' [contenteditable]').first(),'tip B1'); await put(B,fld(B,'definition'),'def B1');
// A offline: other text in the same fields; FW: tip of its own
await open(A,nk.id); await put(A,A.locator(TIP+' [contenteditable]').first(),'tip A offline'); await put(A,fld(A,'note'),'note A offline');
ops('elder|nkhuku|elder FW','sub|nkhuku|chicken|chick','rev|poultry||nkhuku|chicken');
const d=await hist(B,nk.id); log(await d.locator('li,[role=row],[role=option]').allInnerTexts()); await shot(B,'c1-hist'); await btns(d);
await d.getByText('Created word nkhuku').or(d.getByText(/Created word/)).first().click(); await sleep(900); await shot(B,'c1-ver'); await btns(d);
const r=d.getByRole('button',{name:/Restore/}).first(); if(await r.count()){await r.click(); await sleep(900); await shot(B,'c1-restore'); await btns(B.getByRole('dialog').or(B.getByRole('alertdialog')).last()); const r2=B.getByRole('dialog').or(B.getByRole('alertdialog')).last().getByRole('button',{name:/Restore/}).first(); if(await r2.count()) await r2.click(); await sleep(1500);} await shot(B,'c1-after');
await st('restored',nk.id); await exchange('B','A','B'); cli('sync'); await exchange('A','B'); await st('synced',nk.id); cli('fw','tree','nkhuku'); cli('check'); 
// FieldWorks renames a field, deletes the other, while Lite has unsynced text in both; then the restore of an old version
await open(A,mj.id); await put(A,A.locator(TIP+' [contenteditable]').first(),'tip maji A'); await put(A,A.locator(EL+' [contenteditable]').first(),'elder maji A');
ops('renamefield|Usage tips|Advice','delfield|Elder'); await exchange('A'); cli('sync'); await exchange('A','B'); await sleep(1500); await shot(A,'c1-del'); log('A page',await A.locator('[data-field-id^=custom]').allInnerTexts());
await st('field gone',mj.id); const d2=await hist(B,mj.id); await shot(B,'c1-hist2'); log(await d2.innerText()); await d2.getByText(/Created word/).first().click(); await sleep(900); await btns(d2);
const r3=d2.getByRole('button',{name:/Restore/}).first(); if(await r3.count()&&await r3.isEnabled()){await r3.click(); await sleep(900); await shot(B,'c1-restore2'); const r4=B.getByRole('dialog').or(B.getByRole('alertdialog')).last().getByRole('button',{name:/Restore/}).first(); if(await r4.count()) await r4.click(); await sleep(1500);}
await exchange('B','A'); cli('sync'); await exchange('A','B'); await st('end',mj.id); cli('check'); cli('replay','A'); cli('replay','srv');
await b.ctx.close(); await a.ctx.close();
