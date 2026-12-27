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

  test.each(['ret', 'r\u00eat', 're\u0302t'])('finds "%s" inside an accented name', (filter) => {
    expect(searchIn({'1 For\u00eat': [], '2 Fore\u0302t': []}).labels(filter)).toEqual(['1 For\u00eat', '2 Fore\u0302t']);
  });

  test('ignores case, accents and extra spaces, and reasons keep the original spelling', () => {
    const {labels, reasons} = searchIn({'1 École': [], '2 Drink': ['Café au lait']});
    expect(labels('ecole')).toEqual(['1 École']);
    expect(labels('E\u0301COLE')).toEqual(['1 École']);
    expect(reasons(' cafe  au ')).toEqual(['Café au lait']);
  });

  test('finds a word anywhere in a script without spaces', () => {
    expect(searchIn({'1 说话唱歌': [], '2 水': []}).labels('唱歌')).toEqual(['1 说话唱歌']);
    expect(searchIn({'1 音乐': ['说话唱歌']}).reasons('唱歌')).toEqual(['说话唱歌']);
  });

  test('a script outside the basic plane still has whole words and beginnings of words', () => {
    // Adlam, where every letter takes two code units
    const {labels} = searchIn({'1 𞤢𞤣𞤤': [], '2 𞤢𞤣': [], '3 𞤥𞤢𞤣': []});
    expect(labels('𞤢𞤣').slice(0, 2)).toEqual(['2 𞤢𞤣', '1 𞤢𞤣𞤤']);
    expect(searchIn({'1 𞤢𞤣𞤤 𞤥': [], '2 𞤢𞤣 𞤥': []}).labels('𞤢𞤣')[0]).toBe('2 𞤢𞤣 𞤥');
    expect(labels('"𞤢𞤣!"')[0]).toBe('2 𞤢𞤣');
    expect(labels('𞤢𞤣')[2]).toBe('3 𞤥𞤢𞤣'); // only loosely, inside the word
  });

  test.each([
    ['ants', 'ant'],
    ['babies', 'baby'],
    ['horses', 'horse'],
    ['dishes', 'dish'],
    ["chief's", 'chief'],
    ['planting', 'plant'],
    ['dancing', 'dance'],
    ['swimming', 'swim'],
    ['tying', 'tie'],
    ['dyeing', 'dye'],
    ['carried', 'carry'],
    ['stopped', 'stop'],
  ])('"%s" also finds "%s", in names and example words', (typed, base) => {
    const {labels} = searchIn({[`1 ${base}`]: [], '2 Zzz': [base], '3 Zzz': [`${base}xyz`]});
    expect(labels(typed)).toEqual([`1 ${base}`, '2 Zzz']);
  });

  test.each([
    ['thing', 'the'],
    ['seed', 'see'],
    ['dress', 'dres'],
    ['toes', 'to'],
  ])('"%s" does not find "%s"', (typed, other) => {
    expect(searchIn({'1 Zzz': [other]}).labels(typed)).toEqual([]);
  });

  test('the word as typed comes before its base form, and the base form before parts of phrases', () => {
    const {labels} = searchIn({
      '1 Home': ['ants nest'],
      '2 Phrase': ['army ant'],
      '3 Small ant': [],
      '4 Ant': [],
      '5 Insect': ['fly', 'ant'],
      '6 Bug': ['ants'],
    });
    expect(labels('ants')).toEqual(['6 Bug', '4 Ant', '3 Small ant', '5 Insect', '1 Home', '2 Phrase']);
  });

  test('several words find a domain that has each of them, after domains with the phrase', () => {
    const {labels, reasons} = searchIn({
      '1 Cooking utensil': ['pan', 'pot'],
      '2 Pot': [],
      '3 Plant': ['cooking banana', 'potato'],
      '4 Kitchen': ['cooking pot'],
    });
    expect(labels('cooking pot')).toEqual(['4 Kitchen', '1 Cooking utensil', '3 Plant']);
    expect(reasons('cooking pot')).toEqual(['cooking pot', 'pot', 'cooking banana, potato']);
    expect(labels('pots, COOKING')).toEqual(['1 Cooking utensil', '4 Kitchen']);
  });

  test('ignores punctuation around words and the kind of apostrophe', () => {
    const {labels} = searchIn({'4.2 Sing': [], '4.3 Uncle': ["mother's brother"]});
    expect(labels('"sing!"')).toEqual(['4.2 Sing']);
    expect(labels('4.2.')).toEqual(['4.2 Sing']);
    expect(labels('mother’s brother')).toEqual(['4.3 Uncle']);
    expect(labels('?')).toEqual([]);
  });

  test("finds a team's own code that starts with a letter", () => {
    expect(searchIn({'1 Vitamin a1': [], 'A1 Bark cloth': []}).labels('a1')).toEqual(['A1 Bark cloth', '1 Vitamin a1']);
  });

  test('looks for a whole word behind a longer word that starts the same', () => {
    expect(searchIn({'1 Sing': [], '2 Singer who can sing': []}).labels('sing')).toEqual(['1 Sing', '2 Singer who can sing']);
    expect(searchIn({'1 Singer': [], '2 Singer who can sing': []}).labels('sing')[0]).toBe('2 Singer who can sing');
  });

  test('several words find the domain that has them as whole words first, and name each example once', () => {
    const {labels, reasons} = searchIn({'1 Zzz': ['fielder', 'riceless'], '2 Zzz': ['rice field']});
    expect(labels('field rice')).toEqual(['2 Zzz', '1 Zzz']);
    expect(reasons('field rice')[0]).toBe('rice field');
  });

  test('extra spaces do not break up a phrase', () => {
    expect(searchIn({'1 Cooking': ['pot'], '2 Kitchen': ['cooking pot']}).labels('cooking   pot')[0]).toBe('2 Kitchen');
  });

  test('gives at most three words as the reason, best match first', () => {
    const {reasons} = searchIn({'1 Weather': ['rainy', 'heavy rain', 'rain', 'rain cloud', 'raining']});
    expect(reasons('rain')).toEqual(['rain, heavy rain, rain cloud']);
  });

  test('an empty filter gives every domain in its own order', () => {
    expect(searchIn({'2 B': [], '1 A': []}).labels(' ')).toEqual(['2 B', '1 A']);
  });
});
