// filters, gloss order and next word during real editing
import {start,shot,sleep,log,words,find,brief,open,openMenu,exchange,put,fld,btns} from './lib.mjs';
const D=process.argv[2]??'B'; const b=await start(D); const p=b.page;
const title=async()=>(await p.locator('h2:visible').first().innerText().catch(()=>'?')).replace(/\s+/g,' ');
const place=async()=>(await p.getByTestId('place-in-list').innerText().catch(()=>'-')).replace(/\s+/g,' ');
const lexeme=()=>fld(p,'lexemeForm').inputValue().catch(()=>'?');
const next=async()=>{await p.getByRole('button',{name:'Next word'}).click();await sleep(500)};
await p.goto('/project/lab/browse'); await sleep(2500);
const box=p.getByRole('textbox').first(); log('box',await box.getAttribute('placeholder'));
// 1 search 'mawu1', edit away from the search, then next word
await box.fill('mawu2-'); await sleep(1200); log('results',await p.getByTestId('results-line').innerText().catch(()=>'')); 
await p.getByRole('row',{name:/mawu2-10/}).or(p.getByRole('button',{name:/mawu2-10/})).first().click(); await sleep(1000); log('open',await lexeme(),await place()); await shot(p,'f2-0');
const lex=fld(p,'lexemeForm'); await lex.click(); await p.keyboard.press('ControlOrMeta+a'); await p.keyboard.type('zina20'); await p.keyboard.press('Tab'); await sleep(1500); log('after rename',await lexeme(),await place()); await shot(p,'f2-1');
await next(); log('next',await lexeme(),await place()); 
// type and go next at once, without leaving the field
for(let i=0;i<4;i++){const was=await lexeme(); await fld(p,'lexemeForm').click(); await p.keyboard.press('ControlOrMeta+a'); await p.keyboard.type('fast-'+was); await p.getByRole('button',{name:'Next word'}).click(); await sleep([0,120,300,900][i]); const now=await lexeme(); await sleep(900); log(was,'->',now,'then',await lexeme(),await place(), 'saved', (await find(D,'fast-'+was)).length);}
await shot(p,'f2-2');
// 2 filter missing gloss-ish: search by gloss, gloss order, edit gloss
await box.fill(''); await sleep(800); await p.getByRole('button',{name:'Headword'}).first().click(); await sleep(400); await p.getByText('Gloss A-Z').click(); await sleep(1200);
const row=await p.locator('[data-row-id],[role=row]').first().innerText().catch(()=>'?'); log('first row',row); await shot(p,'f2-3');
await p.getByText('gl ax1a').first().click(); await sleep(900); log('gloss order open',await lexeme(),await place());
for(let i=0;i<4;i++){const was=await lexeme(); const g=fld(p,'gloss'); await g.click(); await p.keyboard.press('ControlOrMeta+a'); await p.keyboard.type(i%2?'zz '+was:'aa '+was); await p.getByRole('button',{name:'Next word'}).click(); await sleep([0,300,600,1500][i]); const now=await lexeme(); await sleep(1200); log('gloss order',was,'->',now,'then',await lexeme(),await place(),JSON.stringify((await find(D,was))[0].senses[0].gloss));}
await shot(p,'f2-4');
await b.ctx.close();
