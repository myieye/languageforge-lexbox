import {describe, expect, it} from 'vitest';

import {applyEdit, changedTexts, keepStart, mergeEdit, mergeEdits, undoEdits} from './merge-edit';

type Sense = {id: string; gloss: Record<string, string>; exampleSentences?: {id: string; sentence: object}[]};
type Entry = {id: string; note: Record<string, object>; senses: Sense[]};

function rich(text: string) {
  return {spans: [{text, ws: 'en'}]};
}

function entry(...glosses: string[]): Entry {
  return {id: 'e', note: {}, senses: glosses.map((gloss) => ({id: gloss[0], gloss: {en: gloss}}))};
}

describe('mergeEdit', () => {
  it('redoes an edit beside changes in other fields, senses and the order', () => {
    const current = {...entry('b', 'a elsewhere', 'new'), note: {en: rich('elsewhere')}};
    const {merged, conflicts} = mergeEdit(entry('a', 'b'), entry('a', 'b typed', 'c added'), current);
    expect(merged.senses.map((s) => s.gloss.en)).toEqual(['b typed', 'a elsewhere', 'c added', 'new']);
    expect(merged.note).toEqual({en: rich('elsewhere')});
    expect(conflicts).toEqual([]);
  });

  it('leaves out a field that was changed elsewhere too, even if the text occurs in another field', () => {
    const {merged, conflicts} = mergeEdit(entry('a', 'b'), entry('a typed', 'b'), entry('a elsewhere', 'b', 'a typed'));
    expect(merged).toEqual(entry('a elsewhere', 'b', 'a typed'));
    expect(conflicts).toEqual([{texts: ['a typed'], deleted: false}]);
  });

  it('does not bring back a sense that was deleted', () => {
    expect(mergeEdit(entry('a', 'b', 'c'), entry('a', 'b typed', 'c'), entry('a')))
      .toEqual({merged: entry('a'), conflicts: [{texts: ['b typed'], deleted: true}]});
  });

  it('redoes a deletion unless the sense was changed elsewhere', () => {
    expect(mergeEdit(entry('a', 'b', 'c'), entry('a'), entry('a', 'b', 'c elsewhere')).merged).toEqual(entry('a', 'c elsewhere'));
  });

  it('redoes a new order, or reports it if the order changed elsewhere too', () => {
    expect(mergeEdit(entry('a', 'b', 'c'), entry('c', 'a', 'b'), entry('a', 'b typed', 'c')).merged).toEqual(entry('c', 'a', 'b typed'));
    expect(mergeEdit(entry('a', 'b', 'c'), entry('c', 'a', 'b'), entry('b', 'a', 'c')))
      .toEqual({merged: entry('b', 'a', 'c'), conflicts: [{texts: [], deleted: false}]});
  });

  it('redoes a new order when a sense was added or deleted elsewhere', () => {
    expect(mergeEdit(entry('a', 'b', 'c'), entry('c', 'a', 'b'), entry('a', 'c', 'new')))
      .toEqual({merged: entry('c', 'a', 'new'), conflicts: []});
  });

  it('leaves a sense that was added elsewhere where it is when it redoes a new order', () => {
    expect(mergeEdit(entry('a', 'b', 'c'), entry('c', 'a', 'b'), entry('new', 'a', 'b', 'c')))
      .toEqual({merged: entry('new', 'c', 'a', 'b'), conflicts: []});
    expect(mergeEdit(entry('a', 'b', 'c'), entry('c', 'a', 'b'), entry('a', 'new', 'b', 'c')).merged).toEqual(entry('c', 'new', 'a', 'b'));
  });

  it('reports a removed component that is still there because its sense moved to another entry', () => {
    const before = {id: 'e', components: [{complexFormEntryId: 'e', componentEntryId: 'old', componentSenseId: 's'}]};
    const moved = {id: 'e', components: [{...before.components[0], componentEntryId: 'new'}]};
    expect(mergeEdit<object>(before, {id: 'e', components: []}, moved)).toEqual({merged: moved, conflicts: [{texts: [], deleted: false}]});
  });

  it('keeps and reports a deleted sense that was changed elsewhere when the rest got a new order', () => {
    expect(mergeEdit(entry('a', 'b', 'c'), entry('c', 'a'), entry('a', 'b elsewhere', 'c')))
      .toEqual({merged: entry('c', 'b elsewhere', 'a'), conflicts: [{texts: [], deleted: false}]});
  });

  it('replaces a field that was cleared before, which the backend stores as missing', () => {
    const cleared = {...entry(), note: {en: {spans: []}}, senses: [{id: 'a', gloss: {en: ''}}]};
    const typed = {...entry(), note: {en: rich('note')}, senses: [{id: 'a', gloss: {en: 'typed'}}]};
    const stored = {...entry(), note: {}, senses: [{id: 'a', gloss: {}}]};
    expect(mergeEdit<Entry>(cleared, typed, stored)).toEqual({merged: typed, conflicts: []});
  });

  it('finds nothing left to do when the edit is already there, however accents are encoded', () => {
    const current: Entry = {...entry(), note: {en: rich('e\u0301')}};
    const result = mergeEdit(entry(), {...entry(), note: {en: rich('\u00e9')}}, current);
    expect(result).toEqual({merged: current, conflicts: []});
    expect(result.merged).toBe(current);
  });

  it('recognises a component that was added already, though the backend does not return its id', () => {
    const link = {complexFormEntryId: 'e', componentEntryId: 'other', componentSenseId: undefined};
    const before = {id: 'e', components: []};
    const after = {id: 'e', components: [{...link, id: 'made up', componentHeadword: 'other'}]};
    const current = {id: 'e', components: [{...link, componentHeadword: 'other', componentSenseId: null}]};
    expect(mergeEdit<object>(before, after, current)).toEqual({merged: current, conflicts: []});
    expect(mergeEdit<object>(after, before, current)).toEqual({merged: before, conflicts: []});
  });

  it('recognises a variant by what it links, and merges its types', () => {
    const link = {variantEntryId: 'v', mainEntryId: 'e', hideMinorEntry: false, comment: {}, types: [{id: 'unspecified'}]};
    const other = {...link, variantEntryId: 'w'};
    // FieldWorks gives every link the same empty id
    const [mine, stored] = [{...link, id: 'made up'}, {...link, id: '0', variantHeadword: 'v'}];
    const otherStored = {...other, id: '0'};
    function entryWith(...variants: object[]) {
      return {id: 'e', variants};
    }

    const added = mergeEdit<object>(entryWith(otherStored), entryWith(otherStored, mine), entryWith(otherStored, stored));
    expect(added).toEqual({merged: entryWith(otherStored, stored), conflicts: []});

    const typed = {...mine, types: [{id: 'plural'}]};
    const changed = mergeEdit<object>(entryWith(otherStored, mine), entryWith(otherStored, typed), entryWith(otherStored, {...stored, hideMinorEntry: true}));
    expect(changed).toEqual({merged: entryWith(otherStored, {...stored, hideMinorEntry: true, types: [{id: 'plural'}]}), conflicts: []});

    const removed = mergeEdit<object>(entryWith(otherStored, mine), entryWith(otherStored), entryWith(otherStored, stored));
    expect(removed).toEqual({merged: entryWith(otherStored), conflicts: []});
  });

  it('unticks a type and removes a link though the backend lists the types in another order', () => {
    function entryWith(...types: object[]) {
      return {id: 'e', variants: [{id: 'l', variantEntryId: 'v', mainEntryId: 'e', hideMinorEntry: false, comment: {}, types}]};
    }
    const before = entryWith({id: 'plural'}, {id: 'free'});
    const stored = entryWith({id: 'free'}, {id: 'plural'});
    for (const after of [entryWith({id: 'plural'}), {id: 'e', variants: []}])
      expect(mergeEdit<object>(before, after, stored)).toEqual({merged: after, conflicts: []});
  });

  it('follows a variant whose sense moved to another entry', () => {
    const link = {id: 'l', variantEntryId: 'e', mainEntryId: 'old', mainSenseId: 's', hideMinorEntry: false, comment: {}, types: [{id: 'plural'}]};
    function entryWith(...variantOf: object[]) {
      return {id: 'e', variantOf};
    }
    const moved = {...link, mainEntryId: 'new'};
    const types = [{id: 'free'}];
    expect(mergeEdit<object>(entryWith(link), entryWith({...link, types}), entryWith(moved)))
      .toEqual({merged: entryWith({...moved, types}), conflicts: []});
    expect(mergeEdit<object>(entryWith(link), entryWith(), entryWith(moved)))
      .toEqual({merged: entryWith(moved), conflicts: [{texts: [], deleted: false}]});
  });

  it('reports everything when the entry is gone', () => {
    expect(mergeEdit<Entry | undefined>(entry('a'), entry('a typed'), undefined))
      .toEqual({merged: undefined, conflicts: [{texts: ['a typed'], deleted: false}]});
  });
});

