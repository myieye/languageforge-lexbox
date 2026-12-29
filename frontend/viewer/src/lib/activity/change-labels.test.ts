import {describe, expect, it} from 'vitest';
import type {IChangeContext, IChangeEntity} from '$lib/dotnet-types';
import {knownChangeTypes} from '$lib/dotnet-types/generated-types/LcmCrdt/ChangeType';
import {FW_CLASSIC_VIEW, FW_LITE_VIEW} from '$lib/views/view-data';
import {pt} from '$lib/views/view-text';
import {changeLabel, changeTypeLabel, UNKNOWN_CHANGE} from './change-labels';

const views = [FW_LITE_VIEW, FW_CLASSIC_VIEW];

function change(payload: object): IChangeEntity {
  return {index: 0, commitId: 'c', entityId: 'e', authoredModelVersion: 1, change: {entityId: 'e', ...payload}};
}
function context(entityType: string, previousSnapshot?: object, snapshot?: object): IChangeContext {
  return {commitId: 'c', changeIndex: 0, changeName: '', entityType, affectedEntries: [], previousSnapshot, snapshot} as unknown as IChangeContext;
}

describe('changeTypeLabel', () => {
  it('names every change type the backend has', () => {
    expect(knownChangeTypes.filter((type) => changeTypeLabel(type) === UNKNOWN_CHANGE), 'add these to change-labels.ts').toEqual([]);
  });

  it('gives no two types the same name, so the filter never shows one twice', () => {
    for (const view of views) {
      const labels = knownChangeTypes.map((type) => pt(changeTypeLabel(type), view));
      expect(labels.filter((label, i) => labels.indexOf(label) !== i)).toEqual([]);
    }
  });

  it('uses the words of the view', () => {
    // a reversal entry isn't a word of the dictionary
    expect(knownChangeTypes.map((type) => pt(changeTypeLabel(type), FW_LITE_VIEW).replace(/reversal entr(y|ies)/, '')).filter((label) => /\b(entry|entries|senses?)\b/i.test(label))).toEqual([]);
    expect(knownChangeTypes.map((type) => pt(changeTypeLabel(type), FW_CLASSIC_VIEW)).filter((label) => /\b(words?|meanings?)\b/i.test(label))).toEqual([]);
  });

  it('says so when a newer version made the change', () => {
    expect(changeTypeLabel('CreateVariantChange')).toBe(UNKNOWN_CHANGE);
    expect(changeTypeLabel('constructor')).toBe(UNKNOWN_CHANGE);
    expect(changeTypeLabel('')).toBe(UNKNOWN_CHANGE);
  });
});

describe('changeLabel', () => {
  it('says which way a conversation went, as a number or a name', () => {
    for (const [status, label] of [[1, 'Resolve conversation'], ['Closed', 'Resolve conversation'], [0, 'Reopen conversation'], ['Open', 'Reopen conversation']])
      expect(changeLabel(change({$type: 'SetCommentThreadStatusChange', status}), context('CommentThread'))).toBe(label);
  });

  it('calls bringing a deleted entry back a restore, whatever the change', () => {
    const deleted = {deletedAt: '2026-01-01'};
    for (const $type of ['CreateEntryChange', 'jsonPatch:Entry']) {
      expect(pt(changeLabel(change({$type}), context('Entry', deleted, {})), FW_LITE_VIEW)).toBe('Restore word');
      expect(pt(changeLabel(change({$type}), context('Entry', deleted, deleted)), FW_LITE_VIEW)).not.toBe('Restore word');
      expect(pt(changeLabel(change({$type}), context('Entry', undefined, {})), FW_LITE_VIEW)).not.toBe('Restore word');
    }
    expect(pt(changeLabel(change({$type: 'UndoMerge:Entry'}), context('Entry', deleted, {})), FW_LITE_VIEW)).toBe('Undo a merge of words');
  });
});
