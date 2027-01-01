import {expect, it} from 'vitest';
import {deletionNote} from './deletion-note';

it('only says that a deletion is final where there is no history to restore it from', () => {
  expect(deletionNote({history: true})).toBeUndefined();
  expect(deletionNote({history: false})).toBe("This can't be undone in this project.");
  expect(deletionNote({})).toBe("This can't be undone in this project.");
});
