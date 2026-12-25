import {describe, expect, it} from 'vitest';
import type {ICustomFieldDefinition} from '$lib/dotnet-types';
import {toCustomFields} from './custom-fields';

function definition(props: Partial<ICustomFieldDefinition>): ICustomFieldDefinition {
  return {id: 'f', class: 'LexSense', type: 'MultiUnicode', name: 'Speaker', label: 'Who', wsSelector: -3, valuesAreSynced: true, ...props};
}

describe('toCustomFields', () => {
  it('gives the fields of one entity, by label', () => {
    const fields = toCustomFields([
      definition({id: 'a', label: 'Who'}),
      definition({id: 'b', label: 'Dialect'}),
      definition({id: 'c', class: 'LexEntry'}),
      definition({id: 'd', class: 'MoForm'}),
    ], 'sense');
    expect(fields.map(f => f.fieldId)).toEqual(['b', 'a']);
  });

  it('knows the texts from the definition', () => {
    const [field] = toCustomFields([definition({type: 'String', wsSelector: -2, label: ''})], 'sense');
    expect(field).toMatchObject({label: 'Speaker', single: true, text: {ws: 'vernacular', rich: true}});
  });

  it("leaves out fields whose values aren't here, so FieldWorks's texts don't look empty", () => {
    expect(toCustomFields([definition({valuesAreSynced: false}), definition({type: 'GenDate'})], 'sense')).toEqual([]);
  });
});
