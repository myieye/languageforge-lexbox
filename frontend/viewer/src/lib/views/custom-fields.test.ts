import {describe, expect, it} from 'vitest';
import {WritingSystemType, type ICustomFieldDefinition, type IRichMultiString, type IWritingSystem} from '$lib/dotnet-types';
import {customFieldWritingSystems, fieldValue, onlyInFieldWorks, setCustomTexts, toCustomFields, withText} from './custom-fields';

function definition(props: Partial<ICustomFieldDefinition>): ICustomFieldDefinition {
  return {id: 'f', class: 'LexSense', type: 'MultiUnicode', name: 'Speaker', label: 'Who', wsSelector: -3, valuesAreSynced: true, ...props};
}

function texts(values: Record<string, string>): IRichMultiString {
  return Object.fromEntries(Object.entries(values).map(([ws, text]) => [ws, {spans: [{text, ws}]}]));
}

function ws(wsId: string, isAudio = false): IWritingSystem {
  return {id: wsId, wsId, name: wsId, abbreviation: wsId, font: '', exemplars: [], isAudio, type: WritingSystemType.Analysis};
}

describe('toCustomFields', () => {
  it('gives the text fields by label, whatever their class', () => {
    const fields = toCustomFields([
      definition({id: 'a', label: 'Who'}),
      definition({id: 'b', label: 'Dialect', class: 'LexEntry'}),
      definition({id: 'c', label: '', name: 'Internal'}),
      definition({id: 'd', class: 'MoForm'}),
      definition({id: 'e', type: 'GenDate'}),
      definition({id: 'g', type: 'FromTheFuture'}),
    ]);
    expect(fields.map(({fieldId, entity, label}) => [fieldId, entity, label])).toEqual([
      ['custom-b', 'entry', 'Dialect'], ['custom-c', 'sense', 'Internal'], ['custom-a', 'sense', 'Who'],
    ]);
  });

  it.each([[-1, 'analysis'], [-2, 'vernacular'], [-3, 'analysis'], [-4, 'vernacular'], [-5, 'analysis-vernacular'], [-6, 'vernacular-analysis'], [999, 'analysis']])(
    "takes FieldWorks's choice of writing systems %i as %s", (wsSelector, expected) => {
      expect(toCustomFields([definition({wsSelector})])[0].ws).toBe(expected);
    });

  it('names the fields of a class that only FieldWorks can show, unknown types too', () => {
    const definitions = [
      definition({type: 'GenDate', label: 'Recorded on'}), definition({type: 'FromTheFuture', label: 'A new one'}),
      definition({}), definition({class: 'LexEntry', type: 'RC'}),
    ];
    expect(onlyInFieldWorks(definitions, 'sense')).toEqual(['A new one', 'Recorded on']);
  });
});

describe('withText', () => {
  const single = {single: true};
  const multi = {single: false};

  it('changes one writing system and leaves no empty texts', () => {
    expect(withText(multi, texts({en: 'a', pt: 'b'}), 'en', texts({en: 'c'}).en)).toEqual(texts({en: 'c', pt: 'b'}));
    expect(withText(multi, texts({en: 'a', pt: 'b'}), 'en', {spans: []})).toEqual(texts({pt: 'b'}));
    expect(withText(multi, texts({en: 'a'}), 'en', undefined)).toEqual({});
  });

  it('a single text replaces the one in another writing system', () => {
    expect(withText(single, texts({seh: 'old'}), 'en', texts({en: 'new'}).en)).toEqual(texts({en: 'new'}));
    expect(withText(single, texts({seh: 'old'}), 'seh', {spans: [{text: '', ws: 'seh'}]})).toEqual({});
  });

  it('clearing a single text keeps one that a sync put in its place in another writing system', () => {
    expect(withText(single, texts({en: 'elsewhere'}), 'seh', {spans: []})).toEqual(texts({en: 'elsewhere'}));
  });

  it('a single text is filed under the writing system it starts in, or the backend refuses it', () => {
    const mixed = {spans: [{text: '', ws: 'en'}, {text: 'deux', ws: 'fr'}, {text: 'two', ws: 'en'}]};
    expect(withText(single, texts({en: 'one'}), 'en', mixed)).toEqual({fr: mixed});
  });
});

it('setCustomTexts removes a field without texts', () => {
  const object = {id: 'x', customFields: {texts: {f: texts({en: 'a'}), g: texts({en: 'b'})}}};
  setCustomTexts(object, 'custom-f', {});
  expect(object.customFields).toEqual({texts: {g: texts({en: 'b'})}});
  setCustomTexts(object, 'custom-g', texts({pt: 'c'}));
  expect(fieldValue(object, 'custom-g')).toEqual(texts({pt: 'c'}));
});

describe('customFieldWritingSystems', () => {
  const project = {vernacular: [ws('seh-audio', true), ws('seh'), ws('both')], analysis: [ws('en'), ws('pt'), ws('both')]};
  function shown(field: Parameters<typeof customFieldWritingSystems>[0], values: Record<string, string>, view = {}, heldWs?: string) {
    const {listed, unlisted} = customFieldWritingSystems(field, texts(values), project, view, heldWs);
    return [listed.map(({wsId}) => wsId), unlisted];
  }

  it("offers a new single text the project's default, whatever the view hides", () => {
    expect(shown({single: true, ws: 'analysis'}, {}, {analysis: [{wsId: 'pt'}]})).toEqual([['en'], []]);
    expect(shown({single: true, ws: 'vernacular'}, {})).toEqual([['seh'], []]);
  });

  it('shows a single text in its own writing system, and keeps that when it is cleared', () => {
    expect(shown({single: true, ws: 'analysis'}, {seh: 'a'}, {vernacular: [{wsId: 'both'}]})).toEqual([['seh'], []]);
    expect(shown({single: true, ws: 'analysis'}, {}, {}, 'seh')).toEqual([['seh'], []]);
  });

  it('offers no input beside a single text in a writing system the project does not list', () => {
    expect(shown({single: true, ws: 'analysis'}, {qaa: 'a'})).toEqual([[], ['qaa']]);
  });

  it('shows both kinds in the order of the field, and each writing system once', () => {
    expect(shown({single: false, ws: 'analysis-vernacular'}, {})).toEqual([['en', 'pt', 'both', 'seh-audio', 'seh'], []]);
  });

  it('follows the view, but adds writing systems with text that the field has no row for', () => {
    expect(shown({single: false, ws: 'analysis'}, {seh: 'a', qaa: 'b'}, {analysis: [{wsId: 'pt'}]})).toEqual([['pt', 'seh'], ['qaa']]);
    expect(shown({single: false, ws: 'analysis'}, {seh: 'a'}, {vernacular: [{wsId: 'both'}]})).toEqual([['en', 'pt', 'both'], []]);
  });
});
