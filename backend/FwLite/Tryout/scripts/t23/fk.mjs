// a FieldWorks project opened directly: type, kill, look at the file
import {start,sleep,log,fld,T} from './lib.mjs'; import {execSync} from 'child_process'; import fs from 'fs';
const F=T+'/worlds/ui/fwcopyB/lab/lab.fwdata'; const N=+(process.argv[2]??8);
const crash=()=>execSync(`${T}/down.sh B`), up=()=>execSync(`${T}/up.sh B`,{stdio:'inherit'});
const s=await start('B'); const p=s.page; let kept='';
for(let r=0;r<N;r++){
  await p.goto('/fwdata/lab/browse'); await sleep(4000); if(r===0) log(p.url(),(await p.locator('main').first().innerText()).replace(/\s*\n+\s*/g,' / ').slice(0,150));
  const id=(await (await fetch('http://localhost:5760/api/mini-lcm/FwData/lab/entries?count=1000')).json()).find(e=>e.lexemeForm.seh==='nkhuku').id;
  await p.goto(`/fwdata/lab/browse?entryId=${id}&entryOpen=true`); await p.locator('[data-field-id="lexemeForm"]').first().waitFor({timeout:60000}); await sleep(1500);
  const w=[]; for(const [i,f] of [['a','gloss'],['b','definition'],['c','note']]){ const l=fld(p,f); await l.click(); await p.keyboard.press('ControlOrMeta+a'); await p.keyboard.type(`k${r}${i}x`); await p.keyboard.press('Tab'); w.push([`k${r}${i}x`,Date.now()]); await sleep(150);} 
  const d=[0,100,200,400,700,1000,1500,2500][r%8]; await sleep(d); const t=Date.now(); crash();
  let ok; try{execSync(`python3 -c "import xml.etree.ElementTree as e;e.parse('${F}')"`);ok='file ok'}catch{ok='<<<<< FILE BROKEN'}
  const x=fs.readFileSync(F,'utf8'); log(r,ok,fs.statSync(F).size,...w.map(([v,at])=>`${v} ${t-at}ms: ${x.includes(v)?'in file':'NOT in file'}`)); 
  up(); await sleep(7000); const y=fs.readFileSync(F,'utf8'); log('   after start, page still open:',...w.map(([v])=>y.includes(v)?'ok':'MISSING'),p.url().slice(-30), 'toast',await p.locator('[data-sonner-toast]').allInnerTexts());
}
log(fs.readdirSync(T+'/worlds/ui/fwcopyB/lab')); await s.ctx.close();
