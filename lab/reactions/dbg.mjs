import {browser, open, svc, shot, A} from './lite.mjs';
const h = await open(A, 'h'); console.log(JSON.stringify((await svc(h, 'CombinedProjectsService', 'localProjects')).map(p => [p.name, p.code])));
const w = await open(`${A}/project/demo/browse`, 'w'); await w.waitForTimeout(6000); await shot(w, 'dbg'); console.log(w.url(), (await w.locator('body').innerText()).slice(0, 300));
console.log(await w.evaluate(() => { try { return String(!!window.lexbox.DotNetServiceProvider) + Object.keys(window.lexbox.DotNetServiceProvider ?? {}) + !!window.lexbox.DotNetServiceProvider?.getService('MiniLcmApi') } catch (e) { return String(e) } }));
await browser.close();
