import {start,shot,sleep,log,words,find,brief,open,openMenu,exchange,put,fld,btns,cli,T} from './lib.mjs'; import fs from 'fs';
const ops=(...l)=>{fs.writeFileSync(T+'/ops.txt',l.join('\n'));return cli('fw','all',T+'/ops.txt')};
const by=async(d,id)=>(await words(d)).find(e=>e.id===id); const tree=e=>e&&e.senses.map(s=>`${s.gloss.en}${s.parentSenseId?'<'+(e.senses.find(x=>x.id===s.parentSenseId)?.gloss.en??'?'):''}`).join(', ');

const gi=async(p,g)=>{const l=p.locator('[data-field-id="gloss"] input');for(let i=0;i<await l.count();i++)if(await l.nth(i).inputValue()===g)return l.nth(i);throw new Error('no gloss '+g)};
const st=async(l,...ids)=>{for(const d of ['A','B'])for(const id of ids){const e=await by(d,id);log(l,d,e?e.lexemeForm.seh:'gone',tree(e),brief(e)?.slice(0,900))}};
ops('sub|mwezi|moon|month','sub|mwezi|month|this month','sub|dzuwa|sun|sunshine','rev|heaven||mwezi|moon','rev|heaven|day star|dzuwa|sun','rev|heaven|ray|dzuwa|sunshine','tip|mwezi|tip moon fw');
await exchange('A','B'); cli('sync'); await exchange('A','B');
const mw=(await find('B','mwezi'))[0], dz=(await find('B','dzuwa'))[0]; await st('start',mw.id,dz.id);
const b=await start('B'), a=await start('A'); const B=b.page,A=a.page;
// B merges dzuwa into mwezi, sun = moon. A offline: edits sunshine, custom field, adds an example to it. FW: subsense under sun, moves sunshine under it
await open(B,mw.id); await openMenu(B,'Merge with...'); await B.getByRole('dialog').getByRole('textbox').fill('dzuwa'); await sleep(1000); await B.getByTestId('merge-candidate').filter({hasText:'dzuwa'}).first().click(); await B.getByTestId('merge-preview').waitFor(); await sleep(700);
if((await B.getByText(/ stays\. /).innerText()).startsWith('dz')){await B.getByRole('button',{name:'Keep the other word'}).click();await sleep(500)}
await shot(B,'s3-pre'); await B.getByRole('button',{name:'Same meaning as...'}).first().click(); await sleep(300); log(await B.getByRole('menuitem').allInnerTexts()); await B.getByRole('menuitem',{name:/moon/}).or(B.getByRole('menuitem').first()).first().click(); await sleep(700); await shot(B,'s3-join'); log('summary',await B.getByTestId('merge-summary').innerText());
await B.getByRole('button',{name:'Merge words'}).click(); await sleep(1500); await shot(B,'s3-merged');
await open(A,dz.id); await put(A,await gi(A,'sunshine'),'sunshine A'); const tips=A.locator('[data-field-id^="custom-379e"]').nth(1).locator('[contenteditable]').first(); if(await tips.count()) await put(A,tips,'tip sunshine A'); else log('no tips field for the subsense');
await A.locator('[data-field-id="definition"]').nth(1).locator('[contenteditable]').first().click(); await A.keyboard.type('def sunshine A'); await A.keyboard.press('Tab'); await sleep(500);
ops('sub|dzuwa|sun|dawn','nest|dzuwa|sunshine|dawn','glossof|mwezi|month|month FW');
await exchange('B','A','B'); await st('devices',mw.id); cli('sync'); await exchange('A','B'); await st('merged',mw.id,dz.id); ops('tree|mwezi'); cli('check');
// more work on the merged word, then undo the merge on B
await open(A,mw.id); await put(A,await gi(A,'sunshine A'),'sunshine A2'); await exchange('A','B');
await open(B,mw.id); await openMenu(B,/History/); await sleep(1200); await shot(B,'s3-hist'); await B.getByRole('dialog').getByRole('button',{name:'Undo merge'}).click(); await sleep(800); await shot(B,'s3-undo'); const c=B.getByRole('alertdialog').getByRole('button',{name:/Undo/}); if(await c.count()) await c.first().click(); await sleep(1500);
await exchange('B','A'); cli('sync'); await exchange('A','B'); cli('sync'); await exchange('A','B'); await st('undone',mw.id,dz.id); ops('tree|mwezi','tree|dzuwa'); cli('check'); cli('replay','A');
await b.ctx.close(); await a.ctx.close();
