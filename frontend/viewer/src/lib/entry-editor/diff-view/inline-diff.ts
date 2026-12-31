import {makeDiff, cleanupSemantic, DIFF_DELETE, DIFF_EQUAL, DIFF_INSERT, type Diff} from '@sanity/diff-match-patch';

export type DiffSegmentType = 'equal' | 'added' | 'removed';

export interface DiffSegment {
  value: string;
  type: DiffSegmentType;
}

// Created on first use: constructing it at module load would throw where Intl.Segmenter is missing (Firefox < 125).
let graphemes: Intl.Segmenter | null | undefined;
function graphemeSegmenter(): Intl.Segmenter | null {
  if (graphemes === undefined) {
    graphemes = typeof Intl.Segmenter === 'function' ? new Intl.Segmenter(undefined, {granularity: 'grapheme'}) : null;
  }
  return graphemes;
}

/** Grapheme clusters, or code points where the browser can't segment graphemes. */
function units(s: string): string[] {
  const segmenter = graphemeSegmenter();
  return segmenter ? Array.from(segmenter.segment(s), ({segment}) => segment) : Array.from(s);
}

/**
 * Diffs two strings with diff-match-patch's semantic cleanup, which rolls character-level edits up into
 * readable word-sized chunks. Concatenating the non-added segments rebuilds `before`; the non-removed ones rebuild `after`.
 */
export function computeDiff(before: string, after: string): DiffSegment[] {
  const codec = graphemeCodec(before + after);
  const diffs = replaceWholeWords(cleanupSemantic(makeDiff(codec.encode(before), codec.encode(after))), codec.decode);
  return diffs.map(([op, value]) => ({
    value: codec.decode(value),
    type: op === DIFF_INSERT ? 'added' : op === DIFF_DELETE ? 'removed' : 'equal',
  }));
}

/** Longer ones tell which part of a word stayed. And in a script without spaces a whole sentence is one word here, so only little may go to the change. */
const MAX_LEFTOVER = 3;

/**
 * Of a word that was replaced by another one, a letter or two can be in both by chance, as the last one of "stone" and "house".
 * Such a leftover goes to the change beside it if it is shorter than what changed in its word. One char per grapheme here.
 */
function replaceWholeWords(diffs: Diff[], decode: (s: string) => string): Diff[] {
  // equal, removed, added, equal, removed, added, ..., equal
  const parts = [''];
  for (const [op, value] of diffs) {
    if (op === DIFF_EQUAL && parts.length % 3 === 1) parts[parts.length - 1] += value;
    else if (op === DIFF_EQUAL) parts.push(value);
    else {
      if (parts.length % 3 === 1) parts.push('', '');
      parts[parts.length - (op === DIFF_DELETE ? 2 : 1)] += value;
    }
  }
  if (parts.length % 3 === 0) parts.push('');

  const isLetter = (char: string) => !/^[\s\p{P}]/u.test(decode(char));
  const countLetters = (chars: string[]) => {
    const end = chars.findIndex(char => !isLetter(char));
    return end < 0 ? chars.length : end;
  };
  const start = (s: string) => countLetters(s.split(''));
  const end = (s: string) => countLetters(s.split('').reverse());
  const isLeftover = (length: number, removed: number, added: number) => length > 0 && length <= MAX_LEFTOVER && length < Math.max(removed, added);

  for (let i = 1; i < parts.length;) {
    const [before, removed, added, after] = parts.slice(i - 1, i + 3);
    if (removed && added) {
      const head = start(after);
      if (isLeftover(head, end(removed), end(added))) {
        const leftover = after.slice(0, head);
        parts.splice(i, 3, removed + leftover, added + leftover, after.slice(head));
        joinIfTouching(parts, i + 2);
        continue;
      }
      const tail = end(before);
      if (isLeftover(tail, start(removed), start(added))) {
        const leftover = before.slice(before.length - tail);
        parts.splice(i - 1, 3, before.slice(0, before.length - tail), leftover + removed, leftover + added);
        if (joinIfTouching(parts, i - 1)) i -= 3;
        continue;
      }
    }
    i += 3;
  }
  return parts.map((value, i): Diff => [i % 3 === 0 ? DIFF_EQUAL : i % 3 === 1 ? DIFF_DELETE : DIFF_INSERT, value]).filter(([, value]) => value);
}

/** Two changes with nothing left between them are one. */
function joinIfTouching(parts: string[], equal: number): boolean {
  if (parts[equal] || equal === 0 || equal === parts.length - 1) return false;
  const [removed, added, , moreRemoved, moreAdded] = parts.slice(equal - 2, equal + 3);
  parts.splice(equal - 2, 5, removed + moreRemoved, added + moreAdded);
  return true;
}

export function hasChanges(segments: DiffSegment[]): boolean {
  return segments.some((s) => s.type !== 'equal');
}

// diff-match-patch diffs UTF-16 units, so it would split a combining mark from its base letter. Swapping each
// multi-unit grapheme for one private-use char the text doesn't contain makes graphemes the unit of diffing.
// Without Intl.Segmenter the units are code points, so only surrogate pairs stay whole.
function graphemeCodec(text: string) {
  const used = new Set(text);
  const codeOf = new Map<string, string>();
  const graphemeOf = new Map<string, string>();
  let next = 0xe000;

  function code(grapheme: string): string {
    let c = codeOf.get(grapheme);
    if (!c) {
      while (used.has(String.fromCharCode(next))) next++;
      c = String.fromCharCode(next++);
      codeOf.set(grapheme, c);
      graphemeOf.set(c, grapheme);
    }
    return c;
  }

  return {
    encode: (s: string) => units(s).map((unit) => (unit.length > 1 ? code(unit) : unit)).join(''),
    decode: (s: string) => Array.from(s, (char) => graphemeOf.get(char) ?? char).join(''),
  };
}
