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
  label: string;
  foldedName: string;
  /** Newline-separated, so one indexOf finds out whether any word can match */
  foldedWords: string;
}

/** Best first. Whole words come before beginnings of words, so "sin" finds "sin" before "Sing". */
enum Tier {
  Code,
  FullName,
  WordInName,
  FullExample,
  WordInExample,
  NamePrefix,
  ExamplePrefix,
  Loose,
}

const MAX_REASON_WORDS = 3;
// As in "sin (v)"
const TRAILING_NOTE = / \([^)]*\)$/;
const WORD_CHARACTER = /[\p{L}\p{N}\p{M}]/u;
// These scripts don't put spaces between words, so a word can start anywhere
const UNSPACED_SCRIPT = /[\p{sc=Han}\p{sc=Hiragana}\p{sc=Katakana}\p{sc=Thai}\p{sc=Lao}\p{sc=Khmer}\p{sc=Myanmar}]/u;

type WordMatch = 'whole' | 'prefix' | undefined;

function matchAt(text: string, start: number, end: number): WordMatch {
  if (start > 0 && WORD_CHARACTER.test(text[start - 1]) && !UNSPACED_SCRIPT.test(text[start])) return undefined;
  return end < text.length && WORD_CHARACTER.test(text[end]) ? 'prefix' : 'whole';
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

export class SemanticDomainSearch<T> {
  readonly #domains: IndexedDomain<T>[];

  constructor(domains: SearchableDomain<T>[]) {
    this.#domains = domains.map((domain) => ({
      ...domain,
      label: `${domain.code} ${domain.name}`.toLocaleLowerCase(),
      foldedName: foldText(domain.name),
      foldedWords: foldText(domain.exampleWords.join('\n')),
    }));
  }

  search(filter: string): OptionMatch<T>[] {
    const query = foldText(filter.trim().replace(/\s+/g, ' '));
    if (!query) return this.#domains.map(({domain}) => ({option: domain}));
    return this.#domains
      .map((domain) => this.#match(domain, query, filter))
      .filter((result) => result !== undefined)
      .sort((a, b) => a.tier - b.tier || a.order - b.order)
      .map(({option, reason}) => ({option, reason}));
  }

  #match(d: IndexedDomain<T>, query: string, filter: string): (OptionMatch<T> & {tier: Tier; order: number}) | undefined {
    const option = d.domain;
    if (/^\d/.test(query) && d.label.startsWith(query)) return {option, tier: Tier.Code, order: 0};

    const nameMatch = matchWord(d.foldedName, query);
    if (nameMatch === 'whole') {
      const isFullName = d.foldedName.split(/, ?/).includes(query);
      return {option, tier: isFullName ? Tier.FullName : Tier.WordInName, order: 0};
    }

    const words = this.#matchExampleWords(d, query);
    if (words && words.tier < Tier.NamePrefix) return {option, ...words};
    if (nameMatch === 'prefix') return {option, tier: Tier.NamePrefix, order: 0};
    if (words) return {option, ...words};

    const score = computeCommandScore(d.label, filter.toLocaleLowerCase());
    return score > 0 ? {option, tier: Tier.Loose, order: -score} : undefined;
  }

  #matchExampleWords(d: IndexedDomain<T>, query: string): {tier: Tier; order: number; reason: string} | undefined {
    if (!d.foldedWords.includes(query)) return undefined;
    const matches: {word: string; tier: Tier; index: number}[] = [];
    d.foldedWords.split('\n').forEach((word, index) => {
      const match = matchWord(word, query);
      if (!match) return;
      const isFullExample = word.replace(TRAILING_NOTE, '') === query;
      const tier = isFullExample ? Tier.FullExample : match === 'whole' ? Tier.WordInExample : Tier.ExamplePrefix;
      matches.push({word: d.exampleWords[index], tier, index});
    });
    if (!matches.length) return undefined;
    matches.sort((a, b) => a.tier - b.tier || a.index - b.index);
    return {
      tier: matches[0].tier,
      order: matches[0].index,
      reason: matches.slice(0, MAX_REASON_WORDS).map(({word}) => word).join(', '),
    };
  }
}
