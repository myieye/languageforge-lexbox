import {expect, it} from 'vitest';
import {entries} from './demo-entry-data';

it('demo words have every list that the types promise, as real projects do', () => {
  const senses = entries.flatMap(entry => entry.senses);
  const examples = senses.flatMap(sense => sense.exampleSentences);
  const missing = [
    ...entries.flatMap(entry => (['senses', 'components', 'complexForms', 'complexFormTypes', 'publishIn'] as const).filter(list => !Array.isArray(entry[list]))),
    ...senses.flatMap(sense => (['semanticDomains', 'exampleSentences', 'pictures'] as const).filter(list => !Array.isArray(sense[list]))),
    ...examples.filter(example => !Array.isArray(example.translations)).map(() => 'translations'),
  ];
  expect([...new Set(missing)]).toEqual([]);
});
