import {createRequire} from 'module'; import {execFileSync} from 'child_process'; import fs from 'fs';
const {chromium}=createRequire('/home/user/wt/tryout23/frontend/viewer/package.json')('@playwright/test');
export const T=new URL('.',import.meta.url).pathname.replace(/\/$/,'');
export const PORT={A:5750,B:5760};
export const sleep=ms=>new Promise(r=>setTimeout(r,ms));
export const log=(...a)=>console.log(...a.map(x=>typeof x==='string'?x:JSON.stringify(x)));
export async function start(d,size,opts={}) {
  size??= d==='A'?{width:390,height:780}:{width:1300,height:850};
  const ctx=await chromium.launchPersistentContext(`${T}/profile${opts.profile??d}`,{executablePath:'/opt/pw-browsers/chromium',viewport:size,hasTouch:size.width<500,permissions:['microphone'],baseURL:`http://localhost:${PORT[d]}`,
    args:['--use-fake-device-for-media-stream','--use-fake-ui-for-media-stream','--autoplay-policy=no-user-gesture-required']});
  ctx.setDefaultTimeout(opts.timeout??15000);
  await ctx.addInitScript(()=>localStorage.setItem('isPlaywright','true'));
  const watch=p=>{p.on('pageerror',e=>log('PAGEERROR',e.message.slice(0,300)));p.on('console',m=>{if(m.type()==='error'&&!/Failed to load resource|favicon|negotiat|WebSocket|Failed to start the conn/.test(m.text()))log('CONSOLE',m.text().slice(0,300))})};
  ctx.on('page',watch); const page=ctx.pages()[0]??await ctx.newPage(); watch(page);
  return {ctx,page};
}
export const shot=async(p,n)=>{await sleep(250);await p.screenshot({path:`${T}/shots/${n}.png`})};
export const cli=(...a)=>{const o=execFileSync(T+'/lab.sh',['world','ui',...a],{encoding:'utf8',maxBuffer:1e8}).trim();log('$ '+a.join(' ')+'\n'+o);return o};
export const exchange=async(...ds)=>{for(const d of ds){const r=await fetch(`http://localhost:${PORT[d]}/api/test/lab/lab-exchange?db=${T}/worlds/ui/srv/lab.sqlite`,{method:'POST'});log(` exchange ${d}`,(await r.text()).slice(0,300))}};
export const get=async(d,path,kind='Harmony')=>{const r=await fetch(`http://localhost:${PORT[d]}/api/mini-lcm/${kind}/lab/${path}`);const t=await r.text();try{return JSON.parse(t)}catch{return t.slice(0,300)}};
export const words=async(d,kind)=>get(d,'entries?count=1000',kind);
export const find=async(d,w,kind)=>(await words(d,kind)).filter(e=>Object.values(e.lexemeForm).includes(w)||Object.values(e.citationForm).includes(w));
const x=v=>v==null?v:Object.fromEntries(Object.entries(v).map(([k,y])=>[k,typeof y==='string'?y.slice(-40):y.spans.map(s=>s.text).join('').slice(0,60)]));
export const brief=e=>e&&JSON.stringify({w:e.lexemeForm,cit:x(e.citationForm),note:x(e.note),mt:e.morphType,cf:Object.values(e.customFields?.texts??{}).map(x),comp:e.components.map(c=>c.componentHeadword),cplx:e.complexForms.map(c=>c.complexFormHeadword),var:e.variants?.map(c=>c.variantHeadword),varOf:e.variantOf?.map(c=>c.mainHeadword),s:e.senses.map(s=>({g:s.gloss,d:x(s.definition),pos:s.partOfSpeech?.name?.en,dom:s.semanticDomains.map(d=>d.code),cf:Object.values(s.customFields?.texts??{}).map(x),pics:s.pictures.length,ex:s.exampleSentences.map(q=>[x(q.sentence),Object.values(q.customFields?.texts??{}).map(x)])}))});
export const open=async(page,id,q='')=>{await page.goto(`/project/lab/browse?entryId=${id}&entryOpen=true${q}`);await page.locator('[data-field-id="lexemeForm"]').first().waitFor({timeout:60000});await sleep(500)};
export const png=fs.readFileSync(T+'/media/photo.png');
export const fld=(root,id,n=0)=>root.locator(`[data-field-id="${id}"]`).locator('input:not([type=checkbox]),[contenteditable]').nth(n);
export const put=async(page,loc,text)=>{await loc.click();await page.keyboard.press('ControlOrMeta+a');if(text==='')await page.keyboard.press('Delete');else await page.keyboard.type(text);await loc.blur().catch(()=>{});await sleep(400)};
export const cfs=()=>get('B','../../../nothing').catch(()=>null);
export const menu=page=>page.locator('header button').filter({has:page.locator('.i-mdi-dots-vertical')}).first();
export const openMenu=async(page,name)=>{await menu(page).click();{const mi=page.getByRole('menuitem',{name});await sleep(400);await (await mi.count()?mi.first():page.getByRole('dialog').getByRole('button',{name}).first()).click()};await sleep(400)};
export const btns=async(r)=>log('  buttons',await r.getByRole('button').evaluateAll(b=>b.map(x=>(x.getAttribute('aria-label')||x.title||x.innerText).replace(/\s+/g,' ').trim().slice(0,34))));
