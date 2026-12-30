// node repl.mjs : POST code to :6099, runs it with A and B (pages), prints what it logs
import http from 'http'; import * as L from './lib.mjs'; import fs from 'fs';
let out=[]; const log=(...a)=>out.push(a.map(x=>typeof x==='string'?x:JSON.stringify(x)).join(' '));
const g={...L,log,fs,ctx:{},A:null,B:null,C:null}; const L0=console.log; console.log=(...a)=>out.push(a.join(' '));
g.go=async(d,size)=>{if(g.ctx[d])await g.ctx[d].close().catch(()=>{});const r=await L.start(d,size);g.ctx[d]=r.ctx;g[d]=r.page;return r.page};
g.txt=async(p,n=1500,sel='body')=>log((await p.locator(sel).first().innerText()).replace(/\n+/g,' | ').slice(0,n));
g.W=process.env.WORLD0??'one';
g.x=async(...ds)=>{for(const d of ds){const r=await fetch(`http://localhost:${L.PORT[d]}/api/test/lab/lab-exchange?db=${L.T}/worlds/${g.W}/srv/lab.sqlite`,{method:'POST'});log(` exchange ${d}`,(await r.text()).slice(0,300))}};
g.lab=(...a)=>{let o;try{o=L.sh('lab.sh','world',g.W,...a)}catch(e){o='ERR '+String(e.stdout).slice(-1500)+String(e.message).slice(0,600)}return o};
g.sync=()=>g.lab('sync');
const AF=Object.getPrototypeOf(async function(){}).constructor;
http.createServer((q,s)=>{let b='';q.on('data',c=>b+=c).on('end',async()=>{out=[];try{const r=await new AF('g',`with(g){return (async()=>{${b}\n})()}`)(g);if(r!==undefined)log('=>',r)}catch(e){log('ERROR',String(e.message??e).slice(0,1200))}s.end(out.join('\n')+'\n')})}).listen(6099);
process.on('unhandledRejection',e=>out.push('UNHANDLED '+String(e).slice(0,300)));
