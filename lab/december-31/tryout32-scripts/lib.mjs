import {createRequire} from 'node:module';
const {chromium,devices}=createRequire('/home/user/wt/tryout32/frontend/viewer/package.json')('@playwright/test');
export const S='/tmp/claude-0/-home-user/53a7f984-95af-5aa4-be44-c025e5e764d5/scratchpad/t32';
export const wait=ms=>new Promise(r=>setTimeout(r,ms));
export async function go(port,path,{phone=false,ctx={}}={}){
 const b=await chromium.launch({executablePath:'/opt/pw-browsers/chromium',args:['--use-fake-ui-for-media-stream','--use-fake-device-for-media-stream']});
 const c=await b.newContext({...(phone?{...devices['Pixel 5'],viewport:{width:390,height:800},deviceScaleFactor:1}:{viewport:{width:1280,height:800}}),...ctx});
 await c.addInitScript(()=>localStorage.setItem('fwlite-release-channel','folder-sync comment-on-meaning'));
 const p=await c.newPage();p.setDefaultTimeout(12000);p.b=b;p.c=c;watch(p);
 await p.goto('http://localhost:'+port+path);return p}
export function watch(p){p.on('pageerror',e=>console.log('  PAGEERR',e.message.slice(0,110)));p.on('console',m=>{if(m.type()==='error'&&!/negotiat|start the connection|ERR_CONN|status of 404/.test(m.text()))console.log('  CONSOLE',m.text().slice(0,110))});return p}
export const shot=(p,n)=>p.screenshot({path:S+'/sh/'+n+'.png'});
export const step=async(p,n,f)=>{try{const r=await f();console.log('ok  ',n,r===undefined?'':JSON.stringify(r))}catch(e){console.log('FAIL',n,e.message.split('\n').filter(x=>!x.includes('locator resolved')).slice(0,14).join(' | '));}await wait(400);await shot(p,n.replace(/\W+/g,'_')).catch(()=>{})};
export const api=async(port,kind,code,path,init)=>{const r=await fetch('http://localhost:'+port+'/api/mini-lcm/'+kind+'/'+code+'/'+path,init);const t=await r.text();try{return JSON.parse(t)}catch{return r.status+' '+t.slice(0,300)}};
export const toasts=async p=>(await p.locator('[data-sonner-toast]').allInnerTexts()).map(x=>x.replace(/\s+/g,' ').slice(0,140));
export async function find(p,text){const f=p.locator('input.real-input').first();await f.fill(text);await wait(1200);await p.locator('[role="table"] [role="row"]').filter({hasText:text}).first().click();await p.locator('[data-field-id="lexemeForm"]').first().waitFor();await wait(500)}
export const field=(p,id,n=0)=>p.locator('[data-field-id="'+id+'"]').nth(n);
export const sq=(db,q)=>null;
async function name(p){const n=p.getByRole('dialog').filter({has:p.getByRole('textbox')}).filter({hasNotText:'Folder path'});await wait(1200);if(await p.getByLabel('Folder path').count()===0&&await n.count()){await shot(p,'askname');await n.getByRole('textbox').first().fill(p.me??'Tester');await p.keyboard.press('Enter');await wait(1200)}}
async function folder(p,f){await name(p);await p.getByLabel('Folder path').fill(f);await p.keyboard.press('Enter');}
export const getProject=async(p,f)=>{await p.getByText('Get project from folder').click();await folder(p,f);await wait(9000)};
export const sync=async(p,f=S+'/folder')=>{await p.reload();await wait(5000);if(p.phone){await p.getByRole('button',{name:/menu|sidebar/i}).first().click();await wait(500)}
 await p.getByRole('button',{name:/Sync Changes/}).click();await wait(1500);await shot(p,'sync1');const u=p.getByText('USB Drive / Folder');if(await u.count())await u.first().click();await wait(1000);
 await p.getByRole('dialog').getByRole('button',{name:/folder/i}).last().click();await folder(p,f);await wait(5000);await shot(p,'sync2');const t=(await toasts(p)).join(' ');await p.keyboard.press('Escape');return t};
