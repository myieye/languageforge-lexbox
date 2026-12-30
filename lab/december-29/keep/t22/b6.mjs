import {start,shot,sleep,log,words,find,brief,open,openMenu,btns} from './lib.mjs';
const {ctx,page}=await start('B'); const k=(await find('B','khoma'))[0];
await open(page,k.id); await openMenu(page,/History/); await sleep(1000); await shot(page,'b5-hist'); const dlg=page.getByRole('dialog'); await btns(dlg);
await dlg.getByRole('button',{name:/Merged|merge/i}).first().click(); await sleep(800); await shot(page,'b5-hist2'); await btns(dlg);
await ctx.close();
