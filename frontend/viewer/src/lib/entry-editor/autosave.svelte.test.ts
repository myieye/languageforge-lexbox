import {flushSync} from 'svelte';
import {afterEach, beforeEach, describe, expect, it, vi} from 'vitest';

import {Autosave} from './autosave.svelte';

type Word = {id: string; lexeme: string; gloss: string; senses?: {id: string; definition: string}[]};

const original: Word = {id: 'word', lexeme: 'lexeme', gloss: 'gloss'};

function connection(state: 'lost' | 'restored') {
  window.dispatchEvent(new Event(`fwlite-connection-${state}`));
}

describe('Autosave', () => {
  let saved: Word | undefined;
  let refuse: boolean;
  let autosave: Autosave<Word>;
  let stop: () => void;
  const onNotSaved = vi.fn();
  const onSave = vi.fn();

  function start() {
    stop = $effect.root(() => {
      autosave = new Autosave<Word>({
        storageKey: () => 'word:test',
        load: () => Promise.resolve(saved && {...saved}),
        // like the backend, only what differs
        save: (before, after) => {
          onSave();
          if (refuse || !saved) return Promise.reject(new Error('Simulated refusal'));
          const changed = Object.entries(after).filter(([key, value]) => before[key as keyof Word] !== value);
          saved = {...saved, ...Object.fromEntries(changed)};
          return Promise.resolve(saved);
        },
        onNotSaved,
      });
    });
    flushSync(); // so that it listens for the connection
  }

  beforeEach(() => {
    saved = {...original};
    refuse = false;
    sessionStorage.clear();
    onNotSaved.mockReset();
    onSave.mockReset();
    start();
  });
  afterEach(() => {
    connection('restored');
    stop();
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
    saved!.gloss = 'newer elsewhere';
    start();
    autosave.start();
    // the screen already shows the newer text
    autosave.save({...saved!}, {...saved!, lexeme: 'typed after it'});
    connection('restored');
    await vi.waitFor(() => expect(autosave.hasUnsaved('word')).toBe(false));
    expect(saved).toEqual({id: 'word', lexeme: 'typed after it', gloss: 'newer elsewhere'});
    expect(onNotSaved).toHaveBeenCalledWith(expect.anything(), ['typed before the reload'], undefined);
  });

  it('reports a text in a part that was deleted before the save, though the backend accepts it', async () => {
    const before = {...original, senses: [{id: 'sense', definition: 'definition'}]};
    stop();
    stop = $effect.root(() => {
      autosave = new Autosave<Word>({
        storageKey: () => 'word:test',
        load: () => Promise.resolve(original),
        save: () => Promise.resolve({...original, senses: []}),
        onNotSaved,
      });
    });
    autosave.save(before, {...before, senses: [{id: 'sense', definition: 'typed'}]});
    await vi.waitFor(() => expect(autosave.hasUnsaved('word')).toBe(false));
    expect(onNotSaved).toHaveBeenCalledExactlyOnceWith(expect.anything(), ['typed'], 'part');
  });

  it('reports nothing when the save comes back with changes from elsewhere', async () => {
    const senses = [{id: 'sense', definition: 'definition'}];
    stop();
    stop = $effect.root(() => {
      autosave = new Autosave<Word>({
        storageKey: () => 'word:test',
        load: () => Promise.resolve(original),
        save: () => Promise.resolve({...original, gloss: 'newer elsewhere', senses: [{id: 'other', definition: ''}, ...senses]}),
        onNotSaved,
      });
    });
    autosave.save({...original, senses}, {...original, senses, gloss: 'typed'});
    await vi.waitFor(() => expect(autosave.hasUnsaved('word')).toBe(false));
    expect(onNotSaved).not.toHaveBeenCalled();
  });

  it('says whether a refused edit was to something deleted', async () => {
    refuse = true;
    autosave.save(original, {...original, gloss: 'refused'});
    await vi.waitFor(() => expect(onNotSaved).toHaveBeenCalledWith(expect.anything(), ['refused'], undefined));
    saved = undefined;
    autosave.save(original, {...original, gloss: 'deleted'});
    await vi.waitFor(() => expect(onNotSaved).toHaveBeenCalledWith(expect.anything(), ['deleted'], 'all'));
    expect(autosave.hasUnsaved('word')).toBe(false);
  });

  it("doesn't name a deleted part as the reason when another text wasn't saved either", async () => {
    refuse = true;
    const senses = [{id: 'sense', definition: 'definition'}];
    saved = {...original, gloss: 'newer elsewhere', senses: []};
    autosave.save({...original, senses}, {...original, gloss: 'typed', senses: [{id: 'sense', definition: 'typed too'}]});
    await vi.waitFor(() => expect(onNotSaved).toHaveBeenCalledWith(expect.anything(), ['typed', 'typed too'], undefined));
  });

  describe('while a save is still running', () => {
    type Save = {before: Word; after: Word; resolve: () => void; reject: (error: Error) => void};
    let saves: Save[];

    beforeEach(() => {
      saves = [];
      stop();
      stop = $effect.root(() => {
        autosave = new Autosave<Word>({
          storageKey: () => 'word:test',
          load: () => Promise.resolve(saved && {...saved}),
          save: (before, after) => new Promise((resolve, reject) => saves.push({before, after, resolve: () => resolve(after), reject})),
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
      await vi.waitFor(() => expect(onNotSaved).toHaveBeenCalledWith(first, ['refused'], undefined));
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
