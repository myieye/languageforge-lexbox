// POST code to :6147; A (desktop) and B (phone) are the pages
import http from 'node:http'; import * as L from './lib.mjs'; import fs from 'node:fs';
let out=[]; const log=(...a)=>out.push(a.map(x=>typeof x==='string'?x:JSON.stringify(x)).join(' '));
const g={...L,log,fs}; g.open=async(n,path)=>{if(g[n])await g[n].context().close().catch(()=>{});g[n]=await L.go(n,path)};
g.txt=async(p,n=1500,sel='body')=>log((await p.locator(sel).last().innerText()).replace(/\s*\n+\s*/g,' | ').slice(0,n));
g.btns=async r=>log('buttons',await r.getByRole('button').evaluateAll(b=>b.map(x=>(x.getAttribute('aria-label')||x.title||x.innerText).replace(/\s+/g,' ').trim().slice(0,40))));
const AF=Object.getPrototypeOf(async function(){}).constructor;
http.createServer((q,s)=>{let b='';q.on('data',c=>b+=c).on('end',async()=>{out=[];try{const r=await new AF('g',`with(g){return (async()=>{${b}\n})()}`)(g);if(r!==undefined)log('=>',r)}catch(e){log('ERROR',String(e.message??e).split('\n').filter(x=>!x.includes('locator resolved')).slice(0,14).join(' | ').slice(0,1500))}s.end(out.join('\n')+'\n')})}).listen(6147);
process.on('unhandledRejection',e=>out.push('UNHANDLED '+String(e).slice(0,300)));
