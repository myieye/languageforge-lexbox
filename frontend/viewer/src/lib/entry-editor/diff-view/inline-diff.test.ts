import {afterEach, describe, it, expect, vi} from 'vitest';
import {computeDiff, hasChanges, type DiffSegment} from './inline-diff';

function rebuiltBefore(segments: DiffSegment[]): string {
  return segments.filter((s) => s.type !== 'added').map((s) => s.value).join('');
}

function rebuiltAfter(segments: DiffSegment[]): string {
  return segments.filter((s) => s.type !== 'removed').map((s) => s.value).join('');
}

describe('computeDiff', () => {
  it('marks identical text as a single equal segment', () => {
    const segments = computeDiff('hello world', 'hello world');
    expect(segments).toEqual([{value: 'hello world', type: 'equal'}]);
    expect(hasChanges(segments)).toBe(false);
  });

  it('reconstructs before and after around a replaced word', () => {
    const segments = computeDiff('the cat sat', 'the dog sat');
    expect(hasChanges(segments)).toBe(true);
    expect(rebuiltBefore(segments)).toBe('the cat sat');
    expect(rebuiltAfter(segments)).toBe('the dog sat');
  });

  it('treats text added from empty as a single added segment', () => {
    expect(computeDiff('', 'new value')).toEqual([{value: 'new value', type: 'added'}]);
  });

  it('treats text cleared to empty as a single removed segment', () => {
    expect(computeDiff('old value', '')).toEqual([{value: 'old value', type: 'removed'}]);
  });

  it.each([
    ['word', 'wórd'],
    ['áb', 'àb'],
    ['ó', 'é'],
    ['\u{1F642} hi', '\u{1F643} hi'],
    [' plain', ' pláin'],
  ])('never splits a grapheme across segments: %j → %j', (before, after) => {
    const segments = computeDiff(before, after);
    for (const {value} of segments) {
      expect(value).not.toMatch(/^\p{M}/u);
      expect(value).not.toMatch(/^[\uDC00-\uDFFF]|[\uD800-\uDBFF]$/);
    }
    expect(rebuiltBefore(segments)).toBe(before);
    expect(rebuiltAfter(segments)).toBe(after);
  });
});

describe('computeDiff by words', () => {
  /** [removed|added] */
  function shown(before: string, after: string): string {
    return computeDiff(before, after).map(({type, value}) => type === 'equal' ? value : type === 'removed' ? `[-${value}]` : `[+${value}]`).join('');
  }

  it.each([
    ['definition first', 'definition wrong one', 'definition [-first][+wrong one]'],
    ['the stone', 'the house', 'the [-stone][+house]'],
    ['a first thought', 'a wrong one', 'a [-first thought][+wrong one]'],
    ['his book', 'her book', '[-his][+her] book'],
    ['old houses here', 'old trees here', 'old [-houses][+trees] here'],
    // what stayed tells more than the whole word
    ['word', 'wórd', 'w[-o][+ó]rd'],
    ['nation', 'station', '[-n][+st]ation'],
    ['I walked home', 'I walks home', 'I walk[-ed][+s] home'],
    ['go home', 'going home', 'go[+ing] home'],
    ['cats', 'cat', 'cat[-s]'],
    ['the house', 'the old house', 'the [+old ]house'],
    // without spaces between the words
    ['บ้านหลังใหญ่มาก', 'บ้านหลังเล็กมาก', 'บ้านหลัง[-ใหญ่][+เล็ก]มาก'],
    ['我喜欢吃苹果', '我喜欢吃香蕉', '我喜欢吃[-苹果][+香蕉]'],
    ['အိမ်ကြီး', 'အိမ်သစ်', 'အိမ်[-ကြီး][+သစ်]'],
  ])('%j → %j', (before, after, expected) => {
    expect(shown(before, after)).toBe(expected);
  });

  it('loses and adds nothing, whatever the texts are', () => {
    let seed = 1;
    const random = (max: number) => (seed = seed * 48271 % 2147483647) % max;
    const alphabet = ['a', 'b', 'c', 'e', ' ', ' ', '.', 'e\u0301', 'ก้', '木', '\u{1F642}', 'ŋ'];
    const text = () => Array.from({length: random(14)}, () => alphabet[random(alphabet.length)]).join('');
    for (let i = 0; i < 4_000; i++) {
      const [before, after] = [text(), text()];
      const segments = computeDiff(before, after);
      expect([rebuiltBefore(segments), rebuiltAfter(segments)]).toEqual([before, after]);
      expect(segments.every(({value}) => value)).toBe(true);
      if (segments.some(({type}, i) => type === segments[i + 1]?.type)) throw new Error(`${before} → ${after}: ${JSON.stringify(segments)}`);
    }
  });
});

describe('computeDiff without Intl.Segmenter', () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    vi.resetModules();
  });

  async function importWithoutSegmenter() {
    // Intl's members are non-enumerable, so spreading it would drop them all; inherit them instead.
    // eslint-disable-next-line @typescript-eslint/naming-convention -- the browser API's name
    vi.stubGlobal('Intl', Object.create(Intl, {Segmenter: {value: undefined}}));
    vi.resetModules();
    return (await import('./inline-diff')).computeDiff;
  }

  it('loads and diffs by code point, keeping surrogate pairs whole', async () => {
    const diffWithoutSegmenter = await importWithoutSegmenter();

    const segments = diffWithoutSegmenter('\u{1F642} hi', '\u{1F643} hi');
    for (const {value} of segments) {
      expect(value).not.toMatch(/^[\uDC00-\uDFFF]|[\uD800-\uDBFF]$/);
    }
    expect(rebuiltBefore(segments)).toBe('\u{1F642} hi');
    expect(rebuiltAfter(segments)).toBe('\u{1F643} hi');
  });

  it('splits a combining mark from its base letter', async () => {
    const diffWithoutSegmenter = await importWithoutSegmenter();

    const segments = diffWithoutSegmenter('cafe\u0301 noir', 'cafe\u0300 noir');
    // with Intl.Segmenter the whole é/è grapheme would differ, leaving only "caf" equal
    expect(segments[0]).toEqual({value: 'cafe', type: 'equal'});
    expect(rebuiltBefore(segments)).toBe('cafe\u0301 noir');
    expect(rebuiltAfter(segments)).toBe('cafe\u0300 noir');
  });
});
