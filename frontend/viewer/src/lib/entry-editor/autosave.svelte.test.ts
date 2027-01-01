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
  let refuseUnchanged = false;
  let user: string | undefined;
  const onSave = vi.fn();
  const load = vi.fn(() => Promise.resolve(({...saved})));

  function start() {
    stop = $effect.root(() => {
      autosave = new Autosave<Word>({
        storageKey: () => 'word:test',
        user: () => user,
        load,
        // like the backend, only what differs
        save: (before, after, onlyIfUnchanged) => {
          onSave();
          if (refuse(after)) return Promise.reject(new Error('refused'));
          const changed = Object.entries(after).filter(([key, value]) => before[key as keyof Word] !== value);
          const isNewer = ([key, value]: [string, unknown]) => ![before[key as keyof Word], value].includes(saved![key as keyof Word]);
          if (onlyIfUnchanged && refuseUnchanged && onSave.mock.calls.length < 50) return Promise.resolve(undefined);
          if (onlyIfUnchanged && changed.some(isNewer)) return Promise.resolve(undefined);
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
    refuseUnchanged = false;
    user = undefined;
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

  describe('when somebody else opens the project next', () => {
    const settled = () => vi.waitFor(() => expect(autosave.hasUnsaved('word')).toBe(false));

    async function reopen(as: string | undefined) {
      stop();
      connection('restored');
      user = as;
      start();
      autosave.start();
      await settled();
    }

    it('keeps an edit for the one who made it', async () => {
      user = 'first';
      connection('lost');
      autosave.save(original, {...original, gloss: 'of the first'});

      await reopen('second');
      expect(saved?.gloss).toBe('gloss');
      autosave.save({...saved!}, {...saved!, lexeme: 'of the second'});
      await settled();
      expect(autosave.interrupted).toBe(false);

      await reopen('first');
      expect(saved).toEqual({id: 'word', lexeme: 'of the second', gloss: 'of the first'});
      await reopen('second');
      expect(onSave).toHaveBeenCalledTimes(2);
    });

    it('redoes an edit from before anybody was signed in', async () => {
      connection('lost');
      autosave.save(original, {...original, gloss: 'typed offline'});
      await reopen('second');
      expect(saved?.gloss).toBe('typed offline');
    });

    it('redoes an edit of the one who signed in while it was open', async () => {
      user = 'first';
      autosave.save(original, {...original, lexeme: 'of the first'});
      await settled();
      user = 'second';
      connection('lost');
      autosave.save({...saved!}, {...saved!, gloss: 'of the second'});
      await reopen('second');
      expect(saved?.gloss).toBe('of the second');
    });

    it('keeps the edits of two users apart that wait in the same page', async () => {
      user = 'first';
      connection('lost');
      const first = {...original, gloss: 'of the first'};
      autosave.save(original, first);
      user = 'second';
      autosave.save(first, {...first, lexeme: 'of the second'});

      await reopen('second');
      expect(saved).toEqual({id: 'word', lexeme: 'of the second', gloss: 'gloss'});
      await reopen('first');
      expect(saved).toEqual({id: 'word', lexeme: 'of the second', gloss: 'of the first'});
    });

    it('redoes every edit where nobody signs in', async () => {
      user = 'first';
      connection('lost');
      autosave.save(original, {...original, gloss: 'typed offline'});
      await reopen(undefined);
      expect(saved?.gloss).toBe('typed offline');
    });
  });

  describe('only if unchanged', () => {
    const settled = () => vi.waitFor(() => expect(autosave.hasUnsaved('word')).toBe(false));

    it('keeps the newer text, and saves the rest', async () => {
      saved.gloss = 'newer elsewhere';
      autosave.save(original, {...original, gloss: 'typed', lexeme: 'typed too'}, {onlyIfUnchanged: true});
      await settled();
      expect(saved).toEqual({id: 'word', lexeme: 'typed too', gloss: 'newer elsewhere'});
      expect(onNotSaved).toHaveBeenCalledExactlyOnceWith(expect.anything(), ['typed']);
    });

    it('keeps it also when the next edit was sent before the answer', async () => {
      saved.gloss = 'newer elsewhere';
      const first = {...original, gloss: 'typed'};
      autosave.save(original, first, {onlyIfUnchanged: true});
      autosave.save(first, {...first, gloss: 'typed more', lexeme: 'typed too'}, {onlyIfUnchanged: true});
      await settled();
      expect(saved).toEqual({id: 'word', lexeme: 'typed too', gloss: 'newer elsewhere'});
      expect(onNotSaved).toHaveBeenCalledExactlyOnceWith(expect.anything(), ['typed more']);
    });

    it('does not replace what arrives while an offline edit is redone', async () => {
      connection('lost');
      autosave.save(original, {...original, gloss: 'typed offline'});
      // the word was read before that, but not saved yet
      onSave.mockImplementationOnce(() => (saved!.gloss = 'newer elsewhere'));
      connection('restored');
      await settled();
      expect(saved?.gloss).toBe('newer elsewhere');
      expect(onNotSaved).toHaveBeenCalledExactlyOnceWith(expect.anything(), ['typed offline']);
    });

    it("doesn't say that the text waits for the connection while it is refused", async () => {
      const seen = vi.fn();
      const stopWatching = $effect.root(() => {
        $effect.pre(() => void seen(autosave.interrupted));
      });
      flushSync();
      saved.gloss = 'newer elsewhere';
      autosave.save(original, {...original, gloss: 'typed'}, {onlyIfUnchanged: true});
      while (autosave.hasUnsaved('word')) {
        flushSync();
        await Promise.resolve();
      }
      stopWatching();
      expect(onNotSaved).toHaveBeenCalledOnce();
      expect(seen).toHaveBeenCalledExactlyOnceWith(false);
    });

    it('says so when the connection is lost before a refused text is settled', async () => {
      saved.gloss = 'newer elsewhere';
      load.mockImplementationOnce(() => {
        connection('lost');
        return new Promise<never>(() => {}); // never answered
      });
      autosave.save(original, {...original, gloss: 'typed'}, {onlyIfUnchanged: true});
      await vi.waitFor(() => expect(autosave.interrupted).toBe(true));
      expect(onNotSaved).not.toHaveBeenCalled();
      connection('restored');
      await settled();
      expect(autosave.interrupted).toBe(false);
      expect(onNotSaved).toHaveBeenCalledExactlyOnceWith(expect.anything(), ['typed']);
    });

    it('gives up, and offers the text, when it is refused although nobody changed it', async () => {
      refuseUnchanged = true;
      autosave.save(original, {...original, gloss: 'typed'}, {onlyIfUnchanged: true});
      await settled();
      expect(onSave.mock.calls.length).toBeLessThan(10);
      expect(onNotSaved.mock.calls.map((call: unknown[]) => call[1])).toEqual([['typed']]);
    });

    it('shows a text that was refused while the edit before it was unanswered', async () => {
      const first = {...original, lexeme: 'typed first'};
      saved = {...first, gloss: 'newer elsewhere'};
      let answerFirst!: () => void;
      const save = vi.fn((_: Word, after: Word) => Promise.resolve<Word | undefined>(after))
        .mockImplementationOnce(() => new Promise(resolve => (answerFirst = () => resolve(first))))
        .mockResolvedValueOnce(undefined);
      stop();
      stop = $effect.root(() => {
        autosave = new Autosave<Word>({storageKey: () => 'word:test', load, save, onNotSaved});
      });
      autosave.save(original, first);
      autosave.save(first, {...first, gloss: 'typed'}, {onlyIfUnchanged: true});
      await new Promise(resolve => setTimeout(resolve));
      expect(onNotSaved).not.toHaveBeenCalled();
      answerFirst();
      await settled();
      expect(onNotSaved).toHaveBeenCalledExactlyOnceWith(expect.anything(), ['typed']);
    });

    it('an ordinary edit wins', async () => {
      saved.gloss = 'newer elsewhere';
      autosave.save(original, {...original, gloss: 'typed'});
      await settled();
      expect(saved?.gloss).toBe('typed');
    });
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