it('mergeEdit does not put a custom text beside one from elsewhere when its language changed, as the backend would refuse the whole entry', () => {
  const custom = (gloss: string, texts: object) => ({...entry(gloss), customFields: {texts: {field: texts}}});
  const [before, after] = [custom('a', {seh: rich('old')}), custom('a typed', {en: rich('typed')})];
  expect(mergeEdit<object>(before, after, custom('a', {seh: rich('elsewhere')})))
    .toEqual({merged: custom('a typed', {seh: rich('elsewhere')}), conflicts: [{texts: ['typed'], deleted: false}]});
  expect(mergeEdit<object>(before, after, before)).toEqual({merged: after, conflicts: []});
});

describe('mergeEdits', () => {
  it('does not report a text that a later edit replaced, or whose sense it deleted', () => {
    // The second edit was made after a change from elsewhere was shown, so it doesn't start where the first ended
    const typed = {before: entry('a', 'b'), after: entry('a first', 'b typed')};
    const later = {before: entry('a first', 'b typed', 'elsewhere'), after: entry('a second', 'elsewhere')};
    expect(mergeEdits([typed, later], entry('a', 'b', 'elsewhere')))
      .toEqual({merged: entry('a second', 'elsewhere'), conflicts: []});
  });

  it('still reports a text that was replaced elsewhere before the user edited the field again', () => {
    const typed = {before: entry('a'), after: entry('a typed')};
    const later = {before: entry('a elsewhere'), after: entry('a second')};
    expect(mergeEdits([typed, later], entry('a elsewhere')))
      .toEqual({merged: entry('a second'), conflicts: [{texts: ['a typed'], deleted: false}]});
  });

  it('reports only what differs of an added sense that is there already', () => {
    const added = {before: entry(), after: {...entry(), senses: [{id: 's', gloss: {en: 'mine'}, exampleSentences: [{id: 'x', sentence: {en: rich('example')}}]}]}};
    const current = {...entry(), senses: [{...added.after.senses[0], gloss: {en: 'elsewhere'}}]};
    expect(mergeEdits<Entry>([added], current)).toEqual({merged: current, conflicts: [{texts: ['mine'], deleted: false}]});
  });

  it('does not report an added sense that is there already as it was typed', () => {
    const added = {before: entry(), after: entry('a')};
    const current = {...entry('a', 'elsewhere')};
    expect(mergeEdits<Entry>([added], current)).toEqual({merged: current, conflicts: []});
  });

  it('does not bring back what was cleared elsewhere in an added sense that is there already', () => {
    const sense = {id: 's', gloss: {en: 'gloss'}, partOfSpeech: {id: 'noun'}, exampleSentences: [{id: 'x', sentence: {en: rich('example')}}]};
    const added = {before: entry(), after: {...entry(), senses: [sense]}};
    const current = {...entry(), senses: [{id: 's', gloss: {en: 'gloss'}, partOfSpeech: undefined, exampleSentences: []}]};
    expect(mergeEdits<Entry>([added], current)).toEqual({merged: current, conflicts: [{texts: ['example'], deleted: false}]});
  });
});

