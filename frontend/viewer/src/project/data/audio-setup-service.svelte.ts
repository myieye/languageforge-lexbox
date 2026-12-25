import type {IWritingSystem} from '$lib/dotnet-types';
import {UserProjectRole} from '$lib/dotnet-types/generated-types/LcmCrdt/UserProjectRole';
import type {DetachedResourceReturn} from '$project/detached-resource';
import {type ProjectContext, useProjectContext} from '$project/project-context.svelte';
import {useWritingSystemService, type WritingSystemService} from './writing-system-service.svelte';

const symbol = Symbol.for('fw-lite-audio-setup-service');
export function useAudioSetupService(): AudioSetupService {
  const projectContext = useProjectContext();
  const writingSystemService = useWritingSystemService();
  return projectContext.getOrAdd(symbol, () => new AudioSetupService(projectContext, writingSystemService));
}

/** Recording needs an audio writing system. This adds one for a project that was set up without. */
export class AudioSetupService {
  #projectContext: ProjectContext;
  #writingSystemService: WritingSystemService;
  #missing: DetachedResourceReturn<IWritingSystem[]>;

  constructor(projectContext: ProjectContext, writingSystemService: WritingSystemService) {
    this.#projectContext = projectContext;
    this.#writingSystemService = writingSystemService;
    this.#missing = projectContext.apiResource([], (api) => api.getMissingAudioWritingSystems());
  }

  /** Everyone gets the new row and FW Lite can't remove it, so only managers add it. Projects without roles belong to the user. */
  get canTurnOn(): boolean {
    const {features, projectData} = this.#projectContext;
    return !!features.write && !!features.audio && (!projectData || projectData.role === UserProjectRole.Manager);
  }

  /** Undefined until the writing systems are loaded, so nothing flashes in projects that have audio. */
  get isOn(): boolean | undefined {
    if (!this.#writingSystemService.loaded) return undefined;
    return this.#writingSystemService.vernacular.some((ws) => ws.isAudio);
  }

  /** What a project without audio can offer this person: read-only users can't record, so they get nothing. */
  get offer(): 'turnOn' | 'ask' | undefined {
    const {features} = this.#projectContext;
    if (this.isOn !== false || !features.write || !features.audio) return undefined;
    if (!this.canTurnOn) return 'ask';
    return this.missing.length ? 'turnOn' : undefined;
  }

  /** The audio writing systems that can be added for texts without one. Empty for people who can't add them. */
  get missing(): IWritingSystem[] {
    return this.canTurnOn ? this.#missing.current : [];
  }

  async turnOn(audioWsId: string): Promise<void> {
    await this.#projectContext.api.turnOnAudio(audioWsId);
    await this.refetch();
  }

  async refetch(): Promise<void> {
    await Promise.all([this.#writingSystemService.refetch(), this.canTurnOn ? this.#missing.refetch() : undefined]);
  }
}
