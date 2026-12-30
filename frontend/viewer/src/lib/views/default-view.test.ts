import {describe, expect, it} from 'vitest';
import {choiceToKeepAtOpening, choiceToStore, viewAtOpening} from './default-view';
import {BUILT_IN_VIEWS, FW_CLASSIC_VIEW, FW_LITE_VIEW, type View} from './view-data';

const custom: View = {...FW_LITE_VIEW, id: '5f0c1f0e-7f39-4d5e-8a55-0d3f5a0c9b11', name: 'Custom'};
const views: View[] = [...BUILT_IN_VIEWS, custom];
const LITE = FW_LITE_VIEW.id;
const CLASSIC = FW_CLASSIC_VIEW.id;

describe('viewAtOpening', () => {
  it.each([
    ['own choice', CLASSIC, custom.id, CLASSIC],
    ['own choice of Lite', LITE, CLASSIC, LITE],
    ['default', '', custom.id, custom.id],
    ['default, when the chosen view is gone', 'gone', CLASSIC, CLASSIC],
    ['Lite, when nothing is set', '', null, LITE],
    ['Lite, when the default is gone or from a later version', '', 'gone', LITE],
    ['Lite, when both are gone', 'gone', 'gone too', LITE],
    ['Lite, when the default is not known', '', undefined, LITE],
  ])('shows the %s', (_, own, defaultId, expected) => {
    expect(viewAtOpening(views, own, defaultId).id).toBe(expected);
  });
});

describe('choiceToStore', () => {
  it('stores another view than the default', () => {
    expect(choiceToStore(views, LITE, CLASSIC)).toBe(LITE);
    expect(choiceToStore(views, custom.id, null)).toBe(custom.id);
  });

  it('stores nothing for the view people get anyway', () => {
    expect(choiceToStore(views, CLASSIC, CLASSIC)).toBe('');
    expect(choiceToStore(views, LITE, null)).toBe('');
    expect(choiceToStore(views, LITE, 'gone')).toBe('');
  });

  it('keeps the pick when the default changed since the project was opened', () => {
    const [atOpening, newest] = [CLASSIC, custom.id];
    const stored = choiceToStore(views, atOpening, newest);
    expect(viewAtOpening(views, stored, newest).id).toBe(CLASSIC);
  });

  // a FieldWorks project shares the stored choice with the Lexbox project of the same code
  it('never drops a pick when the default is not known', () => {
    expect(choiceToStore(views, LITE, undefined)).toBe(LITE);
  });
});

describe('choiceToKeepAtOpening', () => {
  it('forgets an old Lite as long as there is no default', () => {
    expect(choiceToKeepAtOpening(LITE, null)).toBe('');
  });

  it('keeps every other choice', () => {
    expect(choiceToKeepAtOpening(LITE, CLASSIC)).toBe(LITE);
    expect(choiceToKeepAtOpening(LITE, undefined)).toBe(LITE);
    expect(choiceToKeepAtOpening(CLASSIC, null)).toBe(CLASSIC);
    expect(choiceToKeepAtOpening('gone', null)).toBe('gone');
  });
});
