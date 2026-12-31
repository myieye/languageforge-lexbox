// Choosing instead of typing: parts of speech, semantic domains, links between words, and a meaning for a word that exists.
import {wait} from './app.mjs';
import {tidy, tokens} from './model.mjs';

const pick = (list, r) => list[Math.floor(r * list.length)];
const uuid = /[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}/;

export const lists = {
  /** Things on the screen that aren't text fields, with the id of the object they belong to. Those of a dialog, if one is open. */
  async spots(selector) {
    return this.p.evaluate((selector) => {
      const dialogs = [...document.querySelectorAll('[role=dialog],[role=alertdialog]')].filter((d) => d.checkVisibility() && d.dataset.state !== 'closed');
      const json = [...document.querySelectorAll('details code')].map((c) => { try { return JSON.parse(c.textContent); } catch { return undefined; } }).find((e) => e?.senses);
      const anchors = [...document.querySelectorAll('[id^=sense],[id^=example]')].filter((e) => /^(sense\d+|example\d+-\d+)$/.test(e.id));
      document.querySelectorAll('[data-robot-spot]').forEach((e) => e.removeAttribute('data-robot-spot'));
      return [...(dialogs.at(-1) ?? document).querySelectorAll(selector)].filter((e) => e.checkVisibility() && !e.disabled && !e.closest('[inert]')).map((e, i) => { // inert: another word is just opening
        e.setAttribute('data-robot-spot', i);
        const field = e.closest('[data-field-id]')?.dataset.fieldId;
        const above = anchors.filter((a) => a.compareDocumentPosition(e) & Node.DOCUMENT_POSITION_FOLLOWING).at(-1)?.id.match(/\d+/g)?.map((n) => n - 1);
        const ofWord = !above || /^(lexemeForm|citationForm|components|variants|variantOf)$/.test(field);
        const object = !json ? undefined : ofWord ? json : above.length === 1 ? json.senses[above[0]] : json.senses[above[0]]?.exampleSentences[above[1]];
        return {i, dialog: !!dialogs.length, field, id: dialogs.length ? undefined : object?.id, ofWord, text: e.innerText.trim() || e.title};
      });
    }, selector);
  },
  spot(s) { return this.p.locator(`[data-robot-spot="${s.i}"]`); },
  /** What was chosen in a place: stored at once, unless it is in a dialog. `before` is what the screen showed. */
  chosen(key, before, after) {
    if (!this.model.allowed(key).has(before) && !this.contended.has(key)) {
      this.note('  STALE choice:', key, 'shows', before, 'expected', [...this.model.allowed(key)]);
      this.contended.add(key);
    }
    this.p.robot.edits.push({key, before});
    if (this.contended.has(key)) this.model.allow(key, after);
    else this.model.expect(key, after);
  },
  /** A place to choose something, in a word or in the open dialog */
  async chooser(selector, which) {
    const inDialog = !!(await this.dialogTitle()), {item} = this.p.robot;
    if (inDialog && !(item && tokens([...item.values.values()].join()).length)) return undefined;
    const s = pick((await this.spots(selector)).filter((s) => s.dialog || s.id), which);
    if (!s || !(await this.click(this.spot(s)))) return undefined;
    if (s.id && !this.model.places.has(s.id + '/@in')) await this.learnIds();
    await wait(250);
    return s;
  },
  async choice(option) {
    return option.evaluate((e) => ({value: e.dataset.value, label: e.innerText.split('\n')[0].trim(), on: e.getAttribute('aria-checked') === 'true'}), undefined, {timeout: 500}).catch(() => undefined);
  },

  async partOfSpeech([which, , option]) {
    const s = await this.chooser('[data-field-id="partOfSpeechId"] [role=combobox]', which);
    if (!s) return 'nowhere';
    const options = this.p.locator('[role=option]:visible'), n = await options.count();
    if (!n) return 'no list';
    const all = []; for (let i = 0; i < n; i++) all.push(await this.choice(options.nth(i)));
    const before = all.find((o) => o?.on)?.value?.match(uuid)?.[0] ?? '';
    const possible = all.map((o, i) => ({...o, i})).filter((o) => o.value && o.value !== 'action' && !o.on && (uuid.test(o.value) || option < 0.15));
    const o = pick(possible, option);
    if (!o || !(await this.click(options.nth(o.i)))) { await this.p.keyboard.press('Escape'); return 'no option'; }
    const after = o.value.match(uuid)?.[0] ?? '';
    this.model.labels.set(after, o.label);
    if (s.dialog) this.p.robot.item.values.set('partOfSpeech/-', after);
    else this.chosen(`${s.id}/partOfSpeech/-`, before, after);
    await wait(100);
    return `${s.id ?? 'dialog'} ${o.label} ${after}`;
  },

  async domains([which, how, option, out]) {
    const s = await this.chooser('[data-field-id="semanticDomains"] [role=combobox]', which);
    if (!s) return 'nowhere';
    const filter = this.p.locator('[data-command-input]:visible,[role=combobox]:is(input):visible').last();
    if (await filter.count() && how < 0.8) { await this.p.keyboard.type(pick(['1', '2.3', '5.2', '8', '4.1'], how / 0.8), {delay: 10}); await wait(200); }
    const options = this.p.locator('[role=option]:visible,[role=treeitem]:visible'), picked = [];
    for (let k = 0; k < (option < 0.4 ? 2 : 1); k++) {
      const n = Math.min(await options.count(), 7), o = n && options.nth(Math.floor(((option * 10 + k * 0.4) % 1) * n));
      const c = o && await this.choice(o), id = c?.value?.match(uuid)?.[0];
      if (!id || !(await this.click(o))) continue;
      this.model.labels.set(id, c.label);
      picked.push({id, label: c.label, before: c.on ? 'yes' : '', after: c.on ? '' : 'yes'});
      await wait(80);
    }
    // Each of these ends it, and all of them keep what was chosen
    if (out < 0.4) await this.p.keyboard.press('Escape');
    else if (out < 0.6) await this.p.keyboard.press('Tab');
    else if (out < 0.8) { if (!(await this.click(this.p.getByRole('button', {name: 'Done', exact: true})))) await this.p.mouse.click(3, 3); }
    else if (!s.dialog) await this.back();
    else await this.p.keyboard.press('Escape');
    for (const {id, before, after} of picked) {
      if (s.dialog) after ? this.p.robot.item?.values.set(`domain/${id}`, after) : this.p.robot.item?.values.delete(`domain/${id}`);
      else this.chosen(`${s.id}/domain/${id}`, before, after);
    }
    return picked.length ? `${s.id ?? 'dialog'} ${picked.map((p) => (p.after ? '+' : '-') + p.label).join(' ')}` : 'no option';
  },

  // ---- links between words
  async links() {
    const {json} = await this.shownIds() ?? {};
    const all = new Set((json?.components ?? []).map((c) => `${json.id}/component/${c.componentEntryId}${c.componentSenseId ? '.' + c.componentSenseId : ''}`));
    for (const c of json?.variantOf ?? []) all.add(`${json.id}/component/variant of/${c.mainEntryId}${c.mainSenseId ? '.' + c.mainSenseId : ''}`);
    for (const c of json?.variants ?? []) all.add(`${c.variantEntryId}/component/variant of/${json.id}${c.mainSenseId ? '.' + c.mainSenseId : ''}`);
    for (const c of json?.complexForms ?? []) all.add(`${c.complexFormEntryId}/component/${json.id}${c.componentSenseId ? '.' + c.componentSenseId : ''}`);
    return all;
  },
  async variant(r) { return this.link(r, '[data-field-id="variants"] button,[data-field-id="variantOf"] button'); },
  async link([which, word, sense, how], where = '[data-field-id="components"] button,[data-field-id="complexForms"] button') {
    if (await this.dialogTitle()) return 'nowhere';
    const all = (await this.spots(where)).filter((s) => s.id && /^Link a/.test(s.text));
    const s = pick(all, which);
    if (!s) return 'nowhere';
    const before = await this.links(), here = this.openEntry();
    const others = [...this.model.places].filter(([k, v]) => k.endsWith('/lexemeForm/seh') && v.size === 1 && [...v][0] && !k.startsWith(here)).map(([, v]) => [...v][0]);
    const text = pick(others, word);
    if (!text || !(await this.click(this.spot(s)))) return 'nowhere';
    await wait(300);
    if (!/^Link a/.test(await this.dialogTitle() ?? '')) return 'no dialog';
    await this.p.keyboard.type(text, {delay: 5});
    const row = this.dialog().locator('[role=row],button').filter({has: this.p.locator('h2')}).filter({hasText: text}).first();
    await row.waitFor({timeout: this.healthy ? 3000 : 9000}).catch(() => {});
    if (!(await this.click(row))) { await this.p.keyboard.press('Escape'); await wait(200); return 'no word ' + text; }
    await wait(300);
    let meaning;
    const toMeaning = /components|variantOf/.test(s.field);
    if (toMeaning && sense < 0.5) { // a meaning instead of the word
      const senses = this.dialog().locator('[data-collapsible-content] :is([role=row],button)').filter({hasText: /\w/}), n = await senses.count();
      if (n > 1) {
        const row = senses.nth(1 + Math.floor(sense * 2 * (n - 1))), shown = await row.innerText({timeout: 500}).catch(() => '');
        if (await this.click(row)) meaning = shown;
      }
    }
    const button = this.dialog().getByRole('button', {name: /^Select (word|entry|meaning|sense)$/});
    if (how > 0.9 || !(await this.click(button))) { await this.click(this.dialog().getByRole('button', {name: 'Cancel'})); await wait(200); return 'cancelled'; }
    for (let i = 0; i < (this.healthy ? 30 : 100) && /^Link a/.test(await this.dialogTitle() ?? ''); i++) await wait(100);
    let added = [];
    const look = async () => { added = [...await this.links()].filter((k) => !before.has(k)); };
    if (/^Link a/.test(await this.dialogTitle() ?? '')) {
      const said = await this.dialog().locator('[role=alert]').innerText({timeout: 300}).catch(() => 'nothing');
      await this.click(this.dialog().getByRole('button', {name: 'Cancel'}));
      await wait(300);
      await look();
      added.forEach((k) => this.model.allow(k, 'part'));
      return `no link with ${text}, the app says: ${said}`;
    }
    if (this.openEntry() !== here) return 'another word is open now';
    for (let i = 0; i < 10 && !added.length; i++) { await look(); if (!added.length) await wait(100); }
    if (!added.length) {
      this.problems.push({kind: 'the new link is not on the screen', place: here, expected: text, found: ''});
      return 'no link appeared';
    }
    for (const key of added) {
      const other = key.split(/[/.]/).find((id) => uuid.test(id) && id !== here && this.model.places.has(id + '/lexemeForm/seh'));
      if (other && ![...this.model.allowed(other + '/lexemeForm/seh')].some((v) => v.includes(text)))
        this.problems.push({kind: 'linked with another word', place: key, expected: text, found: [...this.model.allowed(other + '/lexemeForm/seh')].join()});
      const part = key.split('.')[1];
      if (toMeaning ? !!part !== !!meaning || part && !tidy(meaning).includes([...this.model.allowed(part + '/gloss/en')][0]) : part !== (s.ofWord ? undefined : s.id))
        this.problems.push({kind: 'linked with another meaning', place: key, expected: meaning ?? (s.ofWord ? 'the whole word' : s.id), found: part ?? 'the whole word'});
      this.chosen(key, '', 'part');
    }
    return `${s.field} ${text}${meaning ? ', meaning ' + tidy(meaning) : ''}: ${added}`;
  },
  async unlink([which]) {
    const s = pick((await this.spots('[data-field-id="components"] [aria-haspopup=menu],[data-field-id="complexForms"] [aria-haspopup=menu],[data-field-id="variants"] [aria-haspopup=menu],[data-field-id="variantOf"] [aria-haspopup=menu]')).filter((s) => s.id), which);
    if (!s) return 'nowhere';
    const before = await this.links(), here = this.openEntry();
    if (!(await this.click(this.spot(s)))) return 'nowhere';
    await wait(250);
    if (!(await this.click(this.p.getByRole('menuitem', {name: 'Remove', exact: true})))) { await this.p.keyboard.press('Escape'); return 'no menu'; }
    await wait(150);
    if (this.openEntry() !== here) return 'another word is open now';
    const after = await this.links(), gone = [...before].filter((k) => !after.has(k));
    if (!gone.length) this.problems.push({kind: 'a removed link is still on the screen', place: here, expected: '', found: s.text});
    for (const key of gone) this.chosen(key, 'part', '');
    return `${s.text}: ${gone}`;
  },

  // ---- "Add as new meaning" for a word that exists, in the new word dialog
  async addToExisting([which, more, , speed], meanwhile) {
    await this.escapeAll();
    if (!(await this.click(this.p.getByRole('button', {name: /^New word$/})))) return 'no button';
    await wait(300);
    await this.sync();
    const words = [...this.model.places].filter(([k, v]) => k.endsWith('/lexemeForm/seh') && v.size === 1 && [...v][0]).map(([k, v]) => [k.split('/')[0], [...v][0]]);
    const [target, text] = pick(words, which) ?? [];
    const {item} = this.p.robot;
    if (!text || item?.kind !== 'word' || item.values.size) return 'instead continued a draft';
    if (words.filter(([, t]) => t === text).length > 1) return 'nowhere';
    const lexeme = (await this.fields()).find((f) => f.dialog && f.field === 'lexemeForm' && f.ws === 'seh');
    if (!lexeme || !(await this.click(this.p.locator(`[data-robot="${lexeme.i}"]`)))) return 'no field';
    await this.p.keyboard.type(text, {delay: 5});
    item.values.set('lexemeForm/seh', text);
    let done = await this.type([0, 1, 0, speed], 'gloss');
    const strip = this.dialog().getByRole('button', {name: /already exist/}).first();
    await strip.waitFor({timeout: this.healthy ? 3000 : 6000}).catch(() => {});
    if (!(await this.click(strip))) return done + ', no such word found';
    await wait(300);
    const button = this.dialog().getByRole('button', {name: /^Add as new (meaning|sense) of/}).first();
    if (!(await button.count())) { await this.click(this.dialog().locator('li button').filter({hasText: text}).first()); await wait(300); }
    item.trying = true;
    item.becomes = {kind: 'meaning', parent: target};
    if (more < 0.5 && this.healthy) done += ', ' + await this.freeze([0.2]);
    if (!(await this.click(button))) { item.trying = false; item.becomes = undefined; return done + ', no button'; }
    await meanwhile?.();
    if (more < 0.5) done += ', then ' + await this.type([0, 1, 0, 0], 'gloss'); // goes on typing
    if (this.healthy) for (let i = 0; i < 30 && await this.dialogTitle(); i++) await wait(50);
    return `for ${target}: ${done}`;
  },
  /** The answer to "Add as new meaning" is lost, somebody else changes that meaning, and then it is tried again. */
  async lostAnswer([which, , whose, more]) {
    await this.recover();
    await this.escapeAll();
    if (!(await this.click(this.p.getByRole('button', {name: /^New word$/})))) return 'no button';
    await wait(300);
    await this.sync();
    const {item} = this.p.robot, words = [...this.model.places].filter(([k, v]) => k.endsWith('/lexemeForm/seh') && v.size === 1 && [...v][0]).map(([k, v]) => [k.split('/')[0], [...v][0]]);
    const [target, text] = pick(words, which) ?? [];
    if (!text || item?.kind !== 'word' || item.values.size || words.filter(([, t]) => t === text).length > 1) return 'instead continued a draft';
    const lexeme = (await this.fields()).find((f) => f.dialog && f.field === 'lexemeForm' && f.ws === 'seh');
    if (!lexeme || !(await this.click(this.p.locator(`[data-robot="${lexeme.i}"]`)))) return 'no field';
    await this.p.keyboard.type(text);
    item.values.set('lexemeForm/seh', text);
    await this.type([0, 1, 0, 0], 'gloss');
    const typed = item.values.get('gloss/en');
    if (!typed) return 'no gloss in English';
    const press = async () => {
      const strip = this.dialog().getByRole('button', {name: /already exist/}).first(), button = this.dialog().getByRole('button', {name: /^Add as new (meaning|sense) of/}).first();
      await strip.waitFor({timeout: 6000}).catch(() => {});
      await wait(300);
      if (!(await button.count())) { await this.click(strip); await wait(400); }
      if (!(await button.count())) { await this.click(this.dialog().locator('li button').filter({hasText: text}).first()); await wait(400); }
      return this.click(button);
    };
    const find = async () => (await this.app.api(this.code, 'GET', 'entry/' + target)).senses.find((s) => s.gloss.en === typed);
    this.p.robot.deafAfter = 'CreateSense'; // from then on nothing from the backend arrives any more
    if (!(await press())) { this.p.robot.deaf = this.p.robot.deafAfter = undefined; return 'no such word found'; }
    let sense;
    for (let i = 0; i < 100 && !sense; i++) { sense = await find(); if (!sense) await wait(100); }
    if (!sense) { this.p.robot.deaf = this.p.robot.deafAfter = undefined; return 'the meaning did not arrive'; }
    await this.crowd?.pause();
    if (this.app.kind === 'FwData') await this.fileIsWritten();
    await this.app.kill();
    await wait(300);
    this.p.robot.deaf = this.p.robot.deafAfter = undefined;
    await this.app.start();
    this.crowd?.go();
    // somebody else
    const e = await this.app.api(this.code, 'GET', 'entry/' + target), after = structuredClone(e), s = after.senses.find((x) => x.id === sense.id), theirs = this.token();
    const field = whose < 0.5 ? 'gloss' : 'definition';
    s[field].en = field === 'gloss' ? theirs : {spans: [{text: theirs, ws: 'en'}]};
    await this.app.api(this.code, 'PUT', 'entry/' + target, {before: e, after});
    // from now on it is a meaning like any other
    this.model.items = this.model.items.filter((i) => i !== item);
    this.model.expect(sense.id + '/@in', target);
    this.model.expect(sense.id + '/gloss/en', field === 'gloss' ? theirs : typed);
    if (field === 'definition') this.model.expect(sense.id + '/definition/en', theirs);
    // the second try, also when the page has reloaded
    await wait(1500);
    await this.p.waitForFunction(() => !/Opening project/.test(document.body.innerText), undefined, {timeout: 20000}).catch(() => {});
    if (!(await this.dialogTitle())) { await this.click(this.p.getByRole('button', {name: /^New word$/})); await wait(700); }
    const gloss = (await this.fields()).find((f) => f.dialog && f.field === 'gloss' && f.ws === 'en');
    if (!gloss || tidy(gloss.text) !== typed) return `${sense.id}, not offered again: ${gloss?.text}`;
    let own = typed, written;
    if (more < 0.7) { // typed on, or in another field, before the second try
      const other = field === 'gloss' ? (await this.fields()).find((f) => f.dialog && f.field === 'gloss' && f.ws === 'fr') : gloss, t = this.token();
      if (other && await this.click(this.p.locator(`[data-robot="${other.i}"]`))) {
        await this.p.keyboard.press('End');
        await this.p.keyboard.type((other === gloss ? ' ' : '') + t);
        own = other === gloss ? typed + ' ' + t : t;
        this.model.allow(`${sense.id}/gloss/${other.ws}`, own); // sent only with the second try
        written = [`${sense.id}/gloss/${other.ws}`, own];
      }
    }
    if (!(await press())) return `${sense.id}, no second try`;
    for (let i = 0; i < 60 && await this.dialogTitle(); i++) await wait(100);
    if (await this.dialogTitle()) return `${sense.id}, the second try did not end`;
    this.p.robot.item = undefined;
    if (written) this.model.expect(...written);
    return `${sense.id} in ${text}: they wrote ${field} "${theirs}", the second try had "${own}"`;
  },
  async escapeAll() {
    for (let i = 0; i < 4 && await this.dialogTitle(); i++) { await this.p.keyboard.press('Escape'); await wait(300); await this.sync(); }
  },
};
