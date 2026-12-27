import type {OptionMatch} from '$lib/components/ui/select/select-list';
import {foldText} from '$lib/utils/text-match';
import {computeCommandScore} from 'bits-ui';

export interface SearchableDomain<T> {
  domain: T;
  code: string;
  name: string;
  exampleWords: string[];
}

interface IndexedDomain<T> extends SearchableDomain<T> {
  foldedLabel: string;
  foldedName: string;
  /** Newline-separated, so one indexOf finds out whether any word can match */
  foldedWords: string;
}

/**
 * Best first. Whole words come before beginnings of words, so "sin" finds "sin" before "Sing".
 * "Base form" is what the typed word may come from, like "ant" for "ants".
 */
enum Tier {
  Code,
  FullName,
  WordInName,
  FullExample,
  BaseFormInName,
  BaseFormFullExample,
  WordInExample,
  BaseFormInExample,
  NamePrefix,
  ExamplePrefix,
  EachWord,
  Loose,
}

const BASE_FORM_TIER: Partial<Record<Tier, Tier>> = {
  [Tier.FullName]: Tier.BaseFormInName,
  [Tier.WordInName]: Tier.BaseFormInName,
  [Tier.FullExample]: Tier.BaseFormFullExample,
  [Tier.WordInExample]: Tier.BaseFormInExample,
};

interface Match {
  tier: Tier;
  /** Lowest first, within a tier */
  order: number;
  /** The example words that matched, best first */
  examples: string[];
}

interface Term {
  text: string;
  baseForms: string[];
}

interface Query {
  /** With its punctuation, for the loose match */
  typed: string;
  phrase: Term;
  /** Empty unless there are several */
  words: Term[];
}

const MAX_REASON_WORDS = 3;
// As in "sin (v)"
const TRAILING_NOTE = / \([^)]*\)$/;
const WORD_CHARACTER = /[\p{L}\p{N}\p{M}]/u;
// Without `$`, which some V8 versions (Node 26) match wrongly after a letter of two code units
const WITHOUT_OUTER_PUNCTUATION = /[\p{L}\p{N}\p{M}](?:.*[\p{L}\p{N}\p{M}])?/u;
// These scripts don't put spaces between words, so a word can start anywhere
const STARTS_WITH_UNSPACED_SCRIPT =
  /^[\p{sc=Han}\p{sc=Hiragana}\p{sc=Katakana}\p{sc=Thai}\p{sc=Lao}\p{sc=Khmer}\p{sc=Myanmar}]/u;

/** Phones type a curly apostrophe */
function fold(text: string): string {
  return foldText(text).replaceAll('’', "'");
}

/**
 * What an English plural, possessive, -ing or -ed form may come from. Some guesses aren't words ("washe" for "washes"),
 * which is fine because they only count when they match a whole word.
 */
