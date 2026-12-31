import {afterEach, beforeEach, describe, expect, it, vi} from 'vitest';

import {FwLitePlatform} from '$lib/dotnet-types/generated-types/FwLiteShared/FwLitePlatform';
import {forgetDrafts, hasDrafts} from '$lib/utils/try-storage';
import {Drafts} from './drafts.svelte';

describe('Drafts', () => {
  beforeEach(() => {
    sessionStorage.clear();
    localStorage.clear();
  });
  afterEach(() => vi.unstubAllGlobals());

  it.each([
    [FwLitePlatform.Android, 'text'],
    [FwLitePlatform.iOS, 'text'],
    [FwLitePlatform.Windows, undefined],
  ])('in the %s app that was closed: %s', (os, expected) => {
    // eslint-disable-next-line @typescript-eslint/naming-convention
    vi.stubGlobal('lexbox', {ServiceProvider: {tryGetService: () => ({os})}});
    const open = (user: string) => new Drafts<string>('draft-task:crdt:one', () => user);
    open('one').set('a', 'text');
    sessionStorage.clear();
    expect(open('one').get('a')).toBe(expected);
    expect(open('two').get('a')).toBeUndefined();
    expect(hasDrafts('crdt:one')).toBe(!!expected);
    forgetDrafts('crdt:one');
    expect(open('one').get('a')).toBeUndefined();
  });

  it('come back after a reload, in the order they were changed', () => {
    const drafts = new Drafts<string>('test');
    drafts.set('a', 'first');
    drafts.set('b', 'second');
    drafts.set('a', 'changed');
    const reloaded = new Drafts<string>('test');
    expect(reloaded.get('b')).toBe('second');
    expect(reloaded.newestFirst).toEqual(['changed', 'second']);
    reloaded.delete('a');
    expect(new Drafts<string>('test').newestFirst).toEqual(['second']);
  });

  it('do not turn up in another project', () => {
    new Drafts<string>('one').set('a', 'text');
    expect(new Drafts<string>('two').get('a')).toBeUndefined();
  });

  it('are gone with their project', () => {
    const [deleted, unsaved, ...others] =
      ['draft-task:crdt:one:', 'unsaved-entry:crdt:one:id', 'draft-task:fwdata:one:', 'draft-task:crdt:one-two:', 'other'];
    for (const key of [deleted, unsaved, ...others]) sessionStorage.setItem(key, '[["a", "text"]]');
    expect(hasDrafts('crdt:one')).toBe(true);
    forgetDrafts('crdt:one');
    expect(hasDrafts('crdt:one')).toBe(false);
    expect(Object.keys(sessionStorage).sort()).toEqual(others.sort());
  });

  it('are only text when there is some', () => {
    const drafts = new Drafts<string>('draft-task:crdt:one');
    drafts.set('a', 'text');
    expect(hasDrafts('crdt:one')).toBe(true);
    drafts.delete('a');
    expect(hasDrafts('crdt:one')).toBe(false);
  });

  it('are kept apart by user, who can be known later', () => {
    let user: string | undefined;
    const open = () => new Drafts<string>('test', () => user);
    const drafts = open();
    drafts.set('a', 'before signing in');
    user = 'one';
    expect(drafts.newestFirst).toEqual(['before signing in']);
    drafts.set('b', 'one');
    user = 'two';
    expect(drafts.newestFirst).toEqual([]);
    expect(open().newestFirst).toEqual([]);
    open().set('b', 'two');
    user = 'one';
    expect(drafts.newestFirst).toEqual(['one', 'before signing in']);
    expect(open().newestFirst).toEqual(['one', 'before signing in']);
  });

  it('show a change also where they were first read', () => {
    sessionStorage.setItem('test:', '[["a", "text"]]');
    const drafts = new Drafts<string>('test');
    const stop = $effect.root(() => {
      const shown = $derived(drafts.get('a'));
      expect(shown).toBe('text');
      drafts.set('a', 'changed');
      expect(shown).toBe('changed');
      drafts.delete('a');
      expect(shown).toBeUndefined();
    });
    stop();
  });

  it('work without storage', () => {
    sessionStorage.setItem('test:', 'not json');
    const drafts = new Drafts<string>('test');
    drafts.set('a', 'text');
    expect(drafts.get('a')).toBe('text');
  });
});
