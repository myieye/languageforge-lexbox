import {start,shot,sleep,log,find,open} from './lib.mjs';
const {ctx,page}=await start('B'); const d=(await find('B','denga'))[0]; await open(page,d.id); const c=page.locator('[data-field-id^=custom]').first(); await c.scrollIntoViewIfNeeded(); await sleep(500); await c.screenshot({path:'shots/z2.png'}); log(await c.getByRole('button').evaluateAll(b=>b.map(x=>x.getAttribute('aria-label')||x.title)));
await page.locator('[data-field-id=lexemeForm]').getByRole('button').first().waitFor(); await ctx.close();
