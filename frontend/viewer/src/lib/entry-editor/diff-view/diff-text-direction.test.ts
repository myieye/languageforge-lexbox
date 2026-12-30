import {flushSync, mount, unmount} from 'svelte';
import {afterEach, expect, it, vi} from 'vitest';
import {WritingSystemType, type IMultiString, type IWritingSystem} from '$lib/dotnet-types';
import DiffMultiString from './DiffMultiString.svelte';

vi.mock('$project/data', () => ({useWritingSystemService: () => ({getWritingSystem: () => undefined})}));
vi.mock('./DiffAudio.svelte', () => ({default: () => {}})); // needs matchMedia, which jsdom doesn't have

let app: ReturnType<typeof mount> | undefined;
afterEach(async () => {
  if (app) await unmount(app);
  app = undefined;
  document.body.innerHTML = '';
});

const mixed = 'كتاب is a book.';

/** The direction of the text in each writing system, a hidden one too */
function directions(before: string | undefined, after: string): (string | null)[] {
  const ws = (wsId: string) => ({wsId, name: wsId, abbreviation: wsId, isAudio: false, type: WritingSystemType.Analysis}) as IWritingSystem;
  const texts = (text?: string): IMultiString => text ? {en: text, ur: text, hidden: text} : {};
  app = mount(DiffMultiString, {target: document.body, props: {before: texts(before), after: texts(after), writingSystems: [ws('en'), ws('ur')]}});
  flushSync();
  return [...document.querySelectorAll('[dir]')].map(el => el.getAttribute('dir'));
}

it.each([['added', undefined, ['ltr', 'rtl', 'auto']], ['changed', 'old', ['ltr', 'rtl', 'auto']], ['unchanged', mixed, ['ltr', 'rtl']]])(
  'a text that was %s has the direction of its writing system', (_, before, expected) => {
    expect(directions(before, mixed)).toEqual(expected);
  });
