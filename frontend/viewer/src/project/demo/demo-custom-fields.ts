import type {ICustomFieldDefinition, IEntry, IRichMultiString} from '$lib/dotnet-types';
import type {WithCustomFields} from '$lib/views/custom-fields';

function definition(id: string, props: Pick<ICustomFieldDefinition, 'class' | 'type' | 'label' | 'wsSelector'> & Partial<ICustomFieldDefinition>): ICustomFieldDefinition {
  return {id, name: props.label, valuesAreSynced: ['String', 'MultiUnicode', 'MultiString'].includes(props.type), ...props};
}

// One id starts with a digit and one with a letter: CSS takes only the latter as a name
export const demoCustomFieldIds = {
  region: '3b0c6c1e-7a1b-5f0e-9c55-2f6f1d0a9b01',
  praiseName: 'e4a9b0d2-1f4e-5b7a-8d66-0e9b7c5a4f02',
  researchNote: '9e1f2a3b-4c5d-5e6f-8a7b-6c5d4e3f2a03',
  plural: 'c7b8c9d0-2e3f-5a4b-9c8d-7e6f5a4b3c04',
  speaker: '1f2e3d4c-5b6a-5978-8c7d-6e5f4a3b2c05',
};

export function demoCustomFieldDefinitions(): ICustomFieldDefinition[] {
  const {region, praiseName, researchNote, plural, speaker} = demoCustomFieldIds;
  return [
    definition(region, {class: 'LexEntry', type: 'MultiUnicode', wsSelector: -3, label: 'Region', help: 'Where people use this word'}),
    definition(praiseName, {class: 'LexEntry', type: 'String', wsSelector: -2, label: 'Praise name'}),
    definition('a1b2c3d4-0001-5000-8000-000000000001', {class: 'LexEntry', type: 'GenDate', wsSelector: 0, label: 'Date collected'}),
    definition(researchNote, {class: 'LexSense', type: 'String', wsSelector: -1, label: 'Research note'}),
    definition(plural, {class: 'LexSense', type: 'MultiUnicode', wsSelector: -4, label: 'Plural'}),
    definition('a1b2c3d4-0002-5000-8000-000000000002', {class: 'LexSense', type: 'RC', wsSelector: 0, label: 'Themes'}),
    definition(speaker, {class: 'LexExampleSentence', type: 'String', wsSelector: -1, label: 'Speaker'}),
  ];
}

/** Like the backend, which always sends the property. Only one word has texts. */
export function addDemoCustomFields(entries: IEntry[]): void {
  for (const entry of entries) {
    for (const object of withParts(entry)) object.customFields = {texts: {}};
    if (entry.id !== '5db6e79d-de66-4ec6-84c1-af3cd170f90d') continue; // ambuk
    entry.customFields!.texts[demoCustomFieldIds.region] = texts({en: 'Along the river', pt: 'Ao longo do rio'});
    // Set to analysis, but written in the vernacular: FieldWorks allows that
    entry.senses[0].customFields!.texts[demoCustomFieldIds.researchNote] = texts({seh: 'ambuka'});
    entry.senses[0].exampleSentences[0].customFields!.texts[demoCustomFieldIds.speaker] = texts({en: 'An older farmer'});
  }
}

export function withParts(entry: IEntry): WithCustomFields[] {
  return [entry, ...entry.senses.flatMap((sense) => [sense, ...sense.exampleSentences])];
}

function texts(values: Record<string, string>): IRichMultiString {
  return Object.fromEntries(Object.entries(values).map(([ws, text]) => [ws, {spans: [{text, ws}]}]));
}
