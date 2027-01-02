import {beforeEach, describe, expect, it, vi} from 'vitest';
import type {ProjectContext} from '$project/project-context.svelte';
import type {IEntriesChangedEvent} from '$lib/dotnet-types/generated-types/FwLiteShared/Events/IEntriesChangedEvent';
import {SaveHandler} from '$lib/services/save-event-service.svelte';
import {flushSync} from 'svelte';
import {OpenNotice} from '$lib/restore/open-notice';
import {MergeUndo} from './merge-undo.svelte';

const dismiss = vi.fn();
const dismissOther = vi.fn();
const display = vi.fn();
let pressUndo: () => void;
vi.mock('$lib/notifications/notifications', () => ({
  // eslint-disable-next-line @typescript-eslint/naming-convention -- the name of the class
  AppNotification: {display: (message: string) => { display(message); }, displayAction: (_message: string, action: {callback: () => void}) => {
    pressUndo = action.callback;
    return dismiss;
  }},
}));

describe('MergeUndo', () => {
  const undoMergeEntries = vi.fn(() => new Promise(resolve => setTimeout(resolve)));
  const getEntry = vi.fn(() => Promise.resolve<object | undefined>(undefined));
  const listeners = new Set<(event: {changedEntryIds: string[]}) => void>();
  const notifyChanged = (...changedEntryIds: string[]) => listeners.forEach(listener => listener({changedEntryIds}));
  const onProjectEntriesChanged = (_: string, listener: (event: IEntriesChangedEvent) => void) => {
    listeners.add(listener as never);
    return () => listeners.delete(listener as never);
  };
  function create() {
    let mergeUndo!: MergeUndo;
    const projectContext = {api: {undoMergeEntries, getEntry}, projectCode: 'test'} as unknown as ProjectContext;
    const openNotice = new OpenNotice(projectContext);
    const stop = $effect.root(() => {
      mergeUndo = new MergeUndo(projectContext, new SaveHandler(), {onProjectEntriesChanged}, openNotice);
    });
    flushSync();
    return {mergeUndo, openNotice, closeProject: () => { stop(); openNotice.closeProject(); }};
  }
  beforeEach(() => vi.clearAllMocks());

  it('undoes once when it is pressed twice, and then calls back', async () => {
    const {mergeUndo} = create();
    const onundone = vi.fn();
    mergeUndo.offer('Merged', 'source', 'numba', onundone);
    pressUndo();
    pressUndo();
    await vi.waitFor(() => expect(onundone).toHaveBeenCalled());
    expect(undoMergeEntries).toHaveBeenCalledExactlyOnceWith('source');
  });

  it('takes the offer away when the merge is undone elsewhere, or the project is closed', async () => {
    const {mergeUndo, closeProject} = create();
    mergeUndo.offer('Merged', 'source', 'numba', () => {});
    await mergeUndo.undo('source');
    expect(dismiss).toHaveBeenCalledTimes(1);
    mergeUndo.offer('Merged', 'other', 'numba', () => {});
    closeProject();
    expect(dismiss).toHaveBeenCalledTimes(2);
    expect(listeners.size).toBe(0);
  });

  it('says so instead when somebody else brings the word back', async () => {
    const {mergeUndo} = create();
    mergeUndo.offer('Merged', 'source', 'numba', () => {});
    notifyChanged('other');
    notifyChanged('source'); // an edit from before the merge, which arrives late
    await vi.waitFor(() => expect(getEntry).toHaveBeenCalledExactlyOnceWith('source'));
    expect(dismiss).not.toHaveBeenCalled();

    getEntry.mockResolvedValueOnce({}).mockResolvedValueOnce({});
    notifyChanged('source');
    notifyChanged('source');
    await vi.waitFor(() => expect(display).toHaveBeenCalledExactlyOnceWith(expect.stringContaining('numba is there again')));
    expect(dismiss).toHaveBeenCalledTimes(1);
  });

  it('shows only the message of the last merge, but still says so when the one before did not last', async () => {
    const {mergeUndo} = create();
    mergeUndo.offer('Merged', 'first', 'numba', () => {});
    mergeUndo.offer('Merged', 'second', 'moto', () => {});
    expect(dismiss).toHaveBeenCalledTimes(1);

    getEntry.mockResolvedValueOnce({});
    notifyChanged('first');
    await vi.waitFor(() => expect(display).toHaveBeenCalledExactlyOnceWith(expect.stringContaining('numba is there again')));
    expect(dismiss).toHaveBeenCalledTimes(1);
  });

  it('shares its place with the message about a deletion', () => {
    const {mergeUndo, openNotice, closeProject} = create();
    mergeUndo.offer('Merged', 'source', 'numba', () => {});
    openNotice.show('deleted', () => dismissOther);
    expect(dismiss).toHaveBeenCalledTimes(1);
    mergeUndo.offer('Merged', 'other', 'numba', () => {});
    expect(dismissOther).toHaveBeenCalledTimes(1);
    closeProject();
  });

  it('says nothing about it when the user undid the merge', async () => {
    const {mergeUndo} = create();
    mergeUndo.offer('Merged', 'source', 'numba', () => {});
    getEntry.mockResolvedValue({});
    const undo = mergeUndo.undo('source');
    notifyChanged('source');
    await undo;
    notifyChanged('source');
    await new Promise(resolve => setTimeout(resolve, 10));
    expect(display).not.toHaveBeenCalled();
    getEntry.mockResolvedValue(undefined);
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
