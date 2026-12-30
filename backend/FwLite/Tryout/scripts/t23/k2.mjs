// typing while the backend is killed, page stays open; then page + backend killed together
import {start,shot,sleep,log,words,find,brief,open,exchange,fld,btns,T} from './lib.mjs'; import {execSync} from 'child_process';
const down=d=>execSync(`${T}/down.sh ${d}`), up=d=>execSync(`${T}/up.sh ${d}`,{stdio:'inherit'});
const {ctx,page}=await start('B'); 
const mb=(await find('B','mbuzi'))[0];
const by=async id=>(await words('B')).find(e=>e.id===id);
for (let i=0;i<4;i++){
  await open(page,mb.id); const f=fld(page,'gloss'); await f.click(); await page.keyboard.press('End');
  const t=` t${i}abcdefghij`; const typing=page.keyboard.type(t,{delay:60}); await sleep(100+i*180); down('B'); await typing;
  if(i%2) {await shot(page,'k2-mid');await fld(page,'definition').click(); await page.keyboard.press('End'); await page.keyboard.type(` d${i}xyz`);}
  await shot(page,'k2-down'+i); await sleep(i*700); up('B');
  await sleep(6000); await shot(page,'k2-up'+i); 
  log(i,'gloss on screen',await fld(page,'gloss').inputValue().catch(()=>'?')); 
  await page.locator('body').click({position:{x:600,y:20}}).catch(()=>{}); await sleep(1200);
  log('  data',brief(await by(mb.id)));
  log('  toasts',await page.locator('[data-sonner-toast]').allInnerTexts());
}
await ctx.close();
