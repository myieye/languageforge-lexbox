// One history: a list of actions, chosen by a seed, done in the real app, and judged by the model.
import {chromium, wait} from './app.mjs';
import {wide} from './wide.mjs';
import {lists} from './lists.mjs';
import {media} from './media.mjs';
import {moves} from './moves.mjs';
import {same} from './same.mjs';
import {Colleague} from './colleague.mjs';
import {Crowd} from './crowd.mjs';
import {shownDrafts} from './drafts.mjs';
import {flatten, Model, tidy, tokens} from './model.mjs';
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
  /** Mostly pictures, recordings, lists and links, some of it while the backend is slow or gone */
  media: {type: 8, leave: 2, openWord: 6, step: 3, addMeaning: 2, addExample: 2, newWord: 2, submit: 4, cancel: 0.7, escape: 3, enter: 0.7, back: 3, forward: 1, reload: 2, comment: 2, size: 1.5,
    picture: 4, caption: 3, deletePicture: 0.7, record: 4, partOfSpeech: 5, domains: 5, link: 5, unlink: 1.5, addToExisting: 3, lostAnswer: 1.2, variant: 3, move: 3,
    deleteMeaning: 0.7, deleteWord: 0.7, restore: 1, otherText: 2, otherPicks: 2.5, otherDeletes: 0.7, window: 2.5, freeze: 3, lock: 0.7, killApp: 1, closeTab: 0.5, task: 1},
  /** Mostly typing and moving on while the backend is slow or gone */
  rough: {type: 18, leave: 1, openWord: 6, step: 4, back: 4, forward: 2, reload: 3, freeze: 5, killApp: 1.5, window: 2, closeTab: 0.7, otherText: 3, otherDeletes: 0.7,
    addMeaning: 3, addExample: 2, newWord: 3, submit: 3, escape: 2, size: 2, comment: 2, task: 3, addWords: 2, deleteWord: 0.7, restore: 1.5, page: 1, picture: 1.5, caption: 1, record: 1.5, partOfSpeech: 2, domains: 2, link: 1.5, addToExisting: 1.5, otherPicks: 1, lostAnswer: 0.5, move: 2, variant: 1, otherProject: 1.5},
  wide: {type: 16, leave: 3, openWord: 6, step: 2, addMeaning: 3, addExample: 2, newWord: 3, submit: 5, cancel: 1, escape: 3, enter: 2,
    back: 3, forward: 1, reload: 2, page: 1, comment: 2, size: 2, filter: 0.5, view: 0.7, deleteMeaning: 1, deleteExample: 1, deleteWord: 1, restore: 2,
    otherText: 3, otherAdds: 1, otherDeletes: 1, window: 2, freeze: 2, lock: 1, longLock: 0.3, killApp: 0.7, crashTab: 0.5, closeTab: 1, project: 1, addWords: 2, task: 3, version: 1.5, merge: 1.5, undoMerge: 0.8,
    picture: 1.5, caption: 1.2, deletePicture: 0.4, record: 1.5, partOfSpeech: 2, domains: 2, link: 2, unlink: 0.7, addToExisting: 1.5, otherPicks: 1, lostAnswer: 0.5, move: 2, variant: 1.5, otherProject: 1, typeOver: 1.5},
  /** Mostly what was added last */
  moves: {type: 12, leave: 2, openWord: 6, step: 2, addMeaning: 3, addExample: 4, submit: 3, escape: 2, back: 2, reload: 2, newWord: 2, typeOver: 4, window: 2, closeTab: 0.5, freeze: 2.5, killApp: 1, lock: 0.5, otherText: 2, otherAdds: 1.5,
    deleteMeaning: 1.5, deleteExample: 1, restore: 1, version: 0.7, merge: 0.4, undoMerge: 0.3, move: 9, variant: 4, unlink: 1.5, otherProject: 3, task: 4, addWords: 3, partOfSpeech: 1, size: 1},
  /** Mostly somebody else at the same text, around its save */
  same: {sameText: 22, sameWindows: 5, sameTask: 8, sameAdd: 7, lostAnswer: 1, type: 6, openWord: 6, step: 2, addMeaning: 2, addExample: 5, submit: 2, escape: 2, back: 2, reload: 1.5, newWord: 1.5, window: 1.5,
    size: 1, freeze: 1.5, killApp: 0.5, lock: 0.5, task: 2, addWords: 2, deleteMeaning: 0.5, deleteWord: 0.5, restore: 0.5, otherText: 1, otherDeletes: 0.5, move: 1.5},
  /** A FieldWorks project opened directly: no comments, history of a meaning or restoring, but merging */
  fw: {type: 15, leave: 3, openWord: 7, step: 3, addMeaning: 3, addExample: 3, newWord: 3, submit: 5, cancel: 1, escape: 3, enter: 1.5, back: 3, forward: 1, reload: 2, page: 1, size: 1.5, filter: 0.5, view: 0.7,
    deleteMeaning: 1.2, deleteExample: 1, deleteWord: 1, otherText: 3, otherAdds: 1, otherDeletes: 1, otherPicks: 1, window: 2, freeze: 2, killApp: 1, crashTab: 0.4, closeTab: 0.7, project: 1, addWords: 2.5, task: 3, merge: 2.5, undoMerge: 1,
    picture: 2, caption: 1.5, deletePicture: 0.5, record: 1.5, partOfSpeech: 2, domains: 2, link: 2.5, unlink: 0.8, addToExisting: 2, lostAnswer: 0.5, move: 3, variant: 2, typeOver: 1.5, sameText: 6, sameWindows: 1.5, sameTask: 2, sameAdd: 2},
};

