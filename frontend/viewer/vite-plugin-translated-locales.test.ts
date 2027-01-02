import {describe, expect, it} from 'vitest';

import {translatedShare} from './vite-plugin-translated-locales';

describe('translatedShare', () => {
  const source = {a: {translation: 'A'}, b: {translation: 'B'}, c: {translation: 'C'}, d: {translation: 'D'}, old: {obsolete: true}};

  it('counts the source language itself as complete', () => {
    expect(translatedShare(source, source)).toBe(1);
  });

  it('counts empty and missing texts as untranslated', () => {
    expect(translatedShare(source, {a: {translation: 'x'}, b: {translation: ''}, c: {translation: 'z'}})).toBe(0.5);
  });

  it('ignores texts the app no longer has', () => {
    expect(translatedShare(source, {a: {translation: 'x'}, old: {translation: 'y', obsolete: true}, older: {translation: 'z'}})).toBe(0.25);
  });
});
