import {describe, expect, it} from 'vitest';
import {entityFieldIds, entityTypes, findField, isBorrowedField, newEntryFieldIds} from './entity-config';

describe('newEntryFieldIds', () => {
  it('is the short set the new word dialog starts with', () => {
    expect(newEntryFieldIds()).toEqual(['lexemeForm', 'citationForm', 'gloss', 'definition', 'partOfSpeechId']);
  });
});

describe('findField', () => {
  it('finds a field only on its own entity', () => {
    expect(findField('sense', 'gloss')?.text).toEqual({ws: 'analysis', rich: false});
    expect(findField('entry', 'gloss')).toBeUndefined();
  });

  it.each(['fromTheFuture', '$label', 'constructor'])('gives nothing for %s', (id) => {
    expect(findField('entry', id)).toBeUndefined();
  });
});

it('field ids are unique across entities, so an id alone says which field it is', () => {
  const ids = entityTypes.flatMap(type => (entityFieldIds(type) as string[]).filter(id => !isBorrowedField(type, id)));
  expect(new Set(ids).size).toBe(ids.length);
});
