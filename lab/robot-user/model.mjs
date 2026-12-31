// What a person would expect to find: a text per place, and what was typed into dialogs and comments.
/** What is typed while a dialog closes. It may get lost, but must not get into anything else. */
export const STRAY = '§';
/** Line breaks, double spaces and those letters aside */
export const tidy = (text) => text.normalize().replaceAll(STRAY, ' ').replace(/[\s\u2028\u200b\ufeff]+/g, ' ').trim();
const plain = (v) => (typeof v === 'string' ? v : (v?.spans ?? []).map((s) => s.text).join(''));
export const TOKEN = /z\d+z/g;
/** Stands for any recording */
export const RECORDING = '(a recording)';
const fits = (expected, found) => expected === found || expected === RECORDING && /^sil-media:/.test(found ?? '');
export const tokens = (text) => text?.match(TOKEN) ?? [];

/** Entries as JSON to `object id/field/writing system` -> text. */
export function flatten(entries) {
  const out = new Map();
  const put = (key, text) => text && tidy(text) && out.set(key, tidy(text));
  const multi = (id, field, value) => Object.entries(value ?? {}).forEach(([ws, v]) => put(`${id}/${field}/${ws}`, plain(v)));
  const custom = (o) => Object.entries(o.customFields?.texts ?? {}).forEach(([field, texts]) => multi(o.id, 'custom-' + field, texts));
  for (const e of entries) {
    if (e.deletedAt) continue;
    put(e.id + '/@in', 'word');
    for (const f of ['lexemeForm', 'citationForm', 'literalMeaning', 'note']) multi(e.id, f, e[f]);
    custom(e);
    // as if it were a component, with a word between
    for (const c of e.variantOf ?? []) put(`${e.id}/component/variant of/${c.mainEntryId}${c.mainSenseId ? '.' + c.mainSenseId : ''}`, 'part');
    for (const c of e.components ?? []) put(`${e.id}/component/${c.componentEntryId}${c.componentSenseId ? '.' + c.componentSenseId : ''}`, 'part');
    for (const s of e.senses ?? []) {
      put(s.id + '/@in', e.id);
      put(s.id + '/parent/-', s.parentSenseId);
      for (const f of ['gloss', 'definition']) multi(s.id, f, s[f]);
      custom(s);
      put(`${s.id}/partOfSpeech/-`, s.partOfSpeech?.id ?? s.partOfSpeechId);
      for (const d of s.semanticDomains ?? []) put(`${s.id}/domain/${d.id}`, 'yes');
      for (const p of s.pictures ?? []) {
        put(p.id + '/@in', s.id);
        put(p.id + '/file', p.mediaUri);
        multi(p.id, 'caption', p.caption);
      }
      for (const x of s.exampleSentences ?? []) {
        put(x.id + '/@in', s.id);
        multi(x.id, 'sentence', x.sentence);
        put(`${x.id}/reference/en`, plain(x.reference));
        (x.translations ?? []).forEach((t, i) => multi(x.id, i ? 'translations' + i : 'translations', t.text));
        custom(x);
      }
    }
  }
  return out;
}

/** Where the letters are, as id/field */
export function strays(entries) {
  const found = [];
  const walk = (o, id) => { for (const [k, v] of Object.entries(o ?? {})) { if (k === 'headword' || /Headword$|^(components|complexForms|variants|variantOf)$/.test(k)) continue; if (Array.isArray(v)) v.forEach((x) => walk({[k]: x}, id)); else if (v && typeof v === 'object') { if (v.id && k !== 'partOfSpeech') walk(v, v.id); else if (JSON.stringify(v).includes(STRAY)) found.push(`${id}/${k}`); } } };
  for (const e of entries) walk(e, e.id);
  return [...new Set(found)];
}

export class Model {
  /** key -> the texts that may be there; one, unless it isn't known what the app should have done */
  places = new Map();
  /** {kind, parent, values: Map(field/ws -> text), status: open | submitted | kept | dropped | maybe} */
  items = [];
  removed = new Map();
  removedMarks = new Map();
  /** Marks that have to be somewhere, or in a message: of merged words, whose texts move and are joined */
  somewhere = new Set();
  /** Words whose restoring wasn't answered */
  maybeBack = new Map();
  /** Places of merged words, or of what a version was restored of */
  loose = new Set();
  /** Marks that somebody replaced with something else */
  typedOver = new Set();
  /** Every text that was ever expected in a place */
  past = new Map();

  /** Marks that two words may have */
  shared = new Set();

  /** What was moved: the meanings or examples of something, in their order */
  order = new Map();

  /** What is chosen, by id, as the app calls it in messages */
  labels = new Map();

