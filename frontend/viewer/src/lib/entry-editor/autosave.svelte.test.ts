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
  const takeBack = vi.fn();
  const onNotSaved = vi.fn(() => takeBack);
  let refuse: (after: Word) => boolean;
  const onSave = vi.fn();

  function start() {
    stop = $effect.root(() => {
      autosave = new Autosave<Word>({
        storageKey: () => 'word:test',
        load: () => Promise.resolve({...saved}),
        // like the backend, only what differs
        save: (before, after) => {
          onSave();
          if (refuse(after)) return Promise.reject(new Error('refused'));
          const changed = Object.entries(after).filter(([key, value]) => before[key as keyof Word] !== value);
          saved = {...saved, ...Object.fromEntries(changed)};
          return Promise.resolve({...saved});
        },
        onNotSaved,
      });
    });
    flushSync(); // so that it listens for the connection
  }

  beforeEach(() => {
    saved = {...original};
    sessionStorage.clear();
    onNotSaved.mockClear();
    takeBack.mockClear();
    refuse = () => false;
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

  describe('takes back that a text was not saved', () => {
    const typed = {...original, gloss: 'typed'};

    beforeEach(() => {
      vi.spyOn(console, 'error').mockImplementation(() => {});
      refuse = (after) => after.gloss === 'typed';
    });
    afterEach(() => {
      vi.restoreAllMocks();
    });

    async function settled() {
      await vi.waitFor(() => expect(autosave.hasUnsaved('word')).toBe(false));
    }

    it('once a newer version of it is saved', async () => {
      autosave.save(original, typed);
      autosave.save(typed, {...typed, gloss: 'typed and more'}); // before the first is answered
      await settled();
      expect(onNotSaved).toHaveBeenCalledTimes(1);
      expect(saved.gloss).toBe('typed and more');
      expect(takeBack).toHaveBeenCalledTimes(1);
    });

    it('once it is saved at the next attempt', async () => {
      autosave.save(original, typed);
      await settled();
      expect(takeBack).not.toHaveBeenCalled();
      refuse = () => false;
      autosave.save(original, typed);
      await settled();
      expect(takeBack).toHaveBeenCalledTimes(1);
    });

    it('but not when the newer version is refused too', async () => {
      refuse = (after) => after.gloss.startsWith('typed');
      autosave.save(original, typed);
      autosave.save(typed, {...typed, gloss: 'typed and more'});
      await settled();
      autosave.save(original, {...original, lexeme: 'saved'});
      await settled();
      expect(onNotSaved).toHaveBeenCalledTimes(2);
      expect(takeBack).not.toHaveBeenCalled();
    });

    it('but not when another field is saved', async () => {
      autosave.save(original, typed);
      autosave.save(original, {...original, lexeme: 'saved'});
      await settled();
      expect(saved).toEqual({...original, lexeme: 'saved'});
      expect(takeBack).not.toHaveBeenCalled();
    });

    it('but not when the newer text was typed where it was not shown', async () => {
      autosave.save(original, typed);
      await settled();
      autosave.save(original, {...original, gloss: 'something else'});
      await settled();
      expect(saved.gloss).toBe('something else');
      expect(takeBack).not.toHaveBeenCalled();
    });

    it('but not when only one of two texts is saved', async () => {
      refuse = (after) => after.gloss === 'typed' && after.lexeme === 'too';
      autosave.save(original, {...typed, lexeme: 'too'});
      await settled();
      autosave.save(original, {...original, lexeme: 'too'});
      await settled();
      expect(saved).toEqual({...original, lexeme: 'too'});
      expect(takeBack).not.toHaveBeenCalled();
    });
  });
});
