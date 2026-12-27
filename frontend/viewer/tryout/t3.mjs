import {start,shot,open,goMerge,mergeBtn,combine,choose,words,brief,J,sync,exchange,cli,steps,field,type,get} from './lib3.mjs';
const {browser, context} = await start(); const np=async()=>{const p=await context.newPage(); p.errs=[]; p.on('pageerror',e=>p.errs.push(e.message.slice(0,300))); p.setDefaultTimeout(9000); return p;};
const a=await np(), b=await np(); const step=steps(b); const w=await words('A');
const toasts=async p=>J(' toasts',(await p.locator('[data-sonner-toast]').allInnerTexts()).map(t=>t.replace(/\n+/g,' / ')));
const doMerge=async(p,d,from,other)=>{ await open(p,d,w[from].id); await goMerge(p,other); const dir=await p.getByText(/will be merged into/).first().innerText(); if(!dir.startsWith(from)) { await p.getByRole('button',{name:'Swap'}).click(); await p.waitForTimeout(200);} J(' ',await p.getByText(/will be merged into/).first().innerText()); };
await step('1 B has moto open with unsaved text, A merges it', async()=>{
  await open(b,'B',w.moto.id); await type(b,'gloss','fire UNSAVED'); await b.waitForTimeout(300);
  await doMerge(a,'A','moto','maji'); await combine(a,'water','fire'); await mergeBtn(a).click(); await a.getByText(/^Merged/).waitFor();
  await exchange('A','B'); await b.waitForTimeout(1500); await shot(b,'t3-1a'); await toasts(b); J(' text',(await b.locator('main, body').first().innerText()).slice(-900).replace(/\n+/g,' | '));
  await b.keyboard.press('Tab').catch(()=>{}); await b.waitForTimeout(1000); await shot(b,'t3-1b'); });
await step('2 B adds a meaning and a note to dzuwa, A merges it into mwezi', async()=>{
  await open(b,'B',w.dzuwa.id); await type(b,'note','note by B'); await b.keyboard.press('Tab'); await b.waitForTimeout(600);
  const add=b.getByRole('button',{name:/Add Meaning|New Meaning/i}); J(' add',await add.count()); await add.last().click(); await b.waitForTimeout(600); await type(b,'gloss','meaning by B',{n:1}); await b.keyboard.press('Tab'); await b.waitForTimeout(800); await shot(b,'t3-2');
  await doMerge(a,'A','dzuwa','mwezi'); await combine(a,'moon','sun'); await mergeBtn(a).click(); await a.getByText(/^Merged/).first().waitFor(); });
await step('3 both merge, opposite ways', async()=>{ await doMerge(a,'A','njira','nkhuku'); await mergeBtn(a).click(); await a.getByText(/^Merged njira/).first().waitFor(); await doMerge(b,'B','nkhuku','njira'); await mergeBtn(b).click(); await b.getByText(/^Merged nkhuku/).first().waitFor(); });
await sync(); const [wa,wb]=[await words('A'),await words('B')]; J('same',JSON.stringify(wa)===JSON.stringify(wb)); for(const n of ['moto','maji','dzuwa','mwezi','njira','nkhuku']) J(n,brief(wa[n]));
await b.waitForTimeout(1000); await shot(b,'t3-3');
cli('world','ui','check'); J('errs a',a.errs); J('errs b',b.errs); await browser.close();
