import fs from 'node:fs';
import {start, pick, field, T} from './lib.mjs';
const {browser, open} = await start();
const p = await open('/project/farm/browse'); await p.waitForTimeout(4000); await pick(p,'maji');
await p.evaluate(()=>document.addEventListener('change',e=>console.log('CHG',e.target.files?.length,e.target.files?.[0]?.name,e.target.files?.[0]?.size),true)); p.on('console',m=>m.text().startsWith('CHG')&&console.log(m.text()));
const i=field(p,'pictures').locator('input[type=file]');
await i.setInputFiles(T+'/media/third é.png'); await p.waitForTimeout(1000); console.log('path', await p.getByRole('dialog').count());
await i.setInputFiles({name:'third é.png',mimeType:'image/png',buffer:fs.readFileSync(T+'/media/third é.png')}); await p.waitForTimeout(1000); console.log('buffer', await p.getByRole('dialog').count(), p.errs);
await browser.close();
