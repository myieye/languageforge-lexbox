// One history: a list of actions, chosen by a seed, done in the real app, and judged by the model.
import {copyFileSync} from 'node:fs';
import {chromium, wait} from './app.mjs';
import {wide} from './wide.mjs';
import {flatten, Model, tokens} from './model.mjs';
import {plants} from './plants.mjs';

export function random(seed) {
  let s = (seed * 2654435761) >>> 0;
  return () => {
    s = (s + 0x6d2b79f5) >>> 0;
    let t = Math.imul(s ^ (s >>> 15), 1 | s);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

/** Action -> how often */
export const profiles = {
  basic: {type: 14, leave: 3, openWord: 6, step: 2, addMeaning: 2, addExample: 2, newWord: 3, submit: 4, cancel: 1, escape: 3, enter: 1,
    back: 3, forward: 1, reload: 2, page: 2, comment: 2, size: 1, filter: 1, view: 1},
  wide: {type: 16, leave: 3, openWord: 6, step: 2, addMeaning: 3, addExample: 2, newWord: 3, submit: 5, cancel: 1, escape: 3, enter: 2,
    back: 3, forward: 1, reload: 2, page: 2, comment: 2, size: 2, filter: 1, view: 1, deleteMeaning: 1, deleteExample: 1, deleteWord: 1, restore: 2,
    otherText: 3, otherAdds: 1, otherDeletes: 1, window: 2, freeze: 2, lock: 1, longLock: 0.3, killApp: 1, crashTab: 0.5, closeTab: 1, project: 1, addWords: 2, task: 3},
};

/** The same seed always gives the same list. `r` says which field, word etc., as a share of what there is then. */
export function plan(seed, count, profile = 'wide') {
  const next = random(seed), weights = Object.entries(profiles[profile]);
  const total = weights.reduce((sum, [, w]) => sum + w, 0);
  return Array.from({length: count}, () => {
    let x = next() * total;
    const a = weights.find(([, w]) => (x -= w) < 0)[0];
    return {a, r: [next(), next(), next(), next()].map((n) => +n.toFixed(4)), ms: [0, 0, 30, 150, 400, 1200][Math.floor(next() * 6)]};
  });
}

const pick = (list, r) => list[Math.floor(r * list.length)];
const ENTRY = '[data-robot-entry]';

export class Robot {
  constructor(app, template, code, options = {}) {
    Object.assign(this, {app, template, code, options, log: [], said: '', problems: [], n: 0, healthy: true, contended: new Set()});
  }
  note(...parts) {
    const line = parts.map((p) => (typeof p === 'string' ? p : JSON.stringify(p))).join(' ');
    this.log.push(line);
    if (this.options.verbose) console.log('   ', line);
  }
  token() { return `z${++this.n}z`; }

  async start() {
    copyFileSync(this.template, `${this.app.dir}/projects/${this.code}.sqlite`);
    this.model = new Model(await this.stored());
    this.browser = await chromium.launch({executablePath: process.env.CHROMIUM ?? '/opt/pw-browsers/chromium'});
    await this.newContext();
    await this.newPage();
  }
  async newContext() {
    this.context = await this.browser.newContext({viewport: {width: 1280, height: 800}});
    await this.context.addInitScript(() => {
      localStorage.setItem('fwlite-release-channel', 'dev');
      const seen = new Set();
      const look = () => document.querySelectorAll('[data-sonner-toast],[role=alert],[data-replaced-text]').forEach((e) => {
        const text = e.innerText;
        if (text && !seen.has(text)) { seen.add(text); window.robotSaid?.(text); }
      });
      addEventListener('DOMContentLoaded', () => new MutationObserver(look).observe(document.body, {childList: true, subtree: true, characterData: true}));
    });
    await this.context.exposeFunction('robotSaid', (text) => { this.said += '\n' + text; this.note('  app says:', text.replace(/\s+/g, ' ').slice(0, 160)); });
    const plant = plants[this.options.plant];
    if (plant) {
      this.planted = 0;
      await this.context.route('**/viewer/*.js*', async (route) => {
        const response = await route.fetch(), body = await response.text(), changed = body.replace(plant.find, plant.replace);
        if (changed !== body) this.planted++;
        await route.fulfill({response, body: changed});
      });
    }
    this.pages = [];
  }
  async newPage() {
    const p = await this.context.newPage();
    p.setDefaultTimeout(4000);
    p.on('pageerror', (e) => this.note('  page error:', e.message.slice(0, 200)));
    p.on('console', (m) => { if (m.type() === 'error' && !/negotiat|ERR_CONN|status of 404|WebSocket|Failed to fetch/i.test(m.text())) this.note('  console:', m.text().slice(0, 200)); });
    p.on('dialog', (d) => void d.accept().catch(() => {}));
    p.robot = {pending: undefined, item: undefined, comment: undefined, edits: []};
    this.pages.push(p);
    this.p = p;
    await this.goto(`/project/${this.code}/browse`);
    return p;
  }
  async goto(where) {
    await this.p.goto(this.app.url + where, {timeout: 40000});
    await this.ready();
  }
  async ready() {
    await this.p.locator('[role=table] [role=row], [data-field-id], main').first().waitFor({timeout: 40000}).catch(() => this.note('  page not ready'));
  }

  // ---- looking at the app
  async stored() {
    return flatten(await this.app.api(this.code, 'GET', 'entries?count=100000'));
  }
  comments() {
    return this.app.sql(this.code, 'select Text from UserComment where DeletedAt is null').map((c) => c.Text);
  }
  async drafts(p = this.p) {
    return p.evaluate(async () => {
      const words = await new Promise((done) => {
        const q = indexedDB.open('fw-lite-add-words');
        q.onerror = () => done([]);
        q.onsuccess = () => {
          try { const all = q.result.transaction('words').objectStore('words').getAll(); all.onsuccess = () => { q.result.close(); done(all.result.map((w) => [w.word, w.gloss])); }; all.onerror = () => done([]); }
          catch { q.result.close(); done([]); }
        };
      });
      return JSON.stringify([Object.entries(sessionStorage).filter(([k]) => /^(draft|unsaved)-/.test(k)), words]);
    }).catch(() => '');
  }
  async unsaved(p = this.p) {
    return p.evaluate(() => Object.keys(sessionStorage).filter((k) => k.startsWith('unsaved-')).length).catch(() => 0);
  }
  /** All text fields that can be typed in, with the id of what they belong to. Those of a dialog, if one is open. */
  async fields() {
    return this.p.evaluate(() => {
      const dialogs = [...document.querySelectorAll('[role=dialog],[role=alertdialog]')].filter((d) => d.checkVisibility());
      const root = dialogs.at(-1) ?? document;
      const json = [...document.querySelectorAll('details code')].map((c) => { try { return JSON.parse(c.textContent); } catch { return undefined; } }).find((e) => e?.senses);
      const anchors = [...document.querySelectorAll('[id^=sense],[id^=example]')].filter((e) => /^(sense\d+|example\d+-\d+)$/.test(e.id));
      document.querySelectorAll('[data-robot]').forEach((e) => e.removeAttribute('data-robot'));
      return [...root.querySelectorAll('[data-field-id] input:not([type=file]), [data-field-id] [contenteditable=true]')]
        .filter((e) => e.checkVisibility() && !e.readOnly && !e.disabled).map((e, i) => {
          e.setAttribute('data-robot', i);
          const field = e.closest('[data-field-id]').dataset.fieldId;
          const own = {lexemeForm: 0, citationForm: 0, literalMeaning: 0, note: 0, gloss: 1, definition: 1, sentence: 2, translations: 2, reference: 2}[field];
          const above = anchors.filter((a) => a.compareDocumentPosition(e) & Node.DOCUMENT_POSITION_FOLLOWING).at(-1)?.id.match(/\d+/g)?.map((n) => n - 1);
          const object = !json ? undefined : !above || own === 0 ? json : above.length === 1 ? json.senses[above[0]] : json.senses[above[0]]?.exampleSentences[above[1]];
          return {i, dialog: !!dialogs.length, id: dialogs.length ? undefined : object?.id, field, ws: e.dataset.ws ?? e.getAttribute('lang'), text: e.value ?? e.innerText.replace(/\n$/, ''), focused: e === document.activeElement};
        });
    });
  }
  async read(i) {
    return this.p.locator(`[data-robot="${i}"]`).evaluate((e) => (e.value ?? e.innerText.replace(/\n$/, '')).normalize(), undefined, {timeout: 500}).catch(() => undefined);
  }
  dialog() { return this.p.locator('[role=dialog]:visible,[role=alertdialog]:visible').last(); }
  async dialogTitle() {
    return this.p.evaluate(() => [...document.querySelectorAll('[role=dialog],[role=alertdialog]')].filter((d) => d.checkVisibility() && d.dataset.state !== 'closed').at(-1)?.querySelector('h1,h2,[data-dialog-title]')?.innerText).catch(() => undefined);
  }
  openEntry() { const u = new URL(this.p.url()); return u.pathname.endsWith('/browse') ? u.searchParams.get('entryId') ?? undefined : undefined; }
  async click(locator, {timeout = 700} = {}) {
    const box = await locator.first().evaluate((e) => { e.scrollIntoView({block: 'nearest'}); }, undefined, {timeout}).then(() => locator.first().boundingBox({timeout})).catch(() => undefined);
    if (!box || !box.width) return false;
    await this.p.mouse.click(box.x + box.width / 2, box.y + Math.min(box.height / 2, 200));
    return true;
  }

  // ---- what the person knows
  /** The field that was typed in is left in a normal way: from now on its text has to be stored. */
  left(p = this.p) {
    const x = p.robot.pending;
    if (!x) return;
    p.robot.pending = undefined;
    if (this.contended.has(x.key)) this.model.allow(x.key, x.after);
    else this.model.expect(x.key, x.after);
  }
  /** Text that nobody left, or that the app couldn't store before it died, may be gone. */
  async lose(p, {all}) {
    const x = p.robot.pending;
    p.robot.pending = undefined;
    if (x) this.model.allow(x.key, x.after);
    if (all) for (const {key, before} of p.robot.edits) this.model.allow(key, before);
    for (const item of this.model.items) if (item.page === p && item.status !== 'dropped' && (item.status !== 'submitted' || all)) item.status = 'maybe';
  }
  /** Finds out what became of the dialog, without assuming that a click did what it should. */
  async sync() {
    const {robot} = this.p;
    const title = await this.dialogTitle();
    const kind = !title ? undefined : /^(new|add) (word|entry)$/i.test(title) ? 'word' : /^add (meaning|sense)$/i.test(title) ? 'meaning' : /^add example$/i.test(title) ? 'example' : undefined;
    if (robot.task && !(title === undefined ? await this.dialog().count() : true)) this.taskLeft('submitted');
    if (robot.item && kind !== robot.item.kind) {
      robot.item.status = robot.item.dropping ? 'dropped' : robot.item.trying ? 'submitted' : 'kept';
      this.note('  dialog closed:', robot.item.kind, robot.item.status, Object.fromEntries(robot.item.values));
      robot.item = undefined;
    }
    if (kind) {
      const values = new Map((await this.fields()).filter((f) => f.dialog).map((f) => [`${f.field}/${f.ws}`, f.text.normalize()]));
      const shown = tokens([...values.values()].join(' '));
      if (robot.item?.trying && ![...robot.item.values.values()].some((v) => tokens(v).some((t) => shown.includes(t))) && tokens([...robot.item.values.values()].join(' ')).length) {
        robot.item.status = 'submitted'; // "Add another word" empties the form
        robot.item = undefined;
      }
      if (!robot.item) {
        const again = this.model.items.find((i) => i.kind === kind && i.page === this.p && ['kept', 'submitted', 'maybe'].includes(i.status) && [...i.values.values()].some((v) => tokens(v).some((t) => shown.includes(t))));
        robot.item = again ?? {kind, values: new Map(), page: this.p, parent: undefined};
        if (again) this.note('  offered again:', again.kind, Object.fromEntries(values));
        else this.model.items.push(robot.item);
        robot.item.status = 'open';
        robot.item.trying = robot.item.dropping = false;
        if (kind === 'meaning') robot.item.parent ??= this.openEntry();
      }
    }
    return title;
  }

  // ---- actions
  async do({a, r, ms}) {
    const entry = this.openEntry();
    if (!['type', 'crashTab', 'freeze', 'lock', 'longLock', 'otherText', 'otherAdds', 'otherDeletes', 'killApp', 'window'].includes(a)) this.left();
    const act = async () => {
      let done = await this[a](r);
      if (!/^no\w* ?(where|button|filter|list|focus)/.test(done ?? '') || !['type', 'addMeaning', 'addExample', 'comment', 'filter', 'openWord', 'step', 'deleteMeaning', 'deleteExample', 'deleteWord', 'move'].includes(a)) return done;
      if (await this.dialogTitle()) return done;
      if (a !== 'type' || !this.openEntry()) await this.toWord(r);
      else await wait(400);
      done = await this[a](r);
      return done;
    };
    const done = await act().catch((e) => { this.note('  FAILED', e.message.split('\n')[0].slice(0, 200)); return 'failed'; });
    await wait(ms);
    const title = await this.sync().catch(() => undefined);
    this.note(a, done === undefined ? '' : done, title ? `[${title}]` : '', this.openEntry() !== entry ? '-> ' + this.openEntry() : '');
    if (this.options.watch) this.note('    drafts', await this.drafts());
    const kept = new Set(tokens(await this.drafts())), robot = this.p.robot;
    const out = [...(robot.kept ?? [])].filter((t) => !kept.has(t));
    if (out.length) this.note('  no longer in the drafts:', out);
    robot.kept = kept;
    return done;
  }

  async type([which, how, where, speed]) {
    const all = (await this.fields()).filter((f) => f.dialog || f.id);
    // more often in the fields that a word always has
    const field = pick(all.flatMap((f) => (/lexemeForm|gloss|definition|note|sentence/.test(f.field) ? [f, f] : [f])), which);
    if (!field) return 'nowhere';
    const key = `${field.id}/${field.field}/${field.ws}`;
    const {robot} = this.p;
    if (!field.dialog && robot.pending && robot.pending.key !== key) this.left();
    if (!field.focused) await this.click(this.p.locator(`[data-robot="${field.i}"]`));
    const before = await this.read(field.i);
    if (before === undefined || !(await this.p.locator(`[data-robot="${field.i}"]`).evaluate((e) => e === document.activeElement, undefined, {timeout: 500}).catch(() => false))) return 'no focus ' + key;
    const t = this.token(), {keyboard} = this.p;
    let after;
    if (how < 0.12 && before) { await keyboard.press('Control+a'); after = t; }
    else if (how < 0.35 && before) { await keyboard.press('Control+Home'); after = t + ' ' + before; }
    else { await keyboard.press('Control+End'); after = before ? before + ' ' + t : t; }
    const typed = after === t ? t : after.startsWith(t) ? t + ' ' : ' ' + t;
    await keyboard.type(typed, {delay: Math.floor(speed * 25)});
    const shown = await this.read(field.i);
    if (shown !== after) this.note('  typed', typed, 'expected', after, 'but the field shows', shown ?? '(gone)');
    if (field.dialog && /\/tasks/.test(this.p.url())) return this.typedInTask(`${field.field}/${field.ws}`, before, after);
    if (field.dialog) {
      if (!robot.item) return 'in an unknown dialog';
      robot.item.values.set(`${field.field}/${field.ws}`, after);
      return `${robot.item.kind}: ${field.field}/${field.ws} "${after}"`;
    }
    const old = robot.pending?.key === key ? robot.pending.before : before;
    // the screen was behind, or somebody else is writing there: which text wins isn't sure
    if (!this.model.allowed(key).has(before) && robot.pending?.key !== key) {
      if ([...this.model.allowed(key)].length === 1 && !this.contended.has(key)) this.note('  STALE screen:', key, 'shows', before, 'expected', [...this.model.allowed(key)]);
      this.contended.add(key);
    }
    if (this.pages.some((p) => p !== this.p && p.robot.pending?.key === key)) this.contended.add(key);
    robot.pending = {key, before: old, after};
    robot.edits.push({key, before: old});
    return `${key} "${after}"`;
  }
  /** To the list, and to a word in it if none is open: where the next thing can be done. */
  async toWord([, , which]) {
    this.left();
    if (!this.p.url().includes(`/${this.code}/browse`)) {
      const menu = this.p.locator('[data-sidebar] a, [data-sidebar] button').filter({hasText: /^\s*Browse/});
      if (!(await this.click(menu)) && await this.click(this.p.getByRole('button', {name: /sidebar|menu/i}))) { await wait(400); await this.click(menu); }
      await wait(300);
    }
    if (!this.openEntry()) await this.openWord([which]);
    await wait(500);
  }
  async leave([how]) {
    if (how < 0.7) await this.p.keyboard.press(how < 0.35 ? 'Tab' : 'Shift+Tab');
    else await this.p.evaluate(() => document.activeElement?.blur());
  }
  async escape() { await this.p.keyboard.press('Escape'); }
  async enter() { const {item} = this.p.robot; if (item) item.trying = true; await this.p.keyboard.press('Enter'); }
  async submit() {
    const title = await this.dialogTitle();
    if (!title) return this.sendComment();
    const button = this.dialog().getByRole('button', {name: /^(add|new|create) (word|entry|meaning|sense|example)$/i}).last();
    if (this.p.robot.item) this.p.robot.item.trying = true;
    if (!(await this.click(button))) { if (this.p.robot.item) this.p.robot.item.trying = false; return 'no button'; }
    if (this.healthy) for (let i = 0; i < 40 && (await this.dialogTitle()) === title; i++) await wait(50);
  }
  async cancel() {
    if (!(await this.dialogTitle())) return 'no dialog';
    const {item} = this.p.robot;
    if (item) item.dropping = true;
    if (!(await this.click(this.dialog().getByRole('button', {name: 'Cancel', exact: true})))) { if (item) item.dropping = false; return 'no button'; }
    await wait(150);
  }
  async openWord([which]) {
    const rows = this.p.locator('[role=table] [role=row]');
    if (!(await rows.count())) return 'no list';
    const n = Math.floor(which * Math.min(await rows.count(), 9));
    if (!(await this.click(rows.nth(n)))) return 'no row';
  }
  async step([which]) { if (!(await this.click(this.p.getByRole('button', {name: which < 0.5 ? 'Next word' : 'Previous word'})))) return 'no button'; }
  async addMeaning() { if (!(await this.click(this.p.getByRole('button', {name: 'Add meaning', exact: true})))) return 'no button'; await wait(200); }
  async addExample([which]) {
    const buttons = this.p.locator('[data-add-example]'), n = await buttons.count();
    if (!n) return 'no button';
    const parent = await this.p.evaluate((i) => JSON.parse(document.querySelector('details code').textContent).senses[i]?.id, Math.floor(which * n)).catch(() => undefined);
    if (!(await this.click(buttons.nth(Math.floor(which * n))))) return 'no button';
    await wait(200);
    await this.sync();
    if (this.p.robot.item?.kind === 'example') this.p.robot.item.parent ??= parent;
  }
  async newWord() { if (!(await this.click(this.p.getByRole('button', {name: /^New word$/})))) return 'no button'; await wait(200); }
  async back() { await this.p.goBack({timeout: 3000, waitUntil: 'commit'}).catch(() => {}); await this.awayFrom(); }
  async forward() { await this.p.goForward({timeout: 3000, waitUntil: 'commit'}).catch(() => {}); await this.awayFrom(); }
  async awayFrom() {
    if (this.p.url().startsWith('about:')) await this.goto(`/project/${this.code}/browse`);
  }
  async reload() { await this.p.reload({timeout: 40000}); await this.ready(); }
  async page([which]) {
    const name = pick(['Dashboard', 'Browse', 'Browse', 'Tasks', 'Activity', 'Possible duplicates'], which);
    if (!(await this.click(this.p.locator('[data-sidebar] a, [data-sidebar] button').filter({hasText: new RegExp('^\\s*' + name)})))) return 'no menu';
    return name;
  }
  async size([which]) {
    const size = which < 0.6 ? {width: 390, height: 800} : {width: 1280, height: 800};
    await this.p.setViewportSize(size);
    await wait(200);
    return size.width;
  }
  async filter([which]) {
    const input = this.p.getByPlaceholder(/^Filter/);
    if (!(await this.click(input))) return 'no filter';
    await this.p.keyboard.press('Control+a');
    await this.p.keyboard.type(which < 0.5 ? pick(['m', 'ny', 'a'], which * 2) : ' ');
    if (which >= 0.5) await this.p.keyboard.press('Backspace');
  }
  async view([which]) {
    if (!(await this.click(this.p.getByRole('button', {name: 'View options'}).last()))) return 'no button';
    await wait(200);
    const name = which < 0.5 ? /Classic/ : /Lite/;
    if (!(await this.click(this.p.getByRole('radio', {name}).or(this.p.getByText(name))))) { await this.p.keyboard.press('Escape'); return 'no view'; }
    await this.p.keyboard.press('Escape');
    return String(name);
  }
  async comment([which, , , speed]) {
    const buttons = this.p.getByRole('button', {name: /^(Comment on|Comments$)/});
    const n = await buttons.count();
    if (!n) return 'no button';
    if (!(await this.click(buttons.nth(Math.floor(which * n))))) return 'no button';
    await wait(400);
    const box = this.p.locator('textarea:visible').first();
    if (!(await box.count()) && !(await this.click(this.p.getByRole('button', {name: 'Start a conversation'})))) return 'no box';
    if (!(await this.click(box))) return 'no box';
    const before = (await box.inputValue({timeout: 500})).normalize(), t = this.token();
    let item = before && this.model.items.find((i) => i.kind === 'comment' && i.page === this.p && i.values.get('text') === before);
    if (before && !item) this.note('  unknown comment draft', before);
    if (!item) this.model.items.push(item = {kind: 'comment', page: this.p, values: new Map()});
    await this.p.keyboard.press('Control+End');
    await this.p.keyboard.type(before ? ' ' + t : t, {delay: Math.floor(speed * 25)});
    item.values.set('text', before ? before + ' ' + t : t);
    item.status = 'kept';
    this.p.robot.comment = item;
    return `"${item.values.get('text')}"`;
  }
  async sendComment() {
    const box = this.p.locator('textarea:visible').first(), item = this.p.robot.comment;
    if (!item || !(await box.count()) || (await box.inputValue({timeout: 500})) !== item.values.get('text')) return 'nothing to submit';
    await box.focus({timeout: 500});
    await this.p.keyboard.press('Control+Enter');
    item.status = 'submitted';
    this.p.robot.comment = undefined;
    return 'comment';
  }
}
Object.assign(Robot.prototype, wide);

/** Does the actions, leaves the last field, and compares: at once, and again after a reload. */
export async function history(app, template, actions, options = {}) {
  const robot = new Robot(app, template, options.code ?? 'h' + Date.now().toString(36), options);
  let findings = [], notes = [], done = 0;
  try {
    await robot.start();
    for (const action of actions) { await robot.do(action); done++; }
    await robot.recover();
    robot.left();
    await robot.sync().catch(() => {});
    for (const p of robot.pages) { robot.p = p; await robot.leave([0.9]); robot.left(p); }
    ({findings, notes} = await settle(robot, 'at the end'));
    if (!findings.length) {
      for (const p of robot.pages) { robot.p = p; await robot.reload(); await robot.sync(); }
      ({findings, notes} = await settle(robot, 'after a reload'));
    }
    if (!findings.length) findings = await screens(robot);
  } catch (e) {
    robot.note('BROKE', e.stack);
    findings = [{kind: 'robot broke', expected: '', found: e.message.slice(0, 300)}];
  }
  findings.forEach((f) => robot.note('FINDING', f));
  notes.forEach((f) => robot.note('explained:', f));
  if (options.shot && findings.length) await robot.p?.screenshot({path: options.shot}).catch(() => {});
  await robot.browser?.close().catch(() => {});
  return {findings, notes, log: robot.log, done, planted: robot.planted};
}

async function settle(robot, when) {
  let result;
  for (let i = 0; i < 24; i++) {
    const drafts = (await Promise.all(robot.pages.map((p) => robot.drafts(p)))).join('');
    result = robot.model.judge(await robot.stored(), robot.comments(), robot.said, drafts);
    const unsaved = (await Promise.all(robot.pages.map((p) => robot.unsaved(p)))).some(Boolean);
    if (!result.findings.length && !unsaved) break;
    if (i === 23 && unsaved) result.findings.push({kind: 'still unsaved', expected: '', found: drafts.slice(0, 600)});
    await wait(300);
  }
  result.findings.forEach((f) => (f.when = when));
  return result;
}

/** What a word shows has to be what is stored. */
async function screens(robot) {
  const findings = [];
  for (const p of robot.pages) {
    let wrong = [];
    for (let i = 0; i < 10; i++) {
      const json = await p.evaluate(() => [...document.querySelectorAll('details code')].map((c) => { try { return JSON.parse(c.textContent); } catch { return undefined; } }).find((e) => e?.senses)).catch(() => undefined);
      if (!json || json.deletedAt) return findings;
      const shown = flatten([json]), stored = await robot.stored(), ids = new Set([...shown.keys()].map((k) => k.split('/')[0]));
      wrong = [...new Set([...shown.keys(), ...[...stored.keys()].filter((k) => ids.has(k.split('/')[0]))])].filter((k) => shown.get(k) !== stored.get(k)).map((k) => ({kind: 'the screen shows something else', place: k, expected: stored.get(k) ?? '', found: shown.get(k) ?? ''}));
      if (!wrong.length) break;
      await wait(300);
    }
    findings.push(...wrong);
  }
  return findings;
}
