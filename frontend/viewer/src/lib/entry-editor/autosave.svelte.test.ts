import {flushSync} from 'svelte';
import {afterEach, beforeEach, describe, expect, it, vi} from 'vitest';

import {Autosave} from './autosave.svelte';

type Word = {id: string; lexeme: string; gloss: string};

const original: Word = {id: 'word', lexeme: 'lexeme', gloss: 'gloss'};

function connection(state: 'lost' | 'restored') {
  window.dispatchEvent(new Event(`fwlite-connection-${state}`));
}

describe('Autosave', () => {
  let saved: Word;
  let autosave: Autosave<Word>;
  let stop: () => void;
  const onNotSaved = vi.fn();
  const onSave = vi.fn();

  function start() {
    stop = $effect.root(() => {
      autosave = new Autosave<Word>({
        storageKey: () => 'word:test',
        load: () => Promise.resolve({...saved}),
        // like the backend, only what differs
        save: (before, after) => {
          onSave();
          const changed = Object.entries(after).filter(([key, value]) => before[key as keyof Word] !== value);
          saved = {...saved, ...Object.fromEntries(changed)};
          return Promise.resolve();
        },
        onNotSaved,
      });
    });
    flushSync(); // so that it listens for the connection
  }

  beforeEach(() => {
    saved = {...original};
    sessionStorage.clear();
    onNotSaved.mockReset();
    onSave.mockReset();
    start();
  });
  afterEach(() => {
    connection('restored');
    stop();
  });

  it('says again on the next page what was refused just before this one closed', async () => {
    connection('lost');
    autosave.save(original, {...original, lexeme: 'mine', gloss: 'mine too'});
    saved = {...original, gloss: 'theirs'};
    connection('restored');
    await vi.waitFor(() => expect(autosave.hasUnsaved('word')).toBe(false));
    expect(onNotSaved).toHaveBeenCalledTimes(1);

    window.dispatchEvent(new Event('pagehide'));
    stop();
    start();
    autosave.start();
    await vi.waitFor(() => expect(autosave.hasUnsaved('word')).toBe(false));
    expect(onNotSaved).toHaveBeenCalledTimes(2);
    expect(onNotSaved).toHaveBeenLastCalledWith(expect.anything(), ['mine too']);
    expect(saved).toEqual({id: 'word', lexeme: 'mine', gloss: 'theirs'});
  });

  it('leaves nothing behind when the browser brings the page back', async () => {
    window.dispatchEvent(new Event('pagehide'));
    autosave.leaveToNextPage({before: original, after: {...original, gloss: 'typed'}});
    window.dispatchEvent(new Event('pageshow'));
    stop();
    start();
    autosave.start();
    await vi.waitFor(() => expect(autosave.hasUnsaved('word')).toBe(false));
    expect(onSave).not.toHaveBeenCalled();
  });

  it('keeps an offline edit when the next one was not made on top of it', async () => {
    connection('lost');
    autosave.save(original, {...original, gloss: 'offline'});
    // made where the first edit isn't shown
    autosave.save(original, {...original, lexeme: 'offline too'});
    connection('restored');
    await vi.waitFor(() => expect(autosave.hasUnsaved('word')).toBe(false));
    expect(saved).toEqual({id: 'word', lexeme: 'offline too', gloss: 'offline'});
    expect(onNotSaved).not.toHaveBeenCalled();
  });

  it('sends nothing when nothing changed', () => {
    autosave.save(original, {...original});
    expect(onSave).not.toHaveBeenCalled();
    expect(autosave.hasUnsaved('word')).toBe(false);
  });

  it('reports an edit that a newer text replaced, also when another edit follows', async () => {
    connection('lost');
    autosave.save(original, {...original, gloss: 'typed before the reload'});
    stop();
    saved.gloss = 'newer elsewhere';
    start();
    autosave.start();
    // the screen already shows the newer text
    autosave.save({...saved}, {...saved, lexeme: 'typed after it'});
    connection('restored');
    await vi.waitFor(() => expect(autosave.hasUnsaved('word')).toBe(false));
    expect(saved).toEqual({id: 'word', lexeme: 'typed after it', gloss: 'newer elsewhere'});
    expect(onNotSaved).toHaveBeenCalledWith(expect.anything(), ['typed before the reload']);
  });

  describe('while a save is still running', () => {
    type Save = {before: Word; after: Word; resolve: (result?: unknown) => void; reject: (error: Error) => void};
    let saves: Save[];

    beforeEach(() => {
      saves = [];
      stop();
      stop = $effect.root(() => {
        autosave = new Autosave<Word>({
          storageKey: () => 'word:test',
          load: () => Promise.resolve({...saved}),
          save: (before, after) => new Promise((resolve, reject) => saves.push({before, after, resolve, reject})),
          onNotSaved,
        });
      });
      flushSync();
    });

    it('sends each edit with only its own change, and is done when all are answered', async () => {
      const versions = ['v1', 'v2', 'v3'].map(gloss => ({...original, gloss}));
      versions.forEach((after, i) => autosave.save(versions[i - 1] ?? original, after));
      expect(saves.map(({before, after}) => [before.gloss, after.gloss])).toEqual([['gloss', 'v1'], ['v1', 'v2'], ['v2', 'v3']]);
      saves[0].resolve();
      saves[1].resolve();
      await new Promise(resolve => setTimeout(resolve));
      expect(autosave.hasUnsaved('word')).toBe(true);
      saves[2].resolve();
      await vi.waitFor(() => expect(autosave.hasUnsaved('word')).toBe(false));
    });

    it('reports a refused edit, and still saves the next one', async () => {
      const first = {...original, gloss: 'refused'};
      const second = {...first, lexeme: 'accepted'};
      autosave.save(original, first);
      autosave.save(first, second);
      saves[0].reject(new Error('refused'));
      await vi.waitFor(() => expect(onNotSaved).toHaveBeenCalledWith(first, ['refused']));
      expect(autosave.hasUnsaved('word')).toBe(true);
      saves[1].resolve();
      await vi.waitFor(() => expect(autosave.hasUnsaved('word')).toBe(false));
      expect(onNotSaved).toHaveBeenCalledTimes(1);
    });

    it('keeps the edits of another object apart', async () => {
      const other = {...original, id: 'other'};
      autosave.save(original, {...original, gloss: 'typed'});
      autosave.save(other, {...other, gloss: 'typed too'});
      saves[0].resolve();
      await vi.waitFor(() => expect(autosave.hasUnsaved('word')).toBe(false));
      expect(autosave.hasUnsaved('other')).toBe(true);
      expect(saves[1].before).toEqual(other);
      saves[1].resolve();
      await vi.waitFor(() => expect(autosave.hasUnsaved('other')).toBe(false));
    });
  });
});
