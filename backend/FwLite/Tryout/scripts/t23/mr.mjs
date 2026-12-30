// a reviewed word is merged by one, reviewed again by the other offline; comments; then undo. New Word draft and Add words while the project is switched
import {start,shot,sleep,log,words,find,brief,open,openMenu,exchange,put,fld,cli,T} from './lib.mjs'; import fs from 'fs';
const by=async(d,id)=>(await words(d)).find(e=>e.id===id); const bar=async p=>(await p.getByTestId('review-bar').innerText().catch(()=>'-')).replace(/\s+/g,' ');
const b=await start('B'), a=await start('A'); const B=b.page,A=a.page; await exchange('A','B','A');
const [s,t]=[(await find('B','mawu3-1'))[0],(await find('B','mawu3-2'))[0]]; log(s.id,t.id);
const mark=async(p,id)=>{await open(p,id);await sleep(1200);await p.getByTestId('review-bar').getByRole('button',{name:'Mark reviewed'}).click();await sleep(700)};
await mark(A,s.id); await mark(A,t.id); await exchange('A','B');
// B merges s into t; A meanwhile edits s and marks it again
await open(B,t.id); await openMenu(B,'Merge with...'); await B.getByRole('dialog').getByRole('textbox').fill('mawu3-1'); await sleep(1200); await B.getByTestId('merge-candidate').filter({hasText:/mawu3-1(?!\d)/}).first().click(); await B.getByTestId('merge-preview').waitFor(); await sleep(600); if(!(await B.getByText(/ stays\. /).innerText()).startsWith('mawu3-2')){await B.getByRole('button',{name:'Keep the other word'}).click();await sleep(500)}
await B.getByRole('button',{name:'Merge words'}).click(); await sleep(1500); log('B after the merge',await bar(B));
await open(A,s.id); await put(A,fld(A,'gloss'),'A gloss'); await sleep(1200); await A.getByTestId('review-bar').getByRole('button',{name:'Mark reviewed'}).click(); await sleep(800); await put(A,fld(A,'note'),'A note after mark');
await exchange('B','A','B'); await sleep(1500); await shot(A,'mr-A'); log('A page',(await A.locator('main').first().innerText()).replace(/\s*\n+\s*/g,' / ').slice(0,260));
for(const d of ['A','B'])log(d,'s',brief(await by(d,s.id)),'t',brief(await by(d,t.id)));
cli('sync'); await exchange('A','B'); await open(B,t.id); log('B t',await bar(B)); await openMenu(B,/History/); await sleep(1200); await B.getByRole('dialog').getByRole('button',{name:'Undo merge'}).click(); await sleep(1800); await exchange('B','A'); cli('sync'); await exchange('A','B'); 
for(const id of [s.id,t.id]){await open(A,id);log('A',await bar(A),brief(await by('A',id)));await open(B,id);log('B',await bar(B),brief(await by('B',id))===brief(await by('A',id)))}
cli('check'); cli('replay','A');
// New Word window left open, other project, back
await B.getByRole('button',{name:'New Word'}).click(); await sleep(700); await B.keyboard.type('draftword'); await B.keyboard.press('Tab'); await B.goto('/project/example-project/browse'); await sleep(2500); await B.getByRole('button',{name:'New Word'}).click(); await sleep(900); log('other project new word has',await B.getByRole('dialog').locator('input').first().inputValue()); await B.goto('/project/lab/browse'); await sleep(2500); await B.getByRole('button',{name:'New Word'}).click(); await sleep(900); log('back in lab',await B.getByRole('dialog').locator('input').first().inputValue());
await B.keyboard.press('Escape'); await B.goto('/project/lab/add-words'); await sleep(2500); for(const w of ['swa','swb','swc']){await B.getByRole('textbox').first().click();await B.keyboard.type(w);await B.keyboard.press('Tab');await B.keyboard.type('g '+w);await B.keyboard.press('Enter');} await B.locator('button:has(.i-mdi-chevron-down)').first().click(); await sleep(300); await B.getByRole('menuitem',{name:/Example/}).or(B.getByRole('option',{name:/Example/})).first().click(); await sleep(5000); log(B.url()); for(const w of ['swa','swb','swc'])log(w,(await find('B',w)).map(e=>e.senses.map(x=>x.gloss.en)));
await b.ctx.close(); await a.ctx.close();
