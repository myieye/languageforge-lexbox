import type {IChangeEntity} from '$lib/dotnet-types';
import {flushSync, mount, unmount} from 'svelte';
import {afterEach, beforeEach, describe, expect, it, vi} from 'vitest';
import UndoMergeButton from './UndoMergeButton.svelte';

const features = vi.hoisted(() => ({undoMergeEntries: true}));
const lastMerge = vi.hoisted(() => ({commitId: undefined as string | undefined}));
const undo = vi.hoisted(() => vi.fn(() => Promise.resolve()));
const getMergeCommit = vi.hoisted(() => vi.fn(() => Promise.resolve(lastMerge.commitId)));
vi.mock('$lib/services/feature-service', () => ({useFeatures: () => features}));
vi.mock('$lib/services/service-provider', () => ({useMiniLcmApi: () => ({getMergeCommit})}));
const project = vi.hoisted(() => ({projectData: {fwProjectId: undefined as string | undefined}, api: {isMergeSynced: vi.fn(() => Promise.resolve(true))}}));
vi.mock('$project/project-context.svelte', () => ({useProjectContext: () => project}));
vi.mock('$lib/views/view-service.svelte', () => ({useViewService: () => ({currentView: {base: 'FwLite'}})}));
vi.mock('$lib/services/event-bus', () => ({useProjectEventBus: () => ({onEntriesChanged: () => {}})}));
vi.mock('./merge-undo.svelte', () => ({useMergeUndo: () => ({undo})}));

describe('UndoMergeButton', () => {
  const merge = {entityId: 'source', commitId: 'this', change: {$type: 'Merge:Entry', intoId: 'target'}} as unknown as IChangeEntity;
  const onundone = vi.fn();
  let app: Record<string, unknown>;
  async function show() {
    app = mount(UndoMergeButton, {target: document.body, props: {changes: [merge], onundone}});
    flushSync();
    await new Promise(resolve => setTimeout(resolve, 10));
    flushSync();
    return document.querySelector('button');
  }
  beforeEach(() => {
    vi.clearAllMocks();
    features.undoMergeEntries = true;
    lastMerge.commitId = 'this';
    project.projectData.fwProjectId = undefined;
  });
  afterEach(() => unmount(app));

  it('undoes the merge of the change', async () => {
    const button = await show();
    expect(button?.textContent).toContain('Undo merge');
    button!.click();
    expect(undo).toHaveBeenCalledExactlyOnceWith('source');
    await vi.waitFor(() => expect(onundone).toHaveBeenCalledOnce());
  });

  it('is not there when the merge was undone, also not when the same two were merged again', async () => {
    lastMerge.commitId = undefined;
    expect(await show()).toBeNull();
    void unmount(app);
    lastMerge.commitId = 'later';
    expect(await show()).toBeNull();
  });

  it('is not there where merging is switched off', async () => {
    features.undoMergeEntries = false;
    expect(await show()).toBeNull();
    expect(getMergeCommit).not.toHaveBeenCalled();
  });

  it('says beforehand what cannot come back, once FieldWorks can have the merge', async () => {
    const note = () => document.getElementById(document.querySelector('button')!.getAttribute('aria-describedby')!)?.textContent;
    await show();
    expect(note()).toBeUndefined();
    void unmount(app);

    project.projectData.fwProjectId = 'project';
    project.api.isMergeSynced.mockResolvedValueOnce(false);
    await show();
    expect(note()).toBeUndefined();
    void unmount(app);

    await show();
    expect(project.api.isMergeSynced).toHaveBeenLastCalledWith('source');
    expect(note()).toContain('FieldWorks Classic may have this merge already');
    expect(note()).toContain('a number, a date or an item of a list');
    expect(note()).toContain('reversal entries also keep the other meaning');
  });
});
