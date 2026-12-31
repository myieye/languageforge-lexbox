import {beforeEach, describe, expect, it, vi} from 'vitest';
import type {ProjectContext} from '$project/project-context.svelte';
import {SaveHandler} from '$lib/services/save-event-service.svelte';
import {flushSync} from 'svelte';
import {MergeUndo} from './merge-undo.svelte';

const dismiss = vi.fn();
let pressUndo: () => void;
vi.mock('$lib/notifications/notifications', () => ({
  // eslint-disable-next-line @typescript-eslint/naming-convention -- the name of the class
  AppNotification: {displayAction: (_message: string, action: {callback: () => void}) => {
    pressUndo = action.callback;
    return dismiss;
  }},
}));

describe('MergeUndo', () => {
  const undoMergeEntries = vi.fn(() => new Promise(resolve => setTimeout(resolve)));
  function create() {
    let mergeUndo!: MergeUndo;
    const closeProject = $effect.root(() => {
      mergeUndo = new MergeUndo({api: {undoMergeEntries}} as unknown as ProjectContext, new SaveHandler());
    });
    flushSync();
    return {mergeUndo, closeProject};
  }
  beforeEach(() => vi.clearAllMocks());

  it('undoes once when it is pressed twice, and then calls back', async () => {
    const {mergeUndo} = create();
    const onundone = vi.fn();
    mergeUndo.offer('Merged', 'source', onundone);
    pressUndo();
    pressUndo();
    await vi.waitFor(() => expect(onundone).toHaveBeenCalled());
    expect(undoMergeEntries).toHaveBeenCalledExactlyOnceWith('source');
  });

  it('takes the offer away when the merge is undone elsewhere, or the project is closed', async () => {
    const {mergeUndo, closeProject} = create();
    mergeUndo.offer('Merged', 'source', () => {});
    await mergeUndo.undo('source');
    expect(dismiss).toHaveBeenCalledTimes(1);
    mergeUndo.offer('Merged', 'other', () => {});
    closeProject();
    expect(dismiss).toHaveBeenCalledTimes(2);
  });
});

describe('SaveHandler', () => {
  it('is settled when every save is done, also one that failed or that another one started', async () => {
    const saves = new SaveHandler();
    const done: string[] = [];
    const save = (name: string, ms: number) => saves.handleSave(() => new Promise<void>(resolve => setTimeout(() => { done.push(name); resolve(); }, ms)));
    void save('slow', 20);
    void save('first', 5).then(() => save('second', 30));
    const failed = saves.handleSave(() => Promise.reject(new Error('failed')));
    await saves.settled();
    expect(done).toEqual(['first', 'slow', 'second']);
    await expect(failed).rejects.toThrow('failed');
  });
});
