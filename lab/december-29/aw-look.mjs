import {createRequire} from 'module';
const require = createRequire('/home/user/wt/addwords/frontend/viewer/package.json');
const {chromium} = require('@playwright/test');
const b = await chromium.launch({executablePath:'/opt/pw-browsers/chromium'});
const p = await b.newPage({viewport:{width:390,height:780}});
const t0=Date.now();
p.on('console', m => { const s=m.text(); if(!/vite|ResizeObs/.test(s)) console.log(((Date.now()-t0)/1000).toFixed(1), s.slice(0,160)); });
await p.addInitScript(() => { navigator.mediaDevices.getUserMedia = () => { const c=new AudioContext(); const o=c.createOscillator(); const d=c.createMediaStreamDestination(); o.connect(d); o.start(); return Promise.resolve(d.stream); }; });
await p.goto('http://localhost:5391/testing/project-view/add-words'); 
await p.waitForFunction(()=>window.__PLAYWRIGHT_UTILS__?.demoApi); await p.evaluate(()=>window.__PLAYWRIGHT_UTILS__.setHasHardwareKeyboard(false)); await p.waitForTimeout(1500);
const S='/tmp/run/keep/aw-shot-';
await p.screenshot({path:S+'1.png'});
await p.getByRole('button',{name:'Record a word'}).click(); await p.waitForTimeout(900);
await p.screenshot({path:S+'2.png'});
await p.getByRole('button',{name:'Stop recording'}).click(); 
for (let i=0;i<50;i++){ const s=await p.getByTestId('word-card').getAttribute('data-status').catch(()=>null); if(s!=='saving'){console.log('status',s,(Date.now()-t0)/1000);break;} await p.waitForTimeout(1000);}
await p.screenshot({path:S+'3.png'});
await p.locator('header button').nth(1).click(); await p.waitForTimeout(700); await p.screenshot({path:S+'4.png'});
await b.close();
