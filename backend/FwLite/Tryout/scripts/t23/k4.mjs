// Add words with the whole app killed (browser and backend) at random moments
import {start,shot,sleep,log,words,find,T,btns} from './lib.mjs'; import {execSync} from 'child_process';
const D=process.argv[2]??'B', N=+(process.argv[3]??6);
const crash=()=>execSync(`${T}/down.sh ${D}; pkill -9 -f "[u]ser-data-dir=${T}/profile${D}" || true`), up=()=>execSync(`${T}/up.sh ${D}`,{stdio:'inherit'});
const typed=[]; const tag=process.argv[4]??'aw';
let s=await start(D); 
for(let r=0;r<N;r++){
  const p=s.page; await p.goto('/project/lab/add-words'); const inp=p.getByRole('textbox').first(); await inp.waitFor({timeout:60000}); await sleep(1500);
  if(r===0){await shot(p,'k4-0');await btns(p.locator('main').first())}
  for(let n=0;n<3;n++){const w=`${tag}${r}${'abc'[n]}`; await p.getByRole('textbox').first().click(); await p.keyboard.type(w); await p.keyboard.press('Tab'); await p.keyboard.type('gl '+w); 
    if(r===0&&n===0) await shot(p,'k4-1'); await p.keyboard.press('Enter'); typed.push([w,Date.now()]); await sleep(n===2?Math.random()*500:300);}
  const t=Date.now(); crash(); await sleep(500); up(); s=await start(D); 
  await s.page.goto('/project/lab/add-words'); await sleep(6000); if(r<2) await shot(s.page,'k4-r'+r);
  const all=await words(D); for(const [w,at] of typed.slice(-3)){const m=all.filter(e=>e.lexemeForm.seh===w); log(w,`${t-at}ms before the kill:`,m.length,'x',m.map(e=>e.senses.map(s=>s.gloss.en)))}
}
await s.ctx.close();
