import {expect, it} from 'vitest';
import {isEqualForm, isSameForm} from './allomorph-forms';

it.each([
  [{en: 'a'}, {en: 'a'}, true],
  [{en: 'caf\u00e9'}, {en: 'cafe\u0301'}, true],
  [{en: 'a', fr: 'b'}, {en: 'a'}, true],
  [{en: 'a', fr: 'b'}, {en: 'a', fr: 'c'}, false],
  [{en: 'a'}, {fr: 'a'}, false],
  [{}, {}, false],
])('isSameForm: %j and %j: %s', (a, b, same) => {
  expect(isSameForm(a, b)).toBe(same);
});

it.each([
  [{en: 'caf\u00e9'}, {en: 'cafe\u0301', fr: ''}, true],
  [{en: 'a'}, {en: 'a', fr: 'b'}, false],
  [{en: 'a'}, {en: 'b'}, false],
])('isEqualForm: %j and %j: %s', (a, b, equal) => {
  expect(isEqualForm(a, b)).toBe(equal);
  expect(isEqualForm(b, a)).toBe(equal);
});
