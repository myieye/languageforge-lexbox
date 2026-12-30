import {createRequire} from 'node:module';
const {chromium,devices}=createRequire('/home/user/wt/tryout25/frontend/viewer/package.json')('@playwright/test');
export const S='/tmp/claude-0/-home-user/91f8fe9b-3cb6-5bca-a69a-5615918290ae/scratchpad/t25';
export const wait=ms=>new Promise(r=>setTimeout(r,ms));
export async function go(port,path,{phone=false,ctx={}}={}){
 const b=await chromium.launch({executablePath:'/opt/pw-browsers/chromium',args:['--use-fake-ui-for-media-stream','--use-fake-device-for-media-stream']});
 const c=await b.newContext({...(phone?{...devices['Pixel 5'],viewport:{width:390,height:800}}:{viewport:{width:1280,height:800}}),...ctx});
 await c.addInitScript(()=>localStorage.setItem('fwlite-release-channel','folder-sync'));
 const p=await c.newPage();p.setDefaultTimeout(12000);p.b=b;p.c=c;watch(p);
 await p.goto('http://localhost:'+port+path);return p}
export function watch(p){p.on('pageerror',e=>console.log('  PAGEERR',e.message.slice(0,300)));p.on('console',m=>{if(m.type()==='error')console.log('  CONSOLE',m.text().slice(0,250))});return p}
export const shot=(p,n)=>p.screenshot({path:S+'/sh/'+n+'.png'});
export const step=async(p,n,f)=>{try{const r=await f();console.log('ok  ',n,r===undefined?'':JSON.stringify(r))}catch(e){console.log('FAIL',n,e.message.split('\n').slice(0,6).join(' | '));}await wait(400);await shot(p,n.replace(/\W+/g,'_'))};
export const api=async(port,kind,code,path,init)=>{const r=await fetch('http://localhost:'+port+'/api/mini-lcm/'+kind+'/'+code+'/'+path,init);const t=await r.text();try{return JSON.parse(t)}catch{return r.status+' '+t.slice(0,300)}};
export const toasts=p=>p.locator('[data-sonner-toast]').allInnerTexts();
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
