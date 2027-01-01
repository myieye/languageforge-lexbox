import type {IEntry, ISense} from '$lib/dotnet-types';
import {SaveHandler} from '$lib/services/save-event-service.svelte';
import {defaultEntry, defaultSense} from '$lib/utils';
import {flushSync} from 'svelte';
import {beforeEach, describe, expect, it, vi} from 'vitest';
import {OpenNotice} from '$lib/restore/open-notice';
import type {ProjectContext} from '$project/project-context.svelte';
import {AddedMeanings, type SentMeaning} from './added-meanings.svelte';
import {copy} from './copy';

const dismiss = vi.fn();
const display = vi.fn();
let pressUndo: () => void;
const offered = vi.fn<(options: unknown) => void>();
vi.mock('$lib/notifications/notifications', () => ({
  // eslint-disable-next-line @typescript-eslint/naming-convention -- the name of the class
  AppNotification: {
    display: () => void display(),
    displayAction: (_message: string, action: {callback: () => void}, options: unknown) => {
      offered(options);
      pressUndo = action.callback;
      return dismiss;
    },
  },
}));

function setup() {
  const words = new Map<string, IEntry>(['a', 'b'].map(id => [id, {...defaultEntry(), id, senses: [{...defaultSense(id), id: `${id}1`}]}]));
  const mergedInto = new Map<string, string>();
  const api = {
    getEntry: vi.fn((id: string) => Promise.resolve(copy(words.get(id) ?? null) as IEntry)),
    getMergedInto: (id: string) => Promise.resolve(mergedInto.get(id)),
    createSense: vi.fn((entryId: string, sense: ISense) => {
      const into = mergedInto.get(entryId);
      // Like the backend: it goes along to the other word, and then isn't found in this one
      words.get(into ?? entryId)?.senses.push(copy({...sense, entryId: into ?? entryId}));
      return words.has(entryId) ? Promise.resolve(sense) : Promise.reject(new Error('not found'));
    }),
    // Like the backend: writes only what differs between the two
    updateSense: vi.fn((entryId: string, before: ISense, after: ISense) => {
      const sense = words.get(entryId)!.senses.find(({id}) => id === after.id)!;
      for (const field of ['gloss', 'definition'] as const) {
        for (const ws of Object.keys({...before[field], ...after[field]})) {
          if (JSON.stringify(before[field][ws]) !== JSON.stringify(after[field][ws])) sense[field][ws] = copy(after[field][ws]);
        }
      }
      return Promise.resolve(sense);
    }),
    deleteSense: vi.fn((entryId: string, id: string) => {
      const word = words.get(entryId)!;
      word.senses = word.senses.filter(sense => sense.id !== id);
      return Promise.resolve();
    }),
  };
  function merge(from: string, into: string) {
    words.get(into)!.senses.push(...words.get(from)!.senses.map(sense => ({...sense, entryId: into})));
    words.delete(from);
    mergedInto.set(from, into);
  }
  let added!: AddedMeanings;
  const openNotice = new OpenNotice({api} as unknown as ProjectContext);
  $effect.root(() => { added = new AddedMeanings(() => api, new SaveHandler(), openNotice); });
  flushSync();
  return {words, api, merge, added, openNotice, closeProject: () => openNotice.closeProject(), ids: (id: string) => words.get(id)!.senses.map(sense => sense.id)};
}

const typed = (): ISense => ({...defaultSense('new'), gloss: {en: 'house'}});

async function addAndOffer(all: ReturnType<typeof setup>, confirmEdited = () => Promise.resolve(false)) {
  const result = await all.added.add({id: 'a'}, typed());
  if ('gone' in result || 'elsewhere' in result) throw new Error('not added');
  all.added.offerUndo('Added', 'a', result.sense, confirmEdited);
  return result.sense.id;
}

beforeEach(() => vi.clearAllMocks());

