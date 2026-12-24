import {beforeEach, describe, expect, it} from 'vitest';

import {Drafts} from './drafts.svelte';

describe('Drafts', () => {
  beforeEach(() => sessionStorage.clear());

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

  it('work without storage', () => {
    sessionStorage.setItem('test', 'not json');
    const drafts = new Drafts<string>('test');
    drafts.set('a', 'text');
    expect(drafts.get('a')).toBe('text');
  });
});
