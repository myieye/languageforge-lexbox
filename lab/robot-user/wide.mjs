// The rarer actions of the robot: deleting, other people, other windows, tasks, "Add words", and faults.
import {statSync} from 'node:fs';
import {wait} from './app.mjs';
import {tokens} from './model.mjs';

const pick = (list, r) => list[Math.floor(r * list.length)];

export const wide = {
  // ---- deleting and restoring
  async shownIds() {
    return this.p.evaluate(() => { const e = JSON.parse(document.querySelector('details code').textContent); return {id: e.id, json: e, senses: e.senses.map((s) => ({id: s.id, examples: s.exampleSentences.map((x) => x.id)}))}; }).catch(() => undefined);
  },
  async confirmDelete(id) {
    const {json} = await this.shownIds() ?? {};
    const object = !json || json.id === id ? json : json.senses.find((s) => s.id === id) ?? json.senses.flatMap((s) => s.exampleSentences)
      .concat(json.senses.flatMap((s) => s.pictures ?? [])).find((x) => x.id === id);
    await wait(250);
    const dialog = this.p.getByRole('alertdialog').or(this.p.getByRole('dialog')).last();
    if (!(await dialog.count())) return 'no question';
    if (!(await this.click(dialog.getByRole('button', {name: /^\W*Delete/}).last()))) return 'no button';
    for (let i = 0; i < 20 && await dialog.count(); i++) await wait(50);
    if (this.model.children(id).some((c) => this.p.robot.pending?.key.startsWith(c + '/'))) this.p.robot.pending = undefined;
    this.goneFor(id, (p) => p !== this.p);
    this.model.remove(id, object, {sure: this.healthy});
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
    const s = pick((await this.spots('button[title^="Delete Meaning"],button[title^="Delete Sense"]')).filter((s) => s.id), which);
    if (!s || !(await this.click(this.spot(s)))) return 'no button';
    return this.confirmDelete(s.id);
  },
  async deleteExample([which]) {
    if (!this.openEntry()) return 'nowhere';
    const s = pick((await this.spots('button[title^="Delete Example"]')).filter((s) => s.id), which);
    if (!s || !(await this.click(this.spot(s)))) return 'no button';
    return this.confirmDelete(s.id);
  },
  async deleteWord([, back]) {
    const id = this.openEntry();
    if (!id || !(await this.click(this.p.getByRole('button', {name: 'More options'})))) return 'nowhere';
    await wait(250);
    if (!(await this.click(this.p.getByRole('menuitem', {name: /Delete (word|entry)/}).or(this.p.getByRole('button', {name: /Delete (word|entry)/}))))) { await this.p.keyboard.press('Escape'); return 'no button'; }
    const done = await this.confirmDelete(id);
    if (done !== id || back > 0.5) return done;
    return `${id}, restored: ` + await this.restore();
  },
  async restore() {
    const id = this.openEntry();
    const button = this.p.getByRole('button', {name: /^\W*Restore/});
    if (id && !(await button.count())) await wait(600);
    if (!id || !(await button.count()) || !(await this.click(button))) return 'nothing to restore';
    await wait(this.healthy ? 800 : 100);
    if (this.model.removed.has(id)) { this.model.restore(id); (this.p.robot.restored ??= []).push(id); }
    return id;
  },
  /** Restoring takes a while when others edit, and is lost if the app dies before that (96206). An answered one takes the button away. */
  async unansweredRestores() {
    for (const p of this.pages) for (const id of p.robot.restored?.splice(0) ?? []) {
      const pending = await p.getByRole('button', {name: /^\W*Restore/}).count().catch(() => 1);
      if (!pending && p.url().includes(id)) continue;
      this.note('  restoring was not answered:', id);
      this.model.maybeRestored(id);
    }
  },

  /** An older version of a meaning, from its history */
  async version([which, version]) {
    const ids = await this.shownIds(), n = Math.floor(which * (ids?.senses.length ?? 0));
    if (!ids?.senses.length || !(await this.click(this.spot((await this.spots('button[title^="History of "]')).find((s) => s.id === ids.senses[n].id) ?? {i: 'none'})))) return 'nowhere';
    await wait(900);
    const rows = this.dialog().locator('[role=row],[role=option],li button,[data-row]').filter({hasText: /\w/}), count = await rows.count();
    if (count) await this.click(rows.nth(Math.floor(version * count)));
    await wait(400);
    const what = version < 0.5 ? 'Restore this version' : 'Undo this change';
    if (await this.click(this.dialog().getByRole('button', {name: what}))) {
      await wait(500);
      if (await this.click(this.dialog().getByRole('button', {name: /^\W*(Restore|Undo)$/}))) {
        this.model.olderVersion(ids.senses[n].id);
        await wait(700);
        await this.p.keyboard.press('Escape');
        return `${what}: ${ids.senses[n].id}`;
      }
      await this.p.keyboard.press('Escape');
    }
    await this.p.keyboard.press('Escape');
    return `history of ${count} versions`;
  },
  async merge([which, back, , letter]) {
    const id = this.openEntry();
    if (!id || !(await this.click(this.p.getByRole('button', {name: 'More options'})))) return 'nowhere';
    await wait(250);
    if (!(await this.click(this.p.getByText(/^\s*Merge with another/)))) { await this.p.keyboard.press('Escape'); return 'no button'; }
    await wait(500);
    await this.p.keyboard.type(pick(['m', 'n', 'z'], letter));
    await wait(900);
    const rows = this.dialog().locator('section li button, [role=row], [role=option]').filter({hasText: /\w/}), n = await rows.count();
    if (!n || !(await this.click(rows.nth(Math.floor(which * Math.min(n, 5)))))) { await this.p.keyboard.press('Escape'); await this.p.keyboard.press('Escape'); return 'nothing to merge with'; }
    await wait(1200);
    const page = (await this.p.locator('main').last().innerText().catch(() => '')) ?? '', between = this.p.url().match(/[0-9a-f-]{36}/g) ?? [];
    const button = this.p.getByRole('button', {name: /^\W*Merge (words|entries)$/}).last();
    if (!(await button.isEnabled({timeout: 500}).catch(() => false))) return 'cannot be merged: ' + page.replace(/\s+/g, ' ').slice(0, 80);
    this.said += '\n' + page.split(/Will be lost/).slice(1).join(' ');
    this.model.loosen([...new Set([id, ...between])]);
    await this.click(button);
    await wait(1200);
    if (back < 0.4) return between.join(' + ') + ', undone: ' + (await this.undoMerge() ?? 'yes');
    return between.join(' + ');
  },
  async undoMerge() {
    const button = this.p.getByRole('button', {name: /^\W*Undo merge$/}).or(this.p.locator('[data-sonner-toast]').getByRole('button', {name: 'Undo'}));
    if (!(await button.count())) await this.back();
    if (!(await button.count()) || !(await this.click(button))) return 'nothing to undo';
    await wait(900);
  },

  // ---- another person
  async someEntry(r, open) {
    await this.recover();
    // without what was just deleted here, which may still be on its way
    const gone = (o) => this.model.places.has(o.id + '/@in') && this.model.allowed(o.id + '/@in').has('');
    const entries = (await this.app.api(this.code, 'GET', 'entries?count=100000')).filter((e) => !gone(e) && !e.senses.some(gone));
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
    if (!this.model.places.has(e.id + '/@in')) { // new, and perhaps nothing is left of what it was known by
      const item = this.model.items.find((i) => [...i.values.values()].some((v) => tokens(v).some((t) => tokens(before).includes(t))));
      if (item) (item.ids ??= new Set()).add(o.id);
    }
    this.model.replaced(before, text);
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
    this.model.remove(id, id === e.id ? e : e.senses.find((s) => s.id === id));
    return id;
  },

  /** Somebody else chooses: a part of speech, or a domain */
  async otherPicks([which, kind, option]) {
    const e = await this.someEntry(which, this.openEntry()), s = e && pick(e.senses, option);
    if (!s) return 'no word';
    const after = structuredClone(e), o = after.senses.find((x) => x.id === s.id);
    this.options_ ??= {pos: await this.app.api(this.code, 'GET', 'parts-of-speech'), domains: (await this.app.api(this.code, 'GET', 'semantic-domains')).slice(0, 40)};
    const x = pick(kind < 0.5 ? this.options_.pos : this.options_.domains, option), label = Object.values(x.name)[0];
    const key = kind < 0.5 ? `${s.id}/partOfSpeech/-` : `${s.id}/domain/${x.id}`;
    if (kind < 0.5) { o.partOfSpeech = x; o.partOfSpeechId = x.id; }
    else if (o.semanticDomains.some((d) => d.id === x.id)) return 'nothing to do';
    else o.semanticDomains.push(x);
    await this.app.api(this.code, 'PUT', 'entry/' + e.id, {before: e, after});
    if (this.contended.has(key)) this.model.allow(key, kind < 0.5 ? x.id : 'yes');
    else this.model.expect(key, kind < 0.5 ? x.id : 'yes');
    return `${key} ${label}`;
  },

  // ---- windows
  async window() {
    await this.sync();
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
    // the text of the field that has the focus is only sent while the tab closes, and that can be too late: the same limit
    const last = p.robot.edits.at(-1);
    if (last?.key && await p.evaluate(() => !!document.activeElement?.closest('input,[contenteditable=true]')).catch(() => true)) this.model.allow(last.key, last.before);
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
    if (!(await this.click(this.p.getByText('lab', {exact: true})))) await this.goto(`${this.app.base}/${this.code}/browse`);
    await this.ready();
    if (!this.p.url().includes(this.code)) { this.left(); await this.goto(`${this.app.base}/${this.code}/browse`); return 'opened by its address'; }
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
      if (!/taskId=/.test(this.p.url()) || await this.p.getByRole('button', {name: 'Back to tasks'}).count()) {
        await this.click(this.p.getByRole('button', {name: 'Back to tasks'}).last(), {timeout: 200});
        await wait(300);
        // something is missing in these
        const fields = this.p.locator('[data-field-key="sense:definition"],[data-field-key="example-sentence:translations"],[data-field-key="entry:citationForm"]'), n = await fields.count();
        if (n) { await this.click(fields.nth(Math.floor(which * 10 * n) % n)); await wait(300); }
        const rows = this.p.locator('[data-task-id]').filter({hasText: /Fre|French/});
        if (!/taskId=/.test(this.p.url()) && await rows.count()) await this.click(rows.last());
        await wait(700);
      }
      if (!(await this.dialog().count())) await this.openWord([speed]);
      await wait(500);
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
    if (item?.values.has(place) && item.values.get(place) !== before) { this.taskLeft('submitted'); item = undefined; } // another task came meanwhile
    if (!item) this.model.items.push(item = robot.task = {kind: 'task', page: this.p, status: 'open', values: new Map()});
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
      const box = this.p.locator('#add-gloss'), gloss = this.token();
      if (await box.inputValue({timeout: 500}).catch(() => 'gone') || !(await box.evaluate((e) => e === document.activeElement).catch(() => false))) return `"${half}", continued`;
      await this.p.keyboard.type(gloss, {delay: Math.floor(speed * 25)});
      await this.p.keyboard.press('Enter');
      if (item) item.values.set('gloss/en', gloss);
      return `"${half}", continued with "${gloss}"`;
    }
    const word = this.token(), gloss = this.token(), {keyboard} = this.p, delay = Math.floor(speed * 25);
    const item = {kind: 'word', page: this.p, status: 'maybe', values: new Map([['lexemeForm/seh', word]])};
    item.topic = true; // it may give the words a domain
    this.model.items.push(item);
    await keyboard.type(word, {delay});
    if (which < 0.2) { item.status = 'kept'; return `"${word}", half typed`; }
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
  async fileIsWritten() {
    const file = `${this.app.dir}/fw/${this.code}/${this.code}.fwdata`;
    for (let i = 0; i < 50 && Date.now() - statSync(file).mtimeMs < 1500; i++) await wait(100);
  },
  async killApp([much]) {
    await this.recover();
    // liblcm writes the file after the answer, on another thread: what was saved less than a second ago can be gone. Seen in 72060.
    await this.crowd?.pause();
    await this.unansweredRestores();
    if (this.app.kind === 'FwData') await this.fileIsWritten();
    await this.app.kill();
    this.crowd?.go();
    return this.fault('killed', 0.2 + much * 4, () => this.app.start());
  },
};