/** The same seed always gives the same list. `r` says which field, word etc., as a share of what there is then. */
export function plan(seed, count, profile = 'wide') {
  const next = random(seed), weights = Object.entries(profiles[profile] ?? profile);
  const total = weights.reduce((sum, [, w]) => sum + w, 0);
  return Array.from({length: count}, () => {
    let x = next() * total;
    const a = weights.find(([, w]) => (x -= w) < 0)[0];
    return {a, r: [next(), next(), next(), next()].map((n) => +n.toFixed(4)), ms: [0, 0, 30, 100, 300, 800][Math.floor(next() * 6)]};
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
    this.log.push(`${((Date.now() - (this.began ??= Date.now())) / 1000).toFixed(1).padStart(5)} ${line}`);
    if (this.options.verbose) console.log('   ', line);
  }
  token() { return `z${++this.n}z`; }

  async start() {
    this.note('start');
    this.app.addProject(this.template, this.code);
    this.app.colleague = undefined;
    this.browser = await chromium.launch({executablePath: process.env.CHROMIUM ?? '/opt/pw-browsers/chromium', args: ['--use-fake-device-for-media-stream', '--use-fake-ui-for-media-stream']});
    await this.newContext();
    if (this.app.kind === 'FwData') await (this.app.colleague = new Colleague(this)).start();
    const stored = await this.stored();
    this.model = new Model(stored);
    this.initialMedia = new Set([...stored.values()].filter((v) => /^sil-media:/.test(v)));
    await this.newPage();
    if (this.options.crowd) await (this.crowd = new Crowd(this)).start();
  }
  async newContext() {
    this.context = await this.browser.newContext({viewport: {width: 1280, height: 800}});
    await this.context.addInitScript(() => {
      localStorage.setItem('fwlite-release-channel', 'dev');
      const seen = new Set();
      const look = () => document.querySelectorAll('[data-sonner-toast],[role=alert],[role=status]').forEach((e) => {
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
        const response = await route.fetch(), body = await response.text(), changed = body.replace(plant.find, () => plant.replace);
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
    await p.routeWebSocket(/_blazor/, (ws) => {
      const server = ws.connectToServer();
      ws.onMessage((m) => {
        if (p.robot.deafAfter && Buffer.from(m).includes(p.robot.deafAfter)) p.robot.deaf = true;
        const send = () => server.send(m);
        // from the first save on, so that what the page reads before it is as old as it can be
        const held = p.robot.holdOut;
        if (held && (held.length || /UpdateEntry|CreateEntry|CreateSense|CreateExample/.test(Buffer.from(m).toString('latin1', 0, 400)))) held.push(send); else send();
      });
      server.onMessage((m) => {
        const send = () => { if (!p.robot.deaf) ws.send(m); };
        p.robot.holdIn ? p.robot.holdIn.push(send) : send();
      });
    });
    p.robot = {pending: undefined, item: undefined, comment: undefined, edits: []};
    this.pages.push(p);
    this.p = p;
    await this.goto(`${this.app.base}/${this.code}/browse`);
    return p;
  }
  async goto(where) {
    await this.p.goto(this.app.url + where, {timeout: 40000});
    await this.ready();
  }
  async ready() {
    await this.p.locator('[role=table] [role=row], [data-field-id], h1, h2').filter({hasText: /\w/}).first().waitFor({timeout: 40000}).catch(() => this.note('  page not ready'));
  }

  // ---- looking at the app
  async stored() {
    return flatten(await this.app.api(this.code, 'GET', 'entries?count=100000'));
  }
  async comments() {
    if (this.app.kind === 'FwData') { // they aren't offered there, but a merge can keep a form of the word as an allomorph
      const ids = [...this.model.loose, ...this.joined ?? []].filter((id) => this.model.places.has(id + '/@in') && this.model.allowed(id + '/@in').has('word'));
      const all = await Promise.all(ids.map((id) => this.app.colleague.call('GetAllomorphs', id).catch(() => [])));
      return all.flat().flatMap((a) => Object.values(a.form ?? {}));
    }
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
      return JSON.stringify([Object.entries(sessionStorage).filter(([k]) => /^(draft|unsaved)-/.test(k)), words, Object.entries(localStorage).filter(([k]) => k.startsWith('add-words-draft:'))]);
    }).catch(() => '');
  }
  async unsaved(p = this.p, code = this.code) {
    return p.evaluate((code) => Object.keys(sessionStorage).filter((k) => k.startsWith('unsaved-') && (k + ':').includes(code + ':')).length, code).catch(() => 0);
  }
  /** All text fields that can be typed in, with the id of what they belong to. Those of a dialog, if one is open. */
  async fields() {
    return this.p.evaluate(() => {
      const dialogs = [...document.querySelectorAll('[role=dialog],[role=alertdialog]')].filter((d) => d.checkVisibility() && d.dataset.state !== 'closed');
      if (!dialogs.length && document.querySelector('[role=dialog][data-state=closed]')) return []; // it is just closing: nobody types that fast
      const root = dialogs.at(-1) ?? document;
      const json = [...document.querySelectorAll('details code')].map((c) => { try { return JSON.parse(c.textContent); } catch { return undefined; } }).find((e) => e?.senses);
      const anchors = [...document.querySelectorAll('[id^=sense],[id^=example]')].filter((e) => /^(sense\d+|example\d+-\d+)$/.test(e.id));
      document.querySelectorAll('[data-robot]').forEach((e) => e.removeAttribute('data-robot'));
      const loose = dialogs.length ? ', [contenteditable=true]' : ''; // the caption of a picture has no id
      const seen = {}; // an example can have several translations, one below the other
      return [...root.querySelectorAll('[data-field-id] input:not([type=file]), [data-field-id] [contenteditable=true]' + loose)]
        .filter((e) => e.checkVisibility() && !e.readOnly && !e.disabled).map((e, i) => {
          e.setAttribute('data-robot', i);
          const field = e.closest('[data-field-id]')?.dataset.fieldId ?? 'caption';
          const own = {lexemeForm: 0, citationForm: 0, literalMeaning: 0, note: 0, gloss: 1, definition: 1, sentence: 2, translations: 2, reference: 2}[field];
          const above = anchors.filter((a) => a.compareDocumentPosition(e) & Node.DOCUMENT_POSITION_FOLLOWING).at(-1)?.id.match(/\d+/g)?.map((n) => n - 1);
          const object = !json ? undefined : !above || own === 0 ? json : above.length === 1 ? json.senses[above[0]] : json.senses[above[0]]?.exampleSentences[above[1]];
          const ws = e.dataset.ws ?? e.getAttribute('lang'), n = field === 'translations' ? (seen[`${above}/${ws}`] = (seen[`${above}/${ws}`] ?? -1) + 1) : 0;
          return {i, dialog: !!dialogs.length, id: dialogs.length ? undefined : object?.id, field: field + (n || ''), ws, text: e.value ?? e.innerText, focused: e === document.activeElement};
        });
    });
  }
  /** Which object on the screen is what was handed in as new, so that all its text can be replaced later */
  async learnIds() {
    const json = await this.p.evaluate(() => JSON.parse(document.querySelector('details code').textContent)).catch(() => undefined);
    for (const [key, text] of flatten(json ? [json] : [])) {
      const [id] = key.split('/'), marks = tokens(text);
      const item = !this.model.places.has(id + '/@in') && marks.length && this.model.items.find((i) => [...i.values.values()].some((v) => tokens(v).some((t) => marks.includes(t))));
      if (item) (item.ids ??= new Set()).add(id);
    }
  }
  async read(i) {
    return this.p.locator(`[data-robot="${i}"]`).evaluate((e) => e.value ?? e.innerText, undefined, {timeout: 500}).then(tidy).catch(() => undefined);
  }
  dialog() { return this.p.locator('[role=dialog]:visible,[role=alertdialog]:visible').last(); }
  async dialogTitle() {
    return this.p.evaluate(() => [...document.querySelectorAll('[role=dialog],[role=alertdialog]')].filter((d) => d.checkVisibility() && d.dataset.state !== 'closed').at(-1)?.querySelector('h1,h2,[data-dialog-title]')?.innerText).catch(() => undefined);
  }
  openEntry() { const u = new URL(this.p.url()); return u.pathname.endsWith('/browse') ? u.searchParams.get('entryId') ?? undefined : undefined; }
  /** Like a person: at a place on the screen, whatever happens then. False if something else is there. */
  async click(locator, {timeout = 700} = {}) {
    let at;
    for (let i = 0; i < 4; i++) {
      at = await locator.first().evaluate((e, i) => {
        const r = () => e.getBoundingClientRect(), middle = () => ({x: r().x + r().width / 2, y: r().y + Math.min(r().height / 2, 200)});
        const hit = ({x, y}) => { const top = document.elementFromPoint(x, y); return !!top && (e.contains(top) || top.contains(e) && !top.matches('[data-dialog-overlay],[role=dialog]')); };
        if (!hit(middle())) e.scrollIntoView({block: i ? 'center' : 'nearest'});
        return {...middle(), size: r().width, hit: hit(middle())};
      }, i, {timeout}).catch(() => undefined);
      if (!at?.size) return false;
      if (at.hit) break;
      await wait(120);
    }
    await wait(20);
    const now = await locator.first().boundingBox({timeout}).catch(() => undefined);
    if (at.hit && (!now || Math.abs(now.x + now.width / 2 - at.x) > 3 || Math.abs(now.y + Math.min(now.height / 2, 200) - at.y) > 3)) return this.moving ? false : ((this.moving = true), wait(200).then(() => this.click(locator, {timeout})).finally(() => (this.moving = false)));
    // an open list follows its field a moment after the page scrolled, and can be in front now (96000)
    if (at.hit) at.hit = await locator.first().evaluate((e, {x, y}) => { const top = document.elementFromPoint(x, y); return !!top && (e.contains(top) || top.contains(e)); }, at, {timeout}).catch(() => false);
    if (at.hit) await this.p.mouse.click(at.x, at.y);
    // beside an open dialog or list: that closes it, and the next dialog is another one (96107)
    else if (await this.dialogTitle()) { await this.p.mouse.click(at.x, at.y); await wait(250); await this.sync(); }
    return at.hit;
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
    this.keptAtEnd = await this.drafts(p);
    if (this.second && await this.unsaved(p, this.second.code)) for (const {key, before} of this.second.edits ?? []) this.second.model.allow(key, before);
    const x = p.robot.pending;
    p.robot.pending = undefined;
    if (x) this.model.allow(x.key, x.after);
    if (all) for (const {key, before, order} of p.robot.edits) order ? this.model.order.delete(order) : this.model.allow(key, before);
    const kept = tokens(this.keptAtEnd); // its save hasn't been answered
    for (const item of this.model.items) if (item.page === p && item.status !== 'dropped' && (item.status !== 'submitted' || all || tokens([...item.values.values()].join(' ')).some((t) => kept.includes(t)))) item.status = 'maybe';
  }
  /** The new word became a meaning of a word that exists. The dialog says that texts of the word itself are left out. */
  become(item) {
    if (!item.becomes || !['submitted', 'cancelled'].includes(item.status)) return;
    Object.assign(item, item.becomes, {becomes: undefined});
    for (const k of [...item.values.keys()]) if (/^(lexemeForm|citationForm|literalMeaning|note)\//.test(k)) item.values.delete(k);
  }
  /** Finds out what became of the dialog, without assuming that a click did what it should. */
  async sync() {
    const {robot} = this.p;
    const title = await this.dialogTitle();
    const kind = !title ? undefined : /^(new|add) (word|entry)$/i.test(title) ? 'word' : /^add (meaning|sense)$/i.test(title) ? 'meaning' : /^add example$/i.test(title) ? 'example' : /^add picture$/i.test(title) ? 'picture' : /^edit picture$/i.test(title) ? 'caption' : undefined;
    if (robot.task && !(title === undefined ? await this.dialog().count() : true)) this.taskLeft('submitted');
    if (robot.item && kind !== robot.item.kind) {
      const {item} = robot;
      item.status = item.dropping ? (item.unanswered || item.trying ? 'cancelled' : 'dropped') : item.trying ? 'submitted' : 'kept';
      this.become(item);
      if (item.kind === 'caption' && item.status === 'submitted') this.captionSaved(item);
      this.note('  dialog closed:', robot.item.kind, robot.item.status, Object.fromEntries(robot.item.values));
      robot.item = undefined;
    }
    if (robot.item?.trying && await this.dialog().locator('[role=alert]').filter({hasText: /\w/}).count()) { robot.item.trying = false; robot.item.becomes = undefined; robot.item.unanswered ||= /may not have/.test(await this.dialog().locator('[role=alert]').first().innerText().catch(() => '')); }
    if (kind) {
      const values = new Map((await this.fields()).filter((f) => f.dialog).map((f) => [`${f.field}/${f.ws}`, tidy(f.text)]));
      const shown = tokens([...values.values()].join(' '));
      if (kind === 'word' && robot.item?.trying && ![...robot.item.values.values()].some((v) => tokens(v).some((t) => shown.includes(t))) && tokens([...robot.item.values.values()].join(' ')).length) {
        this.become(Object.assign(robot.item, {status: 'submitted'})); // "Add another word" empties the form
        robot.item = undefined;
      }
      if (!robot.item) {
        const again = this.model.items.find((i) => i.kind === kind && i.page === this.p && ['kept', 'submitted', 'maybe'].includes(i.status) && [...i.values.values()].some((v) => tokens(v).some((t) => shown.includes(t))));
        robot.item = again ?? {kind, values: new Map(), page: this.p, parent: undefined};
        if (again) this.note('  offered again:', again.kind, Object.fromEntries(values));
        else {
          this.model.items.push(robot.item);
          // the text that was looked for is in the new word already
          if (kind === 'word') for (const [place, text] of values) if (text && !tokens(text).length) robot.item.values.set(place, text);
        }
        robot.item.status = 'open';
        robot.item.trying = robot.item.dropping = false;
        if (kind === 'meaning') robot.item.parent ??= this.openEntry();
      }
    }
    return title;
  }

  // ---- actions
  async do({a, r, ms}) {
    if (this.healthy) await this.p.waitForFunction(() => !/Opening project|Loading/.test(document.body.innerText), undefined, {timeout: 12000}).catch(() => {});
    if (this.second && this.p.url().includes(`/${this.second.code}/`)) { this.note('  Back led to the other project'); await this.goto(`${this.app.base}/${this.code}/browse`); }
    await this.reloadBlank();
    const entry = this.openEntry();
    if (!['type', 'crashTab', 'freeze', 'lock', 'longLock', 'otherText', 'otherAdds', 'otherDeletes', 'killApp', 'window', 'otherPicks'].includes(a)) this.left();
    const act = async () => {
      let done = await this[a](r);
      if (/^(no|nothing)\b/.test(done ?? '') && a !== 'type' && (await this.dialogTitle() || /submit|cancel|escape/.test(a)) && !/Link|audio/i.test(await this.dialogTitle() ?? '')) return this.type(r).then((typed) => 'instead type ' + typed);
      if (!/^no\w* ?(where|button|filter|list|focus)/.test(done ?? '') || !['type', 'addMeaning', 'addExample', 'comment', 'filter', 'openWord', 'step', 'deleteMeaning', 'deleteExample', 'deleteWord', 'move', 'picture', 'caption', 'deletePicture', 'record', 'partOfSpeech', 'domains', 'link', 'unlink', 'variant', 'sameText', 'sameWindows'].includes(a)) return done;
      if (await this.dialogTitle()) return done;
      if (a !== 'type' || !this.openEntry()) await this.toWord(r);
      else await wait(400);
      done = await this[a](r);
      return done;
    };
    const done = await act().catch((e) => { this.note('  FAILED', e.message.split('\n')[0].slice(0, 200)); for (const p of this.pages) for (const way of ['holdIn', 'holdOut']) { const held = p.robot[way]; p.robot[way] = undefined; held?.splice(0).forEach((send) => send()); } return 'failed'; });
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

  async type([which, how, where, speed], only) {
    const all = (await this.fields()).filter((f) => (f.dialog || f.id) && (!only || (typeof only === 'function' ? only(f) : f.field === only)) && f.field !== 'allomorphs');
    // more often in the fields that a word always has
    const field = pick(all.flatMap((f) => (/lexemeForm|gloss|definition|note|sentence/.test(f.field) ? [f, f] : [f])), which);
    if (!field) return 'nowhere';
    const key = `${field.id}/${field.field}/${field.ws}`;
    const {robot} = this.p;
    if (field.id && !this.model.places.has(field.id + '/@in')) await this.learnIds();
    if (!field.dialog && robot.pending && robot.pending.key !== key) this.left();
    if (!field.focused) await this.click(this.p.locator(`[data-robot="${field.i}"]`));
    let before = await this.read(field.i);
    // a change from elsewhere takes a moment to show
    const isBehind = () => field.id && this.model.places.has(field.id + '/@in') && robot.pending?.key !== key && !this.contended.has(key) && !this.model.allowed(key).has(before);
    for (let i = 0; i < 12 && isBehind() && before !== undefined; i++) { await wait(150); before = await this.read(field.i); }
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
    if (shown === undefined || !tokens(shown).includes(t)) (this.notShown ??= new Set()).add(t); // e.g. its word was just deleted: nobody expects it to be kept
    if (field.dialog && /\/tasks/.test(this.p.url())) return this.typedInTask(`${field.field}/${field.ws}`, before, after);
    if (field.dialog) {
      if (!robot.item) return 'in an unknown dialog';
      robot.item.values.set(`${field.field}/${field.ws}`, after);
      return `${robot.item.kind}: ${field.field}/${field.ws} "${after}"`;
    }
    this.model.replaced(before, after);
    const old = robot.pending?.key === key ? robot.pending.before : before;
    // the screen was behind, or somebody else is writing there: which text wins isn't sure
    if (this.model.places.has(field.id + '/@in') && !this.model.allowed(key).has(before) && robot.pending?.key !== key) {
      if ([...this.model.allowed(key)].length === 1 && !this.contended.has(key)) {
        this.note('  STALE screen:', key, 'shows', before, 'expected', [...this.model.allowed(key)]);
        const lost = tokens([...this.model.allowed(key)][0]).filter((t) => !tokens(before).includes(t) && !this.said.includes(t));
        if (this.healthy && lost.length) this.problems.push({kind: 'not on the screen when typing there again', place: key, expected: [...this.model.allowed(key)][0], found: before, lost});
      }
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
      await this.menu(/^\s*Browse/);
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
  async enter() {
    const {item} = this.p.robot, on = await this.p.evaluate(() => document.activeElement?.innerText ?? '').catch(() => ''), id = this.openEntry();
    if (item && !/picture|caption/.test(item.kind)) item.trying = true;
    const title = await this.p.evaluate(() => document.activeElement?.title ?? '').catch(() => '');
    if (/^\W*Delete/.test(on) || /^Delete/.test(title)) return 'not on ' + (on || title);
    this.taskLeft('submitted'); // goes to the next one
    if (/^\W*Restore/.test(on) && this.model.removed.has(id)) { this.model.restore(id); (this.p.robot.restored ??= []).push(id); }
    await this.p.keyboard.press('Enter'); }
  async submit(r) {
    const title = await this.dialogTitle();
    if (!title) return this.sendComment();
    const button = this.dialog().getByRole('button', {name: /^((add|new|create) (word|entry|meaning|sense|example|picture)|save)$/i}).last();
    if (this.p.robot.item) this.p.robot.item.trying = true;
    // goes on typing while it is being saved
    const more = r?.[1] < 0.3 && this.healthy && this.p.robot.item && !/picture|caption/.test(this.p.robot.item.kind);
    if (more) await this.freeze([0.2]);
    if (!(await this.click(button))) { if (this.p.robot.item) this.p.robot.item.trying = false; return 'no button'; }
    if (more && await this.dialogTitle() === title) return 'then ' + await this.type([r[0], 1, 0, 0]);
    if (this.healthy) for (let i = 0; i < 40 && (await this.dialogTitle()) === title; i++) await wait(50);
    if (await this.dialogTitle() === title && this.p.robot.item) this.p.robot.item.unanswered = true;
  }
  async cancel() {
    if (!(await this.dialogTitle())) return 'no dialog';
    const {item} = this.p.robot;
    if (item) item.dropping = true;
    if (!(await this.click(this.dialog().getByRole('button', {name: 'Cancel', exact: true})))) { if (item) item.dropping = false; return 'no button'; }
    await wait(150);
  }
  async openWord([which]) {
    const rows = this.p.locator('[role=table] [role=row]').filter({hasText: /\w/});
    if (!(await rows.count())) return 'no list';
    const n = Math.floor(which * Math.min(await rows.count(), 9));
    if (!(await this.click(rows.nth(n)))) return 'no row';
  }
  async step([which]) { if (!(await this.click(this.p.getByRole('button', {name: which < 0.5 ? 'Next word' : 'Previous word'})))) return 'no button'; }
  /** Mostly, a dialog is filled in at once, and handed in */
  async fill([, more, send, speed], main) {
    await this.sync();
    if (more > 0.8 || !this.p.robot.item) return '';
    let done = '\n      ' + await this.type([0, 1, 0, speed], main);
    if (more < 0.4) done += '\n      ' + await this.type([more * 2.5, 1, 0, speed]);
    if (send < 0.6) { await this.submit(); done += '\n      submitted'; }
    return done;
  }
  async addMeaning(r) { if (!(await this.click(this.p.getByRole('button', {name: 'Add meaning', exact: true})))) return 'no button'; await wait(200); return this.fill(r, 'gloss'); }
  async addExample(r) {
    const [which] = r;
    const buttons = this.p.locator('[data-add-example]'), n = await buttons.count();
    if (!n) return 'no button';
    const readParent = () => this.p.evaluate((i) => JSON.parse(document.querySelector('details code').textContent).senses[i]?.id, Math.floor(which * n)).catch(() => undefined);
    const parent = await readParent();
    if (!(await this.click(buttons.nth(Math.floor(which * n))))) return 'no button';
    await wait(200);
    await this.sync();
    if (this.p.robot.item?.kind === 'example') this.p.robot.item.parent ??= parent === await readParent() ? parent : undefined; // another word may just be opening
    return this.fill(r, 'sentence');
  }
  async newWord(r) { if (!(await this.click(this.p.getByRole('button', {name: /^New word$/})))) return 'no button'; await wait(200); return this.fill(r, 'lexemeForm'); }
  async back() { await this.p.goBack({timeout: 3000, waitUntil: 'commit'}).catch(() => {}); await this.awayFrom(); }
  async forward() { await this.p.goForward({timeout: 3000, waitUntil: 'commit'}).catch(() => {}); await this.awayFrom(); }
  async awayFrom() {
    if (this.p.url().startsWith('about:')) await this.goto(`${this.app.base}/${this.code}/browse`);
  }
  async reload() { await this.p.reload({timeout: 40000}); await this.ready(); }
  /** When the backend dies while the page loads, the page stays empty: a person loads it again. */
  async reloadBlank() {
    const blank = () => this.p.evaluate(() => !document.body.innerText.trim()).catch(() => false);
    if (!this.healthy || !(await blank())) return;
    await wait(3000);
    if (!(await blank())) return;
    this.note('  an empty page, loaded again');
    await this.reload();
  }
  /** Something in the menu at the side, which has to be opened on a phone */
  async menu(name) {
    const link = this.p.locator('[data-sidebar] a, [data-sidebar] button').filter({hasText: name});
    if (await this.click(link, {timeout: 300})) return true;
    if (await this.dialogTitle()) return false;
    if (!(await this.click(this.p.locator('button:has(.i-mdi-menu)')))) return false;
    await wait(400);
    return this.click(link);
  }
  async page([which]) {
    const name = pick(['Dashboard', 'Browse', 'Browse', 'Tasks', 'Activity', 'Possible duplicates'], which);
    if (!(await this.menu(new RegExp('^\\s*' + name)))) return 'no menu';
    return name;
  }
  async size([which]) {
    const size = which < 0.6 ? {width: 390, height: 800} : {width: 1280, height: 800};
    await this.p.setViewportSize(size);
    await wait(200);
    return size.width;
  }
  async filter([which]) {
    const input = this.p.locator('input.real-input').first();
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
    if (await box.isDisabled({timeout: 500}).catch(() => false)) return 'no box: the last one is being sent';
    if (!(await this.click(box))) return 'no box';
    // it slides open, so a click can miss it
    if (!(await box.evaluate((e) => e === document.activeElement, undefined, {timeout: 500}))) await box.focus({timeout: 500});
    const before = (await box.inputValue({timeout: 500})).normalize(), t = this.token();
    let item = before && this.model.items.find((i) => i.kind === 'comment' && i.page === this.p && i.values.get('text') === before);
    if (before && !item) this.note('  unknown comment draft', before);
    if (!item) this.model.items.push(item = {kind: 'comment', page: this.p, values: new Map()});
    await this.p.keyboard.press('Control+End');
    await this.p.keyboard.type(before ? ' ' + t : t, {delay: Math.floor(speed * 25)});
    item.values.set('text', before ? before + ' ' + t : t);
    const shown = tidy(await box.inputValue({timeout: 500}).catch(() => ''));
    if (shown !== item.values.get('text')) this.note('  typed', t, 'but the box shows', shown);
    item.status = 'kept';
    item.entry = this.openEntry();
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
Object.assign(Robot.prototype, wide, lists, media, moves, same);

/** Does the actions, leaves the last field, and compares: at once, and again after a reload. */
export async function history(app, template, actions, options = {}) {
  const robot = new Robot(app, template, options.code ?? 'h' + Date.now().toString(36), options);
  let findings = [], notes = [], done = 0;
  try {
    await robot.start();
    for (const action of actions) { await robot.do(action); done++; }
    await robot.recover();
    if (robot.crowd) await robot.crowd.stop();
    robot.left();
    await robot.sync().catch(() => {});
    for (const p of robot.pages) { robot.p = p; await robot.leave([0.9]); robot.left(p); }
    for (const p of robot.pages) { robot.p = p; await robot.reloadBlank(); }
    // an edit that was under way when the project was left is finished when it opens again
    for (const p of robot.pages) if (!p.url().includes(robot.code)) { robot.p = p; robot.note('  not in the project:', p.url()); await robot.goto(`${robot.app.base}/${robot.code}/browse`); }
    ({findings, notes} = await settle(robot, 'at the end'));
    if (!findings.length) {
      for (const p of robot.pages) { robot.p = p; await robot.reload(); await robot.sync(); }
      ({findings, notes} = await settle(robot, 'after a reload'));
    }
    if (!findings.length) findings = await screens(robot);
    if (!findings.length) { const files = robot.files(await robot.stored()); findings.push(...files, ...await shownDrafts(robot)); }
    if (!findings.length) findings.push(...await robot.judgeSecond());
    findings.push(...robot.problems);
    if (robot.crowd) { findings.push(...await robot.crowd.judge()); robot.note(`the API: ${robot.crowd.edits} edits, ${robot.crowd.reads} reads, ${robot.crowd.refused} without an answer`); }
  } catch (e) {
    robot.note('BROKE', e.stack);
    findings = [{kind: 'robot broke', expected: '', found: e.message.slice(0, 300)}];
  }
  findings.forEach((f) => robot.note('FINDING', f));
  notes.forEach((f) => robot.note('explained:', f));
  if (options.shot && findings.length) for (const [i, p] of (robot.pages ?? []).entries()) await p.screenshot({path: options.shot.replace('.png', `${i || ''}.png`)}).catch(() => {});
  await robot.crowd?.stop();
  await robot.browser?.close().catch(() => {});
  await robot.recover();
  return {findings, notes, log: robot.log, done, planted: robot.planted, met: robot.met, crowd: robot.crowd && {edits: robot.crowd.edits, reads: robot.crowd.reads, refused: robot.crowd.refused}};
}

async function settle(robot, when) {
  let result;
  for (let i = 0; i < 24; i++) {
    for (const p of robot.pages) { robot.p = p; await robot.sync().catch(() => {}); } // a dialog can close late
    const drafts = (await Promise.all(robot.pages.map((p) => robot.drafts(p)))).join('');
    result = robot.model.judge(await robot.stored(), await robot.comments(), robot.said, drafts, when === 'at the end' ? (await Promise.all(robot.pages.map((p) => p.evaluate(() => [...document.querySelectorAll('[role=dialog] input,[role=dialog] textarea,[role=dialog] [contenteditable=true]')].map((e) => e.value ?? e.innerText).join(' ')).catch(() => '')))).join(' ') : '');
    const unsaved = (await Promise.all(robot.pages.map((p) => robot.unsaved(p)))).some(Boolean);
    if (!result.findings.length && !unsaved && !result.notes.some((n) => n.why === 'draft' && /^(text of )?new /.test(n.kind))) break; // a save may still be on its way
    if (i === 23 && unsaved) result.findings.push({kind: 'still unsaved', expected: '', found: `${drafts.match(/\\"status\\":\\"\w+/g)} ` + drafts.slice(0, 2000)});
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
