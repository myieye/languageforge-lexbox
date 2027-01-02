import type {IMiniLcmJsInvokable, IWritingSystem} from '$lib/dotnet-types';
import type {IProjectData} from '$lib/dotnet-types/generated-types/LcmCrdt/IProjectData';
import {UserProjectRole} from '$lib/dotnet-types/generated-types/LcmCrdt/UserProjectRole';
import {ProjectContext} from '$project/project-context.svelte';
import {afterEach, describe, expect, it, vi} from 'vitest';
import {AudioSetupService} from './audio-setup-service.svelte';
import type {MorphTypesService} from './morph-types.svelte';
import {WritingSystemService} from './writing-system-service.svelte';

const text = {wsId: 'seh', isAudio: false} as IWritingSystem;
const audio = {wsId: 'seh-Zxxx-x-audio', isAudio: true} as IWritingSystem;

describe('AudioSetupService', () => {
  let cleanupRoot: (() => void) | undefined;
  let context: ProjectContext;
  afterEach(() => {
    context?.destroy();
    cleanupRoot?.();
  });

  async function setup({role, write = true, vernacular = [text]}: {role?: UserProjectRole; write?: boolean; vernacular?: IWritingSystem[]} = {}) {
    let current = vernacular;
    const api = {
      supportedFeatures: () => Promise.resolve({write, audio: true}),
      getWritingSystems: () => Promise.resolve({vernacular: current, analysis: []}),
      getMissingAudioWritingSystems: vi.fn(() => Promise.resolve(current.some((ws) => ws.isAudio) ? [] : [audio])),
      turnOnAudio: vi.fn(() => {
        current = [...current, audio];
        return Promise.resolve(audio);
      }),
    };
    let service!: AudioSetupService;
    let writingSystems!: WritingSystemService;
    cleanupRoot = $effect.root(() => {
      context = new ProjectContext();
      context.setup({
        api: api as unknown as IMiniLcmJsInvokable,
        projectName: 'test',
        projectCode: 'test',
        projectData: role ? ({role} as IProjectData) : undefined,
      });
      writingSystems = new WritingSystemService(context, {} as MorphTypesService);
      service = new AudioSetupService(context, writingSystems);
    });
    await vi.waitFor(() => expect(context.featuresLoaded).toBe(true));
    const receive = (ws: IWritingSystem) => { current = [...current, ws]; };
    return {service, api, writingSystems, receive};
  }

  it.each([
    [UserProjectRole.Manager, true],
    [undefined, true],
    [UserProjectRole.Editor, false],
    [UserProjectRole.EditorLite, false],
  ])('lets role %s turn it on: %s', async (role, expected) => {
    const {service, api} = await setup({role});

    expect(service.canTurnOn).toBe(expected);
    if (expected) await vi.waitFor(() => expect(service.missing).toEqual([audio]));
    else expect(service.missing).toEqual([]);
    expect(api.getMissingAudioWritingSystems).toHaveBeenCalledTimes(expected ? 1 : 0);
  });

  it('is off limits in a read-only project', async () => {
    const {service} = await setup({role: UserProjectRole.Manager, write: false});
    expect(service.canTurnOn).toBe(false);
  });

  it('does not say audio is off before the writing systems are loaded', async () => {
    const {service} = await setup();
    expect(service.isOn).toBeUndefined();
    await vi.waitFor(() => expect(service.isOn).toBe(false));
  });

  it('shows the new writing system without reopening the project', async () => {
    const {service, api, writingSystems} = await setup();
    await vi.waitFor(() => expect(service.missing).toEqual([audio]));

    await service.turnOn(audio.wsId);

    expect(api.turnOnAudio).toHaveBeenCalledWith(audio.wsId);
    expect(service.isOn).toBe(true);
    expect(service.missing).toEqual([]);
    expect(writingSystems.vernacular).toEqual([text, audio]);
  });

  it.each([UserProjectRole.Manager, UserProjectRole.Editor])('shows %s a writing system from a sync', async (role) => {
    const {service, receive} = await setup({role});
    await vi.waitFor(() => expect(service.isOn).toBe(false));
    receive(audio);

    await service.refetch();

    expect(service.isOn).toBe(true);
    expect(service.missing).toEqual([]);
  });
});
