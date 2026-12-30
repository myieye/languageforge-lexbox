import {describe, expect, it} from 'vitest';
import type {IPartOfSpeech, IPublication, ISemanticDomain} from '$lib/dotnet-types';
import {FW_CLASSIC_VIEW, FW_LITE_VIEW, type CustomView, type View} from '$lib/views/view-data';
import type {FieldId} from '$lib/views/entity-config';
import {newEntryFields} from './new-entry-fields';

const shortSet: FieldId[] = ['lexemeForm', 'gloss', 'definition', 'partOfSpeechId'];

function viewWith(...shown: string[]): CustomView {
  function only<T extends {fieldId: string; show: boolean}>(fields: T[]): T[] {
    return fields.map(f => ({...f, show: shown.includes(f.fieldId)}));
  }
  return {
    ...FW_LITE_VIEW, custom: true,
    entryFields: only(FW_LITE_VIEW.entryFields), senseFields: only(FW_LITE_VIEW.senseFields), exampleFields: only(FW_LITE_VIEW.exampleFields),
  };
}

describe('newEntryFields', () => {
  it('offers the short set in the built-in views', () => {
    expect(newEntryFields(FW_LITE_VIEW)).toEqual(shortSet);
    expect(newEntryFields(FW_CLASSIC_VIEW)).toEqual(shortSet);
  });

  it('asks for a citation form only in a custom view, or when there is one already', () => {
    expect(newEntryFields(viewWith('lexemeForm', 'citationForm'))).toEqual(['lexemeForm', 'citationForm']);
    expect(newEntryFields(FW_LITE_VIEW, {citationForm: {seh: 'typed'}})).toContain('citationForm');
    expect(newEntryFields(FW_LITE_VIEW, {citationForm: {seh: ''}})).toEqual(shortSet);
  });

  it('leaves out what the view hides, and never adds to the short set', () => {
    expect(newEntryFields(viewWith('lexemeForm', 'note', 'gloss', 'semanticDomains', 'sentence'))).toEqual(['lexemeForm', 'gloss']);
  });

  it('always offers a headword field', () => {
    expect(newEntryFields(viewWith('gloss'))).toContain('lexemeForm');
    expect(newEntryFields(viewWith('citationForm'))).toEqual(['citationForm']);
  });

  it('shows prefilled fields the view hides', () => {
    const entry = {lexemeForm: {seh: 'searched'}, publishIn: [{} as IPublication]};
    const sense = {partOfSpeech: {} as IPartOfSpeech, semanticDomains: [{} as ISemanticDomain]};
    expect(newEntryFields(viewWith('citationForm'), entry, sense).sort())
      .toEqual(['citationForm', 'lexemeForm', 'partOfSpeechId', 'publishIn', 'semanticDomains']);
  });

  it('offers the custom fields that a custom view ticks, but not the ones of the built-in views', () => {
    const customFields = [{fieldId: 'custom-ticked' as const, show: true}, {fieldId: 'custom-other' as const, show: false}];
    const view = {...viewWith('lexemeForm'), senseFields: customFields};
    expect(newEntryFields(view)).toEqual(['lexemeForm', 'custom-ticked']);
    const {custom: _, ...builtIn} = view;
    expect(newEntryFields(builtIn satisfies View)).toEqual(['lexemeForm']);
  });

  it('ignores empty templates', () => {
    expect(newEntryFields(viewWith('citationForm'), {publishIn: []}, {partOfSpeech: undefined, semanticDomains: []})).toEqual(['citationForm']);
  });
});
