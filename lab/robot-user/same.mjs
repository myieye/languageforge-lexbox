// A second person who changes the same text that is being typed, at a chosen moment around its save, or deletes or merges its word.
//
// What a person may expect, whoever saves first:
// 1. What was typed here is stored, or kept as a draft, or named in a message.
// 2. What the other one wrote is stored, or named in a message (the note below the field counts), unless somebody read it and typed over it.
// 3. Neither is there twice.
// Only this isn't required: text that was saved here first may be replaced or deleted by somebody who had it before them.
import {wait} from './app.mjs';
import {flatten, tidy, tokens} from './model.mjs';

const pick = (list, r) => list[Math.floor(r * list.length)];
const text = (v) => (typeof v === 'string' ? v : (v?.spans ?? []).map((s) => s.text).join(''));
const rich = (t, ws) => ({spans: [{text: t, ws}]});

/** When the other change is stored: seen from the typing here, whose save is held back or not */
const MOMENTS = ['unseen', 'typing', 'leaving', 'sending', 'sending', 'left', 'frozen', 'saved'];
/** Then it is sure that the own save came after the other change. */
const OWN_IS_LATER = ['unseen', 'typing', 'sending'];

export const same = {
  /** The entry, and in it the object, of a place */
  async placeOf(key) {
    const [id, field, ws] = key.split('/');
    for (const entry of await this.app.api(this.code, 'GET', 'entries?count=100000')) {
      const o = [entry, ...entry.senses, ...entry.senses.flatMap((s) => s.exampleSentences)].find((o) => o.id === id);
      if (o) return {entry, id, field, ws, text: text(/^translations/.test(field) ? o.translations?.[+field.slice(12)]?.text?.[ws] : field === 'reference' ? o.reference : o[field]?.[ws])};
    }
    return undefined;
  },
  /** Somebody else writes there. @returns what they wrote, once it is stored */
  async writeThere(key, how, at) {
    at ??= await this.placeOf(key);
    if (!at) return undefined;
    const t = this.token(), {entry, id, field, ws} = at, after = structuredClone(entry);
    const written = how === 'clear' ? '' : how === 'replace' || !at.text ? t : `${at.text} ${t}`;
    const o = [after, ...after.senses, ...after.senses.flatMap((s) => s.exampleSentences)].find((o) => o.id === id);
    if (field === 'reference') o.reference = written ? rich(written, 'en') : undefined;
    else {
      const translation = /^translations/.test(field) && o.translations?.[+field.slice(12)];
      if (translation === undefined) return undefined;
      const texts = translation ? translation.text : (o[field] ??= {});
      if (!written) delete texts[ws]; else texts[ws] = /note|definition|literalMeaning|sentence|translations/.test(field) ? rich(written, ws) : written;
    }
    await this.app.api(this.code, 'PUT', 'entry/' + entry.id, {before: entry, after});
    return {mark: written && t, written, before: at.text};
  },
  /** Messages that this page sends to the backend, or gets from it, wait. @returns what lets them go, in their order */
  hold(way, p = this.p) {
    const held = p.robot[way] = [];
    return () => { if (p.robot[way] === held) p.robot[way] = undefined; for (const send of held.splice(0)) send(); };
  },
  /** What the page reads before its save has been read by then, so the other change comes in between */
  async saveIsHeld() {
    for (let i = 0; i < 30 && !this.p.robot.holdOut?.length; i++) await wait(50);
  },
  async leaveSomehow(r) {
    if (r < 0.45) await this.p.keyboard.press('Tab');
    else if (r < 0.65) await this.p.evaluate(() => document.activeElement?.blur());
    else if (r < 0.85) await this.click(this.p.getByRole('button', {name: r < 0.75 ? 'Next word' : 'Previous word'}));
    else { await this.p.goBack({timeout: 3000, waitUntil: 'commit'}).catch(() => {}); await this.awayFrom(); }
    // a button that wasn't there, or Back within the word: a person would go on until they are out of the field
    await this.p.evaluate(() => document.activeElement?.blur()).catch(() => {});
  },
  /** Until nothing is on its way any more */
  async quiet() {
    let last;
    for (let i = 0; i < 40; i++) {
      await wait(250);
      const now = JSON.stringify([...await this.stored()]) + this.said.length;
      if (now === last && !(await Promise.all(this.pages.map((p) => this.unsaved(p)))).some(Boolean)) return;
      last = now;
    }
    this.note('  still not quiet');
  },
  /** The rules above. `own` and `theirs` are marks that are required. */
  async bothAreThere(kind, key, {own, theirs, cleared, saidBefore = 0}, more) {
    await this.quiet();
    let missing, stored, everything;
    for (let i = 0; i < 8; i++) { // a message can come late
      stored = await this.stored();
      everything = [...stored.values()].join(' ') + (this.app.kind === 'FwData' ? (await this.comments()).join(' ') : '');
      const drafts = (await Promise.all(this.pages.map((p) => this.drafts(p)))).join('');
      missing = {own: own.filter((t) => !everything.includes(t) && !this.said.includes(t) && !drafts.includes(t)), theirs: theirs.filter((t) => !everything.includes(t) && !this.said.includes(t))};
      // What is only in a draft may be stored in the next moment. Then the word isn't what it will be yet (85014)
      if (!missing.own.length && !missing.theirs.length && own.every((t) => everything.includes(t) || this.said.includes(t))) break;
      await wait(400);
    }
    const found = stored.get(key) ?? '';
    // "Your last edit wasn't saved. Undo the merge to save it, or copy it before you leave": said, though not with the text
    if (missing.own.length && /Your last edit wasn't saved/.test(this.said.slice(saidBefore))) { this.note('  only announced:', missing.own); missing.own = []; }
    if (missing.own.length) this.problems.push({kind: `typed text is gone (${kind})`, place: key, expected: own, found, lost: missing.own, ...more});
    if (missing.theirs.length) this.problems.push({kind: `overwritten without a word (${kind})`, place: key, expected: theirs, found, lost: missing.theirs, ...more});
    if (cleared !== undefined && found && !/cleared somewhere else/.test(this.said.slice(cleared))) this.problems.push({kind: `cleared, and back without a word (${kind})`, place: key, expected: '', found, lost: [], ...more});
    for (const t of [...own, ...theirs]) {
      const at = [...stored].filter(([, v]) => tokens(v).includes(t)).map(([k]) => k);
      if (at.length > 1) this.problems.push({kind: `there twice (${kind})`, place: key, expected: t, found: at, ...more});
    }
    (this.met ??= {})[kind] = (this.met[kind] ?? 0) + 1;
    return stored;
  },
  /** From now on these words are expected as they are stored: whatever could be wrong with them has been judged. */
  acceptWords(stored, ids, before = []) {
    const now = new Set(ids);
    for (const id of now) for (const [k, v] of stored) if (k.endsWith('/@in') && v === id) now.add(k.split('/')[0]);
    const all = new Set([...now, ...ids.flatMap((id) => this.model.children(id))]);
    for (const k of [...this.model.places.keys()]) if (all.has(k.split('/')[0])) this.model.places.delete(k);
    for (const id of all) if (!now.has(id) || !stored.has(id + '/@in')) this.model.places.set(id + '/@in', new Set(['']));
    for (const [k, v] of stored) if (now.has(k.split('/')[0])) this.model.places.set(k, new Set([v]));
    for (const id of all) { this.model.order.delete(id + '/meanings'); this.model.order.delete(id + '/examples'); }
    // links from elsewhere can lead to the other word now
    for (const [k, v] of stored) if (k.includes('/component/') && [...all].some((id) => k.includes(id))) this.model.allow(k, v);
    for (const id of all) for (const k of this.model.linksTo(id)) this.model.allow(k, '');
    const marks = new Set([...before, ...[...stored].filter(([k]) => now.has(k.split('/')[0])).flatMap(([, v]) => tokens(v))]);
    this.model.items = this.model.items.filter((i) => !['submitted', 'maybe', 'cancelled'].includes(i.status) || i.kind === 'comment' || !tokens([...i.values.values()].join(' ')).some((t) => marks.has(t)));
  },
  /** Somebody else deletes or merges it. @returns what has to be done with the model then */
  async takeAway(at, how, r) {
    const {entry} = at;
    if (how === 'merge') {
      const others = (await this.app.api(this.code, 'GET', 'entries?count=100000')).filter((e) => e.id !== entry.id && e.senses.length && !this.elsewhere(e.id));
      const target = pick(others, r);
      if (!target || !entry.senses.length) return undefined;
      await this.app.api(this.code, 'POST', `lab/merge?source=${entry.id}&target=${target.id}&combine=${r < 0.5}`);
      (this.joined ??= []).push(target.id);
      return {marks: tokens(JSON.stringify([entry, target])), ids: [entry.id, target.id], what: `merged into ${target.id}`};
    }
    if (how === 'delete' || at.id === entry.id) {
      await this.app.api(this.code, 'DELETE', 'entry/' + entry.id);
      return {ids: [entry.id], what: 'deleted the word', id: entry.id, object: entry};
    }
    const after = structuredClone(entry), object = [...entry.senses, ...entry.senses.flatMap((s) => s.exampleSentences)].find((o) => o.id === at.id);
    after.senses = after.senses.filter((s) => s.id !== at.id);
    for (const s of after.senses) s.exampleSentences = s.exampleSentences.filter((x) => x.id !== at.id);
    await this.app.api(this.code, 'PUT', 'entry/' + entry.id, {before: entry, after});
    return {ids: [entry.id], what: 'deleted ' + at.id, id: at.id, object};
  },
  /** Something in it is just being typed in another window */
  elsewhere(id) {
    return this.pages.some((p) => p !== this.p && p.robot.pending && this.model.children(id).some((c) => p.robot.pending.key.startsWith(c + '/')));
  },

  /** In Browse, with a word open that is known since the beginning, so that its texts can be compared one by one */
  async atKnownWord(r) {
    this.left();
    await this.p.bringToFront(); // behind another window it isn't drawn, and nobody types there
    if (this.openEntry() && this.model.places.has(this.openEntry() + '/@in') && (await this.fields()).some((f) => f.id)) return true;
    await this.leave([0.9]);
    this.taskLeft('submitted');
    await this.escapeAll();
    const known = (await this.app.api(this.code, 'GET', 'entries?count=100000')).filter((e) => this.model.places.has(e.id + '/@in') && !this.model.allowed(e.id + '/@in').has(''));
    if (!known.length) return false;
    await this.goto(`${this.app.base}/${this.code}/browse?entryId=${pick(known, r).id}&entryOpen=true`);
    for (let i = 0; i < 40 && !(await this.fields()).some((f) => f.id); i++) await wait(100);
    return !!this.openEntry();
  },

  async sameText([which, when, what, speed]) {
    if (await this.dialogTitle() && this.p.robot.item) return 'no field: a dialog is open';
    await this.recover();
    if (!(await this.atKnownWord(which))) return 'nowhere';
    const group = (what * 100) % 1 < 0.4 ? /sentence|translations|reference/ : (what * 100) % 1 < 0.7 ? /gloss|definition/ : /lexemeForm|citationForm|note|literalMeaning/;
    const all = (await this.fields()).filter((f) => f.id && this.model.places.has(f.id + '/@in') && /^(sentence|translations\d*|reference|gloss|definition|lexemeForm|citationForm|note|literalMeaning)$/.test(f.field) && !/audio/.test(f.ws ?? ''));
    const field = pick(all.filter((f) => group.test(f.field)), which) ?? pick(all, which);
    if (!field) return 'nowhere';
    const key = `${field.id}/${field.field}/${field.ws}`, only = (f) => `${f.id}/${f.field}/${f.ws}` === key;
    if (!this.model.places.has(field.id + '/@in') || this.elsewhere(field.id)) return `instead: ${await this.type([which, 0.6, 0, speed], only)}`;
    const at = await this.placeOf(key);
    if (!at || /^translations/.test(at.field) && !at.text && !at.entry.senses.flatMap((s) => s.exampleSentences).find((x) => x.id === at.id)?.translations?.length) return `instead: ${await this.type([which, 0.6, 0, speed], only)}`;
    const moment = pick(MOMENTS, when), how = what < 0.4 || !at.text && what >= 0.62 && what < 0.7 ? 'append' : what < 0.62 ? 'replace' : what < 0.7 ? 'clear' : what < 0.82 ? 'delete' : what < 0.89 ? 'delete part' : 'merge';
    this.contended.add(key);
    const said = this.said.length, before = new Set(tokens(at.text)), out = [];
    let other, taken;
    const others = async () => {
      if (/clear|append|replace/.test(how)) other = await this.writeThere(key, how);
      else taken = await this.takeAway(await this.placeOf(key) ?? at, how, which);
    };
    const type = async (more = 0.6) => out.push(await this.type([which, more, 0, speed], only));
    const leave = async () => { await this.leaveSomehow((when * MOMENTS.length) % 1); };
    if (moment === 'unseen') {
      const go = this.hold('holdIn');
      await others(); await type(); await leave(); await wait(150); go();
    } else if (moment === 'typing') {
      await type(); await others(); await wait(speed < 0.5 ? 0 : 500);
      if (speed < 0.7) await type();
      await leave();
    } else if (moment === 'leaving') {
      await type(); await Promise.all([others(), leave()]);
    } else if (moment === 'sending') {
      await type();
      const go = this.hold('holdOut');
      await leave(); await this.saveIsHeld(); await others(); await wait(speed < 0.5 ? 0 : 400); go();
    } else if (moment === 'left') {
      await type(); await leave(); await others();
    } else if (moment === 'frozen') {
      await type(); await this.freeze([0.12]);
      await Promise.all([others(), leave()]); await this.recover();
    } else {
      await type(); await leave(); await this.quiet(); await others();
    }
    const own = tokens(this.p.robot.pending?.key === key ? this.p.robot.pending.after : '').filter((t) => !before.has(t) && !this.notShown?.has(t));
    this.p.robot.pending = undefined;
    const later = OWN_IS_LATER.includes(moment), more = {moment, how, own, theirs: other?.written};
    // what they had read and left out isn't missing
    const required = other ? own.filter((t) => later || !(tokens(other.before).includes(t) && !tokens(other.written).includes(t)) && (moment === 'saved' || !this.raced(other, own))) : later ? own : [];
    const stored = await this.bothAreThere(`Browse, ${moment === 'typing' ? 'still typing' : moment === 'saved' ? 'saved' : 'left before it was shown'}`, key, {own: required, theirs: other?.mark ? [other.mark] : [], cleared: how === 'clear' && other && later ? said : undefined, saidBefore: said}, more);
    this.contended.delete(key);
    if (taken) {
      if (taken.id) this.model.remove(taken.id, taken.object);
      this.acceptWords(stored, taken.ids, taken.marks);
    } else {
      this.model.replaced(at.text, stored.get(key) ?? '');
      this.model.places.set(key, new Set([stored.get(key) ?? '']));
    }
    return `${moment}, ${how}: ${out.join('; ')}, they ${taken?.what ?? (other ? `wrote "${other.written}"` : 'did nothing')}, now "${stored.get(key) ?? ''}"`;
  },
  /** Which save was first isn't known, and theirs didn't show them the own text: it can have replaced it. */
  raced(other, own) { return !own.some((t) => tokens(other.before).includes(t)); },

  /** Two windows type in the same field, and leave it one after the other. */
  async sameWindows([which, how, speed, gap]) {
    if (await this.dialogTitle() && this.p.robot.item) return 'no field: a dialog is open';
    await this.recover();
    if (!(await this.atKnownWord(which))) return 'nowhere';
    const entry = this.openEntry();
    for (const p of this.pages) this.left(p);
    const all = (await this.fields()).filter((f) => f.id && this.model.places.has(f.id + '/@in') && /^(sentence|gloss|definition|lexemeForm|note)$/.test(f.field) && !/audio/.test(f.ws ?? ''));
    const field = pick(all, which), first = this.p;
    if (!field) return 'nowhere';
    if (this.pages.length < 2) await this.newPage(); else this.p = this.pages.find((p) => p !== first);
    const second = this.p;
    await this.sync(); await this.escapeAll();
    await this.goto(`${this.app.base}/${this.code}/browse?entryId=${entry}&entryOpen=true`);
    await second.waitForFunction((id) => [...document.querySelectorAll('details code')].some((c) => c.textContent.includes(id)), entry, {timeout: 8000}).catch(() => {});
    const key = `${field.id}/${field.field}/${field.ws}`, only = (f) => `${f.id}/${f.field}/${f.ws}` === key;
    const was = (await this.placeOf(key))?.text ?? '';
    this.contended.add(key);
    const typed = [];
    for (const p of [first, second]) {
      this.p = p;
      await p.bringToFront();
      await this.type([which, how < 0.5 ? 0.6 : 0.05, 0, speed], only);
      typed.push(p.robot.pending?.key === key ? p.robot.pending.after : '');
      p.robot.pending = undefined;
    }
    const leave = async (p) => { await p.evaluate(() => document.activeElement?.blur()); };
    const order = gap < 0.5 ? [first, second] : [second, first], pause = [0, 5, 20, 60, 400, 1500, 1500, 1500][Math.floor((gap * 2) % 1 * 8)];
    if (pause) { await leave(order[0]); if (pause > 1000) await this.quiet(); await wait(pause); await leave(order[1]); } else await Promise.all(order.map(leave));
    this.p = first;
    await first.bringToFront();
    const marks = typed.flatMap((t) => tokens(t).filter((x) => !was.includes(x) && !this.notShown?.has(x)));
    const stored = await this.bothAreThere(`two windows, ${pause > 1000 ? 'still typing' : 'left before it was shown'}`, key, {own: marks, theirs: []}, {pause, typed});
    this.contended.delete(key);
    this.model.replaced(was, stored.get(key) ?? '');
    this.model.places.set(key, new Set([stored.get(key) ?? '']));
    return `${key}: ${JSON.stringify(typed)}, ${pause} ms apart, now "${stored.get(key) ?? ''}"`;
  },

  /** The meaning or example that a task is about, if that is sure */
  async taskSubject() {
    const field = (await this.fields()).find((f) => f.dialog && /^(gloss|definition|citationForm|sentence|translations)$/.test(f.field) && !tidy(f.text));
    if (!field) return undefined;
    const shown = tidy(await this.dialog().innerText().catch(() => '')), head = tidy(await this.dialog().locator('.text-2xl').first().innerText({timeout: 500}).catch(() => ''));
    const fits = [];
    for (const e of await this.app.api(this.code, 'GET', 'entries?count=100000')) {
      const word = tidy(Object.values(e.citationForm ?? {})[0] || Object.values(e.lexemeForm ?? {})[0] || '');
      if (!word || !(head === word || head.startsWith(word + ' ') && !this.known?.some((w) => w !== word && w.startsWith(word) && head.startsWith(w)))) continue;
      const objects = field.field === 'citationForm' ? [e] : /gloss|definition/.test(field.field) ? e.senses : e.senses.flatMap((s) => s.exampleSentences);
      for (const o of objects) {
        const now = text(field.field === 'translations' ? o.translations?.[0]?.text?.[field.ws] : o[field.field]?.[field.ws]);
        const about = field.field === 'citationForm' ? word : text(field.field === 'translations' ? Object.values(o.sentence)[0] : Object.values(field.field === 'gloss' ? o.definition ?? {} : o.gloss ?? {})[0]);
        if (!now && about && shown.includes(tidy(about)) && (field.field !== 'translations' || o.translations?.length)) fits.push({key: `${o.id}/${field.field}/${field.ws}`, about: tidy(about), word});
      }
    }
    return fits.length === 1 ? {...fits[0], field} : undefined;
  },
  async sameTask([which, when, what, speed]) {
    await this.recover();
    await this.p.bringToFront();
    this.taskLeft('submitted');
    if (!/\/tasks/.test(this.p.url()) || !(await this.dialog().count())) {
      this.left();
      await this.leave([0.9]);
      await this.escapeAll();
      await this.goto(`${this.app.base}/${this.code}/tasks`);
      await wait(400);
      const fields = this.p.locator('[data-field-key="sense:definition"],[data-field-key="example-sentence:translations"],[data-field-key="entry:citationForm"]'), n = await fields.count();
      if (n) { await this.click(fields.nth(Math.floor(which * 10 * n) % n)); await wait(300); }
      const rows = this.p.locator('[data-task-id]:not([data-task-id^=missing])').filter({hasText: /Fre|French|Sen/});
      if (!/taskId=/.test(this.p.url()) && await rows.count()) await this.click(rows.last());
      await wait(700);
      if (!(await this.dialog().count())) await this.openWord([speed]);
      await wait(500);
      if (!(await this.dialog().count())) return 'no task';
    }
    this.taskLeft('submitted');
    await this.quiet();
    let subject = await this.taskSubject();
    for (let i = 0; i < 4 && !(subject && this.model.places.has(subject.key.split('/')[0] + '/@in')) && await this.click(this.dialog().getByRole('button', {name: 'Skip', exact: true})); i++) { await wait(400); subject = await this.taskSubject(); }
    if (!subject || !this.model.places.has(subject.key.split('/')[0] + '/@in')) return 'instead ' + await this.task([which, 0, 0, speed]);
    const {key} = subject, at = await this.placeOf(key), own = this.token();
    const moment = pick(MOMENTS.filter((m) => m !== 'saved' && m !== 'left'), when), how = what < 0.7 ? 'append' : what < 0.8 ? 'delete' : what < 0.9 ? 'delete part' : 'merge';
    const end = ['Next', 'Next', 'Escape', 'Skip'][Math.floor((when * 100) % 1 * 4)];
    let other, taken;
    const others = async () => { if (how === 'append') other = await this.writeThere(key, how); else taken = await this.takeAway(await this.placeOf(key) ?? at, how, which); };
    const type = async (t) => {
      const f = (await this.fields()).find((f) => f.dialog && f.field === subject.field.field && f.ws === subject.field.ws);
      if (!f || !(await this.click(this.p.locator(`[data-robot="${f.i}"]`)))) return false;
      await this.p.keyboard.press('Control+End');
      await this.p.keyboard.type(t, {delay: Math.floor(speed * 25)});
      return (await this.read(f.i))?.includes(t);
    };
    const finish = async () => { if (end === 'Escape') await this.p.keyboard.press('Escape'); else await this.click(this.dialog().getByRole('button', {name: end, exact: true})); };
    let shown = true;
    if (moment === 'unseen') { const go = this.hold('holdIn'); await others(); shown = await type(own); await finish(); await wait(150); go(); }
    else if (moment === 'typing') { shown = await type(own); await others(); await wait(speed < 0.5 ? 0 : 500); await finish(); }
    else if (moment === 'leaving') { shown = await type(own); await Promise.all([others(), finish()]); }
    else if (moment === 'sending') { shown = await type(own); const go = this.hold('holdOut'); await finish(); await this.saveIsHeld(); await others(); await wait(speed < 0.5 ? 0 : 400); go(); }
    else { shown = await type(own); await this.freeze([0.12]); await Promise.all([others(), finish()]); await this.recover(); }
    const later = OWN_IS_LATER.includes(moment);
    const stored = await this.bothAreThere('task', key, {own: shown && (later || other && end !== 'Skip' && !this.raced(other, [own])) ? [own] : [], theirs: other?.mark ? [other.mark] : []}, {moment, how, end, own});
    if (taken) { if (taken.id) this.model.remove(taken.id, taken.object); this.acceptWords(stored, taken.ids, taken.marks); } else this.model.places.set(key, new Set([stored.get(key) ?? '']));
    return `${moment}, ${how}, ${end}: ${key} "${own}"${shown ? '' : ' (not in the field)'}, they ${taken?.what ?? `wrote "${other?.written}"`}, now "${stored.get(key) ?? ''}"`;
  },

  /** Somebody else is at the word that was just added, while its translation is typed. */
  async sameAdd([which, when, what, speed]) {
    await this.recover();
    await this.p.bringToFront();
    if (await this.dialogTitle()) await this.escapeAll();
    if (!/\/add-words/.test(this.p.url())) {
      this.left();
      await this.leave([0.9]);
      if (!(await this.menu(/^\s*Add words/))) await this.goto(`${this.app.base}/${this.code}/add-words`);
      await wait(500);
    }
    const input = this.p.locator('#add-word');
    if (!(await input.count())) { await this.click(this.p.getByRole('button', {name: 'Type a word'}).or(this.p.getByTitle('Type a word'))); await wait(300); }
    if (!(await this.click(input))) return 'no box';
    if (await input.inputValue({timeout: 500})) return this.addWords([which, 0, 0, speed]);
    const word = this.token(), gloss = this.token(), {keyboard} = this.p, delay = Math.floor(speed * 25);
    await keyboard.type(word, {delay});
    await keyboard.press('Enter');
    let entry;
    for (let i = 0; i < 40 && !entry; i++) { await wait(100); entry = (await this.app.api(this.code, 'GET', 'entries?count=100000')).find((e) => Object.values(e.lexemeForm).includes(word)); }
    if (!entry) { this.problems.push({kind: 'an added word is not saved', place: '', expected: word, found: '', lost: [word]}); return word; }
    const moment = pick(MOMENTS.filter((m) => m !== 'saved' && m !== 'left'), when), how = what < 0.35 ? 'gloss' : what < 0.6 ? 'word' : what < 0.8 ? 'delete' : 'merge';
    const correct = how !== 'gloss' && (which * 10) % 1 < 0.5; // the word itself is typed on instead of its translation
    let mark, taken;
    const others = async () => {
      const e = await this.app.api(this.code, 'GET', 'entry/' + entry.id).catch(() => undefined);
      if (!e) return;
      if (how === 'delete' || how === 'merge' && e.senses.length) { taken = await this.takeAway({entry: e, id: e.id}, how, which); return; }
      const after = structuredClone(e);
      mark = this.token();
      if (how !== 'gloss') after.lexemeForm.seh = what < 0.5 ? mark : `${after.lexemeForm.seh} ${mark}`;
      else if (after.senses.length) after.senses[0].gloss.en = [after.senses[0].gloss.en, mark].filter(Boolean).join(' ');
      else after.senses.push({id: crypto.randomUUID(), entryId: e.id, gloss: {en: mark}, definition: {}, semanticDomains: [], exampleSentences: [], pictures: []});
      // it can just have become another word here
      await this.app.api(this.code, 'PUT', 'entry/' + e.id, {before: e, after}).catch((error) => { if (!/404|not found/i.test(error.message)) throw error; mark = undefined; });
    };
    const inGloss = () => this.p.evaluate(() => document.activeElement?.id === 'add-gloss').catch(() => false);
    for (let i = 0; i < 10 && !(await inGloss()); i++) await wait(100);
    if (!(await inGloss())) { this.problems.push({kind: 'Enter after the word does not lead to its meaning', place: '', expected: 'add-gloss', found: await this.p.evaluate(() => JSON.stringify([document.activeElement?.id, document.querySelector('#add-word')?.value, document.querySelector('#add-gloss')?.value, innerWidth, document.querySelector('main')?.innerText.slice(0, 300)])).catch(() => ''), lost: []}); return word; }
    const type = async () => {
      if (correct) { await this.click(input); await keyboard.press('End'); }
      await keyboard.type(gloss, {delay}); // without a space, or it becomes a phrase, which is another word
    };
    const finish = () => keyboard.press('Enter');
    if (moment === 'unseen') { const go = this.hold('holdIn'); await others(); await type(); await finish(); await wait(150); go(); }
    else if (moment === 'typing') { await type(); await others(); await wait(speed < 0.5 ? 0 : 500); await finish(); }
    else if (moment === 'leaving') { await type(); await Promise.all([others(), finish()]); }
    else if (moment === 'sending') { await type(); const go = this.hold('holdOut'); await finish(); await this.saveIsHeld(); await others(); await wait(speed < 0.5 ? 0 : 400); go(); }
    else { await type(); await this.freeze([0.12]); await Promise.all([others(), finish()]); await this.recover(); }
    const later = OWN_IS_LATER.includes(moment);
    let stored = await this.bothAreThere('Add words', entry.id, {own: later || !taken ? [gloss] : [], theirs: mark ? [mark] : []}, {moment, how, word, own: gloss, correct});
    if (correct) { // no translation
      if (await input.inputValue({timeout: 500}).catch(() => '')) { await this.click(this.p.locator('#add-gloss')); await keyboard.press('Enter'); await this.quiet(); stored = await this.stored(); } // Enter adds a deleted word again
      this.model.shared.add(word); // theirs and the own correction become two words
    }
    // it can have become a word of its own, or a meaning beside theirs
    const all = [...stored].filter(([, v]) => [word, gloss, mark].some((t) => t && tokens(v).includes(t))).map(([k]) => k.split('/')[0]);
    const words = all.map((id) => { let at = id; while (stored.get(at + '/@in') && stored.get(at + '/@in') !== 'word') at = stored.get(at + '/@in'); return at; });
    const fresh = {kind: 'word', values: new Map(), status: 'dropped', page: this.p};
    this.model.items.push(fresh);
    this.acceptWords(stored, [...new Set([...taken?.ids ?? [], entry.id, ...words])], taken?.marks);
    return `${moment}, ${how}: "${word}" ${correct ? 'corrected with ' : ''}"${gloss}", they ${taken?.what ?? `wrote "${mark}"`}, now ${JSON.stringify([...new Set(all)].map((id) => [...stored].filter(([k]) => k.startsWith(id + '/')).map(([k, v]) => k.split('/').slice(1).join('/') + '=' + v)))}`;
  },
};
