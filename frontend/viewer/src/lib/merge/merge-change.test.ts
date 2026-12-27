import {describe, expect, it} from 'vitest';
import type {IChangeEntity} from '$lib/dotnet-types';
import {mergedEntryIdOf} from './merge-change';

const change = (entityId: string, body: object) => ({index: 0, commitId: 'c', entityId, change: body}) as unknown as IChangeEntity;

describe('mergedEntryIdOf', () => {
  it('finds the word that goes from either change of a merge', () => {
    /* eslint-disable @typescript-eslint/naming-convention -- as the backend sends it */
    expect(mergedEntryIdOf(change('source', {'$type': 'Merge:Entry', IntoId: 'target'}))).toBe('source');
    expect(mergedEntryIdOf(change('target', {'$type': 'TakeMerged:Entry', FromId: 'source'}))).toBe('source');
    expect(mergedEntryIdOf(change('target', {'$type': 'TakeMerged:Sense', FromId: 'source'}))).toBeUndefined();
    expect(mergedEntryIdOf(change('target', {'$type': 'Repoint:Sense', FromId: 'source', IntoId: 'target'}))).toBeUndefined();
    /* eslint-enable @typescript-eslint/naming-convention */
  });
});
