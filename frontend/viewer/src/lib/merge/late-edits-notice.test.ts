import type {ILateEdits} from '$lib/dotnet-types/generated-types/LcmCrdt/Merging/ILateEdits';
import {LeftOutEditKind} from '$lib/dotnet-types/generated-types/LcmCrdt/Merging/LeftOutEditKind';
import {AppNotification} from '$lib/notifications/notifications';
import {readable} from 'svelte/store';
import {beforeEach, describe, expect, it, vi} from 'vitest';
import {watchLateEdits} from './late-edits-notice';

const bus = vi.hoisted(() => ({send: (_: {edits: ILateEdits[]}) => {}}));
const displayAction = vi.spyOn(AppNotification, 'displayAction').mockReturnValue(() => {});
const navigate = vi.hoisted(() => vi.fn());
vi.mock('$lib/services/event-bus', () => ({useProjectEventBus: () => ({onLateEditsOfMerged: (callback: typeof bus.send) => bus.send = callback})}));
vi.mock('$lib/views/view-service.svelte', () => ({useViewService: () => ({currentView: {base: 'FwLite'}})}));
vi.mock('$project/project-context.svelte', () => ({useProjectContext: () => ({api: {getEntry: (id: string) => Promise.resolve(id === 'gone' ? undefined : {id})}})}));
vi.mock('./merge-labels', () => ({useMergeLabels: () => ({word: () => 'house'})}));
vi.mock('svelte-routing', () => ({navigate, useRouter: () => ({base: readable({uri: '/project'})})}));

describe('late edits of a merged word', () => {
  const late: ILateEdits = {mergedEntryId: 'merged', entryId: 'into', headword: 'hause', takenAlong: true, leftOut: []};

  async function shown(...edits: ILateEdits[]) {
    bus.send({edits});
    await new Promise(resolve => setTimeout(resolve));
    return displayAction.mock.calls as unknown as [string, {label: string, callback: () => unknown}, {type: string, description: string}][];
  }

  beforeEach(() => {
    vi.clearAllMocks();
    watchLateEdits();
  });

  it('says where the texts are and leads there', async () => {
    const [[message, action, options]] = await shown(late);
    expect(message).toBe('hause was merged into house while somebody edited it');
    expect(options).toEqual({type: 'info', description: 'The new texts are in house now.'});
    action.callback();
    expect(navigate).toHaveBeenCalledExactlyOnceWith(expect.stringMatching(/^\/project\/browse\?.*into/));
  });

  it('gives what has no place there, in one message for the word and its meanings', async () => {
    const messages = await shown(
      {...late, takenAlong: false, leftOut: [{kind: LeftOutEditKind.LexemeForm, text: 'haus'}]},
      {...late, leftOut: [{kind: LeftOutEditKind.PartOfSpeech, text: 'Noun'}, {kind: LeftOutEditKind.Recording}]});
    expect(messages).toHaveLength(1);
    expect(messages[0][2]).toEqual({
      type: 'warning',
      description: 'The new texts are in house now. Not taken over, because house has its own: word "haus", part of speech "Noun", a recording',
    });
  });

  it('has a message for each word, and none for one that is gone', async () => {
    expect(await shown(late, {...late, mergedEntryId: 'other'}, {...late, entryId: 'gone'})).toHaveLength(2);
  });

  it('speaks of meanings when two of the same word were combined', async () => {
    const [[message]] = await shown({...late, mergedEntryId: 'into'});
    expect(message).toBe('Meanings of house were combined while somebody edited them');
  });
});
