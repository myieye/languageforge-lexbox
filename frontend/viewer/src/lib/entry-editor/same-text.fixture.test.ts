// The same cases run against the backend in MiniLcm.Tests/SameTextFixtureTests.cs
import {describe, expect, it} from 'vitest';

import {mergeEdit} from './merge-edit';
import cases from './same-text.fixture.json';

type Case = {name: string; before: object; after: object; current: object; refused: boolean; viewerDiffers?: string};

describe('mergeEdit agrees with what the backend refuses to replace (shared fixture)', () => {
  it.each(cases as Case[])('$name', ({before, after, current, refused, viewerDiffers}) => {
    const {conflicts} = mergeEdit(before, after, current);
    // a known difference is asserted too, so that closing it is noticed
    expect(conflicts.length > 0).toBe(viewerDiffers ? !refused : refused);
  });
});
