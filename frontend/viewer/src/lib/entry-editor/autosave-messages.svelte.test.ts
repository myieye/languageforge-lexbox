import {afterEach, beforeEach, describe, expect, it, vi} from 'vitest';

import {Autosave} from './autosave.svelte';

type Rich = {spans: {text: string; ws: string; bold?: boolean}[]};
type Sense = {id: string; gloss: Record<string, string>; definition: Record<string, Rich>};
type Word = {id: string; lexeme: Record<string, string>; senses: Sense[]};

function rich(text: string, bold?: boolean): Rich {
  return {spans: [{text, ws: 'en', ...(bold && {bold})}]};
}

const stored: Word = {
  id: 'word',
  lexeme: {seh: 'lexeme'},
  senses: [
    {id: 's1', gloss: {en: 'one'}, definition: {en: rich('defined')}},
    {id: 's2', gloss: {en: 'two'}, definition: {}},
  ],
};

/** Like EntrySync: writes only what differs between before and after, on whatever is stored now. */
function write(before: unknown, after: unknown, current: unknown): unknown {
  if (JSON.stringify(before) === JSON.stringify(after)) return current;
  if (Array.isArray(before) && Array.isArray(after)) {
    const [old, edited] = [before as Sense[], after as Sense[]];
    const kept = (current as Sense[]).filter((s) => !old.some((o) => o.id === s.id) || edited.some((e) => e.id === s.id));
    for (const sense of edited) {
      const was = old.find((o) => o.id === sense.id);
      const i = kept.findIndex((k) => k.id === sense.id);
      if (!was && i < 0) kept.push(sense);
      else if (was && i >= 0) kept[i] = write(was, sense, kept[i]) as Sense;
    }
    return kept;
  }
  if (!before || typeof after !== 'object' || 'spans' in (after ?? {})) return after;
  const [old, edited] = [before as Record<string, unknown>, after as Record<string, unknown>];
  const result = {...(current as Record<string, unknown>)};
  for (const key of new Set([...Object.keys(old), ...Object.keys(edited)])) result[key] = write(old[key], edited[key], result[key]);
  return result;
}

