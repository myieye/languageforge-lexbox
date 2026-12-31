// page.mjs <label> <bin> <base> <port> <repeats> <snap|-> <action,action..|all>
import {start,sleep} from './lib.mjs';
const [label,bin,base,port,N,snap,want]=process.argv.slice(2); const n=+N;
const a=await start({bin,base,port:+port,quietConsole:!!process.env.QUIET}); const {page}=a; let errs=0; page.on('pageerror',e=>{errs++;if(errs<4)console.log('pageerror',e.message.slice(0,200))});
await page.goto(a.url); await page.locator('a[href*="/project/"]').first().click(); await sleep(5000); page.setDefaultTimeout(8000);
const T=()=>page.locator('[role="table"],[role="grid"]').first(); const search=page.getByRole('textbox',{name:/filter|search/i}).first();
const nav=x=>page.getByRole('button',{name:new RegExp('^'+x)}).or(page.getByRole('link',{name:new RegExp('^'+x)})).first().click();
const field=()=>page.locator('[data-field-id="lexemeForm"]').first().waitFor();
const scrollTo=f=>page.evaluate(f=>{const t=document.querySelector('[role="table"],[role="grid"]');const e=[t,...t.querySelectorAll('*')].find(x=>x.scrollHeight>x.clientHeight+5000)??t.parentElement;e.scrollTop=e.scrollHeight*f},f);
const menu=()=>page.locator('header button').filter({has:page.locator('.i-mdi-dots-vertical')}).last().click();
const words=['mbo','nga','k','sha','ti','ba','ndi','zu'];
const A={
  idle:[async()=>{},async()=>{await sleep(300)}],
  open:[async()=>{},async i=>{await T().locator('[role="row"]').nth(i%8).click();await field();await sleep(120)}],
  search:[async()=>{},async i=>{await search.fill(i%2?words[(i>>1)%8]:'');await sleep(500)}],
  scroll:[async()=>{await search.fill('');await sleep(800)},async i=>{await scrollTo((i*37%100)/100);await sleep(250)}],
  edit:[async()=>{await T().locator('[role="row"]').nth(3).click();await field()},async i=>{const g=page.locator('[data-field-id="gloss"] input,[data-field-id="gloss"] [contenteditable="true"]').first();await g.click();await page.keyboard.type('s');await page.keyboard.press('Tab');await sleep(350)}],
  history:[async()=>{await T().locator('[role="row"]').nth(3).click();await field()},async()=>{await menu();await page.getByRole('menuitem',{name:/history/i}).click();await page.getByRole('dialog').first().waitFor();await sleep(500);await page.keyboard.press('Escape');await page.getByRole('dialog').first().waitFor({state:'detached'});}],
  newword:[async()=>{},async()=>{await page.getByRole('button',{name:/^(New|Add) ?(entry|word)?/i}).first().click();await page.getByRole('dialog').first().waitFor();await sleep(200);await page.keyboard.press('Escape');await page.getByRole('dialog').first().waitFor({state:'detached'});}],
  activity:[async()=>{},async()=>{await nav('Activity');await sleep(700);await nav('Browse');await sleep(400)}],
  dashboard:[async()=>{},async()=>{await nav('Dashboard');await sleep(1200);await nav('Browse');await sleep(400)}],
  tasks:[async()=>{},async()=>{await nav('Tasks');await sleep(900);await nav('Browse');await sleep(400)}],
};
const list=want==='all'?Object.keys(A):want.split(',');
console.log(label,'start',JSON.stringify(await a.metrics()));
for(const k of list){ const [pre,act]=A[k]; try{ await pre(); let bad=0; const run=async(c,o)=>{for(let i=0;i<c;i++){try{await act(i+o)}catch(e){bad++;if(bad<3)console.log(k,'ERR',e.message.split('\n')[0].slice(0,150));await page.keyboard.press('Escape');await page.keyboard.press('Escape');if(bad>10)throw new Error('too many')}}};
  await run(Math.max(5,n>>2),0); await sleep(1000); const m0=await a.metrics(); if(snap!=='-')await a.snap(`${label}-${k}-a`);
  await run(n,1000); await sleep(1000); const m1=await a.metrics(); if(snap!=='-')await a.snap(`${label}-${k}-b`);
  const d=(x)=>((m1[x]-m0[x])/n); console.log(label.padEnd(5),k.padEnd(10),`n=${n} bad=${bad} heap ${m0.heap}->${m1.heap} (${(d('heap')*1024).toFixed(0)} KB each)  nodes ${m0.nodes}->${m1.nodes} (${d('nodes').toFixed(1)})  attached ${m0.attached}->${m1.attached} listeners ${m0.lis}->${m1.lis} (${d('lis').toFixed(1)}) rss ${m0.rss}->${m1.rss} errs ${errs}`);
 }catch(e){console.log(label,k,'FAIL',e.message.slice(0,200));await page.screenshot({path:`/tmp/run/mem/out/fail-${label}-${k}.png`});} }
if(process.env.LK)for(const [k,c] of (await page.evaluate(()=>[...(window.__lk??[])])).sort((x,y)=>y[1].n-x[1].n).slice(0,8))console.log(c.n,c.v,'\n  ',k);
await a.stop();
