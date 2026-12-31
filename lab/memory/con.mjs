// Does Chromium keep what was logged when no inspector is attached? The page tells the result with fetch
import http from 'node:http'; import {spawn} from 'node:child_process'; import fs from 'node:fs';
const page=m=>`<script>(async()=>{const n=performance.memory;const s=()=>new Promise(r=>setTimeout(r,20));const weak=[];
for(let i=0;i<1500;i++){const o=Array.from({length:5000},(_,k)=>({k,i}));weak.push(new WeakRef(o));if(${m}===1)console.debug('called',o);if(${m}===2)console.debug('called');if(i%50===0)await s()}
await s();gc();await s();gc();await s();fetch('/r?mode=${m}&alive='+weak.filter(w=>w.deref()).length+'&mb='+(performance.memory.usedJSHeapSize>>20))})()</script>`;
const srv=http.createServer((q,r)=>{const u=new URL(q.url,'http://x');if(u.pathname==='/r'){console.log(u.search);r.end();done()}else{r.setHeader('content-type','text/html');r.end(page(u.searchParams.get('m')))}}).listen(18555); let done;
for(const m of [0,1,2]){const p=spawn('/opt/pw-browsers/chromium',['--headless','--no-sandbox','--js-flags=--expose-gc','--enable-precise-memory-info','--user-data-dir=/tmp/run/mem/cp'+m,`http://localhost:18555/?m=${m}`],{stdio:'ignore',detached:true});await Promise.race([new Promise(r=>done=r),new Promise(r=>setTimeout(()=>{console.log('timeout');r()},25000))]);process.kill(-p.pid)}
srv.close();
