// recv.mjs <label> <bin> <base> <port> <n>: another window changes words while this one shows the list, a word, or Activity
import {start,sleep} from './lib.mjs'; const [label,bin,base,port,N]=process.argv.slice(2); process.env.QUIET??=''; const a=await start({bin,base,port:+port}); const {page}=a;
const other=await a.context.newPage(); const open=async p=>{await p.goto(a.url);await p.locator('a[href*="/project/"]').first().click();await sleep(4000)}; await open(page); await open(other); page.setDefaultTimeout(8000);
const row=p=>p.locator('[role="table"],[role="grid"]').first().locator('[role="row"]').nth(3); const nav=x=>page.getByRole('button',{name:new RegExp('^'+x)}).or(page.getByRole('link',{name:new RegExp('^'+x)})).first().click();
await row(other).click(); const g=other.locator('[data-field-id="gloss"] input,[data-field-id="gloss"] [contenteditable="true"]').first(); await g.waitFor(); await other.bringToFront();
let seen=0; const edit=async n=>{for(let i=0;i<n;i++){await g.click();await other.keyboard.type('s');await other.keyboard.press('Tab');await sleep(400)}};
for(const [where,go] of [['word open',()=>row(page).click()],['activity',()=>nav('Activity')],['dashboard',()=>nav('Dashboard')]]){await page.bringToFront();await go();await sleep(1500);await other.bringToFront();await edit(15);const m=await a.metrics();const before=await page.locator('body').innerText();await edit(+N);const b=await a.metrics();
 console.log(label,'receive, '+where,`n=${N} heap ${m.heap}->${b.heap} nodes ${m.nodes}->${b.nodes} listeners ${m.lis}->${b.lis}`,'page changed',before!==await page.locator('body').innerText())}
await a.stop();