export const openViews=async p=>{await p.locator('button:has(.i-mdi-layers)').first().click();await wait(600)};
export const manage=async p=>{await openViews(p);await p.getByText(/Manage (custom )?views/i).click();await wait(1000)};
export const dlg=p=>p.getByRole('dialog').last();
export const plain=v=>typeof v==='string'?v:(v?.spans??[]).map(s=>s.text).join('');
export const ms=o=>Object.fromEntries(Object.entries(o??{}).map(([k,v])=>[k,plain(v)]).filter(([,v])=>v));
export const norm=e=>({lex:ms(e.lexemeForm),cit:ms(e.citationForm),note:ms(e.note),lit:ms(e.literalMeaning),mt:e.morphType,cf:JSON.stringify(e.customFields??null),comp:(e.components??[]).map(c=>c.componentEntryId+(c.componentSenseId??'')),cplx:(e.complexForms??[]).map(c=>c.complexFormEntryId).sort(),pub:(e.publishIn??[]).map(x=>x.id).sort(),s:(e.senses??[]).map(s=>({id:s.id,g:ms(s.gloss),d:ms(s.definition),pos:s.partOfSpeech?.name?.en??s.partOfSpeechId??null,dom:(s.semanticDomains??[]).map(d=>d.code).sort(),pic:(s.pictures??[]).length,ex:(s.exampleSentences??[]).map(x=>({s:ms(x.sentence),t:(x.translations??[]).map(t=>ms(t.text)),r:plain(x.reference)}))}))});
export const all=async(port,kind,code)=>Object.fromEntries((await api(port,kind,code,'entries?count=100000')).map(e=>[e.id,norm(e)]));
export const word=e=>Object.values(e?.lex??{})[0];
export const diff=(a,b)=>{const o=[];const go=(x,y,pa)=>{if(JSON.stringify(x)===JSON.stringify(y))return;if(x&&y&&typeof x==='object'&&typeof y==='object'){for(const k of new Set([...Object.keys(x),...Object.keys(y)]))go(x[k],y[k],pa+'.'+k)}else o.push(pa+': '+JSON.stringify(x)+' -> '+JSON.stringify(y))};for(const k of new Set([...Object.keys(a),...Object.keys(b)])){if(!a[k])o.push('NEW '+JSON.stringify(b[k]));else if(!b[k])o.push('GONE '+word(a[k]));else go(a[k],b[k],word(a[k]))}return o};
export const act=p=>p.evaluate(()=>{const e=document.activeElement;return {tag:e?.tagName,label:(e?.getAttribute('aria-label')||e?.getAttribute('title')||e?.innerText||'').trim().slice(0,60),f:e?.closest('[data-field-id]')?.getAttribute('data-field-id')??'',v:e?.value??e?.textContent?.slice(0,80)}});
export const tabTo=async(p,pred,max=60,key='Tab')=>{for(let i=0;i<max;i++){const a=await act(p);if(pred(a))return a;await p.keyboard.press(key)}throw new Error('tabTo: not reached')};
import {spawn,execSync} from 'node:child_process';
export const lock=(dir,code,sec)=>new Promise(r=>{const c=spawn('python3',[S+'/lock.py',S+'/'+dir+'/projects/'+code+'.sqlite',String(sec)]);const done=new Promise(d=>c.on('exit',d));c.stdout.once('data',()=>r({c,done}))});
import fs from 'node:fs';
export const pid=port=>{for(const d of fs.readdirSync('/proc'))if(/^\d+$/.test(d))try{const e=fs.readFileSync('/proc/'+d+'/cmdline','utf8');if(e.startsWith('dotnet')&&e.includes('FwLiteWeb.dll')&&fs.readFileSync('/proc/'+d+'/environ','utf8').includes('localhost:'+port))return +d}catch{}throw new Error('no server')};
export const restart=(n,port)=>{execSync(`${S}/start.sh ${n} ${port}`,{stdio:'ignore'})};
export async function goP(port,path,dir){const c=await chromium.launchPersistentContext(S+'/prof-'+dir,{executablePath:'/opt/pw-browsers/chromium',args:['--use-fake-ui-for-media-stream','--use-fake-device-for-media-stream'],...devices['Pixel 5'],viewport:{width:390,height:800},deviceScaleFactor:1,permissions:['microphone','camera']});await c.addInitScript(()=>localStorage.setItem('fwlite-release-channel','folder-sync comment-on-meaning'));const p=c.pages()[0]??await c.newPage();p.setDefaultTimeout(12000);p.b=c;p.c=c;p.phone=true;p.dir=dir;watch(p);await p.goto('http://localhost:'+port+path);return p}
export const kb=(p,on)=>p.setViewportSize({width:390,height:on?400:800});
export const killBrowser=p=>{const pid=execSync("pgrep -o -f '^/opt/pw-browsers.*user-data-dir=.*[p]rof-"+p.dir+"( |$)'").toString().trim();if(!(+pid>1))throw new Error('no browser');process.kill(+pid,'SIGKILL')};
