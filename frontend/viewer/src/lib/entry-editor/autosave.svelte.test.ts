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

  function start() {
    stop = $effect.root(() => {
      autosave = new Autosave<Word>({
        storageKey: () => 'word:test',
        load: () => Promise.resolve(saved && {...saved}),
        // like the backend, only what differs
        save: (before, after) => {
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
});