describe('adding', () => {
  it('puts the meaning at the end', async () => {
    const {added, ids} = setup();
    const result = await added.add({id: 'a'}, typed());
    if ('gone' in result || 'elsewhere' in result) throw new Error('not added');
    expect(ids('a')).toEqual(['a1', result.sense.id]);
    expect(result.entry.senses.at(-1)?.gloss.en).toBe('house');
  });

  it('writes nothing when the word is gone, and says where it went', async () => {
    const {added, words, merge, api} = setup();
    merge('a', 'b');
    expect(await added.add({id: 'a'}, typed())).toMatchObject({gone: true, mergedInto: {id: 'b'}});
    words.delete('b');
    expect(await added.add({id: 'b'}, typed())).toEqual({gone: true, mergedInto: undefined});
    expect(api.createSense).not.toHaveBeenCalled();
  });

  it('finds the meaning in the other word when the merge comes in between', async () => {
    const {added, merge, api, ids} = setup();
    const word = await api.getEntry('a');
    api.getEntry.mockImplementationOnce(() => { merge('a', 'b'); return Promise.resolve(word); });
    const result = await added.add({id: 'a'}, typed());
    if ('gone' in result || 'elsewhere' in result) throw new Error('not added');
    expect(result.entry.id).toBe('b');
    expect(ids('b').filter(id => id === result.sense.id)).toHaveLength(1);
  });

  it('finds the meaning in the other word when the merge comes right after', async () => {
    const {added, merge, api, ids} = setup();
    const createSense = api.createSense.getMockImplementation()!;
    api.createSense.mockImplementationOnce(async (id, sense) => { await createSense(id, sense); merge('a', 'b'); return sense; });
    const result = await added.add({id: 'a'}, typed());
    if ('gone' in result || 'elsewhere' in result) throw new Error('not added');
    expect(result.entry.id).toBe('b');
    expect(ids('b')).toContain(result.sense.id);
  });

  it('passes on any other error', async () => {
    const {added, api} = setup();
    api.createSense.mockRejectedValueOnce(new Error('disk full'));
    await expect(added.add({id: 'a'}, typed())).rejects.toThrow('disk full');
  });

  describe('again, after a try that got no answer', () => {
    async function failAfterSaving(all: ReturnType<typeof setup>, meaning: ISense, isSaved = true): Promise<SentMeaning> {
      const word = await all.api.getEntry('a');
      if (!isSaved) all.api.createSense.mockRejectedValueOnce(new Error('no answer'));
      all.api.getEntry.mockResolvedValueOnce(word).mockRejectedValueOnce(new Error('no answer'));
      let sent: SentMeaning | undefined;
      await expect(all.added.add({id: 'a'}, meaning, {onSending: value => sent = value})).rejects.toThrow('no answer');
      return sent!;
    }

    it('takes the meaning that is there, with what was typed since', async () => {
      const all = setup();
      const meaning = typed();
      const sent = await failAfterSaving(all, meaning);
      const result = await all.added.add({id: 'a'}, {...meaning, definition: {en: {spans: [{text: 'to live in', ws: 'en'}]}}}, {sent});
      if ('gone' in result || 'elsewhere' in result) throw new Error('not added');
      expect(all.ids('a')).toEqual(['a1', sent.sense.id]);
      expect(result.sense).toMatchObject({gloss: {en: 'house'}, definition: {en: {spans: [{text: 'to live in'}]}}});
    });

    it('takes a custom text along that was typed since', async () => {
      const all = setup();
      const meaning = {...typed(), customFields: {texts: {source: {}}}};
      const sent = await failAfterSaving(all, meaning);
      const texts = {source: {en: {spans: [{text: 'book', ws: 'en'}]}}};
      await all.added.add({id: 'a'}, {...meaning, customFields: {texts}}, {sent});
      expect(all.api.updateSense).toHaveBeenCalledExactlyOnceWith('a', expect.objectContaining({customFields: {texts: {source: {}}}}), expect.objectContaining({customFields: {texts}}));
    });

    it('writes nothing more when nothing was typed since', async () => {
      const all = setup();
      const meaning = typed();
      const sent = await failAfterSaving(all, meaning);
      expect(await all.added.add({id: 'a'}, meaning, {sent})).toMatchObject({entry: {id: 'a'}, sense: {id: sent.sense.id}});
      expect(all.api.updateSense).not.toHaveBeenCalled();
    });

    it('leaves what somebody else changed in it meanwhile, and asks before an undo', async () => {
      const all = setup();
      const meaning = {...typed(), gloss: {en: 'house', fr: ''}};
      const sent = await failAfterSaving(all, meaning);
      all.words.get('a')!.senses.at(-1)!.definition = {en: {spans: [{text: 'theirs', ws: 'en'}]}};
      const result = await all.added.add({id: 'a'}, {...meaning, gloss: {en: 'house', fr: 'maison'}}, {sent});
      if ('gone' in result || 'elsewhere' in result) throw new Error('not added');
      expect(all.words.get('a')!.senses.at(-1)).toMatchObject({gloss: {en: 'house', fr: 'maison'}, definition: {en: {spans: [{text: 'theirs'}]}}});

      const confirm = vi.fn(() => Promise.resolve(false));
      all.added.offerUndo('Added', 'a', result.sense, confirm);
      pressUndo();
      await vi.waitFor(() => expect(confirm).toHaveBeenCalled());
      expect(all.api.deleteSense).not.toHaveBeenCalled();
    });

    it('can be undone without a question when nobody changed it, also with an accent stored in another way', async () => {
      const all = setup();
      const meaning = {...typed(), gloss: {en: 'caf\u00e9'}};
      const sent = await failAfterSaving(all, meaning);
      const stored = all.words.get('a')!.senses.at(-1)!;
      stored.gloss.en = stored.gloss.en.normalize('NFD');
      const result = await all.added.add({id: 'a'}, {...meaning, definition: {en: {spans: [{text: 'a place', ws: 'en'}]}}}, {sent});
      if ('gone' in result || 'elsewhere' in result) throw new Error('not added');
      const confirm = vi.fn(() => Promise.resolve(false));
      all.added.offerUndo('Added', 'a', result.sense, confirm);
      pressUndo();
      await vi.waitFor(() => expect(dismiss).toHaveBeenCalled());
      expect(confirm).not.toHaveBeenCalled();
      expect(all.ids('a')).toEqual(['a1']);
    });

    it('says where it is and changes nothing when the user picks another word now', async () => {
      const all = setup();
      const meaning = typed();
      const sent = await failAfterSaving(all, meaning);
      expect(await all.added.add({id: 'b'}, {...meaning, gloss: {en: 'home'}}, {sent})).toMatchObject({elsewhere: true, entry: {id: 'a'}, sense: {id: sent.sense.id}});
      expect(all.ids('b')).toEqual(['b1']);
      expect(all.api.updateSense).not.toHaveBeenCalled();
    });

    it('and then adds it to the other word, but not twice to the first one', async () => {
      const all = setup();
      const meaning = typed();
      let sent: SentMeaning | undefined = await failAfterSaving(all, meaning);
      const onSending = (value: SentMeaning) => sent = value;
      await all.added.add({id: 'b'}, meaning, {sent, onSending});
      expect(await all.added.add({id: 'a'}, {...meaning, gloss: {en: 'home'}}, {sent, onSending})).toMatchObject({entry: {id: 'a'}, sense: {gloss: {en: 'home'}}});
      expect(all.ids('a')).toHaveLength(2);
      await all.added.add({id: 'b'}, meaning, {sent, onSending});
      expect(all.ids('b')).toHaveLength(2);
    });

    it('goes back to the first text when a change of it got no answer either', async () => {
      const all = setup();
      const meaning = typed();
      let sent: SentMeaning | undefined = await failAfterSaving(all, meaning);
      const onSending = (value: SentMeaning) => sent = value;
      const word = await all.api.getEntry('a');
      all.api.getEntry.mockResolvedValueOnce(word).mockRejectedValueOnce(new Error('no answer'));
      await expect(all.added.add({id: 'a'}, {...meaning, gloss: {en: 'home'}}, {sent, onSending})).rejects.toThrow('no answer');
      expect(all.words.get('a')!.senses.at(-1)!.gloss.en).toBe('home');
      await all.added.add({id: 'a'}, meaning, {sent, onSending});
      expect(all.words.get('a')!.senses.at(-1)!.gloss.en).toBe('house');
    });

    it('writes a change whose first try did not arrive', async () => {
      const all = setup();
      const meaning = typed();
      let sent: SentMeaning | undefined = await failAfterSaving(all, meaning);
      const onSending = (value: SentMeaning) => sent = value;
      all.api.updateSense.mockRejectedValueOnce(new Error('no answer'));
      await expect(all.added.add({id: 'a'}, {...meaning, gloss: {en: 'home'}}, {sent, onSending})).rejects.toThrow('no answer');
      await all.added.add({id: 'a'}, {...meaning, gloss: {en: 'home'}}, {sent, onSending});
      expect(all.words.get('a')!.senses.at(-1)!.gloss.en).toBe('home');
    });

    it('counts the word that the first one was merged into as the same', async () => {
      const all = setup();
      const meaning = typed();
      const sent = await failAfterSaving(all, meaning);
      all.merge('a', 'b');
      const result = await all.added.add({id: 'b'}, {...meaning, gloss: {en: 'home'}}, {sent});
      expect(result).toMatchObject({entry: {id: 'b'}, sense: {id: sent.sense.id, gloss: {en: 'home'}}});
      expect(result).not.toHaveProperty('elsewhere');
    });

    it('adds it when it did not arrive', async () => {
      const all = setup();
      const meaning = typed();
      const sent = await failAfterSaving(all, meaning, false);
      await all.added.add({id: 'a'}, meaning, {sent});
      expect(all.ids('a')).toHaveLength(2);
    });
  });
});

