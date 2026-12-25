import {chromium, devices} from '@playwright/test';
export const T = '/tmp/claude-0/-home-user/d8b712f2-56db-58d8-9eaa-ba47d4e268d4/scratchpad/tryout';
export const B = 'http://localhost:5390';
export async function start({phone=false, ctx={}}={}) {
  const browser = await chromium.launch({executablePath: '/opt/pw-browsers/chromium', args: ['--use-fake-ui-for-media-stream','--use-fake-device-for-media-stream']});
  const context = await browser.newContext({...(phone ? devices['Pixel 5'] : {viewport:{width:1400,height:950}}), permissions:['microphone','clipboard-read','clipboard-write'], ...ctx});
  const open = async (path) => {
    const page = await context.newPage();
    page.errs = [];
    page.on('pageerror', e => page.errs.push('PAGEERR ' + e.message.slice(0,300)));
    page.on('console', m => { if (m.type()==='error') page.errs.push('CONSOLE ' + m.text().slice(0,300)); });
    await page.goto(B + path); await page.waitForLoadState('load');
    return page;
  };
  return {browser, context, open};
}
export const shot = (p, n) => p.screenshot({path: `${T}/shots/${n}.png`});
export const api = async (kind, code, path, init) => { const r = await fetch(`${B}/api/mini-lcm/${kind}/${code}/${path}`, init); const t = await r.text(); try { return JSON.parse(t); } catch { return r.status + ' ' + t.slice(0,300); } };
export const rows = p => p.locator('[role="table"] [role="row"]');
export async function pick(p, text) {
  const f = p.locator('input.real-input').first(); await f.fill(text); await p.waitForTimeout(900);
  await rows(p).filter({hasText: text}).first().click(); await p.locator('[data-field-id="lexemeForm"]').first().waitFor();
  await p.waitForTimeout(400);
}
export const field = (p, id, n=0) => p.locator(`[data-field-id="${id}"]`).nth(n);
export async function type(p, id, text, {n=0, ws=0}={}) {
  const el = field(p, id, n).locator('input, [contenteditable="true"], textarea').nth(ws);
  await el.click(); await p.keyboard.press('ControlOrMeta+a'); await p.keyboard.type(text); return el;
}
import fs from 'node:fs';
export const img = n => ({name:n, mimeType:'image/png', buffer:fs.readFileSync(T+'/media/'+n)});
export const text = v => v == null ? v : Object.fromEntries(Object.entries(v).map(([k,x])=>[k, typeof x==='string'?x:x.spans.map(s=>s.text).join('')]));
export const entry = async (df, code, w) => { const e = (await api(df,code,'entries')).filter(e=>e.lexemeForm['sr-Latn']===w)[0]; return e && {id:e.id, lex:e.lexemeForm, cit:e.citationForm, note:text(e.note), senses:e.senses.map(s=>({id:s.id.slice(0,4), gloss:s.gloss, def:text(s.definition), pos:s.partOfSpeech?.name?.en, dom:s.semanticDomains.map(d=>d.code), pics:s.pictures.map(p=>[p.id.slice(0,4),p.mediaUri.slice(-6),text(p.caption)]), ex:s.exampleSentences.map(x=>({s:text(x.sentence),t:x.translations.map(t=>text(t.text)),r:x.reference?.spans?.map(q=>q.text).join('')}))}))}; };
export async function addPic(p, n, cap) { await field(p,'pictures').locator('input[type=file]').setInputFiles(img(n)); const d=p.getByRole('dialog').last(); await d.waitFor(); if (cap) { await d.locator('[contenteditable="true"]').first().click(); await p.keyboard.type(cap); } await d.getByRole('button',{name:'Submit'}).click(); await d.waitFor({state:'hidden'}); await p.waitForTimeout(700); }
export async function editPic(p) { const f=field(p,'pictures'); await f.getByRole('button',{name:'Picture actions'}).first().click(); await p.getByRole('menuitem',{name:'Edit'}).click(); const d=p.getByRole('dialog').last(); await d.waitFor(); await p.waitForTimeout(400); return d; }
export const steps = p0 => async (n, f) => { try { await f(); await p0.waitForTimeout(500); console.log('ok  ', n); } catch (e) { console.log('FAIL', n, e.message.split('\n').slice(0,4).join(' | ')); await shot(p0,'fail-'+n.replace(/\W+/g,'_')); } };
export const J = (l,o) => console.log(l, JSON.stringify(o));
