// back.mjs <label> <bin> <base> <port> <minutes>: the server under all actions, managed and native apart
import {start,sleep} from './lib.mjs'; import {execFileSync,spawn} from 'node:child_process'; import fs from 'node:fs';
const [label,bin,base,port,mins,acts='open,search,scroll,edit,activity,dashboard,tasks']=process.argv.slice(2); process.env.QUIET='1';
const env=process.env.EXTRA?JSON.parse(process.env.EXTRA):{}; const a=await start({bin,base,port:+port,quietConsole:true,env}); const {page}=a; const pid=a.srv.pid;
const csv=`/tmp/run/mem/out/${label}.csv`; fs.rmSync(csv,{force:true}); const cnt=spawn('/root/dntools/dotnet-counters',['collect','-p',pid,'--format','csv','-o',csv,'--refresh-interval','2','--counters','System.Runtime'],{stdio:'ignore',env:{...process.env,DOTNET_ROOT:'/root/.dotnet'}});
await page.goto(a.url); await page.locator('a[href*="/project/"]').first().click(); await sleep(5000); page.setDefaultTimeout(6000);
const T=()=>page.locator('[role="table"],[role="grid"]').first(); const search=page.getByRole('textbox',{name:/filter|search/i}).first(); const nav=x=>page.getByRole('button',{name:new RegExp('^'+x)}).or(page.getByRole('link',{name:new RegExp('^'+x)})).first().click();
const scrollTo=f=>page.evaluate(f=>{const t=document.querySelector('[role="table"],[role="grid"]');const e=[t,...t.querySelectorAll('*')].find(x=>x.scrollHeight>x.clientHeight+5000)??t.parentElement;e.scrollTop=e.scrollHeight*f},f);
const words=['mbo','nga','k','sha','ti','ba','ndi','zu']; const A={
 open:async i=>{for(let k=0;k<5;k++){await T().locator('[role="row"]').nth((i+k)%8).click();await sleep(150)}}, search:async i=>{for(let k=0;k<4;k++){await search.fill(words[(i+k)%8]);await sleep(500)}await search.fill('');await sleep(500)},
 scroll:async i=>{for(let k=0;k<5;k++){await scrollTo(((i*5+k)*37%100)/100);await sleep(250)}await scrollTo(0);await sleep(300)}, edit:async()=>{await T().locator('[role="row"]').nth(3).click();const g=page.locator('[data-field-id="gloss"] input,[data-field-id="gloss"] [contenteditable="true"]').first();for(let k=0;k<3;k++){await g.click();await page.keyboard.type('s');await page.keyboard.press('Tab');await sleep(350)}},
 activity:async()=>{await nav('Activity');await sleep(900);await nav('Browse');await sleep(500)}, dashboard:async()=>{await nav('Dashboard');await sleep(1600);await nav('Browse');await sleep(400)}, tasks:async()=>{await nav('Tasks');await sleep(1200);await nav('Browse');await sleep(400)}};
const gc=()=>{const f=`/tmp/run/mem/out/${label}.gcdump`;try{execFileSync('/root/dntools/dotnet-gcdump',['collect','-p',pid,'-o',f],{stdio:'ignore',env:{...process.env,DOTNET_ROOT:'/root/.dotnet'}})}catch(e){console.log('gcdump',e.message.slice(0,100))}return f};
const last=()=>{try{const l=fs.readFileSync(csv,'utf8').trim().split('\n');const r={};for(const x of l.slice(-160)){const m=/^[^,]*,[^,]*,(.*),(Metric|Rate),([\d.eE+-]+)$/.exec(x);if(m)r[m[1]]=+m[3]}return r}catch{return {}}};
const state=(t)=>{const c=last();const f=k=>Object.entries(c).filter(([n])=>n.includes(k)).reduce((s,[,v])=>s+v,0);const mb=x=>Math.round(x/1048576);console.log(label,t,'rss',a.rss(),'anon',a.anon(),'file',a.file(),'| gc used',mb(f('last_collection.heap.size')),'committed',mb(f('last_collection.memory.committed')),'frag',mb(f('last_collection.heap.fragmentation')),'jitMB',mb(f('jit.compiled_il')),'threads',f('thread_pool.thread.count'),'dbconn',fs.readdirSync(`/proc/${pid}/fd`).filter(x=>{try{return fs.readlinkSync(`/proc/${pid}/fd/${x}`).endsWith('crdt.sqlite')}catch{return false}}).length)};
let n=0,bad=0;const list=acts.split(',');const t0=Date.now();let next=0,dumped=false; const T_=+mins*60000;
while(Date.now()-t0<T_){for(const k of list){try{await A[k](n)}catch(e){bad++;await page.keyboard.press('Escape');await nav('Browse').catch(()=>{})}}n++;
 if(Date.now()>next){next=Date.now()+60000;state(((Date.now()-t0)/60000).toFixed(1)+'min loops '+n+' bad '+bad)}
 if(!dumped&&Date.now()-t0>T_/4){dumped=true;const f=gc();fs.renameSync(f,`/tmp/run/mem/out/${label}-a.gcdump`);await sleep(2500);state('after forced GC, loops '+n)}}
const f=gc();fs.renameSync(f,`/tmp/run/mem/out/${label}-b.gcdump`);await sleep(2500);state('end, after forced GC, loops '+n);
if(process.env.KEEP){for(let i=0;i<+process.env.KEEP;i++){await sleep(60000);state('idle '+(i+1)+'min')}}
cnt.kill('SIGINT');await sleep(1000);await a.stop();
