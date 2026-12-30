import type {IPreferencesService} from '$lib/dotnet-types/generated-types/FwLiteShared/Services';
import {startView} from '$lib/first-start/start-view.svelte';
import {ProjectStorage} from '$lib/storage/project-storage.svelte';
import {FW_LITE_VIEW} from '$lib/views/view-data';
import {ProjectContext} from '$project/project-context.svelte';
import {flushSync, mount, unmount} from 'svelte';
import {afterEach, beforeEach, describe, expect, it, vi} from 'vitest';
import StartViewCard from './StartViewCard.svelte';

const {context} = vi.hoisted(() => ({context: {} as {project: unknown, storage: unknown}}));
vi.mock('$project/project-context.svelte', async (original) => ({...await original<object>(), useProjectContext: () => context.project}));
vi.mock('$lib/storage/project-storage.svelte', async (original) => ({...await original<object>(), useProjectStorage: () => context.storage}));
vi.mock('$lib/views/view-service.svelte', () => ({useViewService: () => ({ready: true, currentView: FW_LITE_VIEW})}));

describe('the card that asks for a view', () => {
  let card: ReturnType<typeof mount> | undefined;
  let closeProject: (() => void) | undefined;

  beforeEach(() => {
    vi.spyOn(startView, 'asking', 'get').mockReturnValue(true);
    vi.spyOn(startView, 'askOnce').mockResolvedValue(true);
  });
  afterEach(async () => {
    if (card) await unmount(card);
    card = undefined;
    closeProject?.();
    vi.restoreAllMocks();
  });

  function open({inParatext = false, ownChoice = Promise.resolve<string | undefined>(undefined)} = {}) {
    let project!: ProjectContext;
    closeProject = $effect.root(() => {
      project = new ProjectContext();
    });
    project.inParatext = inParatext;
    context.project = project;
    context.storage = new ProjectStorage('test', {get: () => ownChoice} as unknown as IPreferencesService);
    card = mount(StartViewCard, {target: document.body, props: {returnFocus: () => {}}});
  }
  function shown() {
    return !!document.querySelector('section');
  }
  async function settle() {
    await new Promise(resolve => setTimeout(resolve, 5));
    flushSync();
  }

  it('shows in FW Lite itself', async () => {
    open();
    await settle();
    expect(shown()).toBe(true);
    expect(startView.askOnce).toHaveBeenCalledOnce();
  });

  it('doesn\'t show in Paratext, and uses up no opening there', async () => {
    open({inParatext: true});
    await settle();
    expect(shown()).toBe(false);
    expect(startView.askOnce).not.toHaveBeenCalled();
  });

  it('waits until it is known whether a view was chosen in the project', async () => {
    let arrive!: (view: string) => void;
    open({ownChoice: new Promise(resolve => arrive = resolve)});
    await settle();
    expect(shown()).toBe(false);
    arrive('FieldWorks');
    await settle();
    expect(shown()).toBe(false);
    expect(startView.askOnce).not.toHaveBeenCalled();
  });
});