describe('undo', () => {
  it('is offered for a while, because the meaning can also be deleted in its word', async () => {
    await addAndOffer(setup());
    expect(offered).toHaveBeenCalledExactlyOnceWith(expect.objectContaining({timeout: 'long'}));
  });

  it('removes only the added meaning, once', async () => {
    const all = setup();
    await addAndOffer(all);
    all.words.get('a')!.senses.push({...defaultSense('a'), id: 'later'});
    pressUndo();
    pressUndo();
    await vi.waitFor(() => expect(dismiss).toHaveBeenCalled());
    expect(all.ids('a')).toEqual(['a1', 'later']);
    expect(all.api.deleteSense).toHaveBeenCalledTimes(1);
  });

  it('stays when the word changes, although the meaning is there', async () => {
    const all = setup();
    await addAndOffer(all);
    await all.openNotice.dismissIfBack();
    expect(dismiss).not.toHaveBeenCalled();
  });

  it('replaces the message about a deletion, and the next deletion replaces it', async () => {
    const all = setup();
    const dismissDeletion = vi.fn();
    all.openNotice.show('deleted', () => dismissDeletion);
    await addAndOffer(all);
    expect(dismissDeletion).toHaveBeenCalledTimes(1);
    all.openNotice.show('deleted', () => dismissDeletion);
    expect(dismiss).toHaveBeenCalledTimes(1);
  });

  it('leaves the message that is the only way to get a word back', async () => {
    const all = setup();
    const dismissDeletion = vi.fn();
    all.openNotice.show('deleted', () => dismissDeletion, {isOnlyWay: true});
    await addAndOffer(all);
    expect(dismissDeletion).not.toHaveBeenCalled();
    all.openNotice.show('other', () => vi.fn(), {isOnlyWay: true});
    expect(dismissDeletion).not.toHaveBeenCalled();
    expect(dismiss).not.toHaveBeenCalled();
  });

  it('asks first when it was edited since', async () => {
    const all = setup();
    const confirm = vi.fn(() => Promise.resolve(false));
    const id = await addAndOffer(all, confirm);
    all.words.get('a')!.senses.at(-1)!.gloss.en = 'home';
    pressUndo();
    await vi.waitFor(() => expect(confirm).toHaveBeenCalled());
    await new Promise(resolve => setTimeout(resolve));
    expect(all.ids('a')).toContain(id);
    expect(dismiss).not.toHaveBeenCalled();
    confirm.mockResolvedValue(true);
    pressUndo();
    await vi.waitFor(() => expect(dismiss).toHaveBeenCalled());
    expect(all.ids('a')).not.toContain(id);
  });

  it.each([
    ['complexForms', (id: string) => ({componentSenseId: id})],
    ['variants', (id: string) => ({mainSenseId: id})],
  ] as const)('asks first when something in %s links to it', async (field, link) => {
    const all = setup();
    const confirm = vi.fn(() => Promise.resolve(false));
    const id = await addAndOffer(all, confirm);
    all.words.get('a')![field] = [link(id)] as never;
    pressUndo();
    await vi.waitFor(() => expect(confirm).toHaveBeenCalled());
    expect(all.api.deleteSense).not.toHaveBeenCalled();
  });

  it('finds it after the word was merged', async () => {
    const all = setup();
    const id = await addAndOffer(all);
    all.merge('a', 'b');
    pressUndo();
    await vi.waitFor(() => expect(dismiss).toHaveBeenCalled());
    expect(all.api.deleteSense).toHaveBeenCalledExactlyOnceWith('b', id);
  });

  it('says so when it is gone already', async () => {
    const all = setup();
    const id = await addAndOffer(all);
    await all.api.deleteSense('a', id);
    pressUndo();
    await vi.waitFor(() => expect(display).toHaveBeenCalled());
    expect(all.api.deleteSense).toHaveBeenCalledTimes(1);
  });

  it('is no longer offered when the project is closed', async () => {
    const all = setup();
    await addAndOffer(all);
    all.closeProject();
    expect(dismiss).toHaveBeenCalled();
  });
});
