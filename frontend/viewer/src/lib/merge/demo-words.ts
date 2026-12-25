import {MorphTypeKind, type IEntry, type ISense, type IExampleSentence, type IPartOfSpeech} from '$lib/dotnet-types';

/** Invented words for trying out the merge screens: one duplicate, one pair of real homographs, and a singular with its plural. */
export const mergeDemoIds = {
  duplicate: ['0b6e4c5a-0000-4000-8000-000000000001', '0b6e4c5a-0000-4000-8000-000000000002'],
  homographs: ['0b6e4c5a-0000-4000-8000-000000000003', '0b6e4c5a-0000-4000-8000-000000000004'],
  plural: ['0b6e4c5a-0000-4000-8000-000000000005', '0b6e4c5a-0000-4000-8000-000000000006'],
} as const;

const rich = (ws: string, text: string) => ({[ws]: {spans: [{ws, text}]}});
let next = 100;
const newId = () => `0b6e4c5a-0000-4000-8000-${String(next++).padStart(12, '0')}`;

function example(senseId: string, seh: string, en: string): IExampleSentence {
  return {id: newId(), senseId, sentence: rich('seh', seh), translations: [{id: newId(), text: rich('en', en)}]};
}

export function mergeDemoWords(partsOfSpeech: IPartOfSpeech[]): IEntry[] {
  const pos = (name: string) => partsOfSpeech.find(p => p.name.en === name);
  const [noun, verb] = [pos('Noun') ?? partsOfSpeech[0], pos('Verb') ?? partsOfSpeech[1]];

  function sense(entryId: string, gloss: ISense['gloss'], partOfSpeech: IPartOfSpeech, more: Partial<ISense> = {}): ISense {
    return {id: newId(), entryId, gloss, definition: {}, partOfSpeech, partOfSpeechId: partOfSpeech.id, semanticDomains: [], exampleSentences: [], pictures: [], ...more};
  }
  function word(id: string, form: string, homographNumber: number, senses: ISense[], more: Partial<IEntry> = {}): IEntry {
    return {
      id, lexemeForm: {seh: form}, citationForm: {}, literalMeaning: {}, note: {}, morphType: MorphTypeKind.Stem, homographNumber, senses,
      components: [], complexForms: [], complexFormTypes: [], variantOf: [], variants: [], publishIn: [], ...more,
    };
  }

  const {duplicate, homographs, plural} = mergeDemoIds;
  const child = sense(duplicate[0], {en: 'child', pt: 'criança'}, noun);
  child.exampleSentences = [example(child.id, 'Kalumba ali kusewera.', 'The child is playing.')];
  const child2 = sense(duplicate[1], {en: 'Child; young one'}, noun, {definition: rich('en', 'a person who is not yet grown up')});
  child2.exampleSentences = [example(child2.id, 'Kalumba wanga.', 'My child.')];
  return [
    word(duplicate[0], 'kalumba', 1, [child, sense(duplicate[0], {en: 'beginner'}, noun)], {note: rich('en', 'Check the tone.')}),
    word(duplicate[1], 'kalumba', 2, [child2], {note: rich('en', 'Recorded in the second workshop.'), citationForm: {seh: 'kalumba'}}),
    word(homographs[0], 'mbalezo', 1, [sense(homographs[0], {en: 'plate', pt: 'prato'}, noun)]),
    word(homographs[1], 'mbalezo', 2, [sense(homographs[1], {en: 'to spread out'}, verb), sense(homographs[1], {en: 'bowl'}, noun)]),
    word(plural[0], 'mutendo', 0, [sense(plural[0], {en: 'tree'}, noun)]),
    word(plural[1], 'mitendo', 0, [sense(plural[1], {en: 'trees'}, noun)]),
  ];
}
