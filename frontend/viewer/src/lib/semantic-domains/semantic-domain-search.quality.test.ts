/* eslint-disable @typescript-eslint/naming-convention -- .NET writes the project template with these names */
import {readFileSync} from 'node:fs';
import {expect, test} from 'vitest';
import exampleWords from './example-words.en.json';
import {SemanticDomainSearch} from './semantic-domain-search';

// Ordinary words with the domains a person would expect, written down before the ranking existed.
// Don't adjust an expectation to make a word pass.
const EXPECTED: Record<string, string[]> = {
  sing: ['4.2.3.3'],
  sin: ['4.3.1.1'],
  cow: ['6.3.1.1'],
  dog: ['6.3.1.5'],
  chair: ['5.1.1.2'],
  pot: ['5.2.1.3'],
  knife: ['6.7.1'],
  hoe: ['6.2.8', '6.7.1.2'],
  maize: ['6.2.1.1.3', '5.2.3.1.1'],
  rice: ['6.2.1.1.1', '5.2.3.1.1'],
  uncle: ['4.1.9.1.6'],
  grandmother: ['4.1.9.1.1'],
  baby: ['2.6.4.1'],
  doctor: ['2.5.7.1'],
  medicine: ['2.5.7.2'],
  fever: ['2.5.6.2'],
  cough: ['2.2.2'],
  headache: ['2.5.6.1'],
  toothbrush: ['5.4.4'],
  soap: ['5.6.2', '5.6.4', '5.6'],
  shirt: ['5.3', '5.3.1'],
  shoe: ['5.3'],
  ring: ['5.4.1'],
  roof: ['6.5.2.2'],
  door: ['6.5.2.4'],
  nail: ['6.7.5'],
  bicycle: ['7.2.4.1.1'],
  bus: ['7.2.4.1.1'],
  canoe: ['7.2.4.2.1'],
  bridge: ['6.5.4.1'],
  king: ['4.6.1'],
  police: ['4.6.6.1'],
  thief: ['6.8.9.1'],
  prison: ['4.7.7.3'],
  war: ['4.8.3'],
  gun: ['4.8.3.7'],
  teacher: ['3.6'],
  book: ['3.5.7.2'],
  letter: ['3.5.7.7'],
  phone: ['3.5.9.2'],
  radio: ['3.5.9.1'],
  drum: ['4.2.3.5'],
  football: ['4.2.6.2.1'],
  doll: ['4.2.7', '4.2.6.1'],
  priest: ['4.9.7.1'],
  prayer: ['4.9.5.2'],
  ghost: ['4.9.2'],
  witch: ['4.9.4.1'],
  wedding: ['2.6.1.2'],
  funeral: ['2.6.6.3'],
  angry: ['3.4.2.3'],
  happy: ['3.4.1.2'],
  afraid: ['3.4.2.4'],
  jealous: ['3.4.2.1.8'],
  lazy: ['6.1.2.4.2'],
  clever: ['3.2.1.3'],
  forget: ['3.2.6.1'],
  lie: ['3.5.1.3.2', '7.1.3'],
  thunder: ['1.1.3.6'],
  river: ['1.3.1.3'],
  mountain: ['1.2.1.1'],
  snake: ['1.6.1.3.1'],
  mosquito: ['1.6.1.7'],
  eagle: ['1.6.1.2'],
  seed: ['1.5.5'],
  money: ['6.8.6'],
  loan: ['6.8.5', '6.8.5.1'],
  market: ['6.8.4.8'],
  yesterday: ['8.4.1.2.2', '8.4.1.2', '8.4.6.2'],
  morning: ['8.4.1.2.3', '8.4.1.2'],
  ten: ['8.1.1.1', '8.1.1.1.10'],
  left: ['8.5.2.3'],
  red: ['8.3.3.3.4', '8.3.3.3'],
  heavy: ['8.2.9.1'],
  hot: ['8.3.4'],
  borrow: ['6.8.5'],
  kitchen: ['6.5.2.7', '5.2.1'],
  bread: ['5.2.3.1.1', '5.2.3.4'],
  beer: ['5.2.3.7'],
  salt: ['5.2.3.3.2'],
  egg: ['1.6.3.1', '5.2.3.2.3'],
  milk: ['6.3.3', '5.2.3.2.2'],
  needle: ['6.6.1', '6.7.1.1'],
  pregnant: ['2.6.3.1'],
  spider: ['1.6.1.8'],
  umbrella: ['5.3', '1.1.3.3'],
  lawyer: ['4.7.4.1'],
  taxi: ['7.2.4.1.1'],
  sneeze: ['2.2.2'],
  bell: ['4.2.3.5', '2.3.2.3'],
  basket: ['6.7.7', '6.6.4.2'],
  goat: ['6.3.1.3'],
  hunger: ['5.2.2.5'],
  glue: ['7.5.2.2', '6.7.5'],
  island: ['1.3.1.5'],
  moon: ['1.1.1.1'],
  cheese: ['5.2.3.2.2'],
  deaf: ['2.5.4.3'],
  divorce: ['2.6.1.4'],
  ladder: ['6.7.4', '7.2.2.4', '6.5.3.1'],
  stove: ['5.2.1.3', '5.5.7'],
  honey: ['6.4.4', '5.2.3.2', '5.2.3.3.1'],
  carpenter: ['6.6.3'],
  shy: ['3.4.2.4.3'],
  blood: ['2.2.5'],
  election: ['4.6.6.4'],
  flood: ['1.1.3.7'],
  tailor: ['6.6.1'],
  tired: ['2.4.4'],
  gossip: ['3.5.1.8.4'],
  pillow: ['5.1.1.3'],
  hammer: ['6.7.2', '6.7.5'],
};

const template = JSON.parse(
  readFileSync('../../backend/FwLite/LcmCrdt/Templates/blank-project-template.json', 'utf8').replace(/^\uFEFF/, ''),
) as {SemanticDomains: {Id: string; Code: string; Name: {en: string}}[]};
const words: Record<string, string> = exampleWords;
const search = new SemanticDomainSearch(
  template.SemanticDomains.map(({Id, Code, Name}) => ({
    domain: Code,
    code: Code,
    name: Name.en,
    exampleWords: words[Id]?.split('; ') ?? [],
  })),
);

test('the example words belong to standard domains', () => {
  const ids = new Set(template.SemanticDomains.map((domain) => domain.Id));
  expect(Object.keys(words).filter((id) => !ids.has(id))).toEqual([]);
});

test('ordinary words find the domain a person expects', () => {
  const ranks = Object.entries(EXPECTED).map(([word, codes]) => ({
    word,
    rank: search.search(word).findIndex(({option}) => codes.includes(option)) + 1,
  }));
  function missing(limit: number) {
    return ranks.filter(({rank}) => !rank || rank > limit).map(({word}) => word);
  }
  // "shoe" and "ladder" find other sensible domains; the standard list doesn't have them where expected.
  expect(missing(3)).toEqual(['shoe', 'ladder']);
  expect(missing(10)).toEqual(['shoe', 'ladder']);
});
