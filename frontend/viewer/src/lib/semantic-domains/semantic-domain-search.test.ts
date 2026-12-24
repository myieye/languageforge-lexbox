import {describe, expect, test} from 'vitest';
import {SemanticDomainSearch} from './semantic-domain-search';

function searchIn(domains: Record<string, string[]>) {
  const search = new SemanticDomainSearch(
    Object.entries(domains).map(([label, exampleWords]) => {
      const [code, ...name] = label.split(' ');
      return {domain: label, code, name: name.join(' '), exampleWords};
    }),
  );
  return {
    labels: (filter: string) => search.search(filter).map(({option}) => option),
    reasons: (filter: string) => search.search(filter).map(({reason}) => reason),
  };
}

describe('SemanticDomainSearch', () => {
  test('finds a domain by an example word and says which', () => {
    const {labels, reasons} = searchIn({'4.2.3.3 Sing': ['choir', 'solo'], '6.5 Building': ['house']});
    expect(labels('choir')).toEqual(['4.2.3.3 Sing']);
    expect(reasons('choir')).toEqual(['choir']);
  });

  test('a name match needs no reason', () => {
    expect(searchIn({'4.2.3.3 Sing': ['sing', 'solo']}).reasons('sing')).toEqual([undefined]);
  });

  test('true matches for "sin" come before "Sing"', () => {
    const {labels} = searchIn({
      '4.2.3.3 Sing': ['sing'],
      '4.3.1.1 Bad': ['commit a sin'],
      '4.7.3 Break the law': ['crime', 'sin'],
      '8.1 Quantity': ['single'],
    });
    expect(labels('sin')).toEqual(['4.7.3 Break the law', '4.3.1.1 Bad', '4.2.3.3 Sing', '8.1 Quantity']);
  });

  test('names come before example words that match equally well', () => {
    const {labels} = searchIn({
      '1 Swim': ['water'],
      '2 Quality of water': [],
      '3 Water': [],
      '4 Oil, water': [],
    });
    expect(labels('water')).toEqual(['3 Water', '4 Oil, water', '2 Quality of water', '1 Swim']);
  });

  test('an earlier example word is a stronger match', () => {
    const {labels} = searchIn({'1 Tool': ['hammer', 'saw', 'nail'], '2 Hand': ['nail', 'finger']});
    expect(labels('nail')).toEqual(['2 Hand', '1 Tool']);
  });

  test('a note after an example word does not make it a weaker match', () => {
    const { labels } = searchIn({ '1 Repent': ['confess', 'sin'], '2 Bad': ['sin (v)', 'evil'] });
    expect(labels('sin')).toEqual(['2 Bad', '1 Repent']);
  });

  test('a code finds the domain and those below it, in order', () => {
    const {labels} = searchIn({'1.2 Land': [], '1.2.1 Mountain': [], '2.1.2 Torso': ['1.2'], '8 Time': ['1.2']});
    expect(labels('1.2').slice(0, 2)).toEqual(['1.2 Land', '1.2.1 Mountain']);
  });

  test('still finds what the plain filter found: inside words and with letters missing', () => {
    const {labels} = searchIn({'4.1 Grandfather': [], '6.2 Growing bananas': []});
    expect(labels('father')).toEqual(['4.1 Grandfather']);
    expect(labels('grow banan')).toEqual(['6.2 Growing bananas']);
    expect(labels('bnanas')).toEqual(['6.2 Growing bananas']);
  });

  test('ignores case, accents and extra spaces, and reasons keep the original spelling', () => {
    const {labels, reasons} = searchIn({'1 École': [], '2 Drink': ['Café au lait']});
    expect(labels('ecole')).toEqual(['1 École']);
    expect(labels('E\u0301COLE')).toEqual(['1 École']);
    expect(reasons(' cafe  au ')).toEqual(['Café au lait']);
  });

  test('finds a word anywhere in a script without spaces', () => {
    expect(searchIn({'1 说话唱歌': [], '2 水': []}).labels('唱歌')).toEqual(['1 说话唱歌']);
  });

  test('gives at most three words as the reason, best match first', () => {
    const {reasons} = searchIn({'1 Weather': ['rainy', 'heavy rain', 'rain', 'rain cloud', 'raining']});
    expect(reasons('rain')).toEqual(['rain, heavy rain, rain cloud']);
  });

  test('an empty filter gives every domain in its own order', () => {
    expect(searchIn({'2 B': [], '1 A': []}).labels(' ')).toEqual(['2 B', '1 A']);
  });
});
