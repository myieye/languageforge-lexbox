import {delay} from '$lib/utils/time';
import {matchWords, MIN_LENGTH_FOR_ONE_LETTER, sharedGlosses, type ComparableWord, type WordMatchKind} from './word-match';

export interface DuplicateSet {
  /** The kind and the words. Another set when a word joins or leaves. */
  key: string;
  kind: WordMatchKind;
  ids: string[];
  /** One for each word, from what made it look like the others. A decision about the set is kept as these. */
  marks: string[];
}

/** A gloss that so many words have says nothing about two of them */
const MAX_WORDS_WITH_GLOSS = 50;
/** A decision is kept as one mark per word up to here, and as a single one above */
const MAX_SEPARATE_MARKS = 20;

const kinds: WordMatchKind[] = ['same-word', 'spelling', 'similar'];

/**
 * Every set of words that look like the same one, strongest first. A generator, so that a large dictionary doesn't
 * freeze the page: it yields often, and does little between two yields.
 */
export function* findDuplicateSets(words: readonly ComparableWord[]): Generator<void, DuplicateSet[]> {
  const byId = new Map(words.map(word => [word.id, word]));
  const found: Record<WordMatchKind, {ids: string[]; gloss?: string}[]> = {'same-word': [], 'spelling': [], 'similar': []};

  const exact = yield* group(words, word => word.forms.map(form => `${word.isAffix}:${form.wsId}:${form.exact}`));
  for (const ids of exact) found['same-word'].push({ids});

  const folded = yield* group(words, word => word.forms.map(form => `${word.isAffix}:${form.wsId}:${form.folded}`));
  for (const ids of folded) {
    if (hasPair(ids.map(id => byId.get(id)!), 'spelling')) found.spelling.push({ids});
    yield;
  }

  const glosses = yield* group(words, word => word.meanings.flatMap(meaning => meaning.glosses), true);
  for (const [gloss, ids] of glosses) {
    if (ids.length > MAX_WORDS_WITH_GLOSS) continue;
    for (const similar of similarWords(ids.map(id => byId.get(id)!))) found.similar.push({ids: similar, gloss});
    yield;
  }

  const result: (DuplicateSet & {sameMeaning: boolean; name: string})[] = [];
  for (const kind of kinds) {
    for (const {ids, gloss} of withoutSubsets(found[kind])) {
      const members = ids.map(id => byId.get(id)!);
      result.push({
        key: keyOf(kind, ids),
        kind,
        ids,
        marks: marksOf(kind, members, gloss),
        sameMeaning: hasSharedGloss(members),
        name: members[0].forms[0]?.exact ?? '',
      });
      yield;
    }
  }
  const {compare} = new Intl.Collator();
  return result
    .sort((a, b) => kinds.indexOf(a.kind) - kinds.indexOf(b.kind) || Number(b.sameMeaning) - Number(a.sameMeaning) || compare(a.name, b.name) || (a.key < b.key ? -1 : 1))
    .map(({key, kind, ids, marks}) => ({key, kind, ids, marks}));
}

function keyOf(kind: WordMatchKind, ids: string[]): string {
  return [kind, ...ids].join(' ');
}

/** The sets as they will be without these words. The rest of a set may still turn out not to be one. */
export function withoutWords(sets: DuplicateSet[], gone: ReadonlySet<string>): DuplicateSet[] {
  if (!gone.size) return sets;
  return sets.flatMap(set => {
    if (!set.ids.some(id => gone.has(id))) return [set];
    const ids = set.ids.filter(id => !gone.has(id));
    const marks = set.marks.length === set.ids.length ? set.marks.filter((_, i) => !gone.has(set.ids[i])) : set.marks;
    return ids.length > 1 ? [{...set, key: keyOf(set.kind, ids), ids, marks}] : [];
  });
}

/** Runs it without blocking the page for longer than a frame or so. Stops when `isCurrent` says that nobody waits for it any more. */
export async function inSlices<T>(work: Generator<void, T>, isCurrent: () => boolean = () => true): Promise<T | undefined> {
  while (isCurrent()) {
    const end = performance.now() + 12;
    do {
      const {done, value} = work.next();
      if (done) return value;
    } while (performance.now() < end);
    await delay(0);
  }
  return undefined;
}

