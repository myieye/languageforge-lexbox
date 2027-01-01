import {createRequire} from 'node:module'; import fs from 'node:fs'; import {execFileSync} from 'node:child_process';
const {chromium,devices}=createRequire('/home/user/wt/hour/frontend/viewer/package.json')('@playwright/test');
export const H='/tmp/run/h41', URL_='http://127.0.0.1:6148', CODE='lab'; export const wait=ms=>new Promise(r=>setTimeout(r,ms));
export const here=new URL('.',import.meta.url).pathname;
export async function go(name,path='/'){ const phone=name==='B'||name==='F', port={A:6140,B:6141,D:6145,E:6143,F:6144}[name];
 const c=await chromium.launchPersistentContext(`${H}/prof-${name}`,{executablePath:'/opt/pw-browsers/chromium',args:['--use-fake-ui-for-media-stream','--use-fake-device-for-media-stream'],...(phone?{...devices['Pixel 5'],viewport:{width:390,height:800},deviceScaleFactor:1}:{viewport:{width:1280,height:800}}),locale:'en-US',permissions:['microphone','camera']});
 const p=c.pages()[0]??await c.newPage(); p.setDefaultTimeout(12000); p.name_=name; p.port=port; p.phone=phone; p.said=[]; p.errs=[]; p.base=`http://localhost:${port}/${name==='D'?'fwdata':'project'}/${CODE}`;
 await p.exposeFunction('said',t=>p.said.push({at:Date.now(),t})).catch(()=>{});
 await p.addInitScript(()=>new MutationObserver(m=>{for(const x of m)for(const n of x.addedNodes){const e=n.nodeType===1&&(n.matches?.('[data-sonner-toast]')?n:n.querySelector?.('[data-sonner-toast]'));if(e)setTimeout(()=>window.said(e.innerText.replace(/\s+/g,' ')),80)}}).observe(document,{childList:true,subtree:true}));
 p.on('pageerror',e=>p.errs.push({at:Date.now(),t:'PAGE '+e.message.slice(0,300)})); p.on('console',m=>{if(m.type()==='error')p.errs.push({at:Date.now(),t:'CONSOLE '+m.text().slice(0,300)})});
 await p.goto(`http://localhost:${port}${path}`); return p}
export const sync=async n=>{const t=Date.now(),port=n==='B'?6141:6140;const r=await fetch(`http://localhost:${port}/api/test/${CODE}/lab-http?url=${URL_}`,{method:'POST'});const x=await r.text();return {ok:r.ok,ms:Date.now()-t,r:r.ok?JSON.parse(x):x.slice(0,600)}};
export const api=async(n,path)=>(await fetch(`http://localhost:${{A:6140,B:6141,D:6145,E:6143,F:6144}[n]}/api/mini-lcm/${n==='D'?'FwData':'Harmony'}/${CODE}/${path}`)).json();
export const shot=(p,n)=>p.screenshot({path:`${H}/sh/${n}.png`});
export const sh=(f,...a)=>execFileSync(f,a,{encoding:'utf8',maxBuffer:1e8});