describe('keepStart', () => {
  it('keeps what a text was typed on, and takes over the rest', () => {
    const before = entry('a', 'b', 'gone');
    const shown = {...entry('c', 'b typed', 'a elsewhere'), note: {en: rich('typed')}};
    const current = {...entry('c', 'b elsewhere', 'a elsewhere'), note: {en: rich('elsewhere'), fr: rich('français')}};
    shown.note = {...current.note, en: rich('typed')};
    expect(keepStart<Entry>(before, shown, current)).toEqual({...entry('c', 'b', 'a elsewhere'), note: {en: undefined, fr: rich('français')}});
  });

  it('keeps a text that was taken back, or removed elsewhere', () => {
    expect(keepStart(entry('a'), entry('a'), entry('a elsewhere'))).toEqual(entry('a'));
    const without = {id: 'e', note: {}, senses: [{id: 'a', gloss: {}}]};
    expect(keepStart<Entry>(entry('a'), entry('a typed'), without)).toEqual(entry('a'));
  });

  it('leaves lists as they are now, as toggles are redone on them', () => {
    const [noun, verb, mine] = [{id: 'noun'}, {id: 'verb'}, {id: 'mine'}];
    expect(keepStart({list: [noun]}, {list: [verb, mine]}, {list: [verb]})).toEqual({list: [verb]});
  });
});

