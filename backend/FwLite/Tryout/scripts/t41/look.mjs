// look.mjs <A|B> <phone|desk> < code with p: a window of its own beside the run
import {createRequire} from 'node:module'; import fs from 'node:fs'; import * as L from './lib.mjs';
const {chromium,devices}=createRequire('/home/user/wt/hour/frontend/viewer/package.json')('@playwright/test'); const [,,d,kind]=process.argv;
const b=await chromium.launch({executablePath:'/opt/pw-browsers/chromium',args:['--use-fake-ui-for-media-stream','--use-fake-device-for-media-stream']}); const c=await b.newContext({...(kind==='phone'?{...devices['Pixel 5'],viewport:{width:390,height:800},deviceScaleFactor:1}:{viewport:{width:1280,height:800}}),locale:'en-US'});
await c.addInitScript(()=>localStorage.setItem('fwlite-release-channel','folder-sync comment-on-meaning')); const p=await c.newPage(); p.setDefaultTimeout(8000); p.base=`http://localhost:${d==='B'?6141:6140}/project/lab`;
const txt=async(n=1500,sel='body')=>console.log((await p.locator(sel).last().innerText()).replace(/\s*\n+\s*/g,' | ').slice(0,n)); const AF=Object.getPrototypeOf(async function(){}).constructor;
try{await new AF('p','L','txt','shot','wait',fs.readFileSync(0,'utf8'))(p,L,txt,n=>L.shot(p,n),L.wait)}catch(e){console.log('ERROR',e.message.slice(0,700));await L.shot(p,'look-error')} await b.close();