  constructor(flat) {
    this.adopt(flat);
  }
  adopt(flat) {
    this.places = new Map([...flat].map(([k, v]) => [k, new Set([v])]));
  }
  allowed(key) {
    return this.places.get(key) ?? new Set(['']);
  }
  expect(key, ...texts) {
    this.past.set(key, new Set([...(this.past.get(key) ?? []), ...this.allowed(key)]));
    texts.map(tidy).forEach((text) => this.loose.has(key.split('/')[0]) && tokens(text).forEach((t) => this.somewhere.add(t)));
    this.places.set(key, new Set(texts.map(tidy)));
  }
  /** Somebody typed over it, so it needn't be anywhere any more */
  replaced(before, after) {
    for (const t of tokens(before)) if (!tokens(after).includes(t)) { this.somewhere.delete(t); this.typedOver.add(t); }
  }
  /** Either what was expected so far, or this */
  allow(key, ...texts) {
    this.places.set(key, new Set([...this.allowed(key), ...texts.map(tidy)]));
  }
  /** Nobody knows whether this recording was saved */
  allowRecording(key) {
    this.places.set(key, new Set([...this.allowed(key), RECORDING]));
  }
  isAllowed(key, found) {
    return [...this.allowed(key)].some((v) => fits(v, found));
  }
  /** Links with something, which go when it goes */
  linksTo(id) {
    return [...this.places.keys()].filter((k) => k.includes('/component/') && k.split('/component/')[1].includes(id));
  }
  children(id) {
    const ids = [id];
    for (const i of ids) for (const [k, v] of this.places) if (k.endsWith('/@in') && v.has(i)) ids.push(k.split('/')[0]);
    return ids;
  }
  /** @param object as JSON, to know which of the new objects are in it */
  remove(id, object, {sure = true} = {}) {
    const inIt = tokens(JSON.stringify(object ?? ''));
    inIt.forEach((t) => { this.somewhere.delete(t); this.typedOver.add(t); });
    this.removedMarks.set(id, inIt);
    for (const item of this.items) if (['submitted', 'open'].includes(item.status) && !/message|comment/.test(item.kind)
      && (item.parent === id || object && JSON.stringify(object).includes(item.parent ?? '-') || inIt.some((t) => [...item.values.values()].join().includes(t)))) item.status = 'maybe';
    const kept = [];
    for (const i of this.children(id)) for (const [k, v] of this.places) {
      if (!k.startsWith(i + '/')) continue;
      kept.push([k, v]);
      this.places.set(k, sure ? new Set(['']) : new Set([...v, '']));
    }
    for (const k of this.linksTo(id)) this.allow(k, '');
    // what is below a meaning stays, one level up
    const up = this.allowed(id + '/parent/-');
    for (const [k, v] of this.places) if (k.endsWith('/parent/-') && v.has(id)) this.allow(k, '', ...up);
    if (!this.removed.has(id)) this.removed.set(id, kept); // the menu of a deleted word offers it again
  }
  restore(id) {
    for (const [k, v] of this.removed.get(id) ?? []) if (k.includes('/component/')) this.allow(k, ...v); else this.places.set(k, new Set([...v, ...(this.places.get(k)?.size > 1 ? this.places.get(k) : [])]));
    this.removed.delete(id);
    this.removedMarks.get(id)?.forEach((t) => this.typedOver.delete(t));
  }
  /** The app died before it answered: all of it is back or nothing, and then the page still says that it was deleted. `judge` finds out which. */
  maybeRestored(id) {
    const texts = new Map();
    for (const i of this.children(id)) for (const [k, v] of this.places) if (k.startsWith(i + '/')) { const either = new Set([...v, '']); texts.set(k, [v, either]); this.places.set(k, either); }
    this.maybeBack.set(id, texts);
  }
  /** From now on it only matters that every text is still somewhere */
  loosen(ids) {
    for (const id of ids.flatMap((i) => this.children(i))) {
      this.order.delete(id + '/meanings');
      this.order.delete(id + '/examples');
      this.loose.add(id);
      for (const [k, v] of this.places) if (k.startsWith(id + '/') && v.size === 1) tokens([...v][0]).forEach((t) => this.somewhere.add(t));
    }
    for (const item of this.items) if (['submitted', 'open'].includes(item.status) && item.kind !== 'comment') {
      for (const v of item.values.values()) tokens(v).forEach((t) => this.somewhere.add(t));
      item.status = 'maybe'; // which of them are in the merged words isn't known here
    }
  }
  /** An older version came back: each text of the object is one it had before */
  olderVersion(id) {
    this.order.clear(); // it may have been elsewhere then
    for (const i of this.children(id)) for (const k of [...this.places.keys()].filter((k) => k.startsWith(i + '/'))) this.places.set(k, new Set([...this.allowed(k), ...(this.past.get(k) ?? []), '']));
  }

