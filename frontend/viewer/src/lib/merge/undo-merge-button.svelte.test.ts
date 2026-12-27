import type {IChangeEntity} from '$lib/dotnet-types';
import {flushSync, mount, unmount} from 'svelte';
import {afterEach, beforeEach, describe, expect, it, vi} from 'vitest';
import UndoMergeButton from './UndoMergeButton.svelte';

const features = vi.hoisted(() => ({undoMergeEntries: true}));
const mergedInto = vi.hoisted(() => new Map<string, string>());
const undo = vi.hoisted(() => vi.fn(() => Promise.resolve()));
const getMergedInto = vi.hoisted(() => vi.fn((id: string) => Promise.resolve(mergedInto.get(id))));
vi.mock('$lib/services/feature-service', () => ({useFeatures: () => features}));
vi.mock('$lib/services/service-provider', () => ({useMiniLcmApi: () => ({getMergedInto})}));
vi.mock('$lib/services/event-bus', () => ({useProjectEventBus: () => ({onEntriesChanged: () => {}})}));
vi.mock('./merge-undo.svelte', () => ({useMergeUndo: () => ({undo})}));

describe('UndoMergeButton', () => {
  const merge = {entityId: 'source', change: {$type: 'Merge:Entry', intoId: 'target'}} as unknown as IChangeEntity;
  let app: Record<string, unknown>;
  async function show() {
    app = mount(UndoMergeButton, {target: document.body, props: {changes: [merge]}});
    flushSync();
    await new Promise(resolve => setTimeout(resolve, 10));
    flushSync();
    return document.querySelector('button');
  }
  beforeEach(() => {
    vi.clearAllMocks();
    features.undoMergeEntries = true;
    mergedInto.clear();
    mergedInto.set('source', 'target');
  });
  afterEach(() => unmount(app));

  it('undoes the merge of the change', async () => {
    const button = await show();
    expect(button?.textContent).toContain('Undo merge');
    button!.click();
    expect(undo).toHaveBeenCalledExactlyOnceWith('source');
  });

  it('is there when the remaining word was merged on, but not when this merge was undone or replaced', async () => {
    mergedInto.set('source', 'third').set('target', 'third');
    expect(await show()).toBeTruthy();
    void unmount(app);
    mergedInto.delete('target');
    expect(await show()).toBeNull();
    void unmount(app);
    mergedInto.clear();
    expect(await show()).toBeNull();
  });

  it('is not there where merging is switched off', async () => {
    features.undoMergeEntries = false;
    expect(await show()).toBeNull();
    expect(getMergedInto).not.toHaveBeenCalled();
  });
});
