// What a person would expect to find: a text per place, and what was typed into dialogs and comments.
/** Line breaks and double spaces aside */
export const tidy = (text) => text.normalize().replace(/[\s\u2028\u200b\ufeff]+/g, ' ').trim();
const plain = (v) => (typeof v === 'string' ? v : (v?.spans ?? []).map((s) => s.text).join(''));
export const TOKEN = /z\d+z/g;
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
    for (const s of e.senses ?? []) {
      put(s.id + '/@in', e.id);
      for (const f of ['gloss', 'definition']) multi(s.id, f, s[f]);
      custom(s);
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

export class Model {
  /** key -> the texts that may be there; one, unless it isn't known what the app should have done */
  places = new Map();
  /** {kind, parent, values: Map(field/ws -> text), status: open | submitted | kept | dropped | maybe} */
  items = [];
  removed = new Map();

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
    this.places.set(key, new Set(texts.map(tidy)));
  }
  /** Either what was expected so far, or this */
  allow(key, ...texts) {
    this.places.set(key, new Set([...this.allowed(key), ...texts.map(tidy)]));
  }
  children(id) {
    const ids = [id];
    for (const i of ids) for (const [k, v] of this.places) if (k.endsWith('/@in') && v.has(i)) ids.push(k.split('/')[0]);
    return ids;
  }
  remove(id, {sure = true} = {}) {
    const kept = [];
    for (const i of this.children(id)) for (const [k, v] of this.places) {
      if (!k.startsWith(i + '/')) continue;
      kept.push([k, v]);
      this.places.set(k, sure ? new Set(['']) : new Set([...v, '']));
    }
    this.removed.set(id, kept);
  }
  restore(id) {
    for (const [k, v] of this.removed.get(id) ?? []) this.places.set(k, new Set([...v, ...(this.places.get(k)?.size > 1 ? this.places.get(k) : [])]));
    this.removed.delete(id);
  }

  /**
   * @param actual flattened entries; `comments`: texts; `said`: everything the app put in messages; `drafts`: what it still keeps; `screen`: the text in open dialogs
   * @returns what was lost, doubled or misplaced, and in `notes` what is only explained by a message or a draft
   */
  judge(actual, comments, said, drafts, screen = '') {
    const findings = [], notes = [];
    const report = (kind, place, expected, found) => {
      const lost = [...new Set(tokens([expected].flat().join(' ')))].filter((t) => !tokens(found).includes(t));
      const covered = (text) => lost.length > 0 && lost.every((t) => text.includes(t));
      const row = {kind, place, expected, found, lost};
      if (covered(said)) notes.push({...row, why: 'said'});
      else if (covered(drafts)) notes.push({...row, why: 'draft'});
      else findings.push(row);
    };
    for (const item of this.items) {
      const all = [...item.values.values()].join(' ');
      // typed in something that somebody else deleted: gone, but the app has to say so
      if (item.kind === 'message' && ![...actual.values()].some((v) => tokens(all).every((t) => v.includes(t)))) report('gone without a message', '', all, '');
      if (item.kind !== 'task') continue;
      for (const [place, v] of item.values) { // a task doesn't say which object it is about
        const key = [...actual.keys()].find((k) => k.endsWith('/' + place) && actual.get(k) === v);
        if (key && this.places.has(key.split('/')[0] + '/@in')) this.expect(key, v);
        else if (!key && item.status !== 'maybe') report('text of a task', place, v, '');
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
      const allowed = this.allowed(key);
      if (!allowed.has(found)) report('changed', key, [...allowed], found);
    }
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
      const own = mine.filter(([, places]) => (item.kind === 'word') === (places.get('@in') === 'word') && (item.kind === 'word' || item.kind !== 'example' || places.get('@in') === item.parent));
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
      for (const [id] of mine) for (const [k, texts] of this.places) if (k.startsWith(id + '/') && !texts.has(actual.get(k) ?? '')) report('changed', k, [...texts], actual.get(k) ?? '');
      for (const [place, v] of values) if (!mine.some(([id]) => later(id, place)) && !mine.some(([, places]) => places.get(place) === v)) {
        const at = mine.flatMap(([, places]) => [...places].filter(([p]) => p === place).map(([, x]) => x)).join(' ');
        report(`text of new ${item.kind}`, place, v, at);
      }
      for (const [id, places] of mine) for (const [place, v] of places) if (!place.startsWith('@') && !later(id, place) && !values.some(([p, x]) => p === place && x === v))
        findings.push({kind: 'unexpected text in new ' + item.kind, place: id + '/' + place, expected: '', found: v});
      if (item.parent && item.kind !== 'word' && !mine.some(([, places]) => places.get('@in') === item.parent) && !this.removed.has(item.parent))
        findings.push({kind: item.kind + ' in the wrong place', expected: item.parent, found: mine.map(([, v]) => v.get('@in'))});
    }
    for (const [id, places] of added) if (!seen.has(id) && !(places.size === 1 && seen.has(places.get('@in')))) findings.push({kind: 'unexpected object', place: id, expected: '', found: Object.fromEntries(places)});
    // one text in two places
    const where = new Map();
    for (const [k, v] of actual) for (const t of new Set(tokens(v))) where.set(t, [...(where.get(t) ?? []), k]);
    for (const [t, keys] of where) if (keys.length > 1 && !findings.some((f) => JSON.stringify(f).includes(t))) findings.push({kind: 'doubled', expected: t, found: keys});
    return {findings, notes};
  }
}