  /**
   * @param actual flattened entries; `comments`: texts; `said`: everything the app put in messages; `drafts`: what it still keeps; `screen`: the text in open dialogs
   * @returns what was lost, doubled or misplaced, and in `notes` what is only explained by a message or a draft
   */
  judge(actual, comments, said, drafts, screen = '') {
    for (const [id, texts] of this.maybeBack) for (const [k, [before, either]] of texts) if (this.places.get(k) === either) this.places.set(k, actual.has(id + '/@in') ? before : new Set(['']));
    const findings = [], notes = [];
    const report = (kind, place, expected, found) => {
      const lost = [...new Set(tokens([expected].flat().join(' ')))].filter((t) => !tokens(found).includes(t));
      const label = !lost.length && this.labels.get(place?.match(/domain\/(.*)/)?.[1] ?? [expected].flat()[0]);
      const covered = (text) => (lost.length > 0 || !!label) && [...lost, ...(label ? [label] : [])].every((t) => text.includes(t));
      const row = {kind, place, expected, found, lost};
      if (covered(said)) notes.push({...row, why: 'said'});
      else if (covered(drafts)) notes.push({...row, why: 'draft'});
      else findings.push({...row, lost: lost.filter((t) => !said.includes(t) && !drafts.includes(t))});
    };
    for (const item of this.items) {
      const all = [...item.values.values()].join(' ');
      // typed in something that somebody else deleted: gone, but the app has to say so
      if (item.kind === 'message' && ![...actual.values()].some((v) => tokens(all).every((t) => v.includes(t)))) report('gone without a message', '', all, '');
      if (item.kind !== 'task') continue;
      for (const [place, v] of item.values) { // a task doesn't say which object it is about
        const key = [...actual.keys()].find((k) => k.endsWith('/' + place) && actual.get(k) === v);
        if (key && this.places.has(key.split('/')[0] + '/@in')) this.expect(key, v);
        else if (!key && [...actual].some(([k, x]) => k.endsWith('/' + place) && tokens(v).every((t) => x.includes(t)))) continue; // somebody wrote more there since
        else if (!key && item.status !== 'maybe' && !screen.includes(tokens(v)[0] ?? '-')) report('text of a task', place, v, '');
      }
    }
    // text typed later in what was added since is compared with that object
    const known = new Set([...this.places.keys()].filter((k) => k.endsWith('/@in')).map((k) => k.split('/')[0]));
    const added = new Map(); // id -> places of an object that the model doesn't know yet
    for (const [k, v] of actual) {
      const [id] = k.split('/');
      if (known.has(id)) continue;
      if (!added.has(id)) added.set(id, new Map());
      added.get(id).set(k.slice(id.length + 1), v);
    }
    for (const key of new Set([...this.places.keys(), ...actual.keys()])) {
      if (!known.has(key.split('/')[0])) continue;
      const found = actual.get(key) ?? '';
      if (this.loose.has(key.split('/')[0])) continue;
      const allowed = this.allowed(key);
      if (key.includes('/component/') && [...this.loose].some((id) => key.includes(id))) continue;
      if (!this.isAllowed(key, found)) report('changed', key, [...allowed], found);
    }
    const everything = [...actual.values()].join(' ') + comments.join(' ');
    for (const t of this.somewhere) if (!everything.includes(t)) report('gone after a merge', '', t, '');
    const seen = new Set();
    for (const item of this.items) {
      const values = [...item.values].map(([k, v]) => [k, tidy(v)]).filter(([, v]) => v);
      const all = values.map(([, v]) => v).join(' ');
      if (!tokens(all).length) continue;
      if (item.kind === 'message' || item.status === 'open' && screen.includes(tokens(all)[0])) continue;
      if (item.kind === 'task') {
        const [[place, v]] = values;
        for (const [id, places] of added) if (places.get(place) === v) seen.add(id); // an example for its translation
        continue;
      }
      if (item.kind === 'caption') { // of a picture that is there; once saved it is in its place
        const at = this.places.get(item.target + '/@in');
        if (['kept', 'open'].includes(item.status) && at && !at.has('') && !tokens(all).every((t) => [...actual.values()].some((v) => v.includes(t)))) report('unfinished caption', item.target, all, '');
        continue;
      }
      if (item.kind === 'comment') {
        const n = comments.filter((c) => tokens(c).some((t) => tokens(all).includes(t)));
        if (n.length > 1) findings.push({kind: 'doubled comment', expected: all, found: n});
        else if (item.status === 'submitted' && n[0] !== all) report('comment', 'comment', all, n[0] ?? '');
        else if (item.status === 'kept' && !n.length) report('unsent comment', 'comment', all, '');
        else if (item.status === 'dropped' && n.length) findings.push({kind: 'cancelled comment is there', expected: '', found: n});
        continue;
      }
      const mine = [...added].filter(([id, places]) => places.get('@in') && (item.ids?.has(id) || [...places.values()].some((v) => tokens(v).some((t) => tokens(all).includes(t)))));
      for (const m of mine) for (const a of added) if (a[1].get('@in') === m[0] && !mine.includes(a)) mine.push(a); // its empty first meaning
      mine.forEach(([id]) => seen.add(id));
      const own = mine.filter(([, places]) => (item.kind === 'word') === (places.get('@in') === 'word') && (item.kind === 'picture') === places.has('file') && (item.kind === 'word' || !mine.some(([id]) => id === places.get('@in'))));
      if (item.status === 'cancelled') continue; // too late to stop what was sent, or not
      if (own.length > 1) findings.push({kind: 'doubled ' + item.kind, expected: Object.fromEntries(values), found: own.map(([id, v]) => [id, Object.fromEntries(v)])});
      if (['dropped', 'kept', 'open'].includes(item.status)) {
        if (mine.length) findings.push({kind: `${item.status} ${item.kind} is there`, expected: Object.fromEntries(values), found: mine.map(([, v]) => Object.fromEntries(v))});
        else if (item.status !== 'dropped') report('unfinished ' + item.kind, '', all, '');
        continue;
      }
      if (!mine.length) {
        if (item.status !== 'maybe') report('new ' + item.kind, '', all, '');
        continue;
      }
      // a word and its first meaning are typed in one dialog
      const later = (id, place) => this.places.get(`${id}/${place}`);
      for (const [id] of mine) for (const [k, texts] of this.places) if (k.startsWith(id + '/') && !this.isAllowed(k, actual.get(k) ?? '')) report('changed', k, [...texts], actual.get(k) ?? '');
      for (const [place, v] of values) if (!(tokens(v).length && tokens(v).every((t) => this.typedOver.has(t))) && !mine.some(([id]) => later(id, place)) && !mine.some(([, places]) => fits(v, places.get(place)))) {
        const at = mine.flatMap(([, places]) => [...places].filter(([p]) => p === place).map(([, x]) => x)).join(' ');
        report(`text of new ${item.kind}`, place, v, at);
      }
      for (const [id, places] of mine) for (const [place, v] of places) if (!place.startsWith('@') && !later(id, place) && !this.loose.size && !this.items.some((i) => [...i.values].some(([p, x]) => p === place && (fits(tidy(x), v)
        // the page was loaded again while the first part was being saved, and the rest is kept
        || tokens(v).length && tidy(x).startsWith(v) && tokens(x).every((t) => v.includes(t) || drafts.includes(t) || said.includes(t))))) && place !== 'file' && !(item.topic && place.startsWith('domain/')) && !(item.maybeRecording && /^sil-media:/.test(v)))
        findings.push({kind: 'unexpected text in new ' + item.kind, place: id + '/' + place, expected: '', found: v});
      if (item.parent && item.kind !== 'word' && !mine.some(([, places]) => places.get('@in') === item.parent) && !this.removed.has(item.parent) && !this.loose.has(item.parent))
        findings.push({kind: item.kind + ' in the wrong place', expected: item.parent, found: mine.map(([, v]) => v.get('@in'))});
    }
    for (const [id, places] of added) if (!seen.has(id) && !this.loose.size && !(places.size === 1 && seen.has(places.get('@in')))) findings.push({kind: 'unexpected object', place: id, expected: '', found: Object.fromEntries(places)});
    const now = [...actual.keys()].filter((k) => k.endsWith('/@in')).map((k) => k.split('/')[0]);
    for (const [of, ids] of this.order) {
      const parent = of.split('/')[0], level = (id) => actual.get(id + '/parent/-') ?? actual.get(id + '/@in');
      const there = ids.filter((id) => now.includes(id) && level(id) === parent), found = now.filter((id) => there.includes(id));
      // a refused edit is only said to be missing, not that it was a move
      if (there.join() !== found.join()) (/not saved/.test(said.replaceAll('Not saved yet', '')) ? notes : findings).push({kind: 'in another order', place: of, expected: there, found, why: 'said'});
    }
    // one text in two places
    const where = new Map();
    for (const [k, v] of actual) for (const t of new Set(tokens(v))) where.set(t, [...(where.get(t) ?? []), k]);
    for (const [t, keys] of where) if (keys.length > 1 && !this.shared.has(t) && !this.loose.size && !findings.some((f) => JSON.stringify(f).includes(t))) findings.push({kind: 'doubled', expected: t, found: keys});
    return {findings, notes};
  }
}
