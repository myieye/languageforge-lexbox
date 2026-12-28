import {describe, expect, it} from 'vitest';
import type {IChangeEntity} from '$lib/dotnet-types';
import {isMerge, mergedEntryIdOf} from './merge-change';

/* eslint-disable @typescript-eslint/naming-convention -- as the backend sends it */
const change = ($type: string) => ({index: 0, commitId: 'c', entityId: 'source', change: {$type, IntoId: 'target'}}) as unknown as IChangeEntity;
const types = ['Merge:Entry', 'Merge:Sense', 'UndoMerge:Entry', 'UndoMerge:Sense', 'DeleteWithMerged:Entry', 'delete:Entry'];

describe('isMerge', () => {
  it('tells a merge from its undo and from a delete', () => {
    expect(types.filter(type => isMerge(change(type)))).toEqual(['Merge:Entry', 'Merge:Sense']);
    expect(isMerge(undefined)).toBe(false);
  });
});

describe('mergedEntryIdOf', () => {
  it('finds the word that goes', () => {
    expect(types.map(type => mergedEntryIdOf(change(type)))).toEqual(['source', undefined, undefined, undefined, undefined, undefined]);
  });
});
