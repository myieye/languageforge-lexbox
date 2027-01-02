import {expect, it} from 'vitest';
import type {CustomField} from '../custom-fields';
import {moveTicked, rowsInOrder, tickedInOrder} from './custom-field-order';

const [a, b, c, d] = ['a', 'b', 'c', 'd'].map((id) => ({fieldId: `custom-${id}`, label: id}) as CustomField);

it('shows the saved order first, then the others', () => {
  expect(rowsInOrder([a, b, c, d], ['gloss', 'custom-d', 'custom-gone', 'custom-b'])).toEqual([d, b, a, c]);
});

it('moves ticked rows among themselves', () => {
  expect(moveTicked([d, a, b, c], ['custom-b', 'custom-d'])).toEqual([b, a, d, c]);
});

it('keeps what the view says about a field', () => {
  const items = [{fieldId: 'custom-a', isReadOnly: true}, {fieldId: 'custom-b'}, {fieldId: 'custom-c', isReadOnly: true}];
  expect(tickedInOrder(items, [d, b, a, c], (row) => row !== c)).toEqual([{fieldId: 'custom-d'}, {fieldId: 'custom-b'}, {fieldId: 'custom-a', isReadOnly: true}]);
});

it('keeps ids it has no row for', () => {
  const items = [{fieldId: 'gloss'}, {fieldId: 'custom-b'}, {fieldId: 'custom-gone'}, {fieldId: 'fromTheFuture'}];
  expect(tickedInOrder(items, [a, b, c], (row) => row !== c).map(({fieldId}) => fieldId))
    .toEqual(['gloss', 'custom-gone', 'fromTheFuture', 'custom-a', 'custom-b']);
});
