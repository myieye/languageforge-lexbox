import {afterEach, beforeEach, describe, expect, it, vi} from 'vitest';

import type {ReplacedText} from '$lib/entry-editor/replaced-texts';
import {ReplacedTextFields} from './replaced-text-fields';

const replaced: ReplacedText = {subjectId: 'sense', fieldId: 'gloss', wsId: 'en', own: 'mine', text: 'theirs'};

describe('ReplacedTextFields', () => {
  const fields = new ReplacedTextFields();
  const tell = vi.fn<(texts: ReplacedText[]) => void>();
  const told = () => tell.mock.calls.flatMap(([texts]) => texts);
  const field = (since: number | undefined, isShown = true) => ({
    isFor: () => true,
    show: () => since,
    isShown: () => isShown,
  });
  let remove: (() => void) | undefined;

  beforeEach(() => void vi.useFakeTimers());
  afterEach(() => {
    vi.useRealTimers();
    tell.mockClear();
  });

  it('tells what no field can show', () => {
    fields.show([replaced], tell);
    remove = fields.add(field(undefined));
    fields.show([replaced], tell);
    remove();
    expect(told()).toEqual([replaced, replaced]);
  });

  it('tells what was gone before anybody could read it, but not what was there for long', () => {
    remove = fields.add(field(Date.now()));
    fields.show([replaced], tell);
    vi.advanceTimersByTime(1000);
    expect(told()).toEqual([]);
    remove();
    expect(told()).toEqual([replaced]);

    remove = fields.add(field(Date.now()));
    fields.show([replaced], tell);
    vi.advanceTimersByTime(6000);
    remove();
    remove = fields.add(field(Date.now(), false)); // the text was changed since
    fields.show([replaced], tell);
    remove();
    expect(told()).toEqual([replaced]);
  });
});
