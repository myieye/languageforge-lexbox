// Control: the same with an ordinary delete
import {start, shot, field, api, rows, steps, J} from './libm.mjs';
const ids = Object.fromEntries((await api('Harmony','lab','entries')).map(e=>[e.lexemeForm.seh,e.id])); const w='dzuwa';
const {browser, open} = await start({phone:true, ctx:{viewport:{width:390,height:844}}}); const p = await open('/project/lab/browse'); await p.waitForTimeout(6000); p.setDefaultTimeout(8000);
await rows(p).filter({hasText:w}).first().tap(); await field(p,'lexemeForm').waitFor(); await p.waitForTimeout(700);
await p.getByRole('button',{name:/comment/i}).first().tap(); await p.waitForTimeout(900); await p.getByRole('button',{name:/conversation/i}).last().tap(); await p.waitForTimeout(600); await p.keyboard.type('comment on a deleted word');
await fetch('http://localhost:5490/api/mini-lcm/Harmony/lab/entry/'+ids[w],{method:'DELETE'}); await p.waitForTimeout(1500);
await p.getByRole('button',{name:'Comment',exact:true}).tap(); await p.waitForTimeout(1500); await shot(p,'c1');
J('textareas', await p.locator('textarea').count()); J('text',(await p.locator('body').innerText()).slice(-160));
await p.getByRole('button',{name:/restore/i}).first().tap(); await p.waitForTimeout(2500); await shot(p,'c2'); J('after restore',(await p.locator('body').innerText()).slice(-160)); J('errs',p.errs); await browser.close();