describe('The messages about texts that were not saved', () => {
  let backend: Word;
  /** What the person has on the screen, committed fields included. */
  let screen: Word;
  let autosave: Autosave<Word>;
  let stop: () => void;
  let shown: string[][];
  let refusing: boolean;

  beforeEach(() => {
    sessionStorage.clear();
    vi.spyOn(console, 'error').mockImplementation(() => {});
    backend = structuredClone(stored);
    screen = structuredClone(stored);
    shown = [];
    refusing = false;
    stop = $effect.root(() => {
      autosave = new Autosave<Word>({
        storageKey: () => 'word:table',
        load: () => Promise.resolve(structuredClone(backend)),
        save: (before, after) => {
          if (refusing) return Promise.reject(new Error('refused'));
          backend = structuredClone(write(before, after, backend)) as Word;
          return Promise.resolve(structuredClone(backend));
        },
        // The same texts share a message
        onNotSaved: (_, texts) => {
          function takeBack() {
            shown = shown.filter((other) => other.join() !== texts.join());
          }
          takeBack();
          shown.push(texts);
          return takeBack;
        },
      });
    });
  });
  afterEach(() => {
    stop();
    vi.restoreAllMocks();
  });

  function edit(change: (word: Word) => void) {
    const before = structuredClone(screen);
    change(screen);
    autosave.save(before, structuredClone(screen));
  }
  function refused(change: (word: Word) => void) {
    refusing = true;
    edit(change);
    refusing = false;
  }
  async function answered() {
    await vi.waitFor(() => expect(autosave.hasUnsaved('word')).toBe(false));
  }
  /** After an answer the screen shows what is stored. */
  async function refreshed() {
    await answered();
    screen = structuredClone(backend);
  }
  function elsewhere(change: (word: Word) => void) {
    change(backend);
  }
  function gloss(text: string, sense = 0, ws = 'en') {
    return (word: Word) => void (word.senses[sense].gloss[ws] = text);
  }
  function definition(value: Rich) {
    return (word: Word) => void (word.senses[0].definition.en = value);
  }
  function addSense(text: string) {
    return (word: Word) => void word.senses.push({id: 's3', gloss: {en: text}, definition: {}});
  }
  function removeSense(id: string) {
    return (word: Word) => void (word.senses = word.senses.filter((s) => s.id !== id));
  }

  const missing: [string, string[][], () => Promise<void> | void][] = [
    ['another field is saved', [['typed']], () => {
      refused(gloss('typed'));
      edit((w) => (w.lexeme.seh = 'other'));
    }],
    ['another writing system of the field is saved, with the same text', [['typed']], () => {
      refused(gloss('typed'));
      edit(gloss('typed', 0, 'fr'));
    }],
    ['the same field of another meaning gets the same text', [['typed']], () => {
      refused(gloss('typed'));
      edit(gloss('typed', 1));
    }],
    ['another text is typed once the field shows the stored one again', [['typed']], async () => {
      refused(gloss('typed'));
      await refreshed();
      edit(gloss('else'));
    }],
    ['the field is emptied once it shows the stored text again', [['typed']], async () => {
      refused(gloss('typed'));
      await refreshed();
      edit(gloss(''));
    }],
    ['someone else changes the field, and another one is saved', [['typed']], async () => {
      refused(gloss('typed'));
      elsewhere(gloss('theirs'));
      await refreshed();
      edit((w) => (w.lexeme.seh = 'other'));
    }],
    ['someone else changes the field, and that text is edited', [['typed']], async () => {
      refused(gloss('typed'));
      elsewhere(gloss('theirs'));
      await refreshed();
      edit(gloss('theirs and mine'));
    }],
    ['someone else deletes the meaning', [['typed']], async () => {
      refused(gloss('typed'));
      elsewhere(removeSense('s1'));
      await refreshed();
      edit((w) => (w.lexeme.seh = 'other'));
    }],
    ['the meaning is deleted once it shows the stored text again', [['typed']], async () => {
      refused(gloss('typed'));
      await refreshed();
      edit(removeSense('s1'));
    }],
    ['a new meaning is refused, and another one is added', [['typed']], async () => {
      refused(addSense('typed'));
      await refreshed();
      edit((w) => void w.senses.push({id: 's4', gloss: {en: 'typed'}, definition: {}}));
    }],
    ['a new meaning is refused, and the backend drops what is typed in it next', [['typed and more'], ['typed']], () => {
      refused(addSense('typed'));
      edit(gloss('typed and more', 2));
    }],
    ['the newer text is refused too, and another field is saved', [['typed'], ['typed and more']], () => {
      refused(gloss('typed'));
      refused(gloss('typed and more'));
      edit((w) => (w.lexeme.seh = 'other'));
    }],
    ['it is refused twice, and another field is saved', [['typed']], async () => {
      refused(gloss('typed'));
      await refreshed();
      refused(gloss('typed'));
      await refreshed();
      edit((w) => (w.lexeme.seh = 'other'));
    }],
    ['only one of two refused fields is typed again', [['typed', 'defined better']], async () => {
      refused((w) => {
        gloss('typed')(w);
        definition(rich('defined better'))(w);
      });
      await refreshed();
      edit(gloss('typed'));
    }],
    ['two fields are refused with the same text, and one is typed again', [['typed']], async () => {
      refused(gloss('typed'));
      await refreshed();
      refused(gloss('typed', 1));
      await refreshed();
      edit(gloss('typed'));
    }],
    ['a rich text is saved without its formatting', [['typed']], async () => {
      refused(definition(rich('typed', true)));
      await refreshed();
      edit(definition(rich('typed')));
    }],
  ];
  it.each(missing)('stay when %s', async (_, expected, history) => {
    await history();
    await answered();
    expect(shown).toEqual(expected);
  });

  const nothingMissing: [string, () => Promise<void> | void][] = [
    ['longer text is typed on top', () => {
      refused(gloss('typed'));
      edit(gloss('typed and more'));
    }],
    ['shorter text is left of it', () => {
      refused(gloss('typed'));
      edit(gloss('ty'));
    }],
    ['it is replaced where it was shown', () => {
      refused(gloss('typed'));
      edit(gloss('else'));
    }],
    ['it is emptied where it was shown', () => {
      refused(gloss('typed'));
      edit(gloss(''));
    }],
    ['the change is undone', () => {
      refused(gloss('typed'));
      edit(gloss('one'));
      edit((w) => (w.lexeme.seh = 'other'));
    }],
    ['the same is typed again', async () => {
      refused(gloss('typed'));
      await refreshed();
      edit(gloss('typed'));
    }],
    ['the same is typed again, after it was refused twice', async () => {
      refused(gloss('typed'));
      await refreshed();
      refused(gloss('typed'));
      await refreshed();
      edit(gloss('typed'));
    }],
    ['the third version is saved', () => {
      refused(gloss('typed'));
      refused(gloss('typed and more'));
      edit(gloss('typed and more still'));
    }],
    ['the meaning that showed it is deleted', () => {
      refused(gloss('typed'));
      edit(removeSense('s1'));
    }],
    ['a rich text is typed on', () => {
      refused(definition(rich('typed', true)));
      edit(definition(rich('typed and more', true)));
    }],
    ['someone else changes another field', () => {
      refused(gloss('typed'));
      elsewhere((w) => (w.lexeme.seh = 'theirs'));
      edit(gloss('typed and more'));
    }],
  ];
  it.each(nothingMissing)('go when %s', async (_, history) => {
    await history();
    await answered();
    expect(shown).toEqual([]);
  });

  it('stay with their word when another one gets the same text', async () => {
    refused(gloss('typed'));
    const other = {...structuredClone(stored), id: 'other'};
    const edited = structuredClone(other);
    gloss('typed')(edited);
    autosave.save(other, edited);
    await vi.waitFor(() => expect(autosave.hasUnsaved('other')).toBe(false));
    await answered();
    expect(shown).toEqual([['typed']]);
  });

  it('do not come back on the next page when they were taken back', async () => {
    refusing = true;
    edit(gloss('typed'));
    await vi.waitFor(() => expect(shown).toEqual([['typed']]));
    refusing = false;
    edit(gloss('typed and more'));
    await vi.waitFor(() => expect(shown).toEqual([]));

    window.dispatchEvent(new Event('pagehide'));
    expect(Object.keys(sessionStorage).filter((key) => key.startsWith('unsaved-'))).toEqual([]);
  });

  it('come back on the next page when it closes before they can be read', async () => {
    refusing = true;
    edit(gloss('typed'));
    await vi.waitFor(() => expect(shown).toEqual([['typed']]));

    window.dispatchEvent(new Event('pagehide'));
    expect(JSON.stringify({...sessionStorage})).toContain('typed');
  });
});
