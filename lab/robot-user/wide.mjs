// The rarer actions of the robot: deleting, other people, other windows, tasks, "Add words", and faults.
import {wait} from './app.mjs';
import {tokens} from './model.mjs';

const pick = (list, r) => list[Math.floor(r * list.length)];

export const wide = {
  // ---- deleting and restoring
  async shownIds() {
    return this.p.evaluate(() => { const e = JSON.parse(document.querySelector('details code').textContent); return {id: e.id, senses: e.senses.map((s) => ({id: s.id, examples: s.exampleSentences.map((x) => x.id)}))}; }).catch(() => undefined);
  },
  async confirmDelete(id) {
    await wait(250);
    const dialog = this.p.getByRole('alertdialog').or(this.p.getByRole('dialog')).last();
    if (!(await dialog.count())) return 'no question';
    if (!(await this.click(dialog.getByRole('button', {name: /^\W*Delete/}).last()))) return 'no button';
    for (let i = 0; i < 20 && await dialog.count(); i++) await wait(50);
    if (this.model.children(id).some((c) => this.p.robot.pending?.key.startsWith(c + '/'))) this.p.robot.pending = undefined;
    this.goneFor(id, (p) => p !== this.p);
    this.model.remove(id, {sure: this.healthy});
    return id;
  },
  /** Text that somebody is typing in what is deleted now: the app has to mention it. */
  goneFor(id, inPages) {
    for (const p of this.pages.filter(inPages)) {
      const x = p.robot.pending;
      if (!x || !this.model.children(id).some((c) => x.key.startsWith(c + '/'))) continue;
      p.robot.pending = undefined;
      const own = tokens(x.after).filter((t) => !tokens(x.before).includes(t));
      this.model.items.push({kind: 'message', page: p, status: 'submitted', values: new Map([['text', own.join(' ')]])});
    }
  },
  async deleteMeaning([which]) {
    const ids = await this.shownIds();
    if (!ids?.senses.length) return 'nowhere';
    const n = Math.floor(which * ids.senses.length);
    if (!(await this.click(this.p.getByRole('button', {name: `Delete Meaning ${n + 1}`, exact: true}).or(this.p.getByRole('button', {name: `Delete Sense ${n + 1}`, exact: true}))))) return 'no button';
    return this.confirmDelete(ids.senses[n].id);
  },
  async deleteExample([which]) {
    const ids = await this.shownIds();
    const all = ids?.senses.flatMap((s, i) => s.examples.map((id, j) => ({id, name: new RegExp(`^Delete Example ${j + 1}, (Meaning|Sense) ${i + 1}$`)}))) ?? [];
    if (!all.length) return 'nowhere';
    const x = pick(all, which);
    if (!(await this.click(this.p.getByRole('button', {name: x.name})))) return 'no button';
    return this.confirmDelete(x.id);
  },
  async deleteWord() {
    const id = this.openEntry();
    if (!id || !(await this.click(this.p.getByRole('button', {name: 'More options'})))) return 'nowhere';
    await wait(250);
    if (!(await this.click(this.p.getByRole('menuitem', {name: /Delete (word|entry)/}).or(this.p.getByRole('button', {name: /Delete (word|entry)/}))))) { await this.p.keyboard.press('Escape'); return 'no button'; }
    return this.confirmDelete(id);
  },
  async restore() {
    const id = this.openEntry();
    const button = this.p.getByRole('button', {name: /^\W*Restore/});
    if (id && !(await button.count())) await wait(600);
    if (!id || !(await button.count()) || !(await this.click(button))) return 'nothing to restore';
    await wait(this.healthy ? 800 : 100);
    if (this.model.removed.has(id)) this.model.restore(id);
    return id;
  },

  // ---- another person
  async someEntry(r, open) {
    await this.recover();
    const entries = (await this.app.api(this.code, 'GET', 'entries?count=100000'));
    return (r < 0.6 && entries.find((e) => e.id === open)) || pick(entries, r);
  },
  async otherText([which, field, how]) {
    const e = await this.someEntry(which, this.openEntry());
    if (!e) return 'no word';
    const after = structuredClone(e), t = this.token(), s = after.senses[0];
    const [o, f, ws] = pick([[after, 'lexemeForm', 'seh'], [after, 'note', 'en'], ...(s ? [[s, 'gloss', 'en'], [s, 'gloss', 'fr'], [s, 'definition', 'en']] : [])], field);
    const rich = /note|definition/.test(f), key = `${o.id}/${f}/${ws}`;
    const before = rich ? (o[f][ws]?.spans ?? []).map((x) => x.text).join('') : (o[f][ws] ?? '');
    const text = how < 0.3 || !before ? t : `${before} ${t}`;
    o[f][ws] = rich ? {spans: [{text, ws}]} : text;
    await this.app.api(this.code, 'PUT', 'entry/' + e.id, {before: e, after});
    const typing = this.pages.some((p) => p.robot.pending?.key === key);
    // the last one wins; the screen shows it a moment later
    if (typing) this.contended.add(key);
    if (typing || this.contended.has(key)) this.model.allow(key, text);
    else this.model.expect(key, text);
    return `${key} "${text}"`;
  },
  async otherAdds([which, kind]) {
    const e = await this.someEntry(which, this.openEntry()), t = this.token(), id = crypto.randomUUID(), s = crypto.randomUUID();
    if (kind < 0.4 || !e) {
      await this.app.api(this.code, 'POST', 'entry', {id, lexemeForm: {seh: t}, senses: []});
      this.model.expect(id + '/@in', 'word');
      this.model.expect(id + '/lexemeForm/seh', t);
      return id;
    }
    const after = structuredClone(e);
    after.senses.push({id: s, entryId: e.id, gloss: {en: t}, definition: {}, semanticDomains: [], exampleSentences: [], pictures: []});
    await this.app.api(this.code, 'PUT', 'entry/' + e.id, {before: e, after});
    this.model.expect(s + '/@in', e.id);
    this.model.expect(s + '/gloss/en', t);
    return s;
  },
  async otherDeletes([which, kind]) {
    const e = await this.someEntry(which, this.openEntry());
    if (!e) return 'no word';
    const id = kind < 0.5 || !e.senses.length ? e.id : pick(e.senses, which).id;
    this.goneFor(id, () => true);
    if (id === e.id) await this.app.api(this.code, 'DELETE', 'entry/' + id);
    else await this.app.api(this.code, 'PUT', 'entry/' + e.id, {before: e, after: {...e, senses: e.senses.filter((s) => s.id !== id)}});
    this.model.remove(id);
    return id;
  },

  // ---- windows
  async window() {
    if (this.pages.length < 2) { await this.newPage(); return 'second window'; }
    this.p = this.pages.find((p) => p !== this.p);
    await this.p.bringToFront();
    return 'other window';
  },
  async closeTab() {
    await this.sync();
    const p = this.p, unsaved = await this.unsaved(p);
    // unsent edits and drafts are kept per tab: a known limit
    await this.lose(p, {all: !this.healthy || !!unsaved});
    const closed = new Promise((r) => p.once('close', r));
    await p.close({runBeforeUnload: true});
    await Promise.race([closed, wait(5000)]);
    await this.anotherPage(p);
  },
  async crashTab() {
    const p = this.p, unsaved = await this.unsaved(p);
    await this.lose(p, {all: !this.healthy || !!unsaved});
    const cdp = await this.context.newCDPSession(p);
    void cdp.send('Page.crash').catch(() => {});
    await wait(300);
    await Promise.race([p.close().catch(() => {}), wait(3000)]);
    await this.anotherPage(p);
  },
  async anotherPage(gone) {
    this.pages = this.pages.filter((p) => p !== gone);
    if (this.pages.length) this.p = this.pages[0];
    else { await this.recover(); await this.newPage(); }
  },
  async project() {
    if (!(await this.menu(/^\s*Close dictionary/))) return 'no menu';
    await wait(700);
    if (!(await this.click(this.p.getByText('lab', {exact: true})))) await this.goto(`/project/${this.code}/browse`);
    await this.ready();
    if (!this.p.url().includes(this.code)) { this.left(); await this.goto(`/project/${this.code}/browse`); return 'opened by its address'; }
  },

  // ---- tasks and "Add words"
  async task([which, , , speed]) {
    if (!/\/tasks/.test(this.p.url())) {
      this.left();
      await this.toWord([0, 0, 0]);
      if (!(await this.menu(/^\s*Tasks/))) return 'no menu';
      await wait(400);
    }
    if (!(await this.dialog().count())) {
      const rows = this.p.locator('[data-task-id]'), fields = this.p.locator('[data-field-key]');
      if (await fields.count()) { await this.click(fields.nth(Math.floor(which * await fields.count()))); await wait(300); }
      if (await rows.count()) await this.click(rows.nth(Math.floor(speed * await rows.count())));
      await wait(700);
    }
    if (!(await this.dialog().count())) return 'no task';
    const typed = await this.type([which, 1, 0, speed]);
    if (which < 0.6) { this.taskLeft('submitted'); await this.click(this.dialog().getByRole('button', {name: 'Next', exact: true})); return typed + ', next'; }
    if (which < 0.7) { this.taskLeft('maybe'); await this.click(this.dialog().getByRole('button', {name: 'Skip', exact: true})); return typed + ', skipped'; }
    if (which < 0.85) { this.taskLeft('submitted'); await this.p.keyboard.press('Escape'); return typed + ', Escape'; }
    return typed;
  },
  typedInTask(place, before, after) {
    const {robot} = this.p;
    let item = robot.task;
    if (!item) this.model.items.push(item = robot.task = {kind: 'task', page: this.p, status: 'maybe', values: new Map()});
    const old = this.model.items.find((i) => i.kind === 'task' && i !== item && i.values.get(place) === before && before);
    if (old) old.values.delete(place);
    item.values.set(place, after);
    return `task: ${place} "${after}"`;
  },
  taskLeft(status) {
    const {task} = this.p.robot;
    if (task) task.status = status;
    this.p.robot.task = undefined;
  },
  async addWords([which, , , speed]) {
    if (!/\/add-words/.test(this.p.url())) {
      this.left();
      await this.toWord([0, 0, 0]);
      if (!(await this.menu(/^\s*Add words/))) return 'no menu';
      await wait(500);
    }
    const input = this.p.locator('#add-word');
    if (!(await input.count())) { await this.click(this.p.getByRole('button', {name: 'Type a word'}).or(this.p.getByTitle('Type a word'))); await wait(300); }
    if (which > 0.7 && await this.click(this.p.getByTitle(/Select a topic|Change the topic/))) { await wait(400); await this.click(this.p.locator('[data-topic]').nth(1)); await wait(300); await this.click(this.p.locator('[data-topic]').nth(0)); await wait(300); }
    if (!(await this.click(input))) return 'no box';
    const half = await input.inputValue({timeout: 500});
    if (half) { // continue with it
      const item = this.model.items.find((i) => i.values.get('lexemeForm/seh') === half);
      await this.p.keyboard.press('Enter');
      if (item) item.status = 'submitted';
      return `"${half}", continued`;
    }
    const word = this.token(), gloss = this.token(), {keyboard} = this.p, delay = Math.floor(speed * 25);
    const item = {kind: 'word', page: this.p, status: 'maybe', values: new Map([['lexemeForm/seh', word]])};
    this.model.items.push(item);
    await keyboard.type(word, {delay});
    if (which < 0.2) return `"${word}", half typed`;
    await keyboard.press('Enter');
    item.status = 'submitted';
    if (which < 0.4) return `"${word}"`;
    await keyboard.type(gloss, {delay});
    await keyboard.press('Enter');
    item.values.set('gloss/en', gloss);
    return `"${word}" "${gloss}"`;
  },

  // ---- faults
  fault(what, seconds, end) {
    this.healthy = false;
    const before = this.ending;
    this.ending = (async () => { await wait(seconds * 1000); await end(); await before; this.healthy = true; this.note(`  (${what} is over)`); })();
    return `${what}, ${seconds.toFixed(1)} s`;
  },
  async recover() { while (this.ending) { const e = this.ending; await e; if (this.ending === e) this.ending = undefined; } },
  async freeze([much]) {
    await this.recover();
    this.app.freeze();
    return this.fault('frozen', 0.3 + much * 7, () => this.app.thaw());
  },
  async lock([much]) {
    await this.recover();
    const open = await this.app.lock(this.code);
    return this.fault('locked', 0.5 + much * 8, open);
  },
  async longLock([much]) {
    await this.recover();
    const open = await this.app.lock(this.code);
    return this.fault('locked', 33 + much * 10, open);
  },
  async killApp([much]) {
    await this.recover();
    await this.app.kill();
    return this.fault('killed', 0.2 + much * 4, () => this.app.start());
  },
};