it('undoEdits takes back edits in a row, but not where something was changed after them', () => {
  const edits = [{before: entry('a', 'b'), after: entry('a2', 'b')}, {before: entry('a2', 'b'), after: entry('a3', 'b3', 'new')}];
  expect(undoEdits(edits, entry('a3', 'b4', 'new'))).toEqual(entry('a', 'b4'));
  expect(undoEdits(edits.toReversed(), entry('a3', 'b4', 'new'))).toEqual(entry('a', 'b4'));
});

describe('applyEdit', () => {
  it('stores what the edit changed, over what changed since, and keeps the rest', () => {
    const current = {...entry('a elsewhere', 'b elsewhere', 'c elsewhere', 'new'), note: {en: rich('elsewhere')}};
    expect(applyEdit(entry('a', 'b', 'c'), entry('a typed', 'b', 'd added'), current))
      .toEqual({...entry('a typed', 'b elsewhere', 'd added', 'new'), note: {en: rich('elsewhere')}});
  });

  it('does not bring back what was deleted since', () => {
    expect(applyEdit(entry('a', 'b'), entry('a typed', 'b typed'), entry('a'))).toEqual(entry('a typed'));
  });

  it('clears a text that was changed since', () => {
    expect(applyEdit(entry('a'), {...entry(), senses: [{id: 'a', gloss: {}}]}, entry('a elsewhere')).senses[0].gloss.en).toBeUndefined();
  });
});

it('changedTexts finds typed texts, without ids, linked items or cleared fields', () => {
  const before = {...entry('a', 'b'), publishIn: []};
  const after = {
    ...entry('a', ''), note: {en: rich('note')}, publishIn: [{id: 'p', name: {en: 'Main'}}], variants: [{id: 'l', variantEntryId: 'v', mainEntryId: 'a', types: [], variantHeadword: 'linked'}],
    senses: [{id: 'a', gloss: {en: ''}}, {id: 'c', gloss: {en: 'c'}, exampleSentences: [{id: 'x', sentence: {en: rich('example')}}]}],
  };
  expect(changedTexts(before, after).sort()).toEqual(['c', 'example', 'note']);
});

it('changedTexts finds texts in Indonesian, whose code is "id"', () => {
  expect(changedTexts({...entry('a')}, {...entry(), senses: [{id: 'a', gloss: {en: 'a', id: 'air'}}]})).toEqual(['air']);
});
