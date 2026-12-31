// POST code to :5977; pages live in g by name: await open('A',5970,'/fwdata/x/browse',{phone:true})
import http from 'http'; import * as L from './lib.mjs'; import fs from 'fs'; import {execSync,spawn} from 'child_process';
let out=[]; const log=(...a)=>out.push(a.map(x=>typeof x==='string'?x:JSON.stringify(x)).join(' '));
const g={find0:L.find,...L,log,fs}; console.log=(...a)=>out.push(a.map(x=>typeof x==='string'?x:JSON.stringify(x)).join(' '));
g.sh=c=>{try{return execSync(c,{encoding:'utf8',maxBuffer:1e8,shell:'/bin/bash',cwd:L.S})}catch(e){return 'ERR '+e.stdout+e.stderr}};
g.open=async(n,port,path,o)=>{if(g[n])await g[n].b.close().catch(()=>{});g[n]=await L.go(port,path,o);return g[n]};
g.txt=async(p,n=1500,sel='body')=>log((await p.locator(sel).last().innerText()).replace(/\s*\n+\s*/g,' | ').slice(0,n));
g.put=async(p,loc,text)=>{await loc.click();await p.keyboard.press('ControlOrMeta+a');if(text==='')await p.keyboard.press('Delete');else await p.keyboard.type(text);await L.wait(100)};
g.inp=(p,id,n=0,root=p)=>root.locator(`[data-field-id="${id}"]`).locator('input:not([type=checkbox]),[contenteditable=true]').nth(n);
g.btns=async r=>log('buttons',await r.getByRole('button').evaluateAll(b=>b.map(x=>(x.getAttribute('aria-label')||x.title||x.innerText).replace(/\s+/g,' ').trim().slice(0,40))));
g.S5=n=>`${L.S}/sh/${n}.png`;
const AF=Object.getPrototypeOf(async function(){}).constructor;
http.createServer((q,s)=>{let b='';q.on('data',c=>b+=c).on('end',async()=>{out=[];try{const r=await new AF('g',`with(g){return (async()=>{${b}\n})()}`)(g);if(r!==undefined)log('=>',r)}catch(e){log('ERROR',String(e.message??e).split('\n').filter(x=>!x.includes('locator resolved')).slice(0,14).join(' | ').slice(0,1500))}s.end(out.join('\n')+'\n')})}).listen(5977);
g.ex=(...q)=>g.sh(q.map(x=>`curl -s -X POST "http://localhost:${x==='A'?5970:5971}/api/test/lab/lab-http?url=http://127.0.0.1:5978"; echo`).join(';'));
g.find=async(p,t)=>{const f=p.locator('input.real-input').first();if(!await f.isVisible()){await p.getByRole('button',{name:'Close',exact:true}).first().click();await L.wait(600)}return L.find(p,t)};
g.app=async(p,id,n,t)=>{const l=g.inp(p,id,n);await l.click();await p.keyboard.press('ControlOrMeta+End');await p.keyboard.type(t,{delay:15});await L.wait(60)};
g.rec=async(p,ms)=>{await g.dlg(p).getByRole("button",{name:"Start recording"}).click();await L.wait(ms);await g.dlg(p).getByRole("button",{name:/stop/i}).click();await L.wait(1200);await g.dlg(p).getByRole("button",{name:/^Save/}).click();await L.wait(1500)};
g.require_spawn=()=>spawn('curl',['-s','-X','POST','http://localhost:5970/api/test/lab/lab-http?url=http://127.0.0.1:5978']);
process.on('unhandledRejection',e=>out.push('UNHANDLED '+String(e).slice(0,300)));