function guessBaseForms(word: string): string[] {
  const [, stem, ending] = /^([a-z]+?)('s|ies|ied|es|s|ing|ed)$/.exec(word) ?? [];
  // Not "dress", "bus" or "seed"
  if (!stem || /(ss|us|eed)$/.test(word)) return [];
  let forms: string[];
  if (ending === "'s" || ending === 's') forms = [stem];
  else if (ending === 'ies' || ending === 'ied') forms = [`${stem}y`, `${stem}ie`];
  // Not "thing" or "string"
  else if (ending === 'ing' && !/[aeiouy]/.test(stem)) return [];
  // "tying", but also "flying"
  else if (ending === 'ing' && stem.endsWith('y')) forms = [stem, `${stem}e`, `${stem.slice(0, -1)}ie`];
  // "washes", "horses", "swimming"
  else forms = [stem, `${stem}e`, stem.replace(/([^aeiou])\1$/, '$1')];
  return [...new Set(forms)].filter((form) => form.length > 2);
}

function toTerm(text: string): Term {
  return {text, baseForms: guessBaseForms(text)};
}

function trimPunctuation(text: string): string {
  return WITHOUT_OUTER_PUNCTUATION.exec(text)?.[0] ?? '';
}

function parseQuery(filter: string): Query | undefined {
  const typed = fold(filter.trim().replace(/\s+/g, ' '));
  if (!typed) return undefined;
  const words = typed.split(' ').map((word) => trimPunctuation(word)).filter(Boolean);
  return {
    typed,
    phrase: toTerm(trimPunctuation(typed) || typed),
    words: words.length > 1 ? words.map(toTerm) : [],
  };
}

type WordMatch = 'whole' | 'prefix' | undefined;

function matchAt(text: string, start: number, end: number): WordMatch {
  // Two code units, because letters like those of Adlam take two
  const before = [...text.slice(Math.max(0, start - 2), start)].at(-1) ?? '';
  const [after = ''] = text.slice(end, end + 2);
  if (WORD_CHARACTER.test(before) && !STARTS_WITH_UNSPACED_SCRIPT.test(text.slice(start, start + 2))) return undefined;
  return WORD_CHARACTER.test(after) ? 'prefix' : 'whole';
}

function matchWord(text: string, query: string): WordMatch {
  let best: WordMatch;
  for (let i = text.indexOf(query); i >= 0; i = text.indexOf(query, i + 1)) {
    const match = matchAt(text, i, i + query.length);
    if (match === 'whole') return match;
    best ??= match;
  }
  return best;
}

function matchName(d: IndexedDomain<unknown>, text: string): Match | undefined {
  const match = matchWord(d.foldedName, text);
  if (!match) return undefined;
  if (match === 'prefix') return {tier: Tier.NamePrefix, order: 0, examples: []};
  return d.foldedName.split(/, ?/).includes(text)
    ? {tier: Tier.FullName, order: 0, examples: []}
    : {tier: Tier.WordInName, order: 1, examples: []};
}

function matchExampleWords(d: IndexedDomain<unknown>, text: string): Match | undefined {
  if (!d.foldedWords.includes(text)) return undefined;
  const matches: {word: string; tier: Tier; index: number}[] = [];
  d.foldedWords.split('\n').forEach((word, index) => {
    const match = matchWord(word, text);
    if (!match) return;
    const isFullExample = word.replace(TRAILING_NOTE, '') === text;
    const tier = isFullExample ? Tier.FullExample : match === 'whole' ? Tier.WordInExample : Tier.ExamplePrefix;
    matches.push({word: d.exampleWords[index], tier, index});
  });
  if (!matches.length) return undefined;
  matches.sort((a, b) => a.tier - b.tier || a.index - b.index);
  return {tier: matches[0].tier, order: matches[0].index, examples: matches.map(({word}) => word)};
}

function byRank(a: Match, b: Match): number {
  return a.tier - b.tier || a.order - b.order;
}

function matchTerm(d: IndexedDomain<unknown>, {text, baseForms}: Term): Match | undefined {
  const matches = [matchName(d, text), matchExampleWords(d, text)].filter((match) => match !== undefined);
  for (const form of baseForms) {
    for (const match of [matchName(d, form), matchExampleWords(d, form)]) {
      const tier = match && BASE_FORM_TIER[match.tier];
      if (tier) matches.push({...match, tier});
    }
  }
  return matches.sort(byRank)[0];
}

function matchEachWord(d: IndexedDomain<unknown>, words: Term[]): Match | undefined {
  if (!words.length) return undefined;
  const matches: Match[] = [];
  for (const word of words) {
    const match = matchTerm(d, word);
    if (!match) return undefined;
    matches.push(match);
  }
  return {
    tier: Tier.EachWord,
    order: matches.reduce((sum, {tier}) => sum + tier, 0),
    examples: [...new Set(matches.flatMap(({examples}) => examples.slice(0, 1)))],
  };
}

function matchLoosely(d: IndexedDomain<unknown>, typed: string): Match | undefined {
  const score = computeCommandScore(d.foldedLabel, typed);
  return score > 0 ? {tier: Tier.Loose, order: -score, examples: []} : undefined;
}

function matchDomain(d: IndexedDomain<unknown>, {typed, phrase, words}: Query): Match | undefined {
  if (d.foldedLabel.startsWith(phrase.text)) return {tier: Tier.Code, order: 0, examples: []};
  return matchTerm(d, phrase) ?? matchEachWord(d, words) ?? matchLoosely(d, typed);
}

export class SemanticDomainSearch<T> {
  readonly #domains: IndexedDomain<T>[];

  constructor(domains: SearchableDomain<T>[]) {
    this.#domains = domains.map((domain) => ({
      ...domain,
      foldedLabel: fold(`${domain.code} ${domain.name}`),
      foldedName: fold(domain.name),
      foldedWords: fold(domain.exampleWords.join('\n')),
    }));
  }

  search(filter: string): OptionMatch<T>[] {
    const query = parseQuery(filter);
    if (!query) return this.#domains.map(({domain}) => ({option: domain}));
    return this.#domains
      .flatMap((d) => {
        const match = matchDomain(d, query);
        return match ? [{...match, option: d.domain}] : [];
      })
      .sort(byRank)
      .map(({option, examples}) => ({option, reason: examples.slice(0, MAX_REASON_WORDS).join(', ') || undefined}));
  }
}
