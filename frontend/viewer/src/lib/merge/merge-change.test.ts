import {describe, expect, it} from 'vitest';
import type {IChangeEntity} from '$lib/dotnet-types';
import {mergedEntryOf} from './merge-change';

const change = (entityId: string, body: object) => ({index: 0, commitId: 'c', entityId, change: body}) as unknown as IChangeEntity;

describe('mergedEntryOf', () => {
  it('finds both words from either change of a merge', () => {
    const words = {mergedId: 'source', intoId: 'target'};
    /* eslint-disable @typescript-eslint/naming-convention -- as the backend sends it */
    expect(mergedEntryOf(change('source', {'$type': 'Merge:Entry', IntoId: 'target'}), true)).toEqual(words);
    expect(mergedEntryOf(change('target', {'$type': 'TakeMerged:Entry', FromId: 'source'}), true)).toEqual(words);
    expect(mergedEntryOf(change('target', {'$type': 'TakeMerged:Sense', FromId: 'source'}), true)).toBeUndefined();
    expect(mergedEntryOf(change('target', {'$type': 'Repoint:Sense', FromId: 'source', IntoId: 'target'}), true)).toBeUndefined();
    expect(mergedEntryOf(change('source', {'$type': 'Merge:Entry', IntoId: 'target'}), false)).toEqual(words);
    expect(mergedEntryOf(change('target', {'$type': 'TakeMerged:Entry', FromId: 'source'}), false)).toBeUndefined();
    /* eslint-enable @typescript-eslint/naming-convention */
  });
});
