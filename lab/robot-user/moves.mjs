// Moving meanings and examples, meanings below meanings, and another project with the same words.
import {copyFileSync} from 'node:fs';
import {wait} from './app.mjs';
import {flatten, Model, STRAY, strays, tokens} from './model.mjs';

const pick = (list, r) => list[Math.floor(r * list.length)];

/** Meanings below the same meaning, or examples of the same one, in their order */
function siblings(json, id) {
  const sense = json.senses.find((s) => s.id === id);
  if (sense) return {of: `${sense.parentSenseId ?? json.id}/meanings`, ids: json.senses.filter((s) => (s.parentSenseId ?? '') === (sense.parentSenseId ?? '')).map((s) => s.id)};
  const owner = json.senses.find((s) => s.exampleSentences.some((x) => x.id === id));
  return owner && {of: owner.id + '/examples', ids: owner.exampleSentences.map((x) => x.id)};
}

export const moves = {
  async move([which, to, kind], again) {
    if (await this.dialogTitle()) return 'nowhere';
    const all = (await this.spots('button[title^="Move "]')).filter((s) => s.id && /^Move (Meaning|Sense|Example)/.test(s.text));
    const s = pick(all.filter((s) => /Example/.test(s.text) === kind < 0.4), which) ?? pick(all, which);
    if (!s) return again || !this.openEntry() || !this.healthy ? 'nowhere' : (await this.otherSibling(this.openEntry(), kind < 0.4)) + await this.move([which, to, kind], true);
    await this.learnIds();
    const json = (await this.shownIds())?.json, here = json && siblings(json, s.id);
    if (!here || !(await this.click(this.spot(s)))) return 'nowhere';
    await wait(250);
    // The page can move under the pointer in the last moment, and another menu looks the same (84028)
    const opened = await this.p.evaluate(() => { const b = document.querySelector('button[title^="Move "][data-state=open]'); return b && {i: b.dataset.robotSpot, title: b.title}; });
    if (opened?.i !== String(s.i)) { await this.p.keyboard.press('Escape'); return `instead of ${s.text} opened ${opened?.title ?? 'nothing'}`; }
    const items = this.p.getByRole('menuitem'), n = await items.count(), at = here.ids.indexOf(s.id);
    if (n !== here.ids.length) { await this.p.keyboard.press('Escape'); return `no menu of ${here.ids.length}: ${n}`; }
    const places = here.ids.map((_, i) => i).filter((i) => i !== at), target = pick(places, to);
    if (!(await this.click(items.nth(target)))) { await this.p.keyboard.press('Escape'); return 'no button'; }
    const expected = here.ids.filter((id) => id !== s.id);
    expected.splice(target, 0, s.id);
    let shown;
    for (let i = 0; i < 12 && shown !== expected.join(); i++) {
      await wait(100);
      const now = (await this.shownIds())?.json;
      shown = now?.id === json.id ? siblings(now, s.id)?.ids.filter((id) => expected.includes(id)).join() : expected.join();
    }
    if (shown !== expected.join()) this.problems.push({kind: 'moved to another place on the screen', place: s.id, expected: expected.join(' '), found: shown ?? ''});
    this.p.robot.edits.push({order: here.of});
    this.model.order.set(here.of, expected);
    return `${s.text} ${s.id}: ${at} -> ${target}`;
  },

  /** Somebody else adds a second one, so that there is something to move */
  async otherSibling(id, example) {
    const e = await this.app.api(this.code, 'GET', 'entry/' + id).catch(() => undefined);
    if (!e?.senses.length || e.deletedAt) return '';
    const after = structuredClone(e), added = crypto.randomUUID(), t = this.token(), s = after.senses[0];
    if (example) s.exampleSentences.push({id: added, senseId: s.id, sentence: {seh: {spans: [{text: t, ws: 'seh'}]}}, translations: []});
    else after.senses.push({id: added, entryId: id, gloss: {en: t}, definition: {}, semanticDomains: [], exampleSentences: [], pictures: []});
    await this.app.api(this.code, 'PUT', 'entry/' + id, {before: e, after});
    this.model.expect(added + '/@in', example ? s.id : id);
    this.model.expect(added + (example ? '/sentence/seh' : '/gloss/en'), t);
    await this.p.locator('button[title^="Move Meaning"],button[title^="Move Sense"],button[title^="Move Example"]').first().waitFor({timeout: 5000}).catch(() => {});
    return `(somebody else added ${added}) `;
  },
  /** A new word, or a new meaning for one that exists, is saved slowly, and somebody types on until the dialog is gone and a while longer. */
  async typeOver([which, how, slow, speed]) {
    await this.recover();
    await this.escapeAll();
    const known = new Set([...(await this.stored()).keys()].map((k) => k.split('/')[0])), had = strays(await this.app.api(this.code, 'GET', 'entries?count=100000'));
    let done;
    if (how < 0.4) done = await this.addToExisting([which, 0.9, 0, speed], () => this.keepTyping(slow));
    else {
      if (how < 0.7) { const f = (await this.fields()).find((f) => f.id); if (f) await this.click(this.p.locator(`[data-robot="${f.i}"]`)); await this.p.keyboard.press('Control+e'); }
      else if (!(await this.click(this.p.getByRole('button', {name: /^New word$/})))) return 'no button';
      await wait(400);
      await this.sync();
      for (let i = 0; i < 3 && this.p.robot.item?.values.size; i++) { // a draft from before
        await this.cancel();
        await this.sync();
        await this.click(this.p.getByRole('button', {name: /^New word$/}));
        await wait(400);
        await this.sync();
      }
      if (this.p.robot.item?.kind !== 'word' || this.p.robot.item.values.size) return 'instead continued a draft';
      done = await this.type([0, 1, 0, speed], 'lexemeForm') + ', ' + await this.type([0, 1, 0, speed], 'gloss');
      this.p.robot.item.trying = true;
      await this.keepTyping(slow, () => this.p.keyboard.press('Enter'));
    }
    await this.sync();
    await wait(300);
    await this.p.evaluate(() => document.activeElement?.blur());
    await wait(900);
    const wrong = strays(await this.app.api(this.code, 'GET', 'entries?count=100000')).filter((k) => !had.includes(k)).filter((k) => known.has(k.split('/')[0]) || !k.endsWith('/gloss'));
    if (wrong.length) this.problems.push({kind: 'letters typed while the dialog closed', place: wrong.join(), expected: '', found: STRAY});
    return done;
  },
  async keepTyping(slow, begin) {
    this.app.freeze();
    void this.fault('frozen', 0.3 + slow, () => this.app.thaw());
    await begin?.();
    let after = 0;
    for (let i = 0; i < 80 && after < 8; i++) {
      await this.p.keyboard.type(i % 4 ? STRAY : ' ');
      await wait(60);
      if (!(await this.dialogTitle())) after++;
    }
  },

  /** Another project with the same words and ids: nothing may get from one into the other. */
  async otherProject([which, how, , speed]) {
    if (await this.dialogTitle()) await this.p.keyboard.press('Escape');
    await this.sync();
    const code = this.code + '-b', {robot} = this.p;
    if (!this.second) {
      this.app.addProject(this.template, code);
      this.second = {code, model: new Model(flatten(await this.app.api(code, 'GET', 'entries?count=100000')))};
    }
    const go = async (code) => {
      if (!(await this.menu(/^\s*Close dictionary/))) return false;
      const link = this.p.locator(`a[href="${this.app.base}/${code}"]`);
      await link.first().waitFor({timeout: this.healthy ? 5000 : 12000}).catch(() => {});
      if (!(await this.click(link))) return false;
      await this.p.waitForURL((u) => u.pathname.startsWith(`${this.app.base}/${code}/`), {timeout: 10000}).catch(() => {});
      await this.ready();
      await this.p.locator('[role=table] [role=row]').filter({hasText: /\w/}).first().waitFor({timeout: 12000}).catch(() => {});
      return this.p.url().includes(`/${code}/`);
    };
    // Whatever was typed here was left, and is saved in this project
    this.left();
    let done = '';
    if (await go(code)) {
      const mine = {code: this.code, model: this.model};
      Object.assign(this, this.second);
      const pending = robot.edits;
      robot.edits = [];
      try {
        if (how < 0.5) {
          await this.click(this.p.getByRole('button', {name: /^New word$/}));
          await wait(400);
          const shown = tokens((await this.fields()).map((f) => f.text).join(' ')).filter((t) => !this.second.drafts?.includes(t));
          if (shown.length) this.problems.push({kind: 'the draft of another project', place: code, expected: '', found: shown.join(' ')});
          await this.p.keyboard.press('Escape');
          await wait(300);
        }
        await this.openWord([which]);
        await wait(500);
        done = await this.type([which, 0.6, 0, speed]);
        this.left();
        if (how > 0.8) await this.leave([0.9]);
      } finally {
        Object.assign(this, mine);
        (this.second.edits ??= []).push(...robot.edits);
        robot.edits = pending;
      }
    } else done = 'did not get there';
    if (!(await go(this.code))) { await this.goto(`${this.app.base}/${this.code}/browse`); done += ', back by its address'; }
    return done;
  },
  /** What is in the other project at the end */
  async judgeSecond() {
    if (!this.second) return [];
    // what was still being saved there waits until it is opened again
    for (const p of this.pages) if (await this.unsaved(p, this.second.code)) { this.p = p; await this.goto(`${this.app.base}/${this.second.code}/browse`); }
    let found = [];
    for (let i = 0; i < 20; i++) {
      found = this.second.model.judge(flatten(await this.app.api(this.second.code, 'GET', 'entries?count=100000')), [], this.said, '').findings;
      if (!found.length) break;
      await wait(300);
    }
    return found.map((f) => ({...f, kind: 'in the other project: ' + f.kind}));
  },
};