function group(words: readonly ComparableWord[], keysOf: (word: ComparableWord) => string[]): Generator<void, string[][]>;
function group(words: readonly ComparableWord[], keysOf: (word: ComparableWord) => string[], withKeys: true): Generator<void, [string, string[]][]>;
/** The ids of the words that share a key, where at least two do */
function* group(words: readonly ComparableWord[], keysOf: (word: ComparableWord) => string[], withKeys = false): Generator<void, string[][] | [string, string[]][]> {
  const groups = new Map<string, string[]>();
  for (const [i, word] of words.entries()) {
    for (const key of new Set(keysOf(word))) {
      const ids = groups.get(key);
      if (ids) ids.push(word.id);
      else groups.set(key, [word.id]);
    }
    if (i % 100 === 0) yield;
  }
  const shared = [...groups].filter(([, ids]) => ids.length > 1);
  return withKeys ? shared : shared.map(([, ids]) => ids);
}

function hasPair(words: ComparableWord[], kind: WordMatchKind): boolean {
  return words.some((word, i) => words.slice(i + 1).some(other => matchWords(word, other) === kind));
}
function hasSharedGloss(words: ComparableWord[]): boolean {
  const few = words.slice(0, MAX_SEPARATE_MARKS);
  return few.some((word, i) => few.slice(i + 1).some(other => sharedGlosses(word, other).length));
}

/** Words of one gloss, joined where two have a similar form */
function similarWords(words: ComparableWord[]): string[][] {
  // Not every pair: similar forms have one of these keys in common
  const byKey = new Map<string, ComparableWord[]>();
  for (const word of words) {
    for (const key of new Set(word.forms.flatMap(form => similarityKeys(form.folded).map(key => `${form.wsId}:${key}`)))) {
      byKey.set(key, [...byKey.get(key) ?? [], word]);
    }
  }
  const setOf = new Map<string, string[]>();
  for (const candidates of byKey.values()) {
    candidates.forEach((word, i) => candidates.slice(i + 1).forEach(other => {
      const [own, others] = [setOf.get(word.id) ?? [word.id], setOf.get(other.id) ?? [other.id]];
      if (own === others || matchWords(word, other) !== 'similar') return;
      const joined = [...own, ...others];
      joined.forEach(id => setOf.set(id, joined));
    }));
  }
  return [...new Set(setOf.values())];
}

/** Two forms that are similar by `isSimilarForm` always share one of these */
export function similarityKeys(form: string): string[] {
  const letters = [...form];
  const keys: string[] = [];
  for (let front = 0; front <= 3; front++) {
    for (let back = 0; front + back <= 3; back++) keys.push(form.slice(front, form.length - back));
  }
  if (letters.length >= MIN_LENGTH_FOR_ONE_LETTER) letters.forEach((_, i) => keys.push([...letters.slice(0, i), ...letters.slice(i + 1)].join('')));
  return keys.filter(key => key.length > 1);
}

/** The same words can look alike in several writing systems, or have several glosses in common */
function withoutSubsets(sets: {ids: string[]; gloss?: string}[]): {ids: string[]; gloss?: string}[] {
  // Which gloss stays must not depend on the order of the words, or a decision about the set would no longer fit
  const sorted = sets.map(set => ({...set, ids: [...set.ids].sort()}))
    .sort((a, b) => b.ids.length - a.ids.length || ((a.gloss ?? '') < (b.gloss ?? '') ? -1 : 1));
  const keptById = new Map<string, Set<string>[]>();
  return sorted.filter(({ids}) => {
    if (keptById.get(ids[0])?.some(kept => ids.every(id => kept.has(id)))) return false;
    const kept = new Set(ids);
    ids.forEach(id => keptById.set(id, [...keptById.get(id) ?? [], kept]));
    return true;
  });
}

function marksOf(kind: WordMatchKind, words: ComparableWord[], gloss = ''): string[] {
  const marks = words.map(word => hash(JSON.stringify([kind, word.id, word.forms.map(({wsId, exact}) => [wsId, exact]), gloss])));
  return words.length > MAX_SEPARATE_MARKS ? [hash(marks.join())] : marks;
}

/** FNV-1a, 32 bits. Short, because thousands of these are kept, and a set is only hidden when all of its marks are in one decision. */
function hash(text: string): string {
  let value = 0x811c9dc5;
  for (let i = 0; i < text.length; i++) value = Math.imul(value ^ text.charCodeAt(i), 0x01000193);
  return (value >>> 0).toString(36);
}
